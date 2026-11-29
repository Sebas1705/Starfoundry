using System.Numerics;
using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The drawn look and the walkable volume of a hull shape agree with the simulation's hit volume (ADR 0061).</summary>
public class HullShapeGeometryTests
{
    private const float W = StationGrid.ModuleX, H = StationGrid.ModuleY, D = StationGrid.ModuleZ;
    private const float Unit = Units.CellUnits;

    private static IEnumerable<int> Codes() => Enumerable.Range(1, HullShapes.MaxCode).Where(HullShapes.IsValid);

    private static Vector2[] ShipSection(int mask = 0) => HullProfile.Octagon(HullProfile.RoofOf(ModuleKind.Hull, true), 1f, mask);

    private static Vector2[] StationSection() => new[] { new Vector2(0f, 0f), new Vector2(W, 0f), new Vector2(W, H), new Vector2(0f, H) };

    [Fact]
    public void A_box_has_no_region_no_caps_and_never_blocks_the_body()
    {
        Assert.Empty(HullShapeGeometry.Region(0));
        Assert.Empty(HullShapeGeometry.Caps(0, StationSection()));
        Assert.True(HullShapeGeometry.BodyClear(0, 0.1f, 0.1f, 0f, 1.8f));
    }

    [Fact]
    public void What_is_drawn_is_inside_the_simulation_hit_volume()
    {
        foreach (int code in Codes())
            for (float x = 0f; x <= W; x += 0.25f)
                for (float y = 0f; y <= H; y += 0.5f)
                    for (float z = 0f; z <= D; z += 0.25f)
                        if (HullShapeGeometry.Inside(code, new Vector3(x, y, z)))
                            Assert.True(HullShapes.Contains(code, (long)MathF.Round(x * Unit), (long)MathF.Round(y * Unit), (long)MathF.Round(z * Unit)), $"shape {code} draws ({x}, {y}, {z}) outside its hit volume");
    }

    [Fact]
    public void The_walking_body_stays_inside_what_is_drawn()
    {
        foreach (int code in Codes())
            for (float x = 0f; x <= W; x += 0.2f)
                for (float z = 0f; z <= D; z += 0.2f)
                    if (HullShapeGeometry.BodyClear(code, x, z, 0.1f, 1.8f))
                    {
                        Assert.True(HullShapeGeometry.Inside(code, new Vector3(x, 0.1f, z)), $"shape {code}: body at ({x}, {z}) feet outside the drawn hull");
                        Assert.True(HullShapeGeometry.Inside(code, new Vector3(x, 1.8f, z)), $"shape {code}: body at ({x}, {z}) head outside the drawn hull");
                    }
    }

    [Fact]
    public void A_cut_corner_takes_walkable_floor_but_the_middle_stays_open()
    {
        int chamfer = HullShapes.Code(HullShapes.Chamfer, 0);
        Assert.False(HullShapeGeometry.BodyClear(chamfer, 0.1f, 0.1f, 0.1f, 1.8f)); // the cut corner
        Assert.True(HullShapeGeometry.BodyClear(chamfer, W / 2f, D / 2f, 0.1f, 1.8f)); // the middle
        Assert.True(HullShapeGeometry.BodyClear(chamfer, W - 0.5f, D - 0.5f, 0.1f, 1.8f)); // the far corner
        int pillar = HullShapes.Code(HullShapes.Pillar, 0);
        foreach (var (x, z) in new[] { (0.1f, 0.1f), (W - 0.1f, 0.1f), (W - 0.1f, D - 0.1f), (0.1f, D - 0.1f) })
            Assert.False(HullShapeGeometry.BodyClear(pillar, x, z, 0.1f, 1.8f));
    }

    [Fact]
    public void A_low_ramp_end_blocks_a_standing_body_but_the_high_end_does_not()
    {
        int ramp = HullShapes.Code(HullShapes.Ramp, 0); // the roof falls towards the front (z = 0)
        Assert.False(HullShapeGeometry.BodyClear(ramp, W / 2f, 0.2f, 0.1f, 2.7f));
        Assert.True(HullShapeGeometry.BodyClear(ramp, W / 2f, D - 0.5f, 0.1f, 2.7f));
        int eave = HullShapes.Code(HullShapes.Eave, 0);
        Assert.False(HullShapeGeometry.BodyClear(eave, W / 2f, 0.1f, 0.1f, 2.4f));
        Assert.True(HullShapeGeometry.BodyClear(eave, W / 2f, 2.5f, 0.1f, 2.4f));
    }

    [Fact]
    public void Every_shape_has_caps_that_lie_on_the_drawn_solid_for_a_ship_and_a_station()
    {
        foreach (int code in Codes())
            foreach (var section in new[] { ShipSection(), StationSection() })
            {
                var caps = HullShapeGeometry.Caps(code, section);
                Assert.NotEmpty(caps);
                var region = HullShapeGeometry.Region(code);
                foreach (var cap in caps)
                {
                    Assert.InRange(cap.Normal.Length(), 0.999f, 1.001f);
                    foreach (var p in cap.Corners)
                    {
                        // every corner is on or inside every plane of the shape and inside the module box
                        foreach (var pl in region) Assert.True(pl.Distance(p) > -1e-3f, $"shape {code}: cap corner {p} is past a plane");
                        Assert.InRange(p.X, -1e-3f, W + 1e-3f);
                        Assert.InRange(p.Y, -1e-3f, H + 1e-3f);
                        Assert.InRange(p.Z, -1e-3f, D + 1e-3f);
                    }
                    // the cap faces away from the middle of the module
                    var middle = new Vector3(W / 2f, 1.5f, D / 2f);
                    Assert.True(Vector3.Dot(cap.Normal, cap.Corners[0] - middle) > 0f, $"shape {code}: a cap faces inwards");
                }
            }
    }

    [Fact]
    public void A_rounded_edge_is_drawn_as_an_arc_that_stays_inside_the_tangent_plane()
    {
        var cut = HullShapes.VerticalCuts(HullShapes.Code(HullShapes.Round, 0))[0];
        var path = HullShapeGeometry.CutPath(cut);
        Assert.Equal(HullShapeGeometry.ArcSegments + 1, path.Length);
        var tangent = HullShapes.Planes(HullShapes.Code(HullShapes.Round, 0))[0];
        foreach (var p in path)
            Assert.True(tangent.Value((long)MathF.Round(p.X * Unit), 480, (long)MathF.Round(p.Y * Unit)) >= -2, $"arc point {p} is cut away by the hit plane");
        Assert.Equal(new Vector2(3f, 0f), path[0], new Vec2Comparer());
        Assert.Equal(new Vector2(0f, 3f), path[^1], new Vec2Comparer());
    }

    [Fact]
    public void The_shell_of_a_shaped_module_carries_the_shape_and_blocks_the_body()
    {
        var shaped = HullProfile.ShellOf(ModuleKind.Hull, false, 0, 0, HullShapes.Code(HullShapes.Chamfer, 0));
        Assert.Equal(HullShapes.Code(HullShapes.Chamfer, 0), shaped.Shape);
        Assert.False(HullProfile.Clear(shaped, 0.2f, 0.2f, 0.1f, 1.8f));
        Assert.True(HullProfile.Clear(shaped, W / 2f, D / 2f, 0.1f, 1.8f));
        Assert.Equal(HullProfile.ShellOf(ModuleKind.Hull, false, 0), HullProfile.ShellOf(ModuleKind.Hull, false, 0, 0, 0));
    }

    [Fact]
    public void Volumes_pass_the_shape_of_each_module_to_its_shell()
    {
        var mods = new Dictionary<(int, int, int), ModuleKind> { [(0, 0, 0)] = ModuleKind.Hull, [(1, 0, 0)] = ModuleKind.Hull };
        int code = HullShapes.Code(HullShapes.Bevel, 1);
        var vols = BodyMotion.Volumes(mods, _ => 0, false, null, k => k == (1, 0, 0) ? code : 0);
        Assert.Equal(new[] { 0, code }, vols.Select(v => v.Shell!.Value.Shape).ToArray());
    }

    private sealed class Vec2Comparer : IEqualityComparer<Vector2>
    {
        public bool Equals(Vector2 a, Vector2 b) => (a - b).Length() < 1e-3f;
        public int GetHashCode(Vector2 v) => 0;
    }
}
