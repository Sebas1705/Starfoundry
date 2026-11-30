using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0060: a stack dropped on the player's ship rides with it (it keeps its place in the frame of the ship), a stack dropped away from the hull lies in the world, and the rule is off for worlds of logs older than version 34.</summary>
public class RidingStackTests
{
    private const int Cell = Units.CellUnits;
    private const ulong Seed = 20261121UL;
    private static readonly ContentDb C = TestContent.Core;
    private static readonly int Ore = C.ItemIndex("core:iron_ore");

    private static SimWorld NewWorld(WorldRules? rules = null) =>
        SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, threats: false, stationRules: false, structures: true, rules: rules);

    private static Reject Run(SimWorld w, Command c)
    {
        w.Submit(0, c);
        w.Step();
        return w.LastResults.Single().Reject;
    }

    private static (int X, int Y, int Z) Here(SimWorld w) { var p = w.Network.GetPlayerInfo(0); return ((int)p.X, (int)p.Y, (int)p.Z); }

    private static Reject Drop(SimWorld w, int slot, int count, int dx = 0)
    {
        var (x, y, z) = Here(w);
        return Run(w, new DropItems(ContainerRef.Person, slot, count, x + dx, y, z));
    }

    private static void Fly(SimWorld w, int ticks)
    {
        Run(w, new SetMovement(1, 0, 0));
        w.Step(ticks);
        Run(w, new SetMovement(0, 0, 0));
    }

    [Fact]
    public void A_stack_dropped_on_the_hull_rides_and_one_dropped_in_open_space_stays()
    {
        var w = NewWorld();
        w.Network.GiveInventory(0, Ore, 20);
        Assert.Equal(Reject.None, Drop(w, 0, 5));
        Assert.Equal(Reject.None, Drop(w, 0, 6, dx: 20 * Cell));
        var onBoard = w.Network.Pickups().Single(k => k.Count == 5);
        var outside = w.Network.Pickups().Single(k => k.Count == 6);
        Assert.Equal(w.Network.ShipStructure(0), onBoard.Ship);
        Assert.Equal(-1, outside.Ship);

        var before = Here(w);
        Fly(w, 90);
        var after = Here(w);
        Assert.NotEqual(before, after);
        var rode = w.Network.Pickups().Single(k => k.Count == 5);
        var stayed = w.Network.Pickups().Single(k => k.Count == 6);
        Assert.Equal((outside.X, outside.Y, outside.Z), (stayed.X, stayed.Y, stayed.Z));
        Assert.Equal((onBoard.X - before.X, onBoard.Y - before.Y, onBoard.Z - before.Z), (rode.X - after.X, rode.Y - after.Y, rode.Z - after.Z)); // the same place relative to the ship
        w.ValidateInvariants();
    }

    [Fact]
    public void A_riding_stack_can_still_be_picked_up_after_the_ship_has_flown_far()
    {
        var w = NewWorld();
        w.Network.GiveInventory(0, Ore, 10);
        Assert.Equal(Reject.None, Drop(w, 0, 10));
        Fly(w, 150);
        var k = Assert.Single(w.Network.Pickups());
        Assert.Equal(Reject.None, Run(w, new PickUp(k.Id, false, (int)k.X, (int)k.Y, (int)k.Z)));
        Assert.Empty(w.Network.Pickups());
        Assert.Equal(10, w.Network.InventoryStack(0, 0).Count);
    }

    [Fact]
    public void A_riding_stack_turns_with_the_ship_and_keeps_its_distance_from_the_pivot()
    {
        var w = NewWorld();
        w.Network.GiveInventory(0, Ore, 4);
        var (x, y, z) = Here(w);
        Assert.Equal(Reject.None, Run(w, new DropItems(ContainerRef.Person, 0, 4, x + 2 * Cell, y, z)));
        int ship = w.Network.ShipStructure(0);
        var s = w.Network.GetStructure(ship);
        var (px, py, pz) = BeltNetwork.PivotOf(s);
        var a = Assert.Single(w.Network.Pickups());
        Assert.Equal(ship, a.Ship);
        long d0 = IntMath.Dist2(a.X - s.OriginX - px, a.Y - s.OriginY - py, a.Z - s.OriginZ - pz);

        w.Network.SetStructureAttitude(ship, Attitude.Of(11585, 0, 0, 11585)); // a quarter roll
        w.Step();
        var b = Assert.Single(w.Network.Pickups());
        Assert.NotEqual((a.X, a.Y, a.Z), (b.X, b.Y, b.Z));
        long d1 = IntMath.Dist2(b.X - s.OriginX - px, b.Y - s.OriginY - py, b.Z - s.OriginZ - pz);
        Assert.InRange(d1 - d0, -8L * Cell * Cell, 8L * Cell * Cell); // a rotation keeps the distance, up to the rounding of the turn

        w.Network.SetStructureAttitude(ship, Attitude.Identity);
        w.Step();
        var c = Assert.Single(w.Network.Pickups());
        Assert.InRange(Math.Abs(c.X - a.X) + Math.Abs(c.Y - a.Y) + Math.Abs(c.Z - a.Z), 0, 3); // level again: back where it was
        w.ValidateInvariants();
    }

    [Fact]
    public void Riding_and_ground_stacks_of_one_item_do_not_merge_but_two_of_a_kind_do()
    {
        var w = NewWorld();
        w.Network.GiveInventory(0, Ore, 30);
        Assert.Equal(Reject.None, Drop(w, 0, 3));
        Assert.Equal(Reject.None, Drop(w, 0, 4, dx: Cell / 4));
        Assert.Equal(7, Assert.Single(w.Network.Pickups()).Count);
        Assert.Equal(Reject.None, Drop(w, 0, 5, dx: 25 * Cell));
        Assert.Equal(2, w.Network.Pickups().Count);
        Assert.Equal(Reject.None, Drop(w, 0, 2, dx: 25 * Cell + Cell / 4));
        Assert.Equal(new[] { 7, 7 }, w.Network.Pickups().Select(k => k.Count).ToArray());
    }

    [Fact]
    public void A_world_with_the_legacy_flag_leaves_the_stack_where_it_fell()
    {
        var w = NewWorld(new WorldRules().WithLegacyRidingStacks(true));
        w.Network.GiveInventory(0, Ore, 10);
        Assert.Equal(Reject.None, Drop(w, 0, 10));
        var before = Assert.Single(w.Network.Pickups());
        Assert.Equal(-1, before.Ship);
        Fly(w, 90);
        var after = Assert.Single(w.Network.Pickups());
        Assert.Equal((before.X, before.Y, before.Z), (after.X, after.Y, after.Z));
        w.ValidateInvariants();
    }

    [Fact]
    public void A_world_where_nothing_rides_hashes_as_it_did_before_the_flag_existed()
    {
        SimWorld Script(bool legacy)
        {
            var w = NewWorld(legacy ? new WorldRules().WithLegacyRidingStacks(true) : null);
            w.Network.GiveInventory(0, Ore, 10);
            Assert.Equal(Reject.None, Drop(w, 0, 4, dx: 25 * Cell));
            Fly(w, 40);
            return w;
        }
        Assert.Equal(Script(true).Checksum(), Script(false).Checksum()); // the stack lies in the world in both
        var riding = NewWorld();
        riding.Network.GiveInventory(0, Ore, 10);
        Assert.Equal(Reject.None, Drop(riding, 0, 4));
        var legacy = NewWorld(new WorldRules().WithLegacyRidingStacks(true));
        legacy.Network.GiveInventory(0, Ore, 10);
        Assert.Equal(Reject.None, Drop(legacy, 0, 4));
        Assert.NotEqual(legacy.Checksum(), riding.Checksum()); // a riding stack is hashed
    }

    [Fact]
    public void The_flag_is_bit_1_of_the_fourth_flags_byte_and_combines_with_the_storage_flag()
    {
        Assert.False(WorldRules.Default.LegacyRidingStacks);
        Assert.All(WorldRules.Presets, p => Assert.False(p.Rules.LegacyRidingStacks));
        var legacy = new WorldRules().WithLegacyRidingStacks(true);
        Assert.True(legacy.LegacyRidingStacks && legacy.AnyLegacy && legacy.HashesAsDefault && !legacy.LegacyStorage);
        Assert.Equal(legacy, WorldRules.Deserialize(legacy.Serialize()));
        Assert.True(WorldRules.Deserialize(legacy.Serialize()).LegacyRidingStacks);
        Assert.False(legacy.WithoutLegacyFlags().LegacyRidingStacks);
        Assert.Equal(legacy.Clamped(), legacy);
        Assert.NotEqual(legacy, new WorldRules());
        Assert.NotEqual(legacy, new WorldRules().WithLegacyStorage(true));
        Assert.Equal(new WorldRules().Serialize(), new WorldRules().WithLegacyRidingStacks(false).Serialize());
        Assert.Equal(4, legacy.Serialize()[0]);
        var both = legacy.WithLegacyStorage(true);
        Assert.True(both.LegacyStorage && both.LegacyRidingStacks);
        Assert.Equal(both, WorldRules.Deserialize(both.Serialize()));
        Assert.True(legacy.WithResourceDensity(DepositRules.MinDensity).LegacyRidingStacks);
    }

    [Fact]
    public void A_log_older_than_version_34_reads_with_the_flag_on_and_a_new_log_is_version_34_and_replays()
    {
        var w = NewWorld();
        w.Network.GiveInventory(0, Ore, 12);
        Assert.Equal(Reject.None, Drop(w, 0, 6));
        Fly(w, 60);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, w.Log, C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: w.Network.Rules);
        var bytes = ms.ToArray();
        Assert.Equal(38, bytes[4]);
        var log = CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyRidingStacks);
        var old = (byte[])bytes.Clone();
        old[4] = 33;
        CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var oldRules);
        Assert.True(oldRules.LegacyRidingStacks);

        var prepared = NewWorld();
        prepared.Network.GiveInventory(0, Ore, 12);
        var replay = SimWorld.Replay(log, w.Tick, initial: prepared);
        Assert.Equal(w.Checksum(), replay.Checksum());
        replay.Network.ValidateInvariants();
    }
}
