using System.Numerics;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The walking body at a seam inside a large module (ADR 0051): no wall and no door frame stands between the two cells, so the whole width of the joint is passable.</summary>
public class SpanSeamBodyTests
{
    private static BodyBox[] Pair(bool ship, int seams) =>
        BodyMotion.Volumes(new[]
        {
            new KeyValuePair<(int, int, int), ModuleKind>((0, 0, 0), ModuleKind.Hull),
            new KeyValuePair<(int, int, int), ModuleKind>((1, 0, 0), ModuleKind.Hull),
        }, k => k.Item1 == 0 ? HullProfile.Right : HullProfile.Left, ship, k => k.Item1 == 0 ? seams & HullProfile.Right : seams & HullProfile.Left);

    private static bool Fits(BodyBox[] v, float x, float z) => BodyMotion.Contains(new Vector3(x, 0f, z), v);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_joint_between_two_modules_has_a_doorway_with_frames_beside_it(bool ship)
    {
        var v = Pair(ship, 0);
        Assert.True(Fits(v, 8f, 4f));        // through the doorway
        Assert.False(Fits(v, 8f, 1.5f));     // the wall beside it is solid
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_seam_inside_a_large_module_is_open_along_its_whole_width(bool ship)
    {
        var v = Pair(ship, HullProfile.Right | HullProfile.Left);
        foreach (float z in new[] { 1.5f, 3f, 4f, 5f, 6.5f }) Assert.True(Fits(v, 8f, z), $"z {z}");
    }

    [Fact]
    public void A_seam_bit_without_a_neighbour_changes_nothing()
    {
        var shell = HullProfile.ShellOf(ModuleKind.Hull, false, 0, HullProfile.Right);
        Assert.Equal(0, shell.Seams);
        Assert.Equal(HullProfile.Right, HullProfile.ShellOf(ModuleKind.Hull, false, HullProfile.Right, HullProfile.Right | HullProfile.Up).Seams);
    }
}
