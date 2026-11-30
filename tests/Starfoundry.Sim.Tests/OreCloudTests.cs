using System.Text.Json.Nodes;
using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0063: ore clouds (zones of thin, medium and rich loose ore, a starter cluster at every anchor), their legacy flag and log version 37.</summary>
public class OreCloudTests
{
    private const ulong Seed = 20261128UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static SimWorld World(WorldRules? rules = null, ulong seed = Seed, ContentDb? content = null) =>
        SimWorld.CreateGalaxy(content ?? C, GameMode.Sandbox, seed, threats: false, stationRules: false, structures: true, rules: rules);

    private static JsonObject Root() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "core.json")))!.AsObject();

    /// <summary>The rocks within <paramref name="radius"/> cells of a point, in cells.</summary>
    private static List<FieldRock> Within(SimWorld w, long px, long py, long pz, long radius)
    {
        var net = w.Network;
        var f = net.EffectiveField!;
        var list = new List<FieldRock>();
        var tmp = new List<FieldRock>();
        long s = f.SectorCells;
        for (long cx = (px - radius) / s - 1; cx <= (px + radius) / s + 1; cx++)
            for (long cy = (py - radius) / s - 1; cy <= (py + radius) / s + 1; cy++)
                for (long cz = (pz - radius) / s - 1; cz <= (pz + radius) / s + 1; cz++)
                {
                    tmp.Clear();
                    ClusterField.Generate(f, f.Clusters!, net.Galaxy!.Systems, net.Galaxy.Seed, (int)cx, (int)cy, (int)cz, net.Rules.LegacyResources ? 100 : net.Rules.ResourceDensityPercent, tmp);
                    foreach (var r in tmp)
                    {
                        double dx = r.X - px, dy = r.Y - py, dz = r.Z - pz;
                        if (dx * dx + dy * dy + dz * dz <= (double)radius * radius) list.Add(r);
                    }
                }
        return list;
    }

    // ---- the flag and the log -----------------------------------------------------------------------------------

    [Fact]
    public void The_flag_is_bit_64_of_the_fourth_flags_byte_roundtrips_and_hashes_as_default_rules()
    {
        var r = new WorldRules().WithLegacyOreClouds(true);
        Assert.True(r.LegacyOreClouds);
        Assert.False(WorldRules.Default.LegacyOreClouds);
        Assert.Equal(r, WorldRules.Deserialize(r.Serialize()));
        Assert.True(r.HashesAsDefault);
        Assert.True(r.AnyLegacy);
        Assert.False(r.WithoutLegacyFlags().LegacyOreClouds);
        Assert.True(r.WithoutLegacyFlags().IsDefault);
        Assert.True(r.WithLegacyKineticDamage(true).LegacyOreClouds);
        Assert.True(r.WithLegacyOreClouds(false).IsDefault);
        Assert.Equal(WorldRules.Default.HashBytes(), r.HashBytes());
    }

    [Fact]
    public void A_new_log_is_version_37_and_older_logs_read_with_the_flag_on()
    {
        var fresh = new MemoryStream();
        CommandCodec.WriteLog(fresh, new List<LoggedCommand>(), C.Hash, GameMode.Sandbox, Seed, structures: true);
        var bytes = fresh.ToArray();
        Assert.Equal(37, bytes[4]);
        CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyOreClouds);
        for (byte version = 8; version <= 36; version++)
        {
            var old = (byte[])bytes.Clone();
            old[4] = version;
            CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
            Assert.True(rules.LegacyOreClouds, $"version {version}");
            Assert.True(rules.HashesAsDefault, $"version {version}");
        }
    }

    [Fact]
    public void A_log_of_version_36_replays_byte_for_byte_with_the_old_field()
    {
        var recorded = World(new WorldRules().WithLegacyOreClouds(true));
        recorded.Submit(0, new SetThrust(0, 0, PlayerRules.ThrustScale));
        recorded.Step(900);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: recorded.Network.Rules);
        var old = ms.ToArray();
        old[4] = 36;
        var log = CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.True(rules.LegacyOreClouds);
        var replay = SimWorld.Replay(log, recorded.Tick, initial: World(rules));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        Assert.False(replay.Network.HasOreClouds);
        Assert.True(World().Network.HasOreClouds);
    }

    [Fact]
    public void Content_without_the_block_leaves_the_flag_with_no_effect_and_the_hash_covers_the_block_only_when_present()
    {
        var root = Root();
        root["world"]!["scale"]!.AsObject().Remove("clouds");
        var without = ContentDb.FromJson(root.ToJsonString());
        Assert.Null(without.World!.Scale!.Clouds);
        Assert.NotNull(C.World!.Scale!.Clouds);
        Assert.NotEqual(C.Hash, without.Hash);
        var a = World(content: without);
        var b = World(new WorldRules().WithLegacyOreClouds(true), content: without);
        a.Step(300); b.Step(300);
        Assert.False(a.Network.HasOreClouds);
        Assert.Equal(a.Checksum(), b.Checksum());
        Assert.Null(a.Network.OreZoneAt(0, 0, 0));
    }

    // ---- the content ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_shipped_block_is_validated()
    {
        var k = C.World!.Scale!.Clouds!;
        Assert.Equal(3, k.LatticeCells.Length);
        Assert.True(k.ThinBelow < k.RichFrom);
        Assert.True(k.ExclusionCells < k.StarterDistanceMin);

        void Bad(Action<JsonObject> edit)
        {
            var root = Root();
            edit(root["world"]!["scale"]!["clouds"]!.AsObject());
            Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(root.ToJsonString()));
        }
        Bad(c => c["bogus"] = 1);                                                       // unknown key
        Bad(c => c["thin_below"] = 900);                                                // the thin zone must end before the rich one starts
        Bad(c => c["lattice_cells"] = JsonNode.Parse("[60000,150000,400000]"));         // octaves fall from coarse to fine
        Bad(c => c["lattice_cells"] = JsonNode.Parse("[400000,150000,5000]"));          // the finest octave is at least two rock sectors
        Bad(c => c["octave_weights"] = JsonNode.Parse("[1,2]"));                        // three octaves
        Bad(c => c["curve"]![0]!["n"] = 5);                                             // starts at noise 0
        Bad(c => c["curve"]![1]!["medium_permille"] = 1000);                            // shares must fit 1000
        Bad(c => c["parents"]!["none_percent"] = JsonNode.Parse("[60,30,95]"));         // none and one together must fit 100
        Bad(c => c["richness_weights"] = JsonNode.Parse("[[1,1,1,1,1],[1,1,1,1,1]]"));  // three zones
        Bad(c => c["starter"]!["exclusion_cells"] = 100);                               // must hold the biggest giant
        Bad(c => c["starter"]!["exclusion_cells"] = 30000);                             // and stay under the starter distance
        Bad(c => c["starter"]!["distance_cells"] = JsonNode.Parse("[18000,90000]"));    // the starter must fit its super-sector
        Bad(c => c["starter"]!["richness"] = 9);

        var tuned = Root();
        tuned["world"]!["scale"]!["clouds"]!["regional_ore_percent"] = 40;
        Assert.NotEqual(C.Hash, ContentDb.FromJson(tuned.ToJsonString()).Hash);
    }

    // ---- the world -------------------------------------------------------------------------------------------------

    [Fact]
    public void Every_start_has_rocks_in_scanner_range_and_a_starter_cluster_near()
    {
        foreach (ulong seed in new ulong[] { Seed, 1, 2, 3, 4, 5 })
        {
            var w = World(seed: seed);
            var net = w.Network;
            long cu = Units.CellUnits;
            var ship = net.GetPlayerInfo(0);
            long px = ship.X / cu, py = ship.Y / cu, pz = ship.Z / cu;
            var rocks = Within(w, px, py, pz, net.ScanRangeCells(0));
            Assert.True(rocks.Count >= 20, $"seed {seed}: {rocks.Count} rocks in scanner range");
            var f = net.EffectiveField!;
            Assert.Empty(Within(w, px, py, pz, f.ExclusionCells));
            var near = net.ClustersNear(ship.X, ship.Y, ship.Z, 40_000);
            Assert.NotEmpty(near);
            Assert.Contains(near, p => IntMath.Length(p.X - px, p.Y - py, p.Z - pz) <= 26_000);
        }
    }

    [Fact]
    public void Thin_zones_are_sparse_but_never_empty_and_every_zone_appears()
    {
        var counts = new List<int>[] { new(), new(), new() };
        foreach (ulong seed in new ulong[] { Seed, 7, 8 })
        {
            var w = World(seed: seed);
            long cu = Units.CellUnits;
            var rng = new SplitMix64(seed);
            for (int tries = 0; tries < 600 && counts.Any(c => c.Count < 6 * (seed == Seed ? 1 : 2)); tries++)
            {
                long x = rng.Next(0, 400_000) - 200_000, y = rng.Next(0, 400_000) - 200_000, z = rng.Next(0, 400_000) - 200_000;
                int zone = w.Network.OreZoneAt(x * cu, y * cu, z * cu)!.Value.Zone;
                if (counts[zone].Count >= 6) continue;
                counts[zone].Add(Within(w, x, y, z, 40_000).Count);
            }
        }
        Assert.All(counts, c => Assert.True(c.Count > 0, "every zone appears"));
        Assert.All(counts.SelectMany(c => c), n => Assert.True(n > 0, "a scan sphere holds at least one rock"));
        Assert.True(counts[0].Average() < counts[1].Average() && counts[1].Average() < counts[2].Average());
    }

    [Fact]
    public void The_zone_is_a_pure_function_of_the_seed_and_changes_smoothly()
    {
        var a = World(); var b = World(); var other = World(seed: Seed + 1);
        long cu = Units.CellUnits;
        int differ = 0;
        for (int i = 0; i < 30; i++)
        {
            long x = i * 41_000L - 600_000, y = i * 17_000L, z = -i * 29_000L;
            var za = a.Network.OreZoneAt(x * cu, y * cu, z * cu)!.Value;
            Assert.Equal(za, b.Network.OreZoneAt(x * cu, y * cu, z * cu)!.Value);
            Assert.InRange(za.Noise, 0, 1023);
            if (za.Noise != other.Network.OreZoneAt(x * cu, y * cu, z * cu)!.Value.Noise) differ++;
            var step = a.Network.OreZoneAt((x + 2_000) * cu, y * cu, z * cu)!.Value;
            Assert.True(Math.Abs(step.Noise - za.Noise) < 60, "two kilometres apart the noise barely moves");
        }
        Assert.True(differ > 20);
    }

    [Fact]
    public void A_cloned_world_keeps_its_clouds_and_the_checksum()
    {
        var w = World();
        w.Step(120);
        var clone = w.Network.Clone();
        Assert.True(clone.HasOreClouds);
        Assert.Equal(w.Checksum(), clone.Checksum());
        w.Step(300); clone.Step(300);
        Assert.Equal(w.Checksum(), clone.Checksum());
    }
}
