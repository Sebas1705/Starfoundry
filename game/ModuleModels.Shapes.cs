using System;
using System.Collections.Generic;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// Hull shapes (ADR 0061): a module is built as the plain box and then cut. Every mesh of the built model is clipped against the planes of the shape
/// (<see cref="HullShapeGeometry.Region"/>, a rounded edge as a six-segment arc whose chords lie inside the hit volume of the simulation), and panels
/// close the cut: an outer plate and an inner liner, inside the module's own outline (a ship's octagon, a station's box).
/// </summary>
public static partial class ModuleModels
{
    private static readonly Dictionary<(ArrayMesh Mesh, int Shape, Transform3D Xf), ArrayMesh?> ClipCache = new();

    /// <summary>Cuts the freshly built <paramref name="root"/> by <paramref name="shape"/> (see the class remarks). A box (0) is left alone.</summary>
    internal static void ApplyShape(Node3D root, int shape, bool ship, ModuleKind kind, int neighbours, string key)
    {
        if (shape == 0 || !HullShapes.IsValid(shape)) return;
        var region = HullShapeGeometry.Region(shape);
        var parts = new List<MeshInstance3D>();
        Collect(root, root, parts);
        foreach (var mi in parts)
        {
            var clipped = ClippedMesh((ArrayMesh)mi.Mesh, shape, region, RelativeTransform(mi, root));
            if (clipped is null) { mi.GetParent().RemoveChild(mi); mi.QueueFree(); }
            else mi.Mesh = clipped;
        }
        AddCaps(root, shape, ship, kind, neighbours, key);
    }

    private static void Collect(Node node, Node3D root, List<MeshInstance3D> into)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: ArrayMesh } mi) into.Add(mi);
            Collect(child, root, into);
        }
    }

    private static Transform3D RelativeTransform(Node3D node, Node3D root)
    {
        var t = node.Transform;
        for (var p = node.GetParent(); p is Node3D n && n != root; p = p.GetParent()) t = n.Transform * t;
        return t;
    }

    private static ArrayMesh? ClippedMesh(ArrayMesh mesh, int shape, IReadOnlyList<ShapePlane> region, Transform3D xf)
    {
        var cacheKey = (mesh, shape, xf);
        if (ClipCache.TryGetValue(cacheKey, out var hit)) return hit;
        var inv = xf.AffineInverse();
        var planes = new (Vector3 N, float D)[region.Count];
        for (int i = 0; i < planes.Length; i++) planes[i] = (new Vector3(region[i].Normal.X, region[i].Normal.Y, region[i].Normal.Z), region[i].D);
        ArrayMesh? result = null;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var n = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var c = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            bool uv = arrays[(int)Mesh.ArrayType.TexUV].VariantType != Variant.Type.Nil;
            var index = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            int count = index?.Length ?? v.Length;
            var ov = new List<Vector3>(); var on = new List<Vector3>(); var oc = new List<Color>();
            for (int t = 0; t + 2 < count; t += 3)
            {
                int i0 = index?[t] ?? t, i1 = index?[t + 1] ?? t + 1, i2 = index?[t + 2] ?? t + 2;
                var poly = new List<Vector3> { xf * v[i0], xf * v[i1], xf * v[i2] };
                bool cut = false;
                foreach (var (pn, pd) in planes)
                {
                    if (poly.Count < 3) break;
                    poly = ClipPolygon(poly, pn, pd, ref cut);
                }
                if (poly.Count < 3) continue;
                if (!cut) { ov.Add(v[i0]); ov.Add(v[i1]); ov.Add(v[i2]); for (int j = 0; j < 3; j++) { on.Add(n[i0]); oc.Add(c[i0]); } continue; } // untouched: the original vertices, bit for bit
                for (int k = 1; k + 1 < poly.Count; k++)
                {
                    var a = inv * poly[0]; var b = inv * poly[k]; var d = inv * poly[k + 1];
                    if ((b - a).Cross(d - a).LengthSquared() < 1e-12f) continue;
                    ov.Add(a); ov.Add(b); ov.Add(d);
                    for (int j = 0; j < 3; j++) { on.Add(n[i0]); oc.Add(c[i0]); }
                }
            }
            if (ov.Count == 0) continue;
            var outArrays = new Godot.Collections.Array();
            outArrays.Resize((int)Mesh.ArrayType.Max);
            outArrays[(int)Mesh.ArrayType.Vertex] = ov.ToArray();
            outArrays[(int)Mesh.ArrayType.Normal] = on.ToArray();
            outArrays[(int)Mesh.ArrayType.Color] = oc.ToArray();
            var mat = mesh.SurfaceGetMaterial(s);
            if (uv)
            {
                FaceUv.Compute(ov, on, Materials.PlanarTile(mat), out var uvs, out var tan);
                outArrays[(int)Mesh.ArrayType.TexUV] = uvs;
                outArrays[(int)Mesh.ArrayType.Tangent] = tan;
            }
            result ??= new ArrayMesh { ResourceName = $"{mesh.ResourceName}.shape{shape}" };
            result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, outArrays);
            result.SurfaceSetMaterial(result.GetSurfaceCount() - 1, mat);
        }
        ClipCache[cacheKey] = result;
        return result;
    }

    /// <summary>Clips a convex polygon to the side of a plane where <c>N . p >= D</c>; <paramref name="cut"/> is set when anything changed.</summary>
    private static List<Vector3> ClipPolygon(List<Vector3> poly, Vector3 n, float d, ref bool cut)
    {
        const float Eps = 1e-5f;
        bool allIn = true;
        foreach (var p in poly) if (p.Dot(n) - d < -Eps) { allIn = false; break; }
        if (allIn) return poly;
        cut = true;
        var res = new List<Vector3>(poly.Count + 2);
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count];
            float da = a.Dot(n) - d, db = b.Dot(n) - d;
            if (da >= 0f) res.Add(a);
            if ((da >= 0f) != (db >= 0f)) res.Add(a + (b - a) * (da / (da - db)));
        }
        return res;
    }

    /// <summary>The outer plate and the inner liner of each cut face of a shape, inside the module's outline.</summary>
    private static void AddCaps(Node3D root, int shape, bool ship, ModuleKind kind, int neighbours, string key)
    {
        float roof = HullProfile.RoofOf(kind, ship);
        System.Numerics.Vector2[] section;
        float zInset;
        if (ship) { section = HullProfile.Octagon(roof, 1f, neighbours & (HullProfile.Left | HullProfile.Right | HullProfile.Up | HullProfile.Down)); zInset = 0f; }
        else
        {
            const float f = StationFace;
            section = new[] { new System.Numerics.Vector2(f, 0f), new System.Numerics.Vector2(W - f, 0f), new System.Numerics.Vector2(W - f, roof), new System.Numerics.Vector2(f, roof) };
            zInset = f;
        }
        var caps = HullShapeGeometry.Caps(shape, section, zInset);
        if (caps.Count == 0) return;
        float inset = ship ? HullProfile.LinerInset : HullProfile.StationWall;
        var outer = ship ? White : Slab;
        var inner = ship ? Panel : SlabLt;
        var middle = new Vector3(W / 2f, 1.5f, D / 2f);
        Models.Add(root, "ShapeCap", $"mod.cap.{(ship ? "s" : "t")}.{shape}.{kind}.{neighbours & 0x33}", ModuleHull(), mb =>
        {
            mb.At(default);
            foreach (var cap in caps)
            {
                var pts = new Vector3[cap.Corners.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = new Vector3(cap.Corners[i].X, cap.Corners[i].Y, cap.Corners[i].Z);
                var nrm = new Vector3(cap.Normal.X, cap.Normal.Y, cap.Normal.Z);
                for (int i = 1; i + 1 < pts.Length; i++)
                {
                    mb.C(outer).Tri(pts[0], pts[i], pts[i + 1], middle);
                    mb.C(inner).Tri(pts[0] - nrm * inset, pts[i] - nrm * inset, pts[i + 1] - nrm * inset, pts[0] + nrm * 8f);
                }
            }
        });
    }
}
