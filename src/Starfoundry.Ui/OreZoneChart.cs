namespace Starfoundry.Ui;

/// <summary>What one square of the ore zone chart says.</summary>
public enum OreCell : byte
{
    /// <summary>Beyond the navigation range of the ship: nothing is said about it.</summary>
    Uncharted,

    /// <summary>Inside the range, but beyond the rock field of every system: there are no rocks.</summary>
    NoField,

    /// <summary>A thin zone of the ore clouds (ADR 0063).</summary>
    Thin,

    /// <summary>A medium zone.</summary>
    Medium,

    /// <summary>A rich zone.</summary>
    Rich,
}

/// <summary>
/// The square the chart covers: a horizontal slice through the field at <see cref="CentreY"/>, <see cref="Size"/> squares of <see cref="Step"/> cells on a side, centred on
/// (<see cref="CentreX"/>, <see cref="CentreZ"/>). The centre lies on a lattice of the world (whole steps), so the same place is always sampled at the same points and the
/// chart only changes when the ship has moved a whole square.
/// </summary>
public readonly record struct OreChartSpec(long CentreX, long CentreY, long CentreZ, long ReachCells, long Step, int Size)
{
    /// <summary>Half the side of the square in cells.</summary>
    public long Half => Step * Size / 2;

    /// <summary>Distance from the centre within which a square is charted: one square short of the reach, so that however the centre was rounded nothing beyond the reach of the ship is shown.</summary>
    public long ChartedRadius => Math.Max(0, ReachCells - Step);

    /// <summary>The point a square is sampled at, in cells: column <paramref name="i"/> runs along X, row <paramref name="j"/> along Z.</summary>
    public (long X, long Y, long Z) SamplePoint(int i, int j) => (CentreX - Half + i * Step + Step / 2, CentreY, CentreZ - Half + j * Step + Step / 2);
}

/// <summary>
/// The ore zone layer of the map (ADR 0063, addendum): which thin, medium and rich zones of loose rock lie round the ship. It reads only the zone class (never the ore of a
/// region, never a rock), and only as far as the navigation display charts, so it tells the player no more than the ranges the design gives the ship. The sampling is a pure
/// function of the square and of the zone function. Every length is in cells (1 cell is 1 m). Engine-free so it is unit tested.
/// </summary>
public static class OreZoneChart
{
    /// <summary>Squares on a side of the chart: about 3 km each at the base navigation range.</summary>
    public const int DefaultSize = 96;

    /// <summary>The smallest and the largest half side of the chart in cells, whatever the navigation range (a world that charts everything gets the largest).</summary>
    public const long MinReach = 10_000, MaxReach = 600_000;

    /// <summary>The chart round a ship at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) cells that reaches <paramref name="navRange"/> cells.</summary>
    public static OreChartSpec SpecFor(long x, long y, long z, long navRange, int size = DefaultSize)
    {
        size = Math.Max(2, size);
        long reach = Math.Clamp(navRange, MinReach, MaxReach);
        long step = Math.Max(1, (2 * reach + size - 1) / size);
        return new OreChartSpec(Snap(x, step), Snap(y, step), Snap(z, step), reach, step, size);
    }

    /// <summary>The nearest whole multiple of <paramref name="step"/> (ties upwards), correct for negative values.</summary>
    private static long Snap(long v, long step)
    {
        long shifted = v + step / 2;
        long q = shifted / step;
        if (shifted % step < 0) q--;
        return q * step;
    }

    /// <summary>The cell of a zone number: 0 thin, 1 medium, 2 rich; anything else is a place without a rock field.</summary>
    public static OreCell CellOf(int zone) => zone switch { 0 => OreCell.Thin, 1 => OreCell.Medium, 2 => OreCell.Rich, _ => OreCell.NoField };

    /// <summary>Samples the square into <paramref name="cells"/> (row by row, Size times Size). <paramref name="zoneAt"/> gives the zone of a point in cells, or a negative number where there is no rock field; it is only asked about charted squares.</summary>
    public static void Sample(in OreChartSpec spec, Func<long, long, long, int> zoneAt, OreCell[] cells)
    {
        if (cells.Length != spec.Size * spec.Size) throw new ArgumentException("The cell buffer does not fit the chart.", nameof(cells));
        double limit = (double)spec.ChartedRadius * spec.ChartedRadius;
        for (int j = 0; j < spec.Size; j++)
            for (int i = 0; i < spec.Size; i++)
            {
                var (px, py, pz) = spec.SamplePoint(i, j);
                double dx = px - spec.CentreX, dz = pz - spec.CentreZ;
                cells[j * spec.Size + i] = dx * dx + dz * dz > limit ? OreCell.Uncharted : CellOf(zoneAt(px, py, pz));
            }
    }
}

/// <summary>Keeps the last sampled chart: it is sampled again only when the square or the world changes.</summary>
public sealed class OreZoneCache
{
    private OreChartSpec _spec;
    private object? _world;
    private OreCell[] _cells = Array.Empty<OreCell>();

    /// <summary>How many times the chart has been sampled (for the tests and the captures).</summary>
    public int Version { get; private set; }

    /// <summary>The chart for a square of a world. <paramref name="world"/> identifies the world the zone function reads: another world (a new game, a loaded save) samples again.</summary>
    public OreCell[] Get(object world, in OreChartSpec spec, Func<long, long, long, int> zoneAt)
    {
        if (ReferenceEquals(world, _world) && spec == _spec) return _cells;
        if (_cells.Length != spec.Size * spec.Size) _cells = new OreCell[spec.Size * spec.Size];
        OreZoneChart.Sample(spec, zoneAt, _cells);
        _spec = spec;
        _world = world;
        Version++;
        return _cells;
    }
}
