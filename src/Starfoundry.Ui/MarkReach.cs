namespace Starfoundry.Ui;

/// <summary>What a HUD mark points at, for the distance rule of <see cref="MarkReach"/>.</summary>
public enum MarkKind
{
    /// <summary>A rock or deposit, including the guided marks that stand on one (the ice of the hydrogen step, a drone target).</summary>
    Rock,

    /// <summary>Home: the station mark and the base mark.</summary>
    Home,

    /// <summary>An enemy.</summary>
    Threat,
}

/// <summary>
/// How far a HUD mark nobody asked for may reach (ADR 0064, addendum on far marks): the system field is kilometres wide and the next system is gigametres away, so a diamond
/// over a deposit or a station ten gigametres off says nothing. Rock marks reach as far as the navigation display charts; the station, base and threat marks reach as far as
/// the working area of a system (its rock field region), or the navigation range when that is wider. A mark the player made on purpose (the destination chosen on the star
/// map, a deposit picked on the nav page, by key or by click) has no limit. Marks on rocks stay opt-in whatever the distance. Every length is in cells (1 cell is 1 m).
/// Engine-free so it is unit tested.
/// </summary>
public static class MarkReach
{
    /// <summary>The horizon of a kind of mark. <paramref name="navRange"/> is the ship's navigation range (<see cref="long.MaxValue"/> in a world whose display lists everything);
    /// <paramref name="fieldRegion"/> is the radius of the rock field region round a system anchor, 0 in a world without system bubbles: such a world has nothing gigametres away, so
    /// its marks keep no limit, as before.</summary>
    public static long Horizon(MarkKind kind, long navRange, long fieldRegion) =>
        fieldRegion <= 0 ? long.MaxValue : kind == MarkKind.Rock ? navRange : Math.Max(navRange, fieldRegion);

    /// <summary>True when a mark at <paramref name="distance"/> cells is drawn. <paramref name="playerMarked"/> lifts the limit; a distance that is not a number is never drawn without it.</summary>
    public static bool Shows(MarkKind kind, double distance, bool playerMarked, long navRange, long fieldRegion)
    {
        if (playerMarked) return true;
        long horizon = Horizon(kind, navRange, fieldRegion);
        if (horizon == long.MaxValue) return !double.IsNaN(distance);
        return distance <= horizon;
    }
}
