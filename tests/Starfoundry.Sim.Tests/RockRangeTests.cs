using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The one rock distance of every HUD readout (gap from the hull to the rock's surface) and the rock-mark setting and key.</summary>
public class RockRangeTests
{
    [Fact]
    public void SurfaceIsTheCentreDistanceLessTheRadius()
    {
        Assert.Equal(67f, RockRange.Surface(100f, 33f));
        Assert.Equal(1567f, RockRange.Surface(3167f, 1600f)); // a 1.6 km rock: the centre is almost two kilometres away, the surface is not
    }

    [Fact]
    public void TheHullReachComesOffToo()
    {
        Assert.Equal(63f, RockRange.Surface(100f, 33f, RockRange.ModuleHalfCells));
        Assert.Equal(63f, RockRange.Surface(new[] { new Vec3(0f, 0f, 100f) }, 33f));
    }

    [Fact]
    public void ThereIsNoNegativeGapWhenTouchingOrInside()
    {
        Assert.Equal(0f, RockRange.Surface(30f, 33f));
        Assert.Equal(0f, RockRange.Surface(35f, 33f, 4f));
        Assert.Equal(0f, RockRange.Surface(new[] { new Vec3(10f, 0f, 0f) }, 33f));
    }

    [Fact]
    public void TheNearestHullPointDecides()
    {
        var module = new[] { new Vec3(0f, 0f, 90f), new Vec3(0f, 0f, 40f), new Vec3(0f, 0f, 70f) };
        Assert.Equal(40f - 33f - 4f, RockRange.Surface(module, 33f));
        Assert.Equal(40f - 33f, RockRange.Surface(module, 33f, 0f));
    }

    [Fact]
    public void ADistanceFromTheCentreAndAGapAreNeverTheSameNumber()
    {
        // The reported mismatch: a mark said 19 m (centre of the rock) where the hazard line said 1 m (surface). With one function both read the same.
        float centre = 19f + 4f, rock = 14f; // the centre of the rock is 23 m from the module centre
        float gap = RockRange.Surface(centre, rock, RockRange.ModuleHalfCells);
        Assert.Equal(centre - rock - 4f, gap);
        Assert.Equal(gap, RockRange.Surface(new[] { new Vec3(0f, 23f, 0f) }, rock));
        Assert.Equal(gap, RockRange.Surface(new[] { new Vec3(23f, 0f, 0f) }, rock)); // the direction does not matter
    }

    [Fact]
    public void NoHullPointsOrANonFiniteDistanceGiveZero()
    {
        Assert.Equal(0f, RockRange.Surface(System.Array.Empty<Vec3>(), 33f));
        Assert.Equal(0f, RockRange.Surface(float.NaN, 33f));
        Assert.Equal(0f, RockRange.Surface(float.PositiveInfinity, 33f));
        Assert.Equal(10f, RockRange.Surface(10f, -5f, -3f)); // a negative radius or reach is ignored
    }

    [Fact]
    public void RockMarksAreOffByDefaultAndRemembered()
    {
        Assert.False(GameSettings.Defaults().RockMarks);
        var on = GameSettings.Defaults() with { RockMarks = true };
        Assert.True(GameSettings.Parse(on.Serialize()).RockMarks);
        Assert.False(GameSettings.Parse("rock_marks=maybe\n", on with { RockMarks = false }).RockMarks);
        Assert.False(GameSettings.Parse("language=es\n").RockMarks);
    }

    [Fact]
    public void TheMarkKeysAreRegisteredAndDoNotClash()
    {
        Assert.Equal("O", InputActions.Get("rockMarks").Keys[0]);
        foreach (var id in new[] { "act.rockMarks.name", "act.rockMarks.hint", "hud.marks", "toast.rockMarksOn", "toast.rockMarksOff", "mark.rockDist" })
            Assert.NotEqual(id, Loc.T(id)); // both languages exist
    }

}
