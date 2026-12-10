using System.Reflection;
using System.Security.Cryptography;
using Starfoundry.Balance;
using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0071: a save is a snapshot of the whole state plus the command tail, and a loaded world is the world that was saved.</summary>
public class StateSnapshotTests
{
    private static readonly ContentDb C = TestContent.CoreFloor;
    private const ulong Seed = 20261121UL;
    private static long Cu => Units.CellUnits;

    private static byte[] Save(SimWorld w, ulong seed, bool threats, bool structures, WorldSnapshot? from = null, ScenarioDef? scenario = null, ContentDb? content = null)
    {
        var ms = new MemoryStream();
        SaveGame.Write(ms, w, content ?? w.Content!, w.Mode, seed, threats, player: 0, structures: structures,
            rules: w.Network.Rules.IsDefault && scenario is null ? null : w.Network.Rules, scenario: scenario, from: from);
        return ms.ToArray();
    }

    private static SimWorld Load(byte[] bytes, ContentDb content, ScenarioCatalog? catalog = null) =>
        SaveGame.Read(new MemoryStream(bytes), content, out _, catalog);

    private static void AssertSame(SimWorld expected, SimWorld actual)
    {
        Assert.Equal(expected.Tick, actual.Tick);
        Assert.Null(WorldCompare.FirstDifference(expected, actual));
        Assert.Equal(expected.Checksum(), actual.Checksum());
        actual.ValidateInvariants();
    }

    // ---- guards against a field that is not saved ---------------------------------------------

    [Fact]
    public void EveryFieldOfTheStateIsOfAKindTheSnapshotCanSave() =>
        Assert.Empty(StateCodec.UnsupportedFields(typeof(SimWorld)));

    [Fact]
    public void OnlyTheHistoryAndScratchOfTheCommandLayerAreLeftOut()
    {
        var left = typeof(SimWorld).Assembly.GetTypes()
            .SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(f => f.IsDefined(typeof(NotSavedAttribute), false))
            .Select(f => $"{f.DeclaringType!.Name}.{f.Name}")
            .OrderBy(n => n, StringComparer.Ordinal);
        Assert.Equal(WorldCompare.NotCompared.Select(n => "SimWorld." + n), left);
    }

    [Fact]
    public void TheSimulationKeepsNoStateOutsideItsObjects()
    {
        // A static that can change would be state no snapshot reaches.
        var mutable = typeof(SimWorld).Assembly.GetTypes()
            .Where(t => !t.FullName!.Contains('<'))
            .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(f => !f.IsInitOnly && !f.IsLiteral)
            .Select(f => $"{f.DeclaringType!.Name}.{f.Name}");
        Assert.Empty(mutable);
    }

    [Fact]
    public void TheComparisonNoticesOneChangedCounter()
    {
        var a = SimWorld.CreateGalaxy(C, GameMode.Campaign, Seed, threats: true, structures: true);
        var b = Load(Save(a, Seed, true, true), C);
        AssertSame(a, b);
        typeof(BeltNetwork).GetField("_usedSum", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(b.Network, 1L);
        typeof(BeltNetwork).GetField("<FuelStarvedTicks>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(b.Network, 7L);
        Assert.NotNull(WorldCompare.FirstDifference(a, b));
    }

    // ---- loading and playing on equals the full replay ------------------------------------------

    /// <summary>
    /// Replays the log from the first tick; at several points saves and loads, then plays the rest of the log in both the loaded world and the one
    /// that only ever replayed, comparing them on the way and at the end.
    /// </summary>
    private static void LoadedWorldsFollowTheReplay(SimWorld played, Func<SimWorld> create, ulong seed, bool threats, bool structures,
        ScenarioDef? scenario = null, ScenarioCatalog? catalog = null)
    {
        var log = played.Log;
        long end = played.Tick;
        ContentDb content = played.Content!;

        static void Advance(SimWorld w, IReadOnlyList<LoggedCommand> log, ref int next, long until)
        {
            while (w.Tick < until)
            {
                while (next < log.Count && log[next].Tick <= w.Tick) { w.Submit(log[next].Player, log[next].Command); next++; }
                w.Step();
            }
        }

        var replay = create();
        int at = 0;
        var loaded = new List<(SimWorld World, int Next)>();
        foreach (int percent in new[] { 5, 35, 65, 90 })
        {
            long tick = end * percent / 100;
            Advance(replay, log, ref at, tick);
            var world = Load(Save(replay, seed, threats, structures, scenario: scenario), content, catalog);
            AssertSame(replay, world);
            loaded.Add((world, at));

            // Every world loaded earlier keeps up with the replay, across further saves and loads of itself.
            for (int i = 0; i < loaded.Count - 1; i++)
            {
                var (w, next) = loaded[i];
                Advance(w, log, ref next, tick);
                AssertSame(replay, w);
                loaded[i] = (w, next);
            }
        }
        Advance(replay, log, ref at, end);
        Assert.Equal(played.Checksum(), replay.Checksum()); // the log is the whole game
        foreach (var (w, from) in loaded)
        {
            int next = from;
            Advance(w, log, ref next, end);
            AssertSame(replay, w);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void StructureCampaign_StationsJumpsAndCombat()
    {
        var bot = new StructureBot(C, Seed);
        bot.Run(75 * 60);
        var w = bot.World;
        Assert.True(w.Network.StationsFounded > 0 && w.Network.WavesSpawned > 0, "the game has to hold something worth saving");
        LoadedWorldsFollowTheReplay(w, () =>
        {
            var fresh = SimWorld.CreateGalaxy(C, GameMode.Campaign, Seed, threats: true, structures: true);
            fresh.Network.EnsurePlayer(0);
            return fresh;
        }, Seed, threats: true, structures: true);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ClassicBaseUnderWaves()
    {
        var bot = new Balance.BalanceBot(C, Seed) { ActionDelaySeconds = 15, Turrets = 3, Walls = 4, Bays = 2, ExtraPlateLine = true, Upgrades = 2, ObserveAfterSeconds = 40 * 60 };
        bot.Run(40 * 60);
        var w = bot.World;
        Assert.True(w.Network.WavesSpawned > 0);
        LoadedWorldsFollowTheReplay(w, () =>
        {
            var fresh = SimWorld.CreateGalaxy(C, GameMode.Campaign, Seed, threats: true);
            fresh.Network.EnsurePlayer(0);
            return fresh;
        }, Seed, threats: true, structures: false);
    }

    // ---- states that are hard to reach with commands --------------------------------------------

    /// <summary>A structure world with two systems, stations in both, a fight going on, a station just lost (salvage) and the ship being rebuilt.</summary>
    private static SimWorld Busy()
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, threats: true, structures: true);
        var n = w.Network;
        n.EnsurePlayer(0);
        for (int i = 0; i < C.Items.Count; i++) n.GiveItems(0, i, 40);
        var ship = n.GetStructure(n.ShipStructure(0));

        int Station(long cellsX)
        {
            int s = n.CreateStructure(0, StructureKind.Station, ship.OriginX + cellsX * Cu, ship.OriginY, ship.OriginZ);
            n.AddStructureModuleUnchecked(s, 0, 0, 0, ModuleKind.Core);
            n.AddStructureModuleUnchecked(s, 1, 0, 0, ModuleKind.Reactor);
            n.AddStructureModuleUnchecked(s, -1, 0, 0, ModuleKind.Defence);
            for (int i = 0; i < C.Items.Count; i++) n.GiveStock(s, i, 25);
            return s;
        }

        Station(300);
        int doomed = Station(600);
        w.Submit(0, new Jump(n.Galaxy!.Systems[0].Lanes[0]));
        w.Step();
        Assert.True(w.LastResults[0].Ok, w.LastResults[0].Reject.ToString());
        w.Step(30 * 60);
        Assert.NotEqual(0, n.CurrentSystem(0));
        ship = n.GetStructure(n.ShipStructure(0));
        Station(200); // in the second system

        // A wave in the system the ship is in, waited for until it is here and shooting.
        n.ScheduleWave(n.CurrentSystem(0));
        for (int t = 0; t < 30 * 600 && n.EnemyCount == 0; t++) w.Step();
        w.Step(30);
        n.HitModule(doomed, 0, 0, 0, 1_000_000);
        var cockpit = n.GetStructure(n.ShipStructure(0)).Modules.First(m => m.Value == ModuleKind.Cockpit).Key;
        n.HitModule(n.ShipStructure(0), cockpit.Mx, cockpit.My, cockpit.Mz, 1_000_000);
        w.Step(1);
        return w;
    }

    [Fact]
    public void MidFightWithSalvageARebuildAndStationsInTwoSystems()
    {
        var w = Busy();
        var n = w.Network;
        Assert.True(n.IsShipRebuilding(0));
        Assert.Contains(n.Pickups(), p => p.Salvage);
        Assert.True(n.EnemyCount > 0, "the fight should still be going on");

        var loaded = Load(Save(w, Seed, true, true), C);
        AssertSame(w, loaded);
        for (int round = 0; round < 8; round++)
        {
            foreach (var x in new[] { w, loaded })
            {
                x.Submit(0, new SetThrust(round % 2 == 0 ? PlayerRules.ThrustScale : 0, 0, 0));
                x.Submit(0, new Scan());
                x.Step(30 * 45);
            }
            AssertSame(w, loaded);
        }
    }

    [Fact]
    public void ABaseWithItemsInFlightAndItsStatisticsCarriesOn()
    {
        var w = new SimWorld(C, GameMode.Sandbox);
        w.Network.EnsurePlayer(0);
        w.Submit(0, new PlaceMachine(0, 0, 0, C.MachineIndex("core:extractor"), C.RecipeIndex("core:mine_iron")));
        w.Submit(0, new PlaceSegment(1, 0, 0, Dir.PosX, 3, BeltTier.Mk1));
        w.Submit(0, new PlaceMachine(4, 0, 0, C.MachineIndex("core:smelter"), -1));
        w.Submit(0, new ConnectFromMachine(0, 0));
        w.Submit(0, new ConnectToMachine(0, 1));
        w.Submit(0, new SetRecipe(1, C.RecipeIndex("core:smelt_iron")));
        w.Step(30 * 60);
        int ore = C.ItemIndex("core:iron_ore");
        Assert.True(w.Network.InTransit > 0 && w.Network.ProducedTotal(ore) > 0);

        var loaded = Load(Save(w, 0, false, false), C);
        AssertSame(w, loaded);
        // The counters outside the hash come back too: the statistics panel and the goals read the same figures.
        for (int i = 0; i < C.Items.Count; i++)
            Assert.Equal((w.Network.ProducedTotal(i), w.Network.UsedTotal(i), w.Network.MinedTotal(i)), (loaded.Network.ProducedTotal(i), loaded.Network.UsedTotal(i), loaded.Network.MinedTotal(i)));
        Assert.True(loaded.Network.UsedTotal(ore) > 0);

        w.Step(30 * 60);
        loaded.Step(30 * 60);
        AssertSame(w, loaded);
    }

    [Fact]
    public void AScenarioKeepsItsScenario()
    {
        var catalog = ScenarioCatalog.FromDirectory(C, Path.Combine(AppContext.BaseDirectory, "content", "scenarios"));
        var def = catalog.All[0];
        var w = SimWorld.CreateScenario(C, def, Seed);
        w.Network.EnsurePlayer(0);
        w.Step(300);
        var loaded = Load(Save(w, Seed, true, true, scenario: def), C, catalog);
        AssertSame(w, loaded);
        w.Step(600);
        loaded.Step(600);
        AssertSame(w, loaded);
    }

    // ---- the command tail -----------------------------------------------------------------------

    [Fact]
    public void AnEarlierSnapshotIsBroughtUpToDateByTheTail()
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, structures: true);
        w.Network.EnsurePlayer(0);
        w.Step(100);
        w.Submit(0, new SetThrust(PlayerRules.ThrustScale, 0, 0)); // applied before the snapshot
        w.Step(50);
        var snapshot = SaveGame.Capture(w);
        w.Submit(0, new SetThrust(0, 0, PlayerRules.ThrustScale));
        w.Step(200);
        w.Submit(0, new Scan());
        w.Step(10);

        var loaded = Load(Save(w, Seed, false, true, from: snapshot), C);
        AssertSame(w, loaded);
        Assert.Equal(2, loaded.Log.Count); // only the tail
    }

    [Fact]
    public void CommandsNotAppliedYetAreSavedAndAppliedByTheNextTick()
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, structures: true);
        w.Network.EnsurePlayer(0);
        var snapshot = SaveGame.Capture(w);
        w.Step(5);
        w.Submit(0, new SetThrust(PlayerRules.ThrustScale, 0, 0));
        foreach (var from in new[] { null, snapshot })
        {
            var loaded = Load(Save(w, Seed, false, true, from: from), C);
            Assert.Equal(1, loaded.PendingCommands);
            AssertSame(w, loaded);
        }
        var after = Load(Save(w, Seed, false, true), C);
        w.Step(60);
        after.Step(60);
        AssertSame(w, after);
    }

    // ---- damaged files ---------------------------------------------------------------------------

    private static (byte[] Bytes, SimWorld World) Small()
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Campaign, Seed, threats: true, structures: true);
        w.Network.EnsurePlayer(0);
        w.Step(90);
        return (Save(w, Seed, true, true), w);
    }

    [Fact]
    public void ACutOrFlippedFileIsRefused()
    {
        var (bytes, _) = Small();
        for (int length = 0; length < bytes.Length; length += 97)
            Assert.Throws<InvalidDataException>(() => Load(bytes[..length], C));
        Assert.Throws<InvalidDataException>(() => Load(bytes[..^1], C));
        for (int at = 0; at < bytes.Length; at += 53)
        {
            var bad = (byte[])bytes.Clone();
            bad[at] ^= 0x41;
            Assert.Throws<InvalidDataException>(() => Load(bad, C));
        }
    }

    [Fact]
    public void ADamagedFileWithAMatchingChecksumIsStillRefusedCleanly()
    {
        var (bytes, w) = Small();
        ulong good = w.Checksum();
        var random = new Random(1);
        for (int i = 0; i < 300; i++)
        {
            var bad = (byte[])bytes.Clone();
            for (int k = 0; k <= i % 3; k++) bad[random.Next(31, bad.Length - 32)] ^= (byte)(1 + random.Next(255));
            SHA256.HashData(bad.AsSpan(0, bad.Length - 32)).CopyTo(bad.AsSpan(bad.Length - 32));
            try
            {
                Assert.Equal(good, Load(bad, C).Checksum()); // a change that did not matter
            }
            catch (InvalidDataException) { }
        }
    }

    [Fact]
    public void ASaveOfAnotherStateLayoutSaysSo()
    {
        var (bytes, _) = Small();
        bytes[4 + 1 + 8 + 8 + 4] ^= 1; // the stored layout
        var e = Assert.Throws<InvalidDataException>(() => Load(bytes, C));
        Assert.Contains("another version of the game", e.Message);
    }

    [Fact]
    public void LoadingDoesNotGetSlowerWithTheLengthOfTheGame()
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, structures: true);
        w.Network.EnsurePlayer(0);
        // A long log: one command every second for an hour. Replaying it is not what loading does any more.
        for (int s = 0; s < 3600; s++)
        {
            w.Submit(0, new SetThrust(s % 2 == 0 ? PlayerRules.ThrustScale / 2 : 0, 0, 0));
            w.Step(30);
        }
        byte[] bytes = Save(w, Seed, false, true);
        var loaded = Load(bytes, C);
        AssertSame(w, loaded);
        Assert.Empty(loaded.Log);
    }
}
