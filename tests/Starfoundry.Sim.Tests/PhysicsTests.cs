using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0062: the hold is limited by mass, a ship accelerates with thrust over its loaded mass and a collision deals kinetic energy; each rule is off for content without the block and for worlds of logs older than version 36.</summary>
public class PhysicsTests
{
    private const ulong Seed = 20261121UL;
    private static readonly ContentDb C = TestContent.CoreFloor;
    private static readonly int Ore = C.ItemIndex("core:iron_ore");
    private static readonly int Hydrogen = C.ItemIndex("core:hydrogen");

    private static SimWorld NewWorld(WorldRules? rules = null) =>
        SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, threats: false, stationRules: false, structures: true, rules: rules);

    /// <summary>Fills the hold of the player with an item up to the mass (or count) limit, as the rules would let a pilot do.</summary>
    private static void Load(BeltNetwork n, int item)
    {
        int room = n.MassHold ? (int)((n.HoldCapacityGrams(0) - n.HoldMassGrams(0)) / C.Physics!.ItemGrams(item)) : n.HoldCapacity(0) - n.HoldTotal(0);
        if (room > 0) n.GiveItems(0, item, room);
    }

    private static WorldRules Legacy(bool hold = false, bool flight = false, bool kinetic = false) =>
        new WorldRules().WithLegacyMassHold(hold).WithLegacyMassFlight(flight).WithLegacyKineticDamage(kinetic);

    [Fact]
    public void The_physics_block_agrees_with_the_physical_table_of_the_interface()
    {
        var ph = C.Physics!;
        var table = PhysicalTable.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "physical_units.json")));
        foreach (var item in C.Items)
            Assert.Equal((long)Math.Round(table.Of(item.Id).Kg * 1000), ph.ItemGrams(item.Index));
        Assert.Equal((long)Math.Round(table.ReferenceLotKg * 1000), ph.ReferenceLotGrams);
        foreach (var kind in Enum.GetValues<ModuleKind>())
            if (ph.ModuleGrams(kind) > 0)
                Assert.InRange(ph.ModuleGrams(kind) - table.ModuleMassUnitTonnes * 1_000_000.0 * ShipHandling.Default.MassOf(kind), -2.0, 2.0);
    }

    [Fact]
    public void Content_without_the_block_has_no_physics_and_the_flags_default_to_on()
    {
        Assert.Null(TestContent.Core.Physics);
        var w = SimWorld.CreateGalaxy(TestContent.Core, GameMode.Sandbox, Seed, threats: false, stationRules: false, structures: true);
        Assert.False(w.Network.MassHold || w.Network.MassFlight || w.Network.KineticDamage);
        var on = NewWorld();
        Assert.True(on.Network.MassHold && on.Network.MassFlight && on.Network.KineticDamage);
    }

    [Fact]
    public void The_flags_are_bits_3_to_5_of_the_fourth_flags_byte_and_round_trip()
    {
        Assert.All(WorldRules.Presets, p => Assert.False(p.Rules.LegacyMassHold || p.Rules.LegacyMassFlight || p.Rules.LegacyKineticDamage));
        var all = Legacy(true, true, true);
        Assert.True(all.AnyLegacy && all.HashesAsDefault);
        Assert.Equal(all, WorldRules.Deserialize(all.Serialize()));
        Assert.True(WorldRules.Deserialize(Legacy(flight: true).Serialize()).LegacyMassFlight);
        Assert.False(WorldRules.Deserialize(Legacy(flight: true).Serialize()).LegacyMassHold);
        Assert.False(all.WithoutLegacyFlags().LegacyKineticDamage);
        Assert.Equal(new WorldRules().Serialize(), Legacy().Serialize());
        Assert.Equal(all, all.Clamped());
        var mixed = new WorldRules().WithLegacyStorage(true).WithLegacyRidingStacks(true).WithLegacyKineticDamage(true);
        Assert.True(mixed.LegacyStorage && mixed.LegacyRidingStacks && mixed.LegacyKineticDamage && !mixed.LegacyMassHold);
        Assert.Equal(mixed, WorldRules.Deserialize(mixed.Serialize()));
    }

    // ---- the hold -------------------------------------------------------------------------------------

    [Fact]
    public void A_mass_limited_hold_takes_light_items_in_bulk()
    {
        var n = NewWorld().Network;
        Load(n, Hydrogen);
        Assert.InRange(n.HoldMassGrams(0), n.HoldCapacityGrams(0) - 2_500, n.HoldCapacityGrams(0));
        Assert.True(n.HoldCount(0, Hydrogen) > n.HoldCapacity(0) * 5);                                // 2.5 kg against the 25 kg lot: up to ten times the count
        Assert.True(n.HoldFillPercent(0) >= 95);
        Assert.True(n.HoldAtMiningLimit(0));
    }

    [Fact]
    public void A_count_limited_hold_is_the_old_rule()
    {
        var n = NewWorld(Legacy(hold: true)).Network;
        Load(n, Hydrogen);
        Assert.Equal(n.HoldCapacity(0), n.HoldTotal(0));
        Assert.False(n.MassHold);
    }

    [Fact]
    public void Heavy_ore_fills_the_hold_before_the_item_count_does()
    {
        var w = NewWorld();
        var n = w.Network;
        Load(n, Ore);
        Assert.True(n.HoldTotal(0) < n.HoldCapacity(0));                                // 30 kg an item against the 25 kg lot
        Assert.True(n.HoldMassGrams(0) <= n.HoldCapacityGrams(0));
        w.ValidateInvariants();
    }

    // ---- acceleration ---------------------------------------------------------------------------------

    [Fact]
    public void The_loaded_mass_sets_the_acceleration()
    {
        var plain = NewWorld(Legacy(flight: true));
        var real = NewWorld();
        int old = plain.Network.ShipAccelMilli(0);
        int now = real.Network.ShipAccelMilli(0);
        Assert.True(old > 0 && now > 0);
        Assert.InRange(now, old * 7 / 10, old * 20 / 10);                                // the starter ship is built around the 172.5 t reference
        Load(real.Network, Ore);                                           // a full hold of ore: slower
        Assert.True(real.Network.ShipAccelMilli(0) < now);
        Assert.True(real.Network.ShipMassGrams(0) > real.Network.StructureMassGrams(real.Network.ShipStructure(0)));
    }

    [Fact]
    public void A_ship_of_exactly_the_reference_mass_keeps_the_old_acceleration()
    {
        // thrust = reference mass * 5 m/s2 and 1 m/s2 = 800/3 thousandths of a unit per tick2: 172.5 t at 862.5 kN is 1333 (the old figure)
        var ph = C.Physics!;
        long accel = (long)((System.Int128)ph.ThrustNewtonsPer100Percent * 800 * 1000 / ((System.Int128)3 * ph.ReferenceShipGrams));
        Assert.Equal(1333, accel);
    }

    [Fact]
    public void Flying_loaded_reaches_less_speed_than_flying_empty_and_repeats_exactly()
    {
        static (long X, long Y, long Z) Fly(SimWorld w)
        {
            w.Submit(0, new SetMovement(1, 0, 0));
            w.Step(20);
            return w.Network.ShipVelocityMilli(0);
        }
        var empty = NewWorld(); var loaded = NewWorld();
        Load(loaded.Network, Ore);
        Assert.True(Fly(loaded).X < Fly(empty).X);
        Assert.Equal(Fly(NewWorld()), Fly(NewWorld()));
    }

    // ---- kinetic damage -------------------------------------------------------------------------------

    [Fact]
    public void The_impact_factor_follows_the_loaded_mass_and_is_100_in_a_legacy_world()
    {
        var real = NewWorld();
        int light = real.Network.ImpactFactorPercent(0);
        Load(real.Network, Ore);
        Assert.True(real.Network.ImpactFactorPercent(0) > light);
        var old = NewWorld(Legacy(kinetic: true));
        Load(old.Network, Ore);
        Assert.Equal(100, old.Network.ImpactFactorPercent(0));
    }

    // ---- interface --------------------------------------------------------------------------------------

    [Fact]
    public void The_hold_gauge_reads_kilograms_when_the_hold_is_mass_limited_and_items_otherwise()
    {
        var real = HoldReading.Of(NewWorld().Network, 0);
        Assert.True(real.Mass);
        Assert.EndsWith(" kg", real.Text);
        Assert.Equal(20_000, real.Capacity);                 // 800 items of the 25 kg lot (the roomy hold, ADR 0065)
        var old = HoldReading.Of(NewWorld(Legacy(hold: true)).Network, 0);
        Assert.False(old.Mass);
        Assert.DoesNotContain("kg", old.Text);
        Assert.Equal(800, old.Capacity);
    }

    [Fact]
    public void Thrust_to_weight_of_the_reference_ship_is_about_one_half()
    {
        var ph = C.Physics!;
        Assert.InRange(CockpitMath.ThrustToWeight(ph.ThrustNewtonsPer100Percent / 1000.0, ph.ReferenceShipGrams / 1000.0), 0.50, 0.52);
        Assert.Equal(0.0, CockpitMath.ThrustToWeight(0, 100));
        Assert.Equal(0.0, CockpitMath.ThrustToWeight(100, 0));
    }

    private static int RamDamage(WorldRules rules, bool loaded)
    {
        var w = NewWorld(rules);
        if (loaded) Load(w.Network, Ore);
        var wg = C.World!;
        int kind = wg.KindIndex("core:asteroid_big");
        ObstacleInfo rock = default;
        for (int i = 0; i < w.Network.ObstacleCount; i++) { var o = w.Network.GetObstacle(i); if (o.Kind == kind && o.Radius > 0) { rock = o; break; } }
        int ship = w.Network.ShipStructure(0);
        w.Network.SetStructureOrigin(ship, rock.X - 4 * Units.CellUnits, rock.Y + rock.Radius + 40 * Units.CellUnits, rock.Z - 4 * Units.CellUnits);
        w.Submit(0, new SetThrust(0, -PlayerRules.ThrustScale * 44 / 48, 0));
        for (int t = 0; t < 500; t++)
        {
            w.Step();
            foreach (var e in w.Network.ObstacleEvents) if (e.Kind == ObstacleEventKind.Impact) return e.Damage;
        }
        return 0;
    }

    [Fact]
    public void A_loaded_ship_hurts_more_than_an_empty_one_at_the_same_speed_and_the_old_rule_ignores_the_load()
    {
        var kinetic = Legacy(flight: true);
        var old = Legacy(flight: true, kinetic: true);
        int heavy = RamDamage(kinetic, loaded: true), light = RamDamage(kinetic, loaded: false);
        Assert.True(light > 0, "the empty ship should hit the rock");
        Assert.True(heavy > light, $"loaded {heavy} vs empty {light}");
        Assert.Equal(RamDamage(old, loaded: true), RamDamage(old, loaded: false));
    }

    // ---- logs -----------------------------------------------------------------------------------------

    [Fact]
    public void A_log_older_than_version_36_reads_with_the_three_flags_on_and_a_new_log_replays()
    {
        var w = NewWorld();
        w.Network.GiveItems(0, Ore, 40);
        w.Submit(0, new SetMovement(1, 0, 0));
        w.Step(90);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, w.Log, C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: w.Network.Rules);
        var bytes = ms.ToArray();
        Assert.Equal(38, bytes[4]);
        var log = CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyMassHold || current.LegacyMassFlight || current.LegacyKineticDamage);
        var old = (byte[])bytes.Clone();
        old[4] = 35;
        CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var oldRules);
        Assert.True(oldRules.LegacyMassHold && oldRules.LegacyMassFlight && oldRules.LegacyKineticDamage);

        var prepared = NewWorld();
        prepared.Network.GiveItems(0, Ore, 40);
        var replay = SimWorld.Replay(log, w.Tick, initial: prepared);
        Assert.Equal(w.Checksum(), replay.Checksum());
    }

    [Fact]
    public void The_physics_block_is_part_of_the_content_hash_and_content_without_it_hashes_as_before()
    {
        Assert.NotEqual(TestContent.Core.Hash, C.Hash);
        Assert.Equal(TestContent.Core.Hash, ContentDb.FromJson(File.ReadAllText(TestContent.LegacyPath)).Hash);
    }
}
