using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0063, addendum: the ore zone layer of the map. The sampling is deterministic, cached, and never shows anything beyond the navigation range of the ship.</summary>
public class OreZoneChartTests
{
    private const ulong Seed = 20261128UL;

    [Theory]
    [InlineData(0L, 0L, 0L, 150_000L)]
    [InlineData(-1L, 1L, -12_345_678L, 150_000L)]
    [InlineData(9_000_000_001L, -7_000_000_003L, 5_000_000_007L, 412_500L)]
    [InlineData(1_563L, -1_563L, 4_687L, 150_000L)]
    public void TheCentreSitsOnTheWorldLatticeWithinHalfASquareOfTheShip(long x, long y, long z, long nav)
    {
        var s = OreZoneChart.SpecFor(x, y, z, nav);
        Assert.Equal(96, s.Size);
        Assert.Equal(nav, s.ReachCells);
        Assert.True(s.Half >= s.ReachCells, "the square covers the whole range");
        foreach (var (c, v) in new[] { (s.CentreX, x), (s.CentreY, y), (s.CentreZ, z) })
        {
            Assert.Equal(0, c % s.Step);
            Assert.InRange(v - c, -(s.Step / 2) - 1, s.Step / 2 + 1);
        }
    }

    [Theory]
    [InlineData(0L, OreZoneChart.MinReach)]
    [InlineData(-5L, OreZoneChart.MinReach)]
    [InlineData(long.MaxValue, OreZoneChart.MaxReach)]
    [InlineData(2_000_000L, OreZoneChart.MaxReach)]
    public void TheReachIsBounded(long nav, long expected) => Assert.Equal(expected, OreZoneChart.SpecFor(0, 0, 0, nav).ReachCells);

    [Fact]
    public void NothingBeyondTheNavigationRangeOfTheShipIsAskedAboutOrShownWhereverTheShipSitsInItsSquare()
    {
        const long nav = 150_000;
        var probe = OreZoneChart.SpecFor(0, 0, 0, nav);
        long h = probe.Step / 2 - 1; // the worst rounding: the ship in a corner of its square, on every axis
        foreach (var (x, y, z) in new[] { (h, h, h), (-h, -h, -h), (h, -h, h), (0L, 0L, 0L) })
        {
            var spec = OreZoneChart.SpecFor(x, y, z, nav);
            var cells = new OreCell[spec.Size * spec.Size];
            int asked = 0;
            double farthest = 0;
            OreZoneChart.Sample(spec, (px, py, pz) =>
            {
                asked++;
                farthest = Math.Max(farthest, Math.Sqrt(Math.Pow(px - x, 2) + Math.Pow(py - y, 2) + Math.Pow(pz - z, 2)));
                return 2;
            }, cells);
            Assert.True(farthest <= nav, $"asked {farthest} cells away");
            Assert.Equal(asked, cells.Count(c => c == OreCell.Rich));
            Assert.Equal(cells.Length - asked, cells.Count(c => c == OreCell.Uncharted));
            Assert.Equal(OreCell.Uncharted, cells[0]);
            Assert.Equal(OreCell.Rich, cells[spec.Size / 2 * spec.Size + spec.Size / 2]);
            Assert.InRange(asked / (double)cells.Length, 0.70, 0.80); // a disc in its square
        }
    }

    [Theory]
    [InlineData(-1, OreCell.NoField)]
    [InlineData(0, OreCell.Thin)]
    [InlineData(1, OreCell.Medium)]
    [InlineData(2, OreCell.Rich)]
    [InlineData(3, OreCell.NoField)]
    public void ZoneNumbersBecomeCells(int zone, OreCell cell) => Assert.Equal(cell, OreZoneChart.CellOf(zone));

    [Fact]
    public void AWrongBufferIsRefused() => Assert.Throws<ArgumentException>(() => OreZoneChart.Sample(OreZoneChart.SpecFor(0, 0, 0, 150_000), (_, _, _) => 0, new OreCell[10]));

    [Fact]
    public void TheCacheSamplesAgainOnlyWhenTheSquareOrTheWorldChanges()
    {
        var cache = new OreZoneCache();
        object world = new(), loaded = new();
        int calls = 0;
        int Zone(long x, long y, long z) { calls++; return 1; }
        var a = OreZoneChart.SpecFor(0, 0, 0, 150_000);
        cache.Get(world, a, Zone);
        int first = calls;
        Assert.True(first > 0);
        cache.Get(world, OreZoneChart.SpecFor(a.Step / 4, 0, -a.Step / 4, 150_000), Zone); // moved within the square
        Assert.Equal(first, calls);
        Assert.Equal(1, cache.Version);
        cache.Get(world, OreZoneChart.SpecFor(a.Step, 0, 0, 150_000), Zone); // the next square
        Assert.Equal(2, cache.Version);
        cache.Get(world, OreZoneChart.SpecFor(a.Step, 0, 0, 412_500), Zone); // a bigger antenna
        Assert.Equal(3, cache.Version);
        cache.Get(loaded, OreZoneChart.SpecFor(a.Step, 0, 0, 412_500), Zone); // a loaded save
        Assert.Equal(4, cache.Version);
    }

    [Fact]
    public void TheChartOfARealWorldIsTheSameEveryTimeAndAgreesWithTheZonesOfTheSimulation()
    {
        static (OreChartSpec, OreCell[], BeltNetwork) Chart()
        {
            var w = SimWorld.CreateGalaxy(TestContent.CoreFloor, GameMode.Sandbox, Seed, threats: false, stationRules: false, structures: true);
            var net = w.Network;
            long nav = net.NavRangeCells(0), cu = Units.CellUnits;
            var spec = OreZoneChart.SpecFor(520_000, 0, 60_000, nav); // near the edge of the field of the home system
            var cells = new OreCell[spec.Size * spec.Size];
            OreZoneChart.Sample(spec, (x, y, z) => SectorField.BeyondAnchors(net.EffectiveField!, net.Galaxy!.Systems, x, y, z) ? -1 : net.OreZoneAt(x * cu, y * cu, z * cu)!.Value.Zone, cells);
            return (spec, cells, net);
        }
        var (spec, first, network) = Chart();
        Assert.Equal(first, Chart().Item2);
        Assert.Contains(OreCell.NoField, first);
        Assert.True(first.Count(c => c is OreCell.Thin or OreCell.Medium or OreCell.Rich) > first.Length / 4);
        for (int j = 0; j < spec.Size; j += 7)
            for (int i = 0; i < spec.Size; i += 7)
            {
                var cell = first[j * spec.Size + i];
                if (cell is OreCell.Uncharted or OreCell.NoField) continue;
                var (x, y, z) = spec.SamplePoint(i, j);
                Assert.Equal(OreZoneChart.CellOf(network.OreZoneAt(x * Units.CellUnits, y * Units.CellUnits, z * Units.CellUnits)!.Value.Zone), cell);
            }
    }

    [Fact]
    public void TheLayerIsOffByDefaultRememberedAndNamedInBothLanguages()
    {
        Assert.False(GameSettings.Defaults().OreZones);
        var on = GameSettings.Defaults() with { OreZones = true };
        Assert.True(GameSettings.Parse(on.Serialize()).OreZones);
        Assert.False(GameSettings.Parse("ore_zones=maybe\n", on with { OreZones = false }).OreZones);
        Assert.False(GameSettings.Parse("language=es\n").OreZones);
        foreach (var id in new[] { "map.ore", "map.oreTip", "map.ore.title", "map.ore.thin", "map.ore.medium", "map.ore.rich", "map.ore.noField", "map.ore.note",
                     "map.ore.hereThin", "map.ore.hereMedium", "map.ore.hereRich", "map.ore.hereNone", "map.ore.nav", "map.ore.scan" })
            Assert.NotEqual(id, Loc.T(id));
    }
}
