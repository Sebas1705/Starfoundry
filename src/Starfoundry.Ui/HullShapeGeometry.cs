using System.Numerics;
using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>One half-space of the drawn hull: a point p is kept when <c>Normal . p >= D</c> (cells from the module's lowest corner, the normal a unit vector).</summary>
public readonly record struct ShapePlane(Vector3 Normal, float D)
{
    /// <summary>The signed distance of a point from the plane (positive on the kept side).</summary>
    public float Distance(Vector3 p) => Vector3.Dot(Normal, p) - D;
}

/// <summary>A flat panel that closes the cut of a hull shape: its corners in order and the unit normal that faces away from the module.</summary>
public readonly record struct ShapeCap(Vector3[] Corners, Vector3 Normal);

/// <summary>
/// The look and the walkable volume of a hull shape (ADR 0061), engine-free so a test can check them against the simulation's hit volume (<see cref="HullShapes"/>).
/// A flat cut is drawn exactly where the simulation cuts. A rounded edge is drawn as a six-segment arc whose chords lie inside the true arc, and the simulation hits the tangent plane, which
/// lies outside it: so the drawn hull is always inside the hit volume and the walking body, which keeps one wall thickness inside the drawn hull, is always inside both.
/// </summary>
public static class HullShapeGeometry
{
    private const float W = StationGrid.ModuleX, H = StationGrid.ModuleY, D = StationGrid.ModuleZ;
    private const float Unit = Units.CellUnits;

    /// <summary>The segments of a drawn arc.</summary>
    public const int ArcSegments = 6;

    /// <summary>The plan position of a point of a corner frame: the corner is the origin, u runs along the first wall and v along the second, both into the module.</summary>
    private static Vector2 FromCorner(int corner, float u, float v) => (corner & 3) switch
    {
        0 => new(u, v),
        1 => new(W - u, v),
        2 => new(W - u, D - v),
        _ => new(u, D - v),
    };

    private static Vector2 ToCorner(int corner, float x, float z) => (corner & 3) switch
    {
        0 => new(x, z),
        1 => new(W - x, z),
        2 => new(W - x, D - z),
        _ => new(x, D - z),
    };

    /// <summary>The line a vertical cut draws in plan, from one wall to the other: two points for a flat cut, an arc for a rounded one.</summary>
    public static Vector2[] CutPath(VerticalCut cut)
    {
        float leg = cut.Leg / Unit;
        if (!cut.Round) return new[] { FromCorner(cut.Corner, leg, 0f), FromCorner(cut.Corner, 0f, leg) };
        var path = new Vector2[ArcSegments + 1];
        for (int i = 0; i <= ArcSegments; i++)
        {
            float t = MathF.PI / 2f * i / ArcSegments;
            path[i] = FromCorner(cut.Corner, leg - leg * MathF.Sin(t), leg - leg * MathF.Cos(t));
        }
        return path;
    }

    /// <summary>The drawn region of a shape as half-spaces inside the box (the box faces are not listed). Empty for a box.</summary>
    public static IReadOnlyList<ShapePlane> Region(int code)
    {
        var list = new List<ShapePlane>();
        if (code == 0) return list;
        int family = HullShapes.FamilyOf(code);
        if (family is HullShapes.Eave or HullShapes.Ramp)
        {
            foreach (var p in HullShapes.Planes(code))
            {
                var n = new Vector3(p.Ax, p.Ay, p.Az);
                float len = n.Length();
                list.Add(new ShapePlane(n / len, p.D / Unit / len));
            }
            return list;
        }
        foreach (var cut in HullShapes.VerticalCuts(code))
        {
            var path = CutPath(cut);
            for (int i = 0; i + 1 < path.Length; i++)
            {
                var a = path[i]; var b = path[i + 1];
                var e = b - a;
                var n = new Vector2(e.Y, -e.X) / e.Length(); // one of the two normals; point it into the module
                if (Vector2.Dot(n, new Vector2(W / 2f, D / 2f) - a) < 0f) n = -n;
                list.Add(new ShapePlane(new Vector3(n.X, 0f, n.Y), Vector2.Dot(n, a)));
            }
        }
        return list;
    }

    /// <summary>True when a point is inside the drawn region.</summary>
    public static bool Inside(int code, Vector3 p)
    {
        if (p.X < 0f || p.Y < 0f || p.Z < 0f || p.X > W || p.Y > H || p.Z > D) return false;
        foreach (var pl in Region(code)) if (pl.Distance(p) < 0f) return false;
        return true;
    }

    /// <summary>
    /// True when the walking body may stand at plan point (x, z) with its soles at <paramref name="feet"/> and its head at <paramref name="head"/> (local cells): clear of every cut by one
    /// wall thickness, measured from the drawn arc. Always true for a box.
    /// </summary>
    public static bool BodyClear(int code, float x, float z, float feet, float head)
    {
        if (code == 0) return true;
        const float wall = HullProfile.StationWall;
        int family = HullShapes.FamilyOf(code);
        if (family is HullShapes.Eave or HullShapes.Ramp)
        {
            var (fx, fz) = ToFront(HullShapes.TurnOf(code), x, z);
            if (family == HullShapes.Eave) return head <= fz + H - HullShapes.FlatLeg / Unit - wall * 1.4143f;
            float drop = HullShapes.RampDrop / Unit;
            return head <= H - drop + 0.15f * fz - wall * 1.0112f;
        }
        foreach (var cut in HullShapes.VerticalCuts(code))
        {
            var q = ToCorner(cut.Corner, x, z);
            float leg = cut.Leg / Unit;
            if (!cut.Round)
            {
                if (q.X + q.Y < leg + wall * 1.4143f) return false;
            }
            else if (q.X < leg && q.Y < leg)
            {
                float d = MathF.Sqrt((q.X - leg) * (q.X - leg) + (q.Y - leg) * (q.Y - leg));
                if (d > leg - wall) return false;
            }
        }
        return true;
    }

    /// <summary>A point of the module turned back to the frame the shape was written in (the front): the sim's turn moves (x, z) to (W - z, x), so the inverse moves it to (z, W - x).</summary>
    private static (float X, float Z) ToFront(int turn, float x, float z)
    {
        for (int i = 0; i < (turn & 3); i++) (x, z) = (z, W - x);
        return (x, z);
    }

    private static (float X, float Z) FromFront(int turn, float x, float z)
    {
        for (int i = 0; i < (turn & 3); i++) (x, z) = (W - z, x);
        return (x, z);
    }

    /// <summary>The planes that bound the prism a section polygon (counter-clockwise, in x and y) makes along the length of the module (z from 0 to the module's depth).</summary>
    public static IReadOnlyList<ShapePlane> PrismPlanes(IReadOnlyList<Vector2> section, float zInset = 0f)
    {
        var list = new List<ShapePlane> { new(new Vector3(0f, 0f, 1f), zInset), new(new Vector3(0f, 0f, -1f), -(D - zInset)) };
        for (int i = 0; i < section.Count; i++)
        {
            var a = section[i]; var b = section[(i + 1) % section.Count];
            var e = b - a;
            if (e.LengthSquared() < 1e-8f) continue; // a squared-off corner has no face
            var n = new Vector2(-e.Y, e.X) / e.Length(); // the inside is to the left of a counter-clockwise edge
            list.Add(new ShapePlane(new Vector3(n.X, n.Y, 0f), Vector2.Dot(n, a)));
        }
        return list;
    }

    /// <summary>
    /// The panels that close the cut of a shape, inside the module's own outline (<paramref name="section"/>: the ship's octagon, or the station box; <paramref name="zInset"/> pulls both ends in along the module): the face of the solid
    /// that lies on each plane of the shape, found by clipping a large panel on the plane against every other plane and against the outline. Each has the normal that faces away from the module.
    /// </summary>
    public static IReadOnlyList<ShapeCap> Caps(int code, IReadOnlyList<Vector2> section, float zInset = 0f)
    {
        var caps = new List<ShapeCap>();
        var region = Region(code);
        if (region.Count == 0) return caps;
        var prism = PrismPlanes(section, zInset);
        for (int i = 0; i < region.Count; i++)
        {
            var pl = region[i];
            var axis = MathF.Abs(pl.Normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            var u = Vector3.Normalize(Vector3.Cross(pl.Normal, axis));
            var v = Vector3.Cross(pl.Normal, u);
            var c = pl.Normal * pl.D;
            const float Big = 64f;
            Vector3[] poly = { c - u * Big - v * Big, c + u * Big - v * Big, c + u * Big + v * Big, c - u * Big + v * Big };
            for (int j = 0; j < region.Count && poly.Length >= 3; j++) if (j != i) poly = Clip(poly, region[j]);
            foreach (var q in prism) { if (poly.Length < 3) break; poly = Clip(poly, q); }
            if (poly.Length < 3 || Area(poly) < 1e-3f) continue;
            caps.Add(new ShapeCap(poly, -pl.Normal));
        }
        return caps;
    }

    private static float Area(Vector3[] poly)
    {
        var sum = Vector3.Zero;
        for (int i = 1; i + 1 < poly.Length; i++) sum += Vector3.Cross(poly[i] - poly[0], poly[i + 1] - poly[0]);
        return sum.Length() / 2f;
    }

    /// <summary>Clips a convex polygon against a half-space, keeping the side where <c>Distance >= 0</c>. Returns an empty array when nothing is left.</summary>
    public static Vector3[] Clip(IReadOnlyList<Vector3> polygon, ShapePlane plane)
    {
        var result = new List<Vector3>(polygon.Count + 2);
        for (int i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i]; var b = polygon[(i + 1) % polygon.Count];
            float da = plane.Distance(a), db = plane.Distance(b);
            if (da >= 0f) result.Add(a);
            if ((da >= 0f) != (db >= 0f)) result.Add(a + (b - a) * (da / (da - db)));
        }
        return result.ToArray();
    }
}
