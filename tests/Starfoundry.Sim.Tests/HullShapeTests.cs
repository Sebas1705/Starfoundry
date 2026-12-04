using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>
/// ADR 0061: hull shapes. Covers the shape tables (codes, planes, the open faces, the blocked cells), the refusals of the designer and the blueprint, the price (a shape costs nothing),
/// the interior check, tags 77 and 78 with the version gate, the rules flag, the hash and a clone.
/// </summary>
public class HullShapeTests
{
    private const int Cell = Units.CellUnits;
    private const ulong Seed = 20261129UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static readonly int Chamfer = HullShapes.Code(HullShapes.Chamfer, 0);
    private static readonly int Round0 = HullShapes.Code(HullShapes.Round, 0);
    private static readonly int Round1 = HullShapes.Code(HullShapes.Round, 1);
    private static readonly int Pillar = HullShapes.Code(HullShapes.Pillar, 0);
    private static readonly int Eave0 = HullShapes.Code(HullShapes.Eave, 0);
    private static readonly int Ramp0 = HullShapes.Code(HullShapes.Ramp, 0);

    private static (SimWorld W, int Ship, int Station) Yard(WorldRules? rules = null)
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, threats: false, stationRules: false, structures: true, rules: rules ?? WorldRules.Default);
        w.Network.EnsurePlayer(0);
        int ship = w.Network.ShipStructure(0);
        int st = w.Network.CreateStructure(0, StructureKind.Station, -16L * Cell, 0, 0);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, 0, ModuleKind.Core);
        w.Network.AddStructureModuleUnchecked(st, -1, 0, 0, ModuleKind.Workshop);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, 1, ModuleKind.Defence);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, -1, ModuleKind.Shipyard);
        w.Network.AddDockPieceUnchecked(st, 0, 0, 0, Dir.PosX);
        foreach (var item in C.Items) w.Network.GiveStock(st, item.Index, 5000);
        foreach (var item in C.Items) w.Network.GiveItems(0, item.Index, 50);
        w.Submit(0, new DockAt(st, 0, 0, 0, Dir.PosX));
        w.Step();
        return (w, ship, st);
    }

    private static Reject Run(SimWorld w, Command c)
    {
        w.Submit(0, c);
        w.Step();
        return w.LastResults.Last().Reject;
    }

    private static DesignModule[] Modules(SimWorld w, int s) =>
        w.Network.GetStructure(s).Modules.Select(kv => new DesignModule(kv.Key.Mx, kv.Key.My, kv.Key.Mz, kv.Value, w.Network.ShapeOf(s, kv.Key))).ToArray();

    private static DesignModule[] With(DesignModule[] mods, (int, int, int) at, int shape) =>
        mods.Select(m => (m.Mx, m.My, m.Mz) == at ? m with { Shape = shape } : m).ToArray();

    // ---- the tables ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Codes_are_canonical_and_the_box_has_no_planes()
    {
        Assert.True(HullShapes.IsValid(0));
        Assert.Empty(HullShapes.Planes(0));
        for (int code = 1; code < 4; code++) Assert.False(HullShapes.IsValid(code)); // family 0 is the box and has one code only
        for (int code = 4; code <= HullShapes.MaxCode; code++)
        {
            bool valid = HullShapes.IsValid(code);
            Assert.Equal(!(HullShapes.FamilyOf(code) == HullShapes.Pillar && HullShapes.TurnOf(code) != 0), valid);
            Assert.Equal(valid, HullShapes.Planes(code).Count > 0);
        }
        Assert.False(HullShapes.IsValid(-1));
        Assert.False(HullShapes.IsValid(HullShapes.MaxCode + 1));
        Assert.Equal(4, HullShapes.Planes(Pillar).Count);
        Assert.Equal(2, HullShapes.Planes(HullShapes.Code(HullShapes.Bevel, 2)).Count);
    }

    [Fact]
    public void The_hit_volume_holds_the_whole_drawn_hull_and_cuts_the_corner()
    {
        int w = StationGrid.ModuleX * Cell, h = StationGrid.ModuleY * Cell;
        // the middle of the module is always inside, the cut corner is out, the opposite corner stays
        foreach (var code in new[] { Chamfer, Round0, Pillar, Eave0, Ramp0 })
            Assert.True(HullShapes.Contains(code, w / 2, h / 2, w / 2), $"centre of {code}");
        Assert.False(HullShapes.Contains(Chamfer, 0, 0, 0));
        Assert.True(HullShapes.Contains(Chamfer, w, 0, w));
        Assert.False(HullShapes.Contains(Round0, 10, h / 2, 10));
        Assert.False(HullShapes.Contains(Pillar, 10, h / 2, w - 10));
        Assert.False(HullShapes.Contains(0, -1, 0, 0)); // outside the box
        // the tangent plane of a rounded edge lies outside the drawn arc, so a point on the arc is inside
        double r = HullShapes.RoundRadius;
        double ax = r - r * Math.Cos(Math.PI / 4), az = ax;
        Assert.True(HullShapes.Contains(Round0, (long)Math.Ceiling(ax) + 1, h / 2, (long)Math.Ceiling(az) + 1));
        // an eave takes the top front edge off, a ramp lowers the roof at the front
        Assert.False(HullShapes.Contains(Eave0, w / 2, h, 0));
        Assert.True(HullShapes.Contains(Eave0, w / 2, h, w));
        Assert.False(HullShapes.Contains(Ramp0, w / 2, h, 0));
        Assert.True(HullShapes.Contains(Ramp0, w / 2, h, w));
    }

    [Fact]
    public void A_face_is_open_only_while_its_middle_stays_straight()
    {
        Assert.All(new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ }, d => Assert.True(HullShapes.FaceOpen(0, d)));
        Assert.All(new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ }, d => Assert.True(HullShapes.FaceOpen(Chamfer, d))); // a flat 2 cell leg leaves the middle four
        Assert.False(HullShapes.FaceOpen(Round0, Dir.NegZ));
        Assert.False(HullShapes.FaceOpen(Round0, Dir.NegX));
        Assert.True(HullShapes.FaceOpen(Round0, Dir.PosX));
        Assert.True(HullShapes.FaceOpen(Round0, Dir.PosZ));
        Assert.All(new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ }, d => Assert.False(HullShapes.FaceOpen(Pillar, d)));
        Assert.False(HullShapes.FaceOpen(Eave0, Dir.NegZ));
        Assert.True(HullShapes.FaceOpen(Eave0, Dir.PosZ));
        Assert.True(HullShapes.CutsRoof(Eave0) && HullShapes.CutsRoof(Ramp0) && !HullShapes.CutsRoof(Round0));
        Assert.True(HullShapes.FaceOpen(0, Dir.PosY)); // the vertical faces are not a matter of shape
    }

    [Fact]
    public void A_floor_cell_in_a_cut_is_blocked_and_the_middle_is_not()
    {
        Assert.False(HullShapes.CellBlocked(0, 0, 0, 0));
        Assert.True(HullShapes.CellBlocked(Chamfer, 0, 0, 0));
        Assert.False(HullShapes.CellBlocked(Chamfer, 7, 0, 7));
        Assert.False(HullShapes.CellBlocked(Chamfer, 3, 0, 3));
        Assert.True(HullShapes.CellBlocked(Pillar, 0, 0, 0) && HullShapes.CellBlocked(Pillar, 7, 0, 7) && HullShapes.CellBlocked(Pillar, 0, 0, 7) && HullShapes.CellBlocked(Pillar, 7, 0, 0));
        Assert.False(HullShapes.CellBlocked(Pillar, 4, 0, 3));
    }

    // ---- the commands ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_station_blueprint_shapes_a_module_for_free_and_keeps_it_through_a_plain_resend()
    {
        var (w, _, st) = Yard();
        var shaped = With(Modules(w, st), (-1, 0, 0), Round0);
        var report = w.CheckBlueprint(0, st, shaped);
        Assert.True(report.Ok, report.Reject.ToString());
        Assert.Empty(report.Cost); // a shape changes the look and the hit volume, not the price
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, shaped)));
        Assert.Equal(Round0, w.Network.ShapeOf(st, (-1, 0, 0)));
        Assert.Single(w.Network.Shapes(st));
        w.ValidateInvariants();
        Assert.Equal(w.Network.Checksum(), w.Network.Clone().Checksum());
        // the same design again changes nothing; a design without a shape takes it off
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, Modules(w, st))));
        Assert.Equal(Round0, w.Network.ShapeOf(st, (-1, 0, 0)));
        var without = Modules(w, st).Select(m => m with { Shape = 0 }).ToArray();
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, without)));
        Assert.Empty(w.Network.Shapes(st));
    }

    [Fact]
    public void A_shape_is_part_of_the_hash_and_a_plain_station_hashes_as_before()
    {
        var (a, _, sa) = Yard();
        var (b, _, sb) = Yard();
        ulong before = a.Network.Checksum();
        Assert.Equal(before, b.Network.Checksum());
        Assert.Equal(Reject.None, Run(a, new ApplyBlueprint(sa, With(Modules(a, sa), (-1, 0, 0), Chamfer))));
        Assert.Equal(Reject.None, Run(b, new ApplyBlueprint(sb, Modules(b, sb))));
        a.Step(5); b.Step(5);
        Assert.NotEqual(a.Network.Checksum(), b.Network.Checksum());
        Assert.Equal(Reject.None, Run(a, new ApplyBlueprint(sa, Modules(a, sa).Select(m => m with { Shape = 0 }).ToArray())));
        a.Step(4); b.Step(5);
        Assert.Equal(a.Network.Checksum(), b.Network.Checksum()); // taking the shape off leaves no trace in the hash
    }

    [Fact]
    public void Refusals_cover_a_bad_code_a_kind_that_takes_none_a_partial_face_a_roof_and_a_large_module()
    {
        var (w, _, st) = Yard();
        var mods = Modules(w, st);
        Reject Check(DesignModule[] m) => w.CheckBlueprint(0, st, m).Reject;
        Assert.Equal(Reject.None, Check(With(mods, (-1, 0, 0), Chamfer)));
        Assert.Equal(Reject.BadShape, Check(With(mods, (-1, 0, 0), HullShapes.MaxCode + 1)));
        Assert.Equal(Reject.BadShape, Check(With(mods, (-1, 0, 0), -1)));
        Assert.Equal(Reject.BadShape, Check(With(mods, (-1, 0, 0), HullShapes.Code(HullShapes.Pillar, 1)))); // a pillar has one turn only
        Assert.Equal(Reject.BadShape, Check(With(mods, (0, 0, 0), Chamfer))); // the core keeps its box
        Assert.Equal(Reject.BadShape, Check(With(mods, (0, 0, -1), Chamfer))); // so does the shipyard
        // the workshop has the core on its +X face: a round edge that eats that face is refused, one that does not is fine
        Assert.Equal(Reject.None, Check(With(mods, (-1, 0, 0), Round0)));
        Assert.Equal(Reject.BadShape, Check(With(mods, (-1, 0, 0), Round1)));
        Assert.Equal(Reject.BadShape, Check(With(mods, (-1, 0, 0), Pillar)));
        // a docking collar needs its face straight
        var withTail = mods.Append(new DesignModule(-2, 0, 0, ModuleKind.Hull)).ToArray();
        Assert.Equal(Reject.BadShape, Check(With(withTail, (-1, 0, 0), HullShapes.Code(HullShapes.Round, 3)))); // corner 3 eats the -X face the new hull stands on
        // nothing stands on a cut roof
        var tower = mods.Append(new DesignModule(-1, 1, 0, ModuleKind.Hull)).ToArray();
        Assert.Equal(Reject.BadShape, Check(With(tower, (-1, 0, 0), Ramp0)));
        Assert.Equal(Reject.BadShape, Check(With(tower, (-1, 0, 0), Eave0)));
        Assert.Equal(Reject.None, Check(With(tower, (-1, 0, 0), Chamfer)));
        // a large module keeps its box
        var big = mods.Concat(new[] { new DesignModule(-3, 0, 0, ModuleKind.Hull), new DesignModule(-2, 0, 0, ModuleKind.Hull), new DesignModule(-3, 0, 1, ModuleKind.Hull), new DesignModule(-2, 0, 1, ModuleKind.Hull) }).ToArray();
        Assert.Equal(Reject.None, w.CheckBlueprint(0, st, With(big, (-3, 0, 0), Chamfer)).Reject);
        w.ValidateInvariants();
    }

    [Fact]
    public void A_machine_cannot_stand_where_a_shape_cuts_the_floor()
    {
        var (w, _, st) = Yard();
        int type = C.MachineIndex("core:smelter");
        var mods = With(Modules(w, st), (-1, 0, 0), Chamfer);
        // the workshop spans cells -8..-1 on X; its low-X low-Z corner cell is the cut one
        var cut = new BlueprintInterior(new[] { new BlueprintMachine(-8, 0, 0, type, -1) }, Array.Empty<BlueprintBelt>(), Array.Empty<BlueprintLink>());
        var fine = new BlueprintInterior(new[] { new BlueprintMachine(-4, 0, 3, type, -1) }, Array.Empty<BlueprintBelt>(), Array.Empty<BlueprintLink>());
        Assert.Equal(Reject.HullCut, w.CheckBlueprint(0, st, mods, cut).Reject);
        Assert.Equal(Reject.None, w.CheckBlueprint(0, st, mods, fine).Reject);
        // a machine already there stops a shape that would cut it
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, Modules(w, st), cut)));
        Assert.Equal(Reject.HullCut, w.CheckBlueprint(0, st, mods).Reject);
    }

    [Fact]
    public void A_ship_design_takes_shapes_on_hull_and_cargo_and_a_world_from_before_refuses_them()
    {
        var (w, ship, _) = Yard();
        var mods = Modules(w, ship);
        var hull = mods.First(m => m.Kind == ModuleKind.Hull);
        var shaped = With(mods, (hull.Mx, hull.My, hull.Mz), Chamfer);
        var report = w.CheckDesign(0, shaped);
        Assert.NotEqual(Reject.BadShape, report.Reject); // the yard fills the hold, so the design may be refused for room, never for its shape
        Assert.NotEqual(Reject.NotAllowedHere, report.Reject);
        var (old, oldShip, _) = Yard(WorldRules.Default.WithLegacyHullShapes(true));
        var om = Modules(old, oldShip);
        var oh = om.First(m => m.Kind == ModuleKind.Hull);
        Assert.Equal(Reject.NotAllowedHere, old.CheckDesign(0, With(om, (oh.Mx, oh.My, oh.Mz), Chamfer)).Reject);
    }

    [Fact]
    public void A_world_from_before_hull_shapes_refuses_every_shape_on_a_station_too()
    {
        var (old, _, st) = Yard(WorldRules.Default.WithLegacyHullShapes(true));
        Assert.Equal(Reject.NotAllowedHere, old.CheckBlueprint(0, st, With(Modules(old, st), (-1, 0, 0), Chamfer)).Reject);
        Assert.Equal(Reject.None, old.CheckBlueprint(0, st, Modules(old, st)).Reject);
        Assert.Empty(old.Network.Shapes(st));
    }

    // ---- the wire ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Tags_77_and_78_roundtrip_the_shapes_the_log_is_version_35_and_older_logs_refuse_them()
    {
        var mods = new[] { new DesignModule(0, 0, 0, ModuleKind.Core), new DesignModule(1, 0, 0, ModuleKind.Workshop, Round0), new DesignModule(2, 0, 0, ModuleKind.Hull, Pillar), new DesignModule(1, 0, 1, ModuleKind.Cargo, Ramp0) };
        var spans = new[] { new DesignSpan(-3, 0, 0, 2) };
        var pieces = new[] { new DockPieceSpec(0, 0, 0, Dir.NegX) };
        var plain = new BlueprintInterior(new[] { new BlueprintMachine(9, 0, 2, 5, -1) }, new[] { new BlueprintBelt(1, 0, 1, Dir.PosX, 2, BeltTier.Mk1) }, Array.Empty<BlueprintLink>());
        var commands = new Command[]
        {
            new DesignerApply(mods), new DesignerApply(mods, pieces, spans),
            new ApplyBlueprint(3, mods), new ApplyBlueprint(3, mods, null, pieces, spans), new ApplyBlueprint(3, mods, plain, pieces, spans), new ApplyBlueprint(3, mods, plain),
        };
        foreach (var c in commands)
        {
            Assert.True(CommandCodec.IsWellFormed(c));
            var bytes = CommandCodec.ToBytes(c);
            Assert.Contains(bytes[0], new byte[] { 77, 78 });
            var back = CommandCodec.FromBytes(bytes);
            Assert.Equal(c.GetType(), back.GetType());
            if (c is ApplyBlueprint a) { var b = (ApplyBlueprint)back; Assert.Equal(a.Modules, b.Modules); Assert.Equal(a.Spans, b.Spans); Assert.Equal(a.Interior, b.Interior); Assert.Equal(a.DockPieces is null, b.DockPieces is null); }
            else { var d = (DesignerApply)c; var e = (DesignerApply)back; Assert.Equal(d.Modules, e.Modules); Assert.Equal(d.Spans, e.Spans); Assert.Equal(d.DockPieces is null, e.DockPieces is null); }
            using var ms = new MemoryStream();
            CommandCodec.WriteLog(ms, new List<LoggedCommand> { new LoggedCommand(5, 0, c) }, C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true);
            var log = ms.ToArray();
            Assert.Equal(41, log[4]);
            CommandCodec.ReadLog(new MemoryStream(log), out _, out _, out _, out _, out _, out _, out var rules);
            Assert.False(rules.LegacyHullShapes);
            var old = (byte[])log.Clone();
            old[4] = 34;
            Assert.Throws<InvalidDataException>(() => CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out _));
        }
        // commands without a shape keep every older tag
        var unshaped = mods.Select(m => m with { Shape = 0 }).ToArray();
        Assert.Equal(65, CommandCodec.ToBytes(new ApplyBlueprint(3, unshaped))[0]);
        Assert.Equal(46, CommandCodec.ToBytes(new DesignerApply(unshaped))[0]);
        Assert.False(CommandCodec.IsWellFormed(new DesignerApply(With(mods, (1, 0, 0), HullShapes.MaxCode + 1))));
        Assert.False(CommandCodec.IsWellFormed(new ApplyBlueprint(3, With(mods, (1, 0, 0), -2))));
    }

    [Fact]
    public void The_flag_is_bit_2_of_the_fourth_flags_byte_and_a_log_before_35_replays_as_recorded()
    {
        Assert.False(WorldRules.Default.LegacyHullShapes);
        Assert.All(WorldRules.Presets, p => Assert.False(p.Rules.LegacyHullShapes));
        var legacy = new WorldRules().WithLegacyHullShapes(true);
        Assert.True(legacy.LegacyHullShapes && legacy.AnyLegacy && legacy.HashesAsDefault);
        Assert.Equal(legacy, WorldRules.Deserialize(legacy.Serialize()));
        Assert.False(legacy.WithoutLegacyFlags().LegacyHullShapes);
        Assert.True(WorldRules.Deserialize(legacy.WithLegacyStorage(true).Serialize()).LegacyStorage);
        Assert.Equal(legacy.Clamped(), legacy);

        var (w, _, st) = Yard(WorldRules.Default.WithLegacyHullShapes(true));
        Assert.Equal(Reject.None, Run(w, new ApplyBlueprint(st, Modules(w, st))));
        w.Step(60);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, w.Log, C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: w.Network.Rules);
        var bytes = ms.ToArray();
        bytes[4] = 34;
        var log = CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.True(rules.LegacyHullShapes);
        Assert.Equal(w.Log.Count, log.Count);
    }

    // ---- many designs -----------------------------------------------------------------------------------------------

    [Fact]
    public void Random_shaped_blueprints_keep_the_invariants_replay_and_clone()
    {
        var rng = new Random(61);
        var (w, _, st) = Yard();
        int accepted = 0, refused = 0;
        for (int round = 0; round < 300; round++)
        {
            var mods = Modules(w, st).ToList();
            var keys = mods.Select(m => (m.Mx, m.My, m.Mz)).ToHashSet();
            if (rng.Next(3) == 0)
            {
                var at = (rng.Next(-4, 3), 0, rng.Next(-2, 3));
                if (!keys.Contains(at) && keys.Any(k => Math.Abs(k.Item1 - at.Item1) + Math.Abs(k.Item2 - at.Item2) + Math.Abs(k.Item3 - at.Item3) == 1))
                    mods.Add(new DesignModule(at.Item1, 0, at.Item3, ModuleKind.Hull));
            }
            int i = rng.Next(mods.Count);
            int code;
            do code = rng.Next(HullShapes.MaxCode + 1); while (!HullShapes.IsValid(code));
            mods[i] = mods[i] with { Shape = code };
            var verdict = Run(w, new ApplyBlueprint(st, mods.ToArray()));
            if (verdict == Reject.None) accepted++; else refused++;
            Assert.True(verdict is Reject.None or Reject.BadShape or Reject.NotAdjacent or Reject.ModuleOccupied or Reject.Overlap or Reject.InvalidArgument or Reject.HullCut or Reject.OutOfRange or Reject.OverlapsDeposit or Reject.NotEnoughItems, verdict.ToString());
        }
        Assert.True(accepted > 20, $"accepted {accepted} refused {refused}");
        w.ValidateInvariants();
        Assert.Equal(w.Network.Checksum(), w.Network.Clone().Checksum());
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, w.Log, C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: w.Network.Rules);
        var log = CommandCodec.ReadLog(new MemoryStream(ms.ToArray()), out _, out _, out _, out _, out _, out _, out _);
        Assert.Equal(w.Log.Count, log.Count);
    }

    // ---- the editor's draft ---------------------------------------------------------------------------------------------

    private static BlueprintDraft Draft(bool shapes = true)
    {
        var d = new BlueprintDraft();
        var modules = new Dictionary<(int Mx, int My, int Mz), ModuleKind>
        {
            [(0, 0, 0)] = ModuleKind.Cockpit, [(1, 0, 0)] = ModuleKind.Hull, [(2, 0, 0)] = ModuleKind.Cargo, [(1, 0, 1)] = ModuleKind.Hull,
        };
        d.Load(modules, StructureKind.Ship, -1, null, null, shapes ? new Dictionary<(int Mx, int My, int Mz), int>() : null);
        return d;
    }

    [Fact]
    public void The_draft_sets_cycles_undoes_turns_mirrors_and_pastes_shapes()
    {
        var d = Draft();
        Assert.True(d.UsesShapes && !d.Dirty);
        Assert.Equal(DesignEditResult.KindNotAllowed, d.SetShape((0, 0, 0), Chamfer)); // a cockpit keeps its box
        Assert.Equal(DesignEditResult.Empty, d.SetShape((9, 0, 0), Chamfer));
        Assert.Equal(DesignEditResult.KindNotAllowed, d.SetShape((1, 0, 0), 2)); // not a code
        Assert.Equal(DesignEditResult.Ok, d.SetShape((1, 0, 0), Chamfer));
        Assert.True(d.Dirty);
        Assert.Equal(Chamfer, d.ShapeOf((1, 0, 0)));
        Assert.Equal(Chamfer, d.ToModules().Single(m => m.Mx == 1 && m.Mz == 0).Shape);
        Assert.IsType<DesignerApply>(d.ToCommand());
        Assert.True(d.Undo());
        Assert.Equal(0, d.ShapeOf((1, 0, 0)));
        Assert.False(d.Dirty);
        Assert.True(d.Redo());
        // the shape tool walks a family's four turns and then the box
        var seen = new List<int>();
        for (int i = 0; i < 5; i++) { Assert.Equal(DesignEditResult.Ok, d.CycleShape((2, 0, 0), HullShapes.Bevel)); seen.Add(d.ShapeOf((2, 0, 0))); }
        Assert.Equal(new[] { HullShapes.Code(HullShapes.Bevel, 0), HullShapes.Code(HullShapes.Bevel, 1), HullShapes.Code(HullShapes.Bevel, 2), HullShapes.Code(HullShapes.Bevel, 3), 0 }, seen);
        Assert.Equal(DesignEditResult.Ok, d.CycleShape((2, 0, 0), HullShapes.Pillar));
        Assert.Equal(DesignEditResult.Ok, d.CycleShape((2, 0, 0), HullShapes.Pillar));
        Assert.Equal(0, d.ShapeOf((2, 0, 0))); // a pillar has one turn: the second click takes it off
        // turning a part turns its shape; a module that goes takes its shape with it
        d.SetShape((1, 0, 1), Round0);
        d.Rotate(new[] { (1, 0, 1) });
        Assert.Equal(Round1, d.ShapeOf((1, 0, 1)));
        d.Remove((1, 0, 1));
        Assert.Equal(0, d.ShapeOf((1, 0, 1)));
        // a move, a mirror and a paste carry the shape (the mirror across x turns the corner)
        d.Move((1, 0, 0), (1, 1, 0));
        Assert.Equal(Chamfer, d.ShapeOf((1, 1, 0)));
        Assert.Equal(0, d.ShapeOf((1, 0, 0)));
        d.SetShape((2, 0, 0), Round0);
        var mirrored = d.Mirror(new[] { (2, 0, 0) }, GridAxis.X, 0);
        Assert.True(mirrored.Any);
        Assert.Equal(HullShapes.Mirror(Round0, 0), d.ShapeOf((-2, 0, 0)));
        Assert.Equal(Round1, HullShapes.Mirror(Round0, 0));
        d.Copy(new[] { (2, 0, 0) });
        Assert.Equal(1, d.Paste((3, 0, 0), C).Done);
        Assert.Equal(Round0, d.ShapeOf((3, 0, 0)));
        // revert goes back to the structure's shapes
        d.Revert();
        Assert.Empty(d.Shapes);
        Assert.False(d.Dirty);
    }

    [Fact]
    public void A_draft_of_a_world_without_shapes_sends_none_and_refuses_the_tool()
    {
        var d = Draft(shapes: false);
        Assert.False(d.UsesShapes);
        Assert.Equal(DesignEditResult.KindNotAllowed, d.SetShape((1, 0, 0), Chamfer));
        Assert.All(d.ToModules(), m => Assert.Equal(0, m.Shape));
    }

    [Fact]
    public void Mirror_and_turn_keep_every_shape_valid_and_come_back_after_two_mirrors()
    {
        for (int code = 0; code <= HullShapes.MaxCode; code++)
        {
            if (!HullShapes.IsValid(code)) continue;
            for (int axis = 0; axis < 3; axis++)
            {
                int m = HullShapes.Mirror(code, axis);
                Assert.True(HullShapes.IsValid(m), $"{code} axis {axis}");
                if (m != 0 || code == 0) Assert.Equal(code, HullShapes.Mirror(m, axis));
            }
            Assert.True(HullShapes.IsValid(HullShapes.Turn(code, 1)));
            Assert.Equal(code, HullShapes.Turn(code, 4));
        }
        // mirroring a vertical-edge shape across x keeps the cut on the mirrored corner: the hit volume mirrors too
        int w = StationGrid.ModuleX * Cell, h = StationGrid.ModuleY * Cell;
        var rng = new Random(7);
        for (int i = 0; i < 400; i++)
        {
            int code = HullShapes.Code(rng.Next(HullShapes.Chamfer, HullShapes.Eave), rng.Next(4));
            if (!HullShapes.IsValid(code)) continue;
            long x = rng.Next(w + 1), y = rng.Next(h + 1), z = rng.Next(w + 1);
            Assert.Equal(HullShapes.Contains(code, x, y, z), HullShapes.Contains(HullShapes.Mirror(code, 0), w - x, y, z));
            Assert.Equal(HullShapes.Contains(code, x, y, z), HullShapes.Contains(HullShapes.Mirror(code, 2), x, y, w - z));
        }
    }
}
