using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0068: a lost ship is rebuilt, a lost station leaves salvage, and hardcore worlds keep one ship. Log version 40.</summary>
public class RespawnTests
{
    private const ulong Seed = 20261204UL;
    private static readonly ContentDb C = TestContent.CoreFloor;
    private static readonly int Hydrogen = C.ItemIndex("core:hydrogen");
    private static readonly int Ingot = C.ItemIndex("core:iron_ingot");
    private static readonly int Plate = C.ItemIndex("core:iron_plate");
    private static readonly int Smelter = C.MachineIndex("core:smelter");
    private static int Tps => Units.TicksPerSecond;
    private static long Cu => Units.CellUnits;

    private static SimWorld World(WorldRules? rules = null, GameMode mode = GameMode.Campaign, bool threats = true)
    {
        var w = SimWorld.CreateGalaxy(C, mode, Seed, threats: threats, stationRules: false, structures: true, rules: rules);
        w.Network.EnsurePlayer(0);
        return w;
    }

    private static int Ship(SimWorld w) => w.Network.ShipStructure(0);

    private static (int Mx, int My, int Mz) Find(SimWorld w, int structure, ModuleKind kind) =>
        w.Network.GetStructure(structure).Modules.First(m => m.Value == kind).Key;

    private static bool Has(SimWorld w, int structure, ModuleKind kind) => w.Network.GetStructure(structure).Modules.Values.Contains(kind);

    private static void Destroy(SimWorld w, int structure, ModuleKind kind)
    {
        var k = Find(w, structure, kind);
        w.Network.HitModule(structure, k.Mx, k.My, k.Mz, 1_000_000);
    }

    private static int Held(SimWorld w, int item) => w.Network.HoldCount(0, item);

    private static int Station(SimWorld w, long cellsX = 300)
    {
        var n = w.Network;
        var ship = n.GetStructure(Ship(w));
        int s = n.CreateStructure(0, StructureKind.Station, ship.OriginX + cellsX * Cu, ship.OriginY, ship.OriginZ);
        n.AddStructureModuleUnchecked(s, 0, 0, 0, ModuleKind.Core);
        return s;
    }

    private static long CellsBetween(SimWorld w, int a, int b)
    {
        var x = w.Network.GetStructure(a);
        var y = w.Network.GetStructure(b);
        long dx = x.OriginX - y.OriginX, dy = x.OriginY - y.OriginY, dz = x.OriginZ - y.OriginZ;
        return (long)Math.Sqrt((double)dx * dx + (double)dy * dy + (double)dz * dz) / Cu;
    }

    private static void Rebuild(SimWorld w) => w.Step(w.Network.RespawnDelayTicks);

    // ---- rules and logs -------------------------------------------------------------------------

    [Fact]
    public void The_flags_roundtrip_and_hardcore_is_a_choice_not_a_legacy_flag()
    {
        var legacy = new WorldRules().WithLegacyDeath(true);
        Assert.Equal(legacy, WorldRules.Deserialize(legacy.Serialize()));
        Assert.True(legacy.AnyLegacy);
        Assert.True(legacy.HashesAsDefault);
        Assert.True(legacy.WithoutLegacyFlags().IsDefault);

        var hard = WorldRules.Hard.WithHardcore(true);
        Assert.Equal(hard, WorldRules.Deserialize(hard.Serialize()));
        Assert.True(hard.WithoutLegacyFlags().Hardcore);
        Assert.False(hard.AnyLegacy);
        Assert.Equal("hard", hard.PresetId());
        Assert.NotEqual(WorldRules.Hard, hard);
        Assert.False(WorldRules.Default.WithHardcore(true).HashesAsDefault);
        Assert.True(hard.WithResourceDensity(100).Hardcore);
        Assert.True(hard.Clamped().Hardcore);
        Assert.True(hard.WithLegacyDeath(true).Hardcore);
        Assert.False(hard.WithHardcore(false).Hardcore);
    }

    [Fact]
    public void A_new_log_is_version_40_and_older_logs_read_with_legacy_death()
    {
        var fresh = new MemoryStream();
        CommandCodec.WriteLog(fresh, new List<LoggedCommand>(), C.Hash, GameMode.Campaign, Seed, structures: true);
        var bytes = fresh.ToArray();
        Assert.Equal(41, bytes[4]);
        CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyDeath);
        var old = (byte[])bytes.Clone();
        old[4] = 39;
        CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.True(rules.LegacyDeath);
        Assert.False(rules.Hardcore);
    }

    [Fact]
    public void The_sandbox_form_offers_hardcore_and_remembers_it()
    {
        Assert.False(new SandboxSettings().ToRules(C).Hardcore);
        var form = new SandboxSettings { Hardcore = true };
        Assert.True(form.ToRules(C).Hardcore);
        var presets = new SandboxPresets();
        Assert.True(presets.Save("one life", form));
        Assert.True(SandboxPresets.Parse(presets.Serialize()).Find("one life")!.Settings.Hardcore);
    }

    // ---- losing the ship ------------------------------------------------------------------------

    [Fact]
    public void A_lost_cockpit_costs_a_quarter_of_the_hold_and_the_ship_comes_back()
    {
        var w = World();
        w.Network.GiveItems(0, Ingot, 200);
        w.Network.GiveItems(0, Plate, 3);
        int hydrogen = Held(w, Hydrogen);
        Destroy(w, Ship(w), ModuleKind.Cockpit);

        var n = w.Network;
        Assert.False(n.ShipLost(0));
        Assert.True(n.IsShipRebuilding(0));
        Assert.False(n.CanFly(0));
        Assert.Equal(1, n.ShipsLost);
        Assert.Equal(150, Held(w, Ingot));
        Assert.Equal(3, Held(w, Plate)); // a quarter of three rounds down to nothing
        Assert.Equal(hydrogen - hydrogen / 4, Held(w, Hydrogen));
        Assert.True(n.ModuleHits.Any(h => h.ShipWrecked));
        Assert.Equal(n.RespawnDelayTicks, n.GetPlayerInfo(0).RespawnRemaining);
        w.ValidateInvariants();

        Rebuild(w);
        Assert.True(Has(w, Ship(w), ModuleKind.Cockpit));
        Assert.False(n.IsShipRebuilding(0));
        Assert.True(n.CanFly(0));
        Assert.Equal(n.ShipMaxHull, n.GetPlayerInfo(0).Hull);
        Assert.True(n.RespawnShield(0) > 0);
        var cost = C.Structures!.ModuleCost(ModuleKind.Cockpit);
        int ingotCost = cost.Where(c => c.Item == Ingot).Sum(c => c.Count);
        Assert.Equal(150 - ingotCost, Held(w, Ingot));
        Assert.True(Held(w, Hydrogen) >= DeathRules.FuelFloor);
        w.ValidateInvariants();
    }

    [Fact]
    public void While_it_is_rebuilt_the_ship_neither_flies_mines_nor_jumps()
    {
        var w = World(mode: GameMode.Sandbox);
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        var before = w.Network.GetStructure(Ship(w)).OriginX;
        w.Submit(0, new SetThrust(PlayerRules.ThrustScale, 0, 0));
        w.Step();
        Assert.Equal(before, w.Network.GetStructure(Ship(w)).OriginX);
        Assert.False(w.Network.GetPlayerInfo(0).HasThrust());
        w.Submit(0, new Jump(1));
        w.Step();
        Assert.Equal(Reject.Busy, w.LastResults.Last().Reject);
        w.Submit(0, new StartMining(0));
        w.Step();
        Assert.False(w.LastResults.Last().Ok);
    }

    [Fact]
    public void The_ship_comes_back_beside_the_players_station()
    {
        var w = World();
        int station = Station(w, 600);
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        Rebuild(w);
        var e = Assert.Single(w.Network.Respawns);
        Assert.True(e.AtStation);
        Assert.InRange(CellsBetween(w, Ship(w), station), 1, 120);
        w.ValidateInvariants();
    }

    [Fact]
    public void Without_a_station_it_comes_back_at_the_system_anchor()
    {
        var w = World();
        var ship = w.Network.GetStructure(Ship(w));
        w.Network.SetStructureOrigin(Ship(w), ship.OriginX + 1500 * Cu, ship.OriginY, ship.OriginZ);
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        Rebuild(w);
        Assert.False(Assert.Single(w.Network.Respawns).AtStation);
        var anchor = w.Network.Galaxy!.Systems[0];
        var p = w.Network.GetPlayerInfo(0);
        Assert.InRange(Math.Abs(p.X - anchor.X * Cu), 0, 200 * Cu);
        Assert.InRange(Math.Abs(p.Z - anchor.Z * Cu), 0, 200 * Cu);
    }

    [Fact]
    public void A_penniless_player_with_a_ship_shot_to_pieces_still_gets_a_working_ship()
    {
        var w = World();
        int ship = Ship(w);
        for (int i = 0; i < C.Items.Count; i++)
            if (Held(w, i) > 0) w.Network.Pay(0, new[] { new ItemStack(i, Held(w, i)) });
        foreach (var kind in new[] { ModuleKind.Engine, ModuleKind.Reactor, ModuleKind.MiningLaser, ModuleKind.Gun, ModuleKind.Cargo })
            Destroy(w, ship, kind);
        Destroy(w, ship, ModuleKind.Cockpit);
        Rebuild(w);
        foreach (var kind in new[] { ModuleKind.Cockpit, ModuleKind.Engine, ModuleKind.Reactor, ModuleKind.MiningLaser, ModuleKind.Gun, ModuleKind.Cargo })
            Assert.True(Has(w, ship, kind), kind.ToString());
        Assert.InRange(Held(w, Hydrogen), DeathRules.FuelFloor - 1, DeathRules.FuelFloor); // the reactor may have taken one in the same tick
        Assert.True(w.Network.CanFly(0));
        w.Step(2 * Tps);
        Assert.True(w.Network.ShipSpeedUnitsPerTick(0) > 0);
        Assert.True(w.Network.HasMiningLaser(0));
        w.ValidateInvariants();
    }

    [Fact]
    public void A_ship_reduced_to_nothing_is_rebuilt_too()
    {
        var w = World();
        int ship = Ship(w);
        foreach (var kind in w.Network.GetStructure(ship).Modules.Values.OrderBy(k => k == ModuleKind.Cockpit ? 1 : 0).ToList())
            Destroy(w, ship, kind);
        Assert.Empty(w.Network.GetStructure(ship).Modules);
        Rebuild(w);
        Assert.True(w.Network.CanFly(0));
        w.ValidateInvariants();
    }

    [Fact]
    public void A_rebuilt_ship_is_left_alone_for_twenty_seconds()
    {
        var w = World();
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        Rebuild(w);
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        Assert.True(Has(w, Ship(w), ModuleKind.Cockpit));
        Assert.Equal(1, w.Network.ShipsLost);
        w.Step(DeathRules.ShieldTicks + 1);
        Assert.Equal(0, w.Network.RespawnShield(0));
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        Assert.Equal(2, w.Network.ShipsLost);
        Rebuild(w);
        w.ValidateInvariants();
    }

    [Fact]
    public void Death_works_in_a_world_without_threats()
    {
        var w = World(threats: false);
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        w.ValidateInvariants();
        Rebuild(w);
        Assert.True(w.Network.CanFly(0));
        w.ValidateInvariants();
    }

    [Fact]
    public void The_game_is_not_lost_with_the_ship_unless_the_world_is_hardcore()
    {
        var w = World();
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        Assert.NotEqual(OutcomeKind.Lost, GameOutcome.Evaluate(w.Network, 0).Kind);

        foreach (var rules in new[] { new WorldRules().WithHardcore(true), new WorldRules().WithLegacyDeath(true) })
        {
            var h = World(rules);
            Destroy(h, Ship(h), ModuleKind.Cockpit);
            Assert.True(h.Network.ShipLost(0));
            Assert.True(h.Network.ModuleHits.Any(x => x.ShipLost && !x.ShipWrecked));
            Assert.Equal(OutcomeKind.Lost, GameOutcome.Evaluate(h.Network, 0).Kind);
            h.Step(DeathRules.ShieldTicks);
            Assert.False(Has(h, Ship(h), ModuleKind.Cockpit));
            h.ValidateInvariants();
        }
    }

    // ---- a crippled ship ------------------------------------------------------------------------

    [Fact]
    public void A_ship_that_lost_its_engine_is_repaired_where_it_drifts_after_a_quiet_minute()
    {
        var w = World();
        int ship = Ship(w);
        long x = w.Network.GetStructure(ship).OriginX;
        Destroy(w, ship, ModuleKind.Engine);
        w.Step(DeathRules.StrandedTicks - 2);
        Assert.False(Has(w, ship, ModuleKind.Engine));
        Assert.True(w.Network.StrandedRepairRemaining(0) > 0);
        w.Step(3);
        Assert.True(Has(w, ship, ModuleKind.Engine));
        Assert.Equal(x, w.Network.GetStructure(ship).OriginX);
        Assert.Equal(-1, w.Network.StrandedRepairRemaining(0));
        Assert.Equal(0, w.Network.ShipsLost);
        w.ValidateInvariants();
    }

    [Fact]
    public void A_gun_alone_or_a_module_taken_off_by_hand_is_not_put_back()
    {
        var w = World(mode: GameMode.Sandbox);
        int ship = Ship(w);
        Destroy(w, ship, ModuleKind.Gun);
        var engine = Find(w, ship, ModuleKind.Engine);
        w.Network.RemoveStructureModuleUnchecked(ship, engine.Mx, engine.My, engine.Mz); // no damage, no record
        w.Step(DeathRules.StrandedTicks + 5);
        Assert.False(Has(w, ship, ModuleKind.Gun));
        Assert.False(Has(w, ship, ModuleKind.Engine));
    }

    [Fact]
    public void Fitting_the_part_by_hand_cancels_the_repair()
    {
        var w = World();
        int ship = Ship(w);
        var at = Find(w, ship, ModuleKind.Engine);
        Destroy(w, ship, ModuleKind.Engine);
        w.Step(Tps);
        w.Network.AddStructureModuleUnchecked(ship, at.Mx, at.My, at.Mz, ModuleKind.Engine);
        w.Step(2);
        Assert.Equal(-1, w.Network.StrandedRepairRemaining(0));
        w.ValidateInvariants();
    }

    // ---- losing a station -----------------------------------------------------------------------

    [Fact]
    public void A_destroyed_core_leaves_half_of_the_station_floating()
    {
        var w = World();
        var n = w.Network;
        int station = Station(w);
        n.GiveStock(station, Plate, 101);
        n.AddMachine(3, 0, 3, Smelter, -1, owner: 0, structure: station);
        var core = n.ModuleWorldCentre(station, 0, 0, 0);
        Destroy(w, station, ModuleKind.Core);

        Assert.False(n.StructureExists(station));
        var salvage = n.Pickups().Where(p => p.Salvage).ToList();
        int expectedPlate = (101 + Cost(Plate, C.Structures!.ModuleCost(ModuleKind.Core)) + Cost(Plate, C.Machines[Smelter].Cost)) / 2;
        int expectedIngot = (Cost(Ingot, C.Structures.ModuleCost(ModuleKind.Core)) + Cost(Ingot, C.Machines[Smelter].Cost)) / 2;
        Assert.Equal(expectedPlate, salvage.Where(p => p.Item == Plate).Sum(p => p.Count));
        Assert.Equal(expectedIngot, salvage.Where(p => p.Item == Ingot).Sum(p => p.Count));
        Assert.All(salvage, p => Assert.True(p.Dropped && Math.Abs(p.X - core.X) <= 8 * Cu && p.Y == core.Y && Math.Abs(p.Z - core.Z) <= 8 * Cu));
        n.ValidateInvariants();

        w.Step(10 * 60 * Tps);
        Assert.Equal(salvage.Count, n.Pickups().Count(p => p.Salvage)); // it lies there
    }

    private static int Cost(int item, ItemStack[] stacks) => stacks.Where(s => s.Item == item).Sum(s => s.Count);

    [Fact]
    public void Salvage_can_be_taken_aboard()
    {
        var w = World();
        int station = Station(w, 40);
        w.Network.GiveStock(station, Plate, 50);
        Destroy(w, station, ModuleKind.Core);
        var stack = w.Network.Pickups().First(p => p.Salvage && p.Item == Plate);
        var ship = w.Network.GetStructure(Ship(w));
        w.Network.SetStructureOrigin(ship.Id, stack.X - 4 * Cu, stack.Y - 20 * Cu, stack.Z - 4 * Cu);
        w.Network.SetStructureOrigin(ship.Id, ship.OriginX, stack.Y, ship.OriginZ);
        int before = Held(w, Plate) + w.Network.InventoryCount(0, Plate);
        w.Submit(0, new PickUp(stack.Id, true, 0, 0, 0));
        w.Step();
        Assert.True(w.LastResults.Last().Ok, w.LastResults.Last().Reject.ToString());
        Assert.Equal(before + stack.Count, Held(w, Plate) + w.Network.InventoryCount(0, Plate));
        w.ValidateInvariants();
    }

    [Fact]
    public void A_free_building_world_salvages_only_what_the_station_held()
    {
        var w = World(mode: GameMode.Sandbox);
        int station = Station(w);
        w.Network.GiveStock(station, Plate, 40);
        Destroy(w, station, ModuleKind.Core);
        var salvage = w.Network.Pickups().Where(p => p.Salvage).ToList();
        Assert.Equal(20, Assert.Single(salvage).Count);
    }

    [Fact]
    public void Hardcore_and_legacy_stations_leave_nothing()
    {
        foreach (var rules in new[] { new WorldRules().WithHardcore(true), new WorldRules().WithLegacyDeath(true) })
        {
            var w = World(rules);
            int station = Station(w);
            w.Network.GiveStock(station, Plate, 40);
            Destroy(w, station, ModuleKind.Core);
            Assert.Empty(w.Network.Pickups());
            w.ValidateInvariants();
        }
    }

    // ---- determinism ----------------------------------------------------------------------------

    private static SimWorld Setup(WorldRules? rules)
    {
        var w = World(rules);
        int station = Station(w);
        w.Network.GiveStock(station, Plate, 80);
        Destroy(w, station, ModuleKind.Core);
        Destroy(w, Ship(w), ModuleKind.Engine);
        Destroy(w, Ship(w), ModuleKind.Cockpit);
        return w;
    }

    [Fact]
    public void A_session_with_a_death_replays_to_the_same_state()
    {
        var recorded = Setup(null);
        recorded.Step(Tps);
        recorded.Submit(0, new SetThrust(0, 0, PlayerRules.ThrustScale));
        recorded.Step(40 * Tps);
        var replay = SimWorld.Replay(recorded.Log.ToList(), recorded.Tick, initial: Setup(null));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        recorded.ValidateInvariants();
    }

    [Fact]
    public void A_log_of_version_39_replays_byte_for_byte_without_respawn()
    {
        var recorded = Setup(new WorldRules().WithLegacyDeath(true));
        recorded.Submit(0, new SetThrust(0, 0, PlayerRules.ThrustScale));
        recorded.Step(20 * Tps);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Campaign, Seed, threats: true, structures: true, rules: recorded.Network.Rules);
        var old = ms.ToArray();
        old[4] = 39;
        var log = CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
        var replay = SimWorld.Replay(log, recorded.Tick, initial: Setup(rules));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        Assert.True(replay.Network.ShipLost(0));
    }
}

file static class PlayerInfoThrust
{
    public static bool HasThrust(this PlayerInfo p) => (p.ThrustX | p.ThrustY | p.ThrustZ) != 0;
}
