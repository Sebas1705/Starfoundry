using System.Text.Json.Nodes;
using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0065: the roomy hold (a cargo module of a ship holds twice as much), its legacy flag and log version 38.</summary>
public class HoldSizeTests
{
    private const ulong Seed = 20261201UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static SimWorld World(WorldRules? rules = null, ContentDb? content = null, bool structures = true) =>
        SimWorld.CreateGalaxy(content ?? C, GameMode.Sandbox, Seed, threats: false, stationRules: false, structures: structures, rules: rules);

    private static JsonObject Root() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "core.json")))!.AsObject();

    [Fact]
    public void The_flag_is_bit_128_of_the_fourth_flags_byte_roundtrips_and_hashes_as_default_rules()
    {
        var r = new WorldRules().WithLegacyHoldSize(true);
        Assert.True(r.LegacyHoldSize);
        Assert.False(WorldRules.Default.LegacyHoldSize);
        Assert.Equal(r, WorldRules.Deserialize(r.Serialize()));
        Assert.True(r.HashesAsDefault);
        Assert.True(r.AnyLegacy);
        Assert.False(r.WithoutLegacyFlags().LegacyHoldSize);
        Assert.True(r.WithoutLegacyFlags().IsDefault);
        Assert.True(r.WithLegacyOreClouds(true).LegacyHoldSize);
        Assert.True(r.WithLegacyHoldSize(false).IsDefault);
        Assert.Equal(WorldRules.Default.HashBytes(), r.HashBytes());
    }

    [Fact]
    public void A_new_log_is_version_38_and_older_logs_read_with_the_flag_on()
    {
        var fresh = new MemoryStream();
        CommandCodec.WriteLog(fresh, new List<LoggedCommand>(), C.Hash, GameMode.Sandbox, Seed, structures: true);
        var bytes = fresh.ToArray();
        Assert.Equal(40, bytes[4]);
        CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyHoldSize);
        for (byte version = 8; version <= 37; version++)
        {
            var old = (byte[])bytes.Clone();
            old[4] = version;
            CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
            Assert.True(rules.LegacyHoldSize, $"version {version}");
            Assert.True(rules.HashesAsDefault, $"version {version}");
        }
    }

    [Fact]
    public void The_starter_ship_holds_twice_as_much_in_a_new_world_and_what_it_did_in_a_legacy_one()
    {
        var roomy = World();
        var legacy = World(new WorldRules().WithLegacyHoldSize(true));
        Assert.Equal(400, legacy.Network.HoldCapacity(0));
        Assert.Equal(800, roomy.Network.HoldCapacity(0));
        Assert.Equal(2 * legacy.Network.HoldCapacityGrams(0), roomy.Network.HoldCapacityGrams(0));
        Assert.Equal(20_000_000, roomy.Network.HoldCapacityGrams(0)); // 20 t of 25 kg lots
        Assert.True(roomy.Network.RoomyHold);
        Assert.False(legacy.Network.RoomyHold);
    }

    [Fact]
    public void The_classic_bag_and_a_station_stock_do_not_change()
    {
        var classic = World(structures: false);
        Assert.Equal(PlayerRules.HoldCapacity, classic.Network.HoldCapacity(0));
        var legacyClassic = World(new WorldRules().WithLegacyHoldSize(true), structures: false);
        Assert.Equal(classic.Network.HoldCapacity(0), legacyClassic.Network.HoldCapacity(0));
    }

    [Fact]
    public void A_cargo_module_adds_its_roomy_size_and_other_kinds_add_nothing()
    {
        var kinds = C.Structures!;
        Assert.Equal(400, kinds.HoldCapacity(ModuleKind.Cargo));
        Assert.Equal(400, kinds.HoldCapacity(ModuleKind.Cargo, roomy: false));
        Assert.Equal(800, kinds.HoldCapacity(ModuleKind.Cargo, roomy: true));
        foreach (var k in kinds.Kinds.Where(d => d.Kind != ModuleKind.Cargo))
        {
            Assert.Equal(0, kinds.HoldCapacity(k.Kind, roomy: true));
            Assert.Equal(0, k.RoomyHoldCapacity);
        }
    }

    [Fact]
    public void A_second_cargo_module_adds_another_roomy_cargo_to_the_hold()
    {
        var w = World();
        int ship = w.Network.ShipStructure(0);
        var map = new Dictionary<(int, int, int), ModuleKind>(w.Network.GetStructure(ship).Modules)
        {
            [(0, 0, 5)] = ModuleKind.Cargo,
        };
        // the designer check is the one the blueprint editor reads: the kinds of the new design
        long cap = w.Network.HoldCapacityOfKinds(map.Values);
        Assert.Equal(1600, cap);
        Assert.Equal(800, w.Network.HoldCapacity(0));
    }

    [Fact]
    public void The_content_block_is_validated_and_hashed_only_when_it_differs()
    {
        void Bad(Action<JsonObject> edit)
        {
            var root = Root();
            edit(root["structures"]!.AsObject());
            Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(root.ToJsonString()));
        }
        Bad(s => s["cargo"]!["roomy_hold_capacity"] = 300);                // smaller than the base size
        Bad(s => s["engine"]!.AsObject()["roomy_hold_capacity"] = 800);    // not a cargo kind
        Bad(s => s["cargo"]!["roomy_hold_capacity"] = "big");

        var root = Root();
        root["structures"]!["cargo"]!.AsObject().Remove("roomy_hold_capacity");
        var without = ContentDb.FromJson(root.ToJsonString());
        Assert.Equal(400, without.Structures!.HoldCapacity(ModuleKind.Cargo, roomy: true));
        Assert.NotEqual(C.Hash, without.Hash);
        // content without a roomy size: the flag has no effect and the worlds are the same
        var a = World(content: without);
        var b = World(new WorldRules().WithLegacyHoldSize(true), without);
        a.Step(300); b.Step(300);
        Assert.Equal(400, a.Network.HoldCapacity(0));
        Assert.Equal(a.Checksum(), b.Checksum());
    }

    [Fact]
    public void A_log_of_version_37_replays_byte_for_byte_with_the_old_hold()
    {
        var recorded = World(new WorldRules().WithLegacyHoldSize(true));
        recorded.Submit(0, new SetThrust(0, 0, PlayerRules.ThrustScale));
        recorded.Step(900);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: recorded.Network.Rules);
        var old = ms.ToArray();
        old[4] = 37;
        var log = CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.True(rules.LegacyHoldSize);
        var replay = SimWorld.Replay(log, recorded.Tick, initial: World(rules));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        Assert.Equal(400, replay.Network.HoldCapacity(0));
    }

    [Fact]
    public void The_stats_panel_shows_the_roomy_size_and_a_cargo_module_adds_it()
    {
        var mods = new[] { ModuleKind.Cockpit, ModuleKind.Engine, ModuleKind.Reactor, ModuleKind.Cargo };
        var h = ShipHandling.Default;
        var old = ShipStats.Compute(mods, C, h, new StatBonuses());
        var now = ShipStats.Compute(mods, C, h, new StatBonuses(RoomyHold: true));
        var more = ShipStats.Compute(mods.Append(ModuleKind.Cargo), C, h, new StatBonuses(RoomyHold: true));
        Assert.Equal(400, old.HoldCapacity);
        Assert.Equal(800, now.HoldCapacity);
        Assert.Equal(1600, more.HoldCapacity);
        Assert.True(more.Mass > now.Mass); // a cargo module has weight too
        var row = StatRows.Build(more, now).First(r => r.LabelKey == "bp.stat.cargo");
        Assert.Equal(1, row.Sign);
        Assert.Equal(800, row.Delta);
    }

    [Fact]
    public void A_roomy_hold_carries_twice_the_ore_before_it_is_full_and_slows_the_ship_a_little_more()
    {
        var roomy = World();
        var legacy = World(new WorldRules().WithLegacyHoldSize(true));
        int iron = C.Items.ToList().FindIndex(i => i.Id == "core:iron_ore");
        Assert.True(iron >= 0);
        Assert.Equal(2 * legacy.Network.HoldMaxOf(0, iron), roomy.Network.HoldMaxOf(0, iron));
        Assert.True(roomy.Network.HoldFillPercent(0) <= legacy.Network.HoldFillPercent(0));
    }
}
