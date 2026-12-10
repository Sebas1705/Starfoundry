using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>Routing of split belts (even, priority and overflow, filter) and bridges (ADR 0072): in the network, through ApplyBlueprint and in the floor plan.</summary>
public class BeltRoutingTests
{
    private const int Cell = Units.CellUnits;
    private const ulong Seed = 20261210UL;
    private static readonly ContentDb C = TestContent.CoreFloor;
    private static int Iron => C.ItemIndex("core:iron_ingot");
    private static int Carbon => C.ItemIndex("core:carbon");

    // ---- the network -----------------------------------------------------------------------------------------------

    /// <summary>A fed trunk that splits north (-Z) and south (+Z), each branch a sink unless <paramref name="blocked"/>.</summary>
    private sealed class Split
    {
        public readonly BeltNetwork Net = new(C);
        public readonly int Trunk, North, South;

        public Split(bool sinkNorth = true, bool sinkSouth = true, params int[] pattern)
        {
            Trunk = Net.AddSegment(0, 0, 0, 1, 0, 0, 3, BeltTier.Mk1);
            North = Net.AddSegment(2, 0, -1, 0, 0, -1, 2, BeltTier.Mk1);
            South = Net.AddSegment(2, 0, 1, 0, 0, 1, 2, BeltTier.Mk1);
            Net.Connect(Trunk, North);
            Net.Connect(Trunk, South);
            Net.SetSource(Trunk, (pattern.Length == 0 ? new[] { Iron } : pattern).Select(i => (ushort)i).ToArray());
            if (sinkNorth) Net.SetSink(North);
            if (sinkSouth) Net.SetSink(South);
        }

        public void Run(int ticks)
        {
            for (int i = 0; i < ticks; i++) { Net.Step(); Net.ValidateInvariants(); }
        }

        public void Conserved() => Assert.Equal(Net.Spawned, Net.Consumed + Net.Destroyed + Net.InTransit);
    }

    [Fact]
    public void Priority_sends_everything_to_the_marked_output_and_only_the_overflow_to_the_other()
    {
        var open = new Split();
        open.Net.SetRoute(open.Trunk, RouteMode.Priority, Dir.PosZ);
        open.Run(1200);
        Assert.True(open.Net.ConsumedBy(open.South) > 0);
        Assert.Equal(0, open.Net.ConsumedBy(open.North) + open.Net.CountOn(open.North));

        var full = new Split(sinkSouth: false);
        full.Net.SetRoute(full.Trunk, RouteMode.Priority, Dir.PosZ);
        full.Run(1200);
        Assert.True(full.Net.CountOn(full.South) > 0);
        Assert.True(full.Net.ConsumedBy(full.North) > 0, "the overflow did not take the other output");
        full.Conserved();
    }

    [Fact]
    public void A_filter_sends_its_item_one_way_and_everything_else_the_other()
    {
        var s = new Split(pattern: new[] { Iron, Carbon, Carbon });
        s.Net.SetRoute(s.Trunk, RouteMode.Filter, Dir.NegZ, Iron);
        s.Run(1500);
        long north = s.Net.ConsumedBy(s.North), south = s.Net.ConsumedBy(s.South);
        Assert.True(north > 0 && south > 0);
        Assert.InRange(south - 2 * north, -4, 4);
        s.Conserved();
    }

    [Fact]
    public void A_filter_with_a_full_branch_waits_and_never_sends_an_item_the_wrong_way()
    {
        var s = new Split(sinkNorth: false, pattern: new[] { Iron, Carbon });
        s.Net.SetRoute(s.Trunk, RouteMode.Filter, Dir.NegZ, Iron);
        s.Run(2000);
        long south = s.Net.ConsumedBy(s.South);
        s.Run(600);
        Assert.Equal(south, s.Net.ConsumedBy(s.South)); // the iron at the front holds back the carbon behind it
        s.Conserved();
    }

    [Fact]
    public void Removing_the_filtered_branch_holds_its_items_and_removing_the_rule_releases_them()
    {
        var s = new Split(pattern: new[] { Iron });
        s.Net.SetRoute(s.Trunk, RouteMode.Filter, Dir.NegZ, Iron);
        s.Run(100);
        s.Net.RemoveSegment(s.North);
        s.Run(1200);
        Assert.Equal(0, s.Net.ConsumedBy(s.South) + s.Net.CountOn(s.South));
        int waiting = s.Net.CountOn(s.Trunk);
        Assert.True(waiting > 0);
        s.Net.SetRoute(s.Trunk, RouteMode.Even); // the filter is taken off while items are queued
        s.Run(1200);
        Assert.True(s.Net.ConsumedBy(s.South) >= waiting);
        s.Conserved();
    }

    [Fact]
    public void A_filtered_loop_circulates_what_it_keeps_and_lets_out_the_rest()
    {
        var net = new BeltNetwork(C);
        // a square: a -> b -> c -> d -> a, with an exit from a
        int a = net.AddSegment(0, 0, 0, 1, 0, 0, 3, BeltTier.Mk1);
        int b = net.AddSegment(2, 0, 1, 0, 0, 1, 2, BeltTier.Mk1);
        int c = net.AddSegment(1, 0, 2, -1, 0, 0, 2, BeltTier.Mk1);
        int d = net.AddSegment(0, 0, 1, 0, 0, -1, 1, BeltTier.Mk1);
        int exit = net.AddSegment(3, 0, 0, 1, 0, 0, 2, BeltTier.Mk1);
        net.Connect(a, b); net.Connect(b, c); net.Connect(c, d); net.Connect(d, a); net.Connect(a, exit);
        net.SetSink(exit);
        net.SetRoute(a, RouteMode.Filter, Dir.PosX, Carbon);
        net.SetSource(b, new[] { (ushort)Iron, (ushort)Carbon });
        for (int i = 0; i < 4000; i++) { net.Step(); net.ValidateInvariants(); }
        Assert.True(net.ConsumedBy(exit) > 0); // carbon leaves
        Assert.True(net.InTransit > 0);        // iron goes round and in the end fills the loop
        Assert.Equal(net.Spawned, net.Consumed + net.InTransit);
    }

    [Fact]
    public void Two_runs_with_rules_give_the_same_checksum_and_a_rule_changes_it()
    {
        ulong Run(RouteMode mode)
        {
            var s = new Split(pattern: new[] { Iron, Carbon });
            s.Net.SetRoute(s.Trunk, mode, Dir.NegZ, mode == RouteMode.Filter ? Iron : -1);
            s.Run(500);
            return s.Net.Checksum();
        }
        Assert.Equal(Run(RouteMode.Filter), Run(RouteMode.Filter));
        Assert.NotEqual(Run(RouteMode.Filter), Run(RouteMode.Even));
    }

    [Fact]
    public void A_bridge_carries_items_over_a_belt_without_mixing_them()
    {
        var net = new BeltNetwork(C);
        int under = net.AddSegment(1, 0, -2, 0, 0, 1, 5, BeltTier.Mk1); // runs through (1,0,0)
        int bridge = net.AddSegment(0, 0, 0, 1, 0, 0, BridgeRules.Length, BeltTier.Mk1, bridge: true);
        net.SetSource(under, new[] { (ushort)Carbon });
        net.SetSource(bridge, new[] { (ushort)Iron });
        net.SetSink(under);
        net.SetSink(bridge);
        for (int i = 0; i < 900; i++) { net.Step(); net.ValidateInvariants(); }
        Assert.True(net.ConsumedBy(under) > 0 && net.ConsumedBy(bridge) > 0);
        Assert.Equal(bridge, net.BridgeOver(0, 1, 0, 0));
        Assert.Throws<InvalidOperationException>(() => net.Connect(bridge, under));
        Assert.Throws<ArgumentOutOfRangeException>(() => net.AddSegment(9, 0, 0, 1, 0, 0, 4, BeltTier.Mk1, bridge: true));
    }

    // ---- ApplyBlueprint --------------------------------------------------------------------------------------------

    private static (SimWorld W, int Station) Make(bool researched = true)
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Campaign, Seed, threats: false, stationRules: false, structures: true, rules: WorldRules.Default.WithLegacyDockPieces(true));
        w.Network.EnsurePlayer(0);
        int st = w.Network.CreateStructure(0, StructureKind.Station, -18L * Cell, 0, 0);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, 0, ModuleKind.Core);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, -1, ModuleKind.Dock);
        foreach (var item in C.Items) w.Network.GiveStock(st, item.Index, 2000);
        if (researched) w.Network.GrantResearch(C.ResearchIndex("core:logistics"));
        return (w, st);
    }

    private static DesignModule[] Modules(SimWorld w, int st) =>
        w.Network.GetStructure(st).Modules.Select(kv => new DesignModule(kv.Key.Mx, kv.Key.My, kv.Key.Mz, kv.Value)).ToArray();

    private static Reject Run(SimWorld w, Command c)
    {
        w.Submit(0, c);
        w.Step();
        w.ValidateInvariants();
        return w.LastResults.Last().Reject;
    }

    private static BlueprintBelt B(int x, int z, Dir d, int len) => new(x, 0, z, d, len, BeltTier.Mk1);
    private static BlueprintLink Belt(int from, int to) => new(BlueprintLinkKind.BeltToBelt, from, to);

    /// <summary>A split at (3,0,3) east and south; the south branch is crossed by nothing, the east one is bridged over a vertical belt at x = 5.</summary>
    private static BlueprintInterior Plan(RouteMode mode = RouteMode.Filter, bool bridge = true)
    {
        var belts = new List<BlueprintBelt>
        {
            B(1, 3, Dir.PosX, 3) with { Route = mode, RouteDir = mode == RouteMode.Even ? Dir.PosX : Dir.PosX, RouteItem = mode == RouteMode.Filter ? Iron : -1 },
            B(4, 3, Dir.PosX, 3) with { Bridge = bridge },
            B(3, 4, Dir.PosZ, 2),
            B(5, 1, Dir.PosZ, 5),
        };
        var links = new List<BlueprintLink> { Belt(0, 1), Belt(0, 2) };
        return new BlueprintInterior(Array.Empty<BlueprintMachine>(), belts.ToArray(), links.ToArray());
    }

    private static int SegmentAt(SimWorld w, int st, int x, int z)
    {
        var (kind, id) = w.EntityAt(st, x, 0, z);
        return kind == SimWorld.EntityKind.Segment ? id : -1;
    }

    [Fact]
    public void An_interior_builds_rules_and_bridges_and_reads_them_back()
    {
        var (w, st) = Make();
        var cmd = new ApplyBlueprint(st, Modules(w, st), Plan());
        var report = w.CheckBlueprint(0, st, cmd.Modules, cmd.Interior);
        Assert.True(report.Ok, report.Reject.ToString());
        Assert.Equal(Reject.None, Run(w, cmd));
        Assert.Equal(Plan().Belts.OrderBy(b => (b.X, b.Y, b.Z)), w.Network.ReadInterior(st).Belts.OrderBy(b => (b.X, b.Y, b.Z)));
        Assert.Equal(SegmentAt(w, st, 5, 1), SegmentAt(w, st, 5, 3)); // the crossed cell belongs to the belt below
    }

    [Fact]
    public void The_price_includes_the_bridge_and_the_filter_and_the_floor_plan_shows_the_same()
    {
        var (w, st) = Make();
        var net = w.Network;
        var report = w.CheckBlueprint(0, st, Modules(w, st), Plan());
        var plain = w.CheckBlueprint(0, st, Modules(w, st), Plan(RouteMode.Even, bridge: false) with { Belts = Plan(RouteMode.Even, bridge: false).Belts.Take(3).ToArray() });
        Assert.NotEmpty(C.BridgeCost);
        Assert.NotEmpty(C.FilterCost);
        int plate = C.ItemIndex("core:iron_plate");
        int Plates(ItemStack[] c) => c.Where(s => s.Item == plate).Sum(s => s.Count);
        int beltPlates = C.Belts.First(b => b.Tier == BeltTier.Mk1).CostPerCell.Where(s => s.Item == plate).Sum(s => s.Count);
        Assert.Equal(Plates(plain.Cost) + 5 * beltPlates + C.BridgeCost[0].Count + C.FilterCost[0].Count, Plates(report.Cost));

        var diff = InteriorDiff.Compute(BlueprintInterior.Empty, Plan());
        var (price, _) = diff.Amounts(C);
        Assert.Equal(report.Cost, price.Where(p => p.Value > 0).OrderBy(p => p.Key).Select(p => new ItemStack(p.Key, p.Value)).ToArray());

        // fitting and taking off a filter on a belt that stays is priced on its own
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, Modules(w, st), Plan())));
        var off = w.CheckBlueprint(0, st, Modules(w, st), Plan(RouteMode.Priority));
        Assert.True(off.Ok);
        Assert.Empty(off.Cost);
        Assert.Equal(C.FilterCost[0].Count / 2, Plates(off.Refund));
        Assert.Equal(0, off.PartsRemoved);
        var (p2, r2) = InteriorDiff.Compute(net.ReadInterior(st), Plan(RouteMode.Priority)).Amounts(C);
        Assert.All(p2.Values, v => Assert.Equal(0, v));
        Assert.Equal(C.FilterCost[0].Count / 2, r2.GetValueOrDefault(plate));
    }

    [Fact]
    public void Filters_and_bridges_need_their_research_and_priority_does_not()
    {
        var (w, st) = Make(researched: false);
        Assert.Equal(Reject.Locked, Run(w, new ApplyBlueprint(st, Modules(w, st), Plan(RouteMode.Filter, bridge: false) with { Belts = Plan(RouteMode.Filter, bridge: false).Belts.Take(3).ToArray() })));
        Assert.Equal(Reject.Locked, Run(w, new ApplyBlueprint(st, Modules(w, st), Plan(RouteMode.Even))));
        var priority = Plan(RouteMode.Priority, bridge: false);
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, Modules(w, st), priority with { Belts = priority.Belts.Take(3).ToArray() })));
    }

    [Fact]
    public void Bad_bridges_and_rules_are_refused()
    {
        var (w, st) = Make();
        Reject Try(params BlueprintBelt[] belts) => w.CheckBlueprint(0, st, Modules(w, st), new BlueprintInterior(Array.Empty<BlueprintMachine>(), belts, Array.Empty<BlueprintLink>())).Reject;
        var over = B(4, 3, Dir.PosX, 3) with { Bridge = true };
        Assert.NotEqual(Reject.None, Try(B(4, 3, Dir.PosX, 4) with { Bridge = true }));
        Assert.NotEqual(Reject.None, Try(over, B(5, 3, Dir.PosX, 1)));                  // along the bridge, not across
        Assert.NotEqual(Reject.None, Try(over, B(5, 2, Dir.PosZ, 3) with { Bridge = true })); // a bridge under a bridge
        Assert.NotEqual(Reject.None, Try(B(1, 1, Dir.PosX, 2) with { Route = RouteMode.Filter }));
        Assert.NotEqual(Reject.None, Try(B(1, 1, Dir.PosX, 2) with { RouteItem = Iron }));
        Assert.Equal(Reject.None, Try(over));                                            // over empty floor
        Assert.Equal(Reject.None, Try(over, B(5, 2, Dir.PosZ, 3)));
    }

    [Fact]
    public void Removing_a_bridge_or_the_belt_under_it_leaves_the_other_whole()
    {
        var (w, st) = Make();
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, Modules(w, st), Plan())));
        int bridge = SegmentAt(w, st, 4, 3), under = SegmentAt(w, st, 5, 1);
        Assert.True(bridge >= 0 && under >= 0 && bridge != under);
        Assert.Equal(Reject.None, Run(w, new RemoveSegment(bridge)));
        Assert.Equal(under, SegmentAt(w, st, 5, 3));
        Assert.Equal(-1, SegmentAt(w, st, 4, 3));

        var (w2, st2) = Make();
        Assert.Equal(Reject.None, Run(w2, new ApplyBlueprint(st2, Modules(w2, st2), Plan())));
        Assert.Equal(Reject.None, Run(w2, new RemoveSegment(SegmentAt(w2, st2, 5, 1))));
        Assert.Equal(-1, SegmentAt(w2, st2, 5, 3));
        Assert.True(SegmentAt(w2, st2, 4, 3) >= 0);
    }

    [Fact]
    public void Save_and_load_in_the_middle_of_a_transfer_keep_rules_bridges_and_items()
    {
        var (w, st) = Make();
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, Modules(w, st), Plan())));
        w.Network.SetSource(SegmentAt(w, st, 1, 3), new[] { (ushort)Iron, (ushort)Carbon });
        w.Network.SetSource(SegmentAt(w, st, 5, 1), new[] { (ushort)Carbon });
        w.Step(137);
        Assert.True(w.Network.InTransit > 0);
        using var ms = new MemoryStream();
        SaveGame.Write(ms, w, C, GameMode.Campaign, Seed, threats: false, player: 0, structures: true);
        var loaded = SaveGame.Read(new MemoryStream(ms.ToArray()), C, out _);
        Assert.Equal(w.Checksum(), loaded.Checksum());
        w.Step(600);
        loaded.Step(600);
        loaded.ValidateInvariants();
        Assert.Equal(w.Checksum(), loaded.Checksum());
        Assert.Equal(w.Network.ReadInterior(st).Belts, loaded.Network.ReadInterior(st).Belts);
    }

    [Fact]
    public void The_command_roundtrips_replays_and_older_logs_cannot_hold_it()
    {
        var (w, st) = Make();
        var cmd = new ApplyBlueprint(st, Modules(w, st), Plan());
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, new List<LoggedCommand> { new(0, 0, cmd) }, C.Hash, GameMode.Campaign, Seed, structures: true);
        var bytes = ms.ToArray();
        Assert.Equal(43, bytes[4]);
        var read = Assert.IsType<ApplyBlueprint>(CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out _).Single().Command);
        Assert.Equal(cmd.Modules, read.Modules);
        Assert.Equal(cmd.Interior, read.Interior);
        bytes[4] = 42;
        Assert.Throws<InvalidDataException>(() => CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out _));
    }

    // ---- the floor plan --------------------------------------------------------------------------------------------

    private static InteriorDraft Draft()
    {
        var modules = new Dictionary<(int, int, int), ModuleKind> { [(0, 0, 0)] = ModuleKind.Core };
        var d = new InteriorDraft(C);
        d.SetModules(k => modules.TryGetValue(k, out var kind) ? kind : null, false, (_, _) => true);
        d.Load(BlueprintInterior.Empty);
        return d;
    }

    private static string? Drag(InteriorDraft d, int x0, int z0, int x1, int z1) => d.PlaceBelt(InteriorDraft.DragPath((x0, 0, z0), (x1, 0, z1), false));

    [Fact]
    public void A_drag_across_a_belt_bridges_it_and_the_simulation_accepts_the_plan()
    {
        var d = Draft();
        Assert.Null(Drag(d, 3, 1, 3, 5));
        Assert.Null(Drag(d, 1, 3, 6, 3));
        var bridge = Assert.Single(d.Belts, b => b.Bridge);
        Assert.Equal((2, 0, 3), (bridge.X, bridge.Y, bridge.Z));
        Assert.Equal(d.BeltAt((3, 0, 1)), d.BeltAt((3, 0, 3)));
        var (w, st) = Make();
        var report = w.CheckBlueprint(0, st, Modules(w, st), d.ToInterior());
        Assert.True(report.Ok, report.Reject.ToString());

        // erasing the deck takes the bridge, not the belt under it
        Assert.True(d.Erase((2, 0, 3)));
        Assert.DoesNotContain(d.Belts, b => b.Bridge);
        Assert.NotNull(d.BeltAt((3, 0, 3)));
        d.Undo();
        Assert.Single(d.Belts, b => b.Bridge);
    }

    [Fact]
    public void A_drag_is_refused_where_a_bridge_cannot_go()
    {
        var d = Draft();
        Assert.Null(Drag(d, 3, 1, 3, 5));
        Assert.NotNull(Drag(d, 1, 3, 3, 3)); // ends on the belt
        Assert.NotNull(Drag(d, 3, 0, 3, 3)); // along it
        d.CanBridge = false;
        Assert.Equal(PlanReasons.Locked, Drag(d, 1, 3, 6, 3));
        Assert.Single(d.Belts);
    }

    [Fact]
    public void A_split_takes_rules_in_the_plan_and_a_lost_output_is_flagged()
    {
        var d = Draft();
        Assert.Null(Drag(d, 1, 3, 3, 3));
        Assert.Equal(PlanReasons.NoSplit, d.SetRoute((2, 0, 3), RouteMode.Priority, Dir.PosX));
        Assert.Null(Drag(d, 4, 3, 6, 3));
        Assert.Null(Drag(d, 3, 4, 3, 6));
        Assert.Equal(new[] { Dir.PosX, Dir.PosZ }.OrderBy(x => x), d.OutputSides((1, 0, 3)));
        Assert.Null(d.SetRoute((2, 0, 3), RouteMode.Filter, Dir.PosZ, Iron));
        Assert.Empty(d.BrokenRules());
        Assert.True(d.Erase((3, 0, 5)));
        Assert.Single(d.BrokenRules());
        Assert.Equal(RouteMode.Filter, d.BeltAt((1, 0, 3))!.Value.Route); // the rule stays
        var (w, st) = Make();
        Assert.True(w.CheckBlueprint(0, st, Modules(w, st), d.ToInterior()).Ok);
    }
}
