namespace Starfoundry.Ui;

/// <summary>
/// The one definition of "how far is that rock" for every readout and marker of the HUD: the gap in cells from the ship's hull to the
/// surface of the rock, never to its centre. A rock of the clustered field is 33 m to 1.6 km in radius, so the distance to its centre
/// says almost nothing about when the ship touches it or when the laser reaches it; the gap does. Engine-free so it is unit tested.
/// </summary>
public static class RockRange
{
    /// <summary>Half the side of a module box in cells (a module is about 8 cells across): the ship's hull reaches this far from a module centre.</summary>
    public const float ModuleHalfCells = 4f;

    /// <summary>The gap from a point to the rock: the distance to the centre less the radius of the rock and the reach of the hull, and never below zero (touching).</summary>
    public static float Surface(float centreDistance, float rockRadius, float hullReach = 0f) =>
        float.IsFinite(centreDistance) ? MathF.Max(0f, centreDistance - Math.Max(0f, rockRadius) - Math.Max(0f, hullReach)) : 0f;

    /// <summary>
    /// The gap from the hull to the rock when the hull is a set of points (module centres): <paramref name="toRock"/> holds the vector from each
    /// point to the centre of the rock, and the nearest point decides. Empty means no points, so the result is 0.
    /// </summary>
    public static float Surface(IReadOnlyList<Vec3> toRock, float rockRadius, float hullReach = ModuleHalfCells)
    {
        if (toRock.Count == 0) return 0f;
        float nearest = float.MaxValue;
        foreach (var v in toRock) nearest = MathF.Min(nearest, v.Length);
        return Surface(nearest, rockRadius, hullReach);
    }
}
