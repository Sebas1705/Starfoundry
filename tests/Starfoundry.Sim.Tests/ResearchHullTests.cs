using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0069: ship hull research toughens the modules of a ship, and the opening is shorter. Log version 41.</summary>
public class ResearchHullTests
{
    private const ulong Seed = 20261204UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static SimWorld World(WorldRules? rules = null)
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Campaign, Seed, threats: true, stationRules: false, structures: true, rules: rules);
        w.Network.EnsurePlayer(0);
        return w;
    }

    private static int Ship(SimWorld w) => w.Network.ShipStructure(0);

    private static (int Mx, int My, int Mz) Hull(SimWorld w) =>
        w.Network.GetStructure(Ship(w)).Modules.First(m => m.Value == ModuleKind.Hull).Key;

    private static void Research(SimWorld w, params string[] ids)
    {
        foreach (var id in ids) w.Network.GrantResearch(C.ResearchIndex(id));
    }

    [Theory]
    [InlineData("core:ship_armor", 50, 0)]
    [InlineData("core:alloy_hulls", 80, 25)] // with ship armour and structural plating, which it requires
    [InlineData("core:medical_bay", 20, 0)]
    [InlineData("core:composites", 20, 0)]
    public void Ship_hull_research_raises_the_hit_points_of_ship_modules(string node, int ship, int every)
    {
        var w = World();
        int plain = C.Structures!.ModuleHp(ModuleKind.Hull);
        Assert.Equal(plain, w.Network.ModuleMaxHp(ModuleKind.Hull, StructureKind.Ship));
        var k = Hull(w);
        Research(w, node);
        Assert.Equal(plain * (100 + ship + every) / 100, w.Network.ModuleMaxHp(ModuleKind.Hull, StructureKind.Ship));
        Assert.Equal(plain * (100 + ship + every) / 100, w.Network.ModuleHp(Ship(w), k.Mx, k.My, k.Mz));
        Assert.Equal(plain * (100 + every) / 100, w.Network.ModuleMaxHp(ModuleKind.Hull)); // a station does not get the ship bonus
        w.ValidateInvariants();
    }

    [Fact]
    public void Ship_and_module_bonuses_add_up_and_a_damaged_armoured_module_stays_valid()
    {
        var w = World();
        Research(w, "core:ship_armor", "core:structural_plating");
        int plain = C.Structures!.ModuleHp(ModuleKind.Hull);
        Assert.Equal(plain * 175 / 100, w.Network.ModuleMaxHp(ModuleKind.Hull, StructureKind.Ship));
        Assert.Equal(plain * 125 / 100, w.Network.ModuleMaxHp(ModuleKind.Hull));

        // a hit that would have destroyed the plain module leaves the armoured one standing, above the plain maximum or not
        var k = Hull(w);
        w.Network.HitModule(Ship(w), k.Mx, k.My, k.Mz, 10);
        Assert.Equal(plain * 175 / 100 - 10, w.Network.ModuleHp(Ship(w), k.Mx, k.My, k.Mz));
        w.ValidateInvariants();
        w.Network.HitModule(Ship(w), k.Mx, k.My, k.Mz, plain);
        Assert.True(w.Network.GetStructure(Ship(w)).Modules.ContainsKey(k));
        w.ValidateInvariants();
    }

    [Fact]
    public void Older_worlds_keep_the_unused_ship_hull_bonus()
    {
        var w = World(new WorldRules().WithLegacyResearch(true));
        Research(w, "core:ship_armor", "core:structural_plating");
        int plain = C.Structures!.ModuleHp(ModuleKind.Hull);
        Assert.Equal(plain * 125 / 100, w.Network.ModuleMaxHp(ModuleKind.Hull, StructureKind.Ship));
    }

    [Fact]
    public void The_rule_survives_serialisation_and_a_version_40_log_gets_the_old_rule()
    {
        var legacy = new WorldRules().WithLegacyResearch(true);
        Assert.Equal(legacy, WorldRules.Deserialize(legacy.Serialize()));
        Assert.NotEqual(new WorldRules(), legacy);

        SimWorld Setup(WorldRules rules)
        {
            var w = World(rules);
            Research(w, "core:ship_armor");
            var k = Hull(w);
            w.Network.HitModule(Ship(w), k.Mx, k.My, k.Mz, 25);
            return w;
        }
        var recorded = Setup(legacy);
        recorded.Step(200);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Campaign, Seed, threats: true, structures: true, rules: new WorldRules());
        var bytes = ms.ToArray();
        Assert.Equal(43, bytes[4]);
        CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyResearch);
        bytes[4] = 40;
        var log = CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.True(rules.LegacyResearch);
        var replay = SimWorld.Replay(log, recorded.Tick, initial: Setup(rules));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        Assert.NotEqual(recorded.Checksum(), SimWorld.Replay(log, recorded.Tick, initial: Setup(new WorldRules())).Checksum());
    }

    [Fact]
    public void The_opening_is_cheaper_and_better_fuelled()
    {
        var core = C.Structures!.ModuleCost(ModuleKind.Core).ToDictionary(c => C.Items[c.Item].Id, c => c.Count);
        Assert.Equal(new Dictionary<string, int> { ["core:iron_ingot"] = 8, ["core:iron_plate"] = 6 }, core);
        var w = World();
        Assert.Equal(40, w.Network.HoldCount(0, C.ItemIndex("core:hydrogen")));
        Assert.Equal(40, Starfoundry.Ui.ObjectiveTracker.StarterHydrogen(C));
    }
}
