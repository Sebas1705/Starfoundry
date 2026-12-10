using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Starfoundry.Sim;

/// <summary>What a save file says about the game it holds.</summary>
public sealed record SaveInfo(long Ticks, ulong Checksum, GameMode Mode, ulong GalaxySeed, bool Threats, int Player, bool StationRules = false, bool Structures = false, WorldRules? Rules = null, string? ScenarioId = null);

/// <summary>The whole state of a world at one moment, to save the commands that follow it with (see <see cref="SaveGame.Capture"/>).</summary>
public sealed record WorldSnapshot(long Tick, int LogCount, byte[] State);

/// <summary>
/// Saving and loading ([ADR 0071](docs/adr/0071-saves-are-a-state-snapshot-and-a-command-tail.md)). A save is a snapshot of the whole state of the
/// world plus the command tail: the commands after the snapshot, including those submitted and not applied yet. Loading creates the same starting
/// world, puts the snapshot into it and plays the tail, which the deterministic simulation ([ADR 0002](docs/adr/0002-deterministic-simulation-core.md))
/// guarantees ends in the same state, so loading takes the same time after ten minutes and after twenty hours. A file that is damaged, was made
/// with other content or by a build whose state has another layout is refused instead of loaded wrong.
/// </summary>
public static class SaveGame
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("SFSV");
    private const byte Version = 2;
    private const int HashLength = 32;
    private const int MaxState = 256 * 1024 * 1024;

    /// <summary>The layout of the state a save holds: only a build with the same one can load it.</summary>
    public static ulong StateLayout => StateCodec.LayoutHash;

    /// <summary>Takes the state of the world now. <see cref="Write"/> does this itself unless it is given an earlier one.</summary>
    public static WorldSnapshot Capture(SimWorld world, ScenarioDef? scenario = null) =>
        new(world.Tick, world.Log.Count, StateCodec.Write(world, Externals(world, scenario)));

    private static object?[] Externals(SimWorld world, ScenarioDef? scenario) =>
        new object?[] { world.Content, world.Network.Rules, world.Network.Galaxy, scenario };

    /// <summary>
    /// Writes the save. <paramref name="from"/> is an earlier snapshot of this same world: the commands logged since then become the tail, and loading
    /// plays those ticks again.
    /// </summary>
    public static void Write(Stream stream, SimWorld world, ContentDb content, GameMode mode, ulong galaxySeed, bool threats, int player, bool stationRules = false,
        bool structures = false, WorldRules? rules = null, ScenarioDef? scenario = null, WorldSnapshot? from = null)
    {
        from ??= Capture(world, scenario);
        var tail = world.Log.Skip(from.LogCount).Concat(world.Pending).ToList();

        var body = new MemoryStream();
        using (var w = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Magic);
            w.Write(Version);
            w.Write(world.Tick);
            w.Write(world.Checksum());
            w.Write(player);
            w.Write(StateLayout);
        }
        CommandCodec.WriteLog(body, tail, scenario?.HeaderHash(content) ?? content.Hash, mode, galaxySeed, threats, stationRules, structures, rules, scenario?.Id);

        var packed = new MemoryStream();
        using (var z = new DeflateStream(packed, CompressionLevel.Fastest, leaveOpen: true)) z.Write(from.State);
        using (var w = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(from.Tick);
            w.Write(from.State.Length);
            w.Write((int)packed.Length);
            w.Write(packed.GetBuffer(), 0, (int)packed.Length);
        }

        var bytes = body.GetBuffer().AsSpan(0, (int)body.Length);
        stream.Write(bytes);
        stream.Write(SHA256.HashData(bytes));
    }

    /// <summary>Reads only the header (how long the game was, its mode and seed), without restoring anything.</summary>
    public static SaveInfo Peek(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var (ticks, checksum, player, _) = ReadHeader(r);
        CommandCodec.ReadLog(stream, out _, out var mode, out ulong seed, out bool threats, out bool stationRules, out bool structures, out var rules, out string? scenarioId);
        return new SaveInfo(ticks, checksum, mode, seed, threats, player, stationRules, structures, rules, scenarioId);
    }

    /// <summary>
    /// Rebuilds the saved world. Throws <see cref="InvalidDataException"/> if the file is not a save, is damaged, was recorded with other content or by
    /// another version of the simulation, or does not come to the state it was saved in. The returned world's <see cref="SimWorld.Log"/> holds only
    /// the commands applied since the snapshot.
    /// </summary>
    public static SimWorld Read(Stream stream, ContentDb content, out SaveInfo info, ScenarioCatalog? catalog = null)
    {
        var all = new MemoryStream();
        stream.CopyTo(all);
        byte[] bytes = all.ToArray();

        // The header first, so that a save from another version says so instead of "damaged".
        var file = new MemoryStream(bytes, writable: false);
        long ticks;
        ulong checksum, layout;
        int player;
        using (var r = new BinaryReader(file, Encoding.UTF8, leaveOpen: true))
            (ticks, checksum, player, layout) = ReadHeader(r);
        if (layout != StateLayout) throw new InvalidDataException("The save was made by another version of the game and cannot be loaded.");
        if (bytes.Length < file.Position + HashLength
            || !SHA256.HashData(bytes.AsSpan(0, bytes.Length - HashLength)).AsSpan().SequenceEqual(bytes.AsSpan(bytes.Length - HashLength)))
            throw new InvalidDataException("The save is damaged: its checksum does not match.");

        try
        {
            return Restore(file, content, catalog, ticks, checksum, player, out info);
        }
        catch (Exception e) when (e is not InvalidDataException)
        {
            throw new InvalidDataException("The save is damaged: " + e.Message, e);
        }
    }

    private static SimWorld Restore(MemoryStream file, ContentDb content, ScenarioCatalog? catalog, long ticks, ulong checksum, int player, out SaveInfo info)
    {
        var tail = CommandCodec.ReadLog(file, out ulong hash, out var mode, out ulong seed, out bool threats, out bool stationRules,
            out bool structures, out var rules, out string? scenarioId);
        ScenarioDef? scenario = null;
        if (scenarioId is not null)
        {
            if (catalog is null || catalog.Find(scenarioId) is not { } found)
                throw new InvalidDataException($"The save belongs to the scenario '{scenarioId}', which this game does not have.");
            scenario = found;
        }
        if (hash != (scenario?.HeaderHash(content) ?? content.Hash))
            throw new InvalidDataException("The save was made with other game content and cannot be loaded.");
        if (scenario is not null && seed == 0) throw new InvalidDataException("A scenario save needs a galaxy seed.");

        long snapshotTick;
        byte[] state;
        using (var r = new BinaryReader(file, Encoding.UTF8, leaveOpen: true))
        {
            snapshotTick = r.ReadInt64();
            int size = r.ReadInt32(), packedSize = r.ReadInt32();
            if (snapshotTick < 0 || snapshotTick > ticks || size < 0 || size > MaxState || packedSize < 0 || packedSize != file.Length - file.Position - HashLength)
                throw new InvalidDataException("The save is damaged: its state has an impossible size.");
            state = new byte[size];
            using var z = new DeflateStream(new MemoryStream(r.ReadBytes(packedSize)), CompressionMode.Decompress);
            z.ReadExactly(state);
        }

        var world = scenario is not null ? SimWorld.CreateScenario(content, scenario, seed, rules)
            : seed != 0 ? SimWorld.CreateGalaxy(content, mode, seed, threats, stationRules, structures, rules) : new SimWorld(new BeltNetwork(content, mode, rules: rules));
        StateCodec.Read(state, world, Externals(world, scenario));
        if (world.Tick != snapshotTick) throw new InvalidDataException("The save is damaged: its state is from another moment.");

        int next = 0;
        while (world.Tick < ticks)
        {
            while (next < tail.Count && tail[next].Tick <= world.Tick) { world.Submit(tail[next].Player, tail[next].Command); next++; }
            world.Step();
        }
        for (; next < tail.Count; next++) world.Submit(tail[next].Player, tail[next].Command); // submitted, not applied yet
        if (world.Checksum() != checksum) throw new InvalidDataException("The save did not come back to the state it was saved in.");

        info = new SaveInfo(ticks, checksum, mode, seed, threats, player, stationRules, structures, rules, scenarioId);
        return world;
    }

    private static (long Ticks, ulong Checksum, int Player, ulong Layout) ReadHeader(BinaryReader r)
    {
        try
        {
            var magic = r.ReadBytes(Magic.Length);
            if (!magic.AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Not a save file.");
            byte version = r.ReadByte();
            if (version != Version) throw new InvalidDataException($"Unsupported save version {version}.");
            return (r.ReadInt64(), r.ReadUInt64(), r.ReadInt32(), r.ReadUInt64());
        }
        catch (EndOfStreamException e)
        {
            throw new InvalidDataException("The save is cut short.", e);
        }
    }
}
