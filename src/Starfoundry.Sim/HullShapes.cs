namespace Starfoundry.Sim;

/// <summary>One half-space of a hull shape: a point p (in units from the module's lowest corner) is kept when <c>Ax*x + Ay*y + Az*z >= D</c>. The coefficients are small integers, so every test is exact in <c>long</c>.</summary>
public readonly record struct HullPlane(int Ax, int Ay, int Az, int D)
{
    /// <summary>The signed value of the plane at a point: zero on the plane, negative on the side that is cut away.</summary>
    public long Value(long x, long y, long z) => Ax * x + Ay * y + Az * z - D;

    /// <summary>The length of the normal times 100, rounded down (an integer square root, so the same on every machine).</summary>
    public long NormalLength100 => IntMath.ISqrt(((long)Ax * Ax + (long)Ay * Ay + (long)Az * Az) * 10000);
}

/// <summary>A vertical corner cut of a hull shape: a corner of the module's floor plan (0 = low x low z, then round the module), the cut leg in units and whether the drawn edge is an arc.</summary>
public readonly record struct VerticalCut(int Corner, int Leg, bool Round);

/// <summary>
/// The shapes a module may take (ADR 0061): the module stays one 8 x 4 x 8 cell box of one kind, and a shape says which part of the box is filled. A shape code is
/// <c>family * 4 + turn</c> (0 is the plain box). Every shape is a convex part of the box cut by a few planes with integer coefficients, so the hit volume stays an
/// exact integer calculation (ADR 0002); a rounded edge is hit as its tangent plane (the box is never smaller than what is drawn).
/// </summary>
public static class HullShapes
{
    /// <summary>The families. Box is the default and never stored; the others cut the box.</summary>
    public const int Box = 0, Chamfer = 1, Bevel = 2, Round = 3, Barrel = 4, Pillar = 5, Eave = 6, Ramp = 7;

    /// <summary>The number of families, the box included.</summary>
    public const int FamilyCount = 8;

    /// <summary>Largest shape code (family 7, turn 3).</summary>
    public const int MaxCode = FamilyCount * 4 - 1;

    /// <summary>Side of the module floor, in units.</summary>
    private static readonly int W = StationGrid.ModuleX * Units.CellUnits, H = StationGrid.ModuleY * Units.CellUnits, D = StationGrid.ModuleZ * Units.CellUnits;

    /// <summary>The leg of a flat vertical cut and of a roof cut: 2 cells.</summary>
    public const int FlatLeg = 2 * Units.CellUnits;

    /// <summary>The radius of a rounded edge: 3 cells. The hit volume uses the tangent plane through the middle of the arc, 0.5858 of a radius from the corner (rounded down, so it never cuts into the arc).</summary>
    public const int RoundRadius = 3 * Units.CellUnits;
    private const int RoundTangentLeg = 421;

    /// <summary>The roof of a ramp falls 1.2 cells (288 units) over the 8 cells of the module.</summary>
    public const int RampDrop = 288;

    /// <summary>The width a wall must keep straight, from the middle out, to carry a doorway or a docking collar (the doorway is 1.8 cells either side of the middle, plus the jambs).</summary>
    public const int OpenHalf = 2 * Units.CellUnits;

    /// <summary>How far inside the cut a floor cell has to stay clear of the wall (0.2 cells, the wall thickness).</summary>
    private const int WallInset = 48;

    public static int Code(int family, int turn) => family == Box ? 0 : (family << 2) | (turn & 3);
    public static int FamilyOf(int code) => code >> 2;
    public static int TurnOf(int code) => code & 3;

    /// <summary>True for the plain box and for a canonical shape: a known family, and turn 0 for the pillar (a symmetrical shape has one turn only, so one shape has one code).</summary>
    public static bool IsValid(int code) => code == 0 || (code is > 0 and <= MaxCode && FamilyOf(code) is >= Chamfer and < FamilyCount && (FamilyOf(code) != Pillar || TurnOf(code) == 0));

    /// <summary>The module kinds that may take a shape (ADR 0061): the ones that keep no fixed front, doorway or mount a cut could remove.</summary>
    public static bool AllowedOn(ModuleKind kind) => kind is ModuleKind.Hull or ModuleKind.Cargo or ModuleKind.Workshop or ModuleKind.Reactor or ModuleKind.ReactorMk2 or ModuleKind.DroneBay or ModuleKind.Shield or ModuleKind.Defence;

    /// <summary>True for a shape that cuts the roof (an eave or a ramp): a module may not stand on top of it.</summary>
    public static bool CutsRoof(int code) => FamilyOf(code) is Eave or Ramp;

    /// <summary>The vertical corner cuts of a shape, for drawing and for the walking body: empty for a box, an eave and a ramp.</summary>
    public static VerticalCut[] VerticalCuts(int code)
    {
        if (code == 0) return Array.Empty<VerticalCut>();
        int turn = TurnOf(code);
        int c(int k) => (k + turn) & 3;
        return FamilyOf(code) switch
        {
            Chamfer => new[] { new VerticalCut(c(0), FlatLeg, false) },
            Bevel => new[] { new VerticalCut(c(0), FlatLeg, false), new VerticalCut(c(1), FlatLeg, false) },
            Round => new[] { new VerticalCut(c(0), RoundRadius, true) },
            Barrel => new[] { new VerticalCut(c(0), RoundRadius, true), new VerticalCut(c(1), RoundRadius, true) },
            Pillar => new[] { new VerticalCut(0, RoundRadius, true), new VerticalCut(1, RoundRadius, true), new VerticalCut(2, RoundRadius, true), new VerticalCut(3, RoundRadius, true) },
            _ => Array.Empty<VerticalCut>(),
        };
    }

    /// <summary>The side an eave or a ramp lies on, as a quarter turn from the front (-Z): 0 front, 1 +X, 2 rear, 3 -X. Meaningless for other shapes.</summary>
    public static int RoofSide(int code) => TurnOf(code);

    /// <summary>The same shape turned by quarter turns about the vertical axis (the editor turns a part this way). A box and a pillar look the same at every turn.</summary>
    public static int Turn(int code, int quarterTurns) => code == 0 || FamilyOf(code) == Pillar ? code : Code(FamilyOf(code), TurnOf(code) + quarterTurns);

    /// <summary>The mirror image of a shape across a plane that is normal to an axis (0 = x, 1 = y, 2 = z): the editor's mirror tool. A roof cut has no mirror image across the vertical axis and becomes a box.</summary>
    public static int Mirror(int code, int axis)
    {
        if (code == 0 || FamilyOf(code) == Pillar) return code;
        int family = FamilyOf(code), t = TurnOf(code);
        if (family is Eave or Ramp)
        {
            if (axis == 1) return 0;
            int side = axis == 0 ? (t == 1 ? 3 : t == 3 ? 1 : t) : (t == 0 ? 2 : t == 2 ? 0 : t);
            return Code(family, side);
        }
        if (axis == 1) return code; // a vertical edge looks the same upside down
        bool pair = family is Bevel or Barrel;
        int turn = axis == 0 ? (pair ? -t : 1 - t) : (pair ? 2 - t : 3 - t);
        return Code(family, turn);
    }

    private static readonly HullPlane[][] Cache = BuildPlanes();

    /// <summary>The planes of a shape, in units from the module's lowest corner (the box faces are not listed). Empty for a box.</summary>
    public static IReadOnlyList<HullPlane> Planes(int code) => IsValid(code) ? Cache[code] : Array.Empty<HullPlane>();

    private static HullPlane[][] BuildPlanes()
    {
        var all = new HullPlane[MaxCode + 1][];
        for (int code = 0; code <= MaxCode; code++)
        {
            if (!IsValid(code)) { all[code] = Array.Empty<HullPlane>(); continue; }
            var list = new List<HullPlane>();
            int family = FamilyOf(code);
            if (family is Chamfer or Bevel or Round or Barrel or Pillar)
                foreach (var cut in VerticalCuts(code)) list.Add(CornerPlane(cut.Corner, cut.Round ? RoundTangentLeg : cut.Leg));
            else if (family == Eave) list.Add(Turned(new HullPlane(0, -1, 1, FlatLeg - H), TurnOf(code))); // the front edge of the roof, turned to its side
            else if (family == Ramp) list.Add(Turned(new HullPlane(0, -20, 3, -20 * (H - RampDrop)), TurnOf(code))); // the roof is H at the rear and falls to H - RampDrop at the front: 20 y - 3 z <= 20 (H - drop) + 3 * 0
            all[code] = list.ToArray();
        }
        return all;
    }

    /// <summary>The plane that cuts the vertical edge at floor corner <paramref name="corner"/> by <paramref name="leg"/> units on each wall.</summary>
    private static HullPlane CornerPlane(int corner, int leg) => corner switch
    {
        0 => new HullPlane(1, 0, 1, leg),
        1 => new HullPlane(-1, 0, 1, leg - W),
        2 => new HullPlane(-1, 0, -1, leg - W - D),
        _ => new HullPlane(1, 0, -1, leg - D),
    };

    /// <summary>A plane written for the front, turned by quarter turns about the module's vertical axis (the floor is square). A point at (x, z) moves to (W - z, x) at each turn.</summary>
    private static HullPlane Turned(HullPlane p, int turns)
    {
        for (int i = 0; i < turns; i++) p = new HullPlane(-p.Az, p.Ay, p.Ax, p.D - p.Az * W);
        return p;
    }

    /// <summary>True when a point (units from the module's lowest corner) is inside the shape: inside the box and on the kept side of every plane.</summary>
    public static bool Contains(int code, long x, long y, long z)
    {
        if (x < 0 || y < 0 || z < 0 || x > W || y > H || z > D) return false;
        foreach (var p in Planes(code)) if (p.Value(x, y, z) < 0) return false;
        return true;
    }

    /// <summary>
    /// True when a floor cell (a cell index inside the module, 0..7 by 0..3 by 0..7) cannot hold a machine or a belt: one of its eight corners lies within the wall's thickness of a cut,
    /// or beyond it. A box blocks nothing.
    /// </summary>
    public static bool CellBlocked(int code, int cx, int cy, int cz)
    {
        var planes = Planes(code);
        if (planes.Count == 0) return false;
        long cu = Units.CellUnits;
        foreach (var p in planes)
        {
            long margin = WallInset * p.NormalLength100 / 100; // the wall thickness measured along the normal
            for (int i = 0; i < 8; i++)
            {
                long x = (cx + (i & 1)) * cu, y = (cy + ((i >> 1) & 1)) * cu, z = (cz + ((i >> 2) & 1)) * cu;
                if (p.Value(x, y, z) < margin) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True when a lateral face (one of the four horizontal <see cref="Dir"/>s) keeps its middle straight, so a doorway, a neighbour module or a docking collar may sit there. A cut that eats into
    /// the middle four cells (a rounded edge, whose arc runs 3 cells along the wall; the side of an eave, whose wall stops 2 cells high) leaves the face partial, and nothing attaches to it.
    /// </summary>
    public static bool FaceOpen(int code, Dir face)
    {
        if (code == 0) return true;
        int side = face switch { Dir.NegZ => 0, Dir.PosX => 1, Dir.PosZ => 2, Dir.NegX => 3, _ => -1 };
        if (side < 0) return true;
        if (FamilyOf(code) == Eave && RoofSide(code) == side) return false;
        foreach (var cut in VerticalCuts(code))
        {
            // The two faces a corner touches: corner k lies between side k - 1 and side k (0 = front, 1 = +X, 2 = rear, 3 = -X), turned the way the corners go round.
            bool touches = side == cut.Corner || side == ((cut.Corner + 3) & 3);
            if (touches && cut.Leg > OpenHalf) return false;
        }
        return true;
    }
}

