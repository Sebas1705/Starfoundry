using System.Globalization;
using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The engine-free maths of the system bubbles on the client (ADR 0056): the units at gigametre scale, where a planet is drawn, the zone that is braking the drive and the sound of the system drive.</summary>
public class SystemSpaceTests
{
    private const int Cell = Units.CellUnits;
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    private static readonly ContentDb C = TestContent.CoreFloor;
    private static readonly BubbleRules B = C.World!.Scale!.Bubbles!;

    [Theory]
    [InlineData(1.5e9, "1.5 Gm")]
    [InlineData(8e9, "8.0 Gm")]
    [InlineData(2.5e8, "250 Mm")]
    [InlineData(9.99e5, "999 km")]
    public void Lengths_at_the_scale_of_a_bubble_read_in_gigametres_and_megametres(double metres, string expected) =>
        Assert.Equal(expected, Metric.Length(metres, En));

    [Theory]
    [InlineData(1e7, "10 Mm/s")]
    [InlineData(2.5e6, "2.5 Mm/s")]
    [InlineData(1500, "1.5 km/s")]
    [InlineData(6, "6.0 m/s")]
    public void Speeds_of_the_system_drive_read_in_megametres_per_second(double mps, string expected) =>
        Assert.Equal(expected, Metric.Speed(mps, En));

    [Fact]
    public void The_cockpit_splits_a_system_speed_into_a_number_and_its_unit()
    {
        var (n, u) = CockpitMath.SpeedParts(1e7f, En);
        Assert.Equal("Mm/s", u);
        Assert.Equal("10", n);
        Assert.Equal(("6.0", "m/s"), CockpitMath.SpeedParts(6f, En));
        Assert.Equal(("0", "m/s"), CockpitMath.SpeedParts(float.NaN, En));
        Assert.Equal(("0", "m/s"), CockpitMath.SpeedParts(-3f, En));
    }

    [Fact]
    public void Planets_are_named_by_their_system_and_a_roman_numeral()
    {
        Assert.Equal("Vega I", SystemSpace.PlanetName("Vega", 0));
        Assert.Equal("Vega IV", SystemSpace.PlanetName("Vega", 3));
        Assert.Equal("Vega 12", SystemSpace.PlanetName("Vega", 11));
        Assert.Equal("? I", SystemSpace.PlanetName("", 0));
    }

    [Fact]
    public void A_far_planet_is_drawn_on_the_shell_with_its_true_angular_size()
    {
        const double shell = 90_000;
        double distance = 900e6, radius = 12e6;
        var imp = SystemSpace.Place(distance, radius, shell);
        Assert.False(imp.Real);
        Assert.Equal(shell, imp.Distance);
        Assert.Equal(SystemSpace.AngularRadius(distance, radius), SystemSpace.AngularRadius(imp.Distance, imp.Radius), 12);

        var near = SystemSpace.Place(40_000, 8_000, shell);
        Assert.True(near.Real);
        Assert.Equal(40_000, near.Distance);
        Assert.Equal(8_000, near.Radius);

        Assert.Equal(Math.PI / 2, SystemSpace.AngularRadius(5, 10));
        Assert.True(SystemSpace.Place(double.NaN, 5, shell).Real);
    }

    [Fact]
    public void Distance_fades_a_far_system_but_never_to_nothing()
    {
        Assert.Equal(1f, SystemSpace.DistanceFade(0, 8e9));
        Assert.Equal(0.35f, SystemSpace.DistanceFade(8e9, 8e9), 5);
        Assert.Equal(0.35f, SystemSpace.DistanceFade(4e10, 8e9), 5);
    }

    [Fact]
    public void The_real_sun_takes_over_smoothly_outside_the_working_area()
    {
        Assert.Equal(0f, SystemSpace.RealSunWeight(0, 1e6, 1e8));
        Assert.Equal(0f, SystemSpace.RealSunWeight(1e6, 1e6, 1e8));
        Assert.Equal(1f, SystemSpace.RealSunWeight(1e8, 1e6, 1e8));
        Assert.Equal(1f, SystemSpace.RealSunWeight(1.4e9, 1e6, 1e8));
        float mid = SystemSpace.RealSunWeight(5e7, 1e6, 1e8);
        Assert.InRange(mid, 0.3f, 0.7f);
        Assert.True(SystemSpace.RealSunWeight(2e7, 1e6, 1e8) < SystemSpace.RealSunWeight(8e7, 1e6, 1e8));
        Assert.Equal(1f, SystemSpace.RealSunWeight(10, 10, 10));
        Assert.Equal(0f, SystemSpace.RealSunWeight(5, 10, 10));
    }

    [Theory]
    [InlineData(1.5e9, 5e8)]
    [InlineData(3e8, 1e8)]
    [InlineData(1e6, 5e5)]
    [InlineData(6e4, 2e4)]
    public void System_map_rings_use_one_two_five_steps(double radius, double expectedAtMost)
    {
        double step = SystemSpace.RingStep(radius);
        Assert.True(step <= expectedAtMost * 1.0001, $"{step}");
        double exp = Math.Pow(10, Math.Floor(Math.Log10(step)));
        Assert.Contains(Math.Round(step / exp), new[] { 1.0, 2.0, 5.0 });
        Assert.True(step * 6 >= radius * 0.5 && step * 2 <= radius * 1.01 || radius < 10 * step, $"{step} for {radius}");
    }

    [Fact]
    public void The_drive_level_rises_with_the_log_of_the_speed()
    {
        Assert.Equal(0f, SystemSpace.DriveLevel(0));
        Assert.Equal(0f, SystemSpace.DriveLevel(100));
        Assert.Equal(1f, SystemSpace.DriveLevel(1e7));
        Assert.Equal(1f, SystemSpace.DriveLevel(1e9));
        Assert.Equal(0.6f, SystemSpace.DriveLevel(1e5), 3);
        Assert.True(SystemSpace.DriveLevel(1e4) < SystemSpace.DriveLevel(1e6));
    }

    [Fact]
    public void The_engine_rises_in_pitch_and_level_with_the_system_drive_and_stays_silent_when_idle()
    {
        Assert.Equal(AudioMix.EnginePitch(1f), AudioMix.EnginePitch(1f, 0f));
        Assert.True(AudioMix.EnginePitch(1f, 1f) > AudioMix.EnginePitch(1f, 0.5f));
        Assert.Equal(AudioMix.EnginePitch(1f) + 1.1f, AudioMix.EnginePitch(1f, 1f), 4);
        Assert.Equal(AudioMix.EngineDb(1f, 1f), AudioMix.EngineDb(1f, 1f, 0f));
        Assert.Equal(AudioMix.EngineDb(1f, 1f) + 6f, AudioMix.EngineDb(1f, 1f, 1f), 4);
        Assert.Equal(AudioMix.Silent, AudioMix.EngineDb(0f, 0f, 1f));
        Assert.Equal(AudioMix.EnginePitch(1f) + 1.1f, AudioMix.EnginePitch(1f, 7f), 4); // the drive level is clamped
    }

    [Fact]
    public void Every_system_text_has_both_languages()
    {
        foreach (var key in new[] { "hud.sys.free", "hud.sys.spool", "hud.sys.brakeField", "hud.sys.brakePlanet", "hud.sys.brakePlanetNear", "hud.sys.brakeHelio", "nav.anchor",
                                    "map.systemView", "map.galaxyView", "map.systemViewTip", "map.you", "map.heliopause", "map.fromStar", "map.away", "scan.void", "nav.rangeVoid" })
        {
            Assert.True(Loc.Has(key), key);
            var saved = Loc.Lang;
            try
            {
                foreach (var lang in new[] { Language.Es, Language.En })
                {
                    Loc.Lang = lang;
                    Assert.False(string.IsNullOrWhiteSpace(Loc.T(key)), $"{key} {lang}");
                }
            }
            finally { Loc.Lang = saved; }
        }
    }

    [Fact]
    public void The_nav_list_always_keeps_the_planets_and_the_anchor_of_a_bubble()
    {
        var rows = new[]
        {
            new NavTarget(NavKind.Planet, 3, "Vega II", 8e8f, 20f, "status:system"),
            new NavTarget(NavKind.Anchor, 1, "anchor of Vega", 1.2e9f, 100f, "status:gate"),
            new NavTarget(NavKind.Deposit, 1, "Iron", 9e8f, 10f, "item:core:iron_ore"),
        };
        var kept = NavList.Within(rows, 150_000).ToList();
        Assert.Equal(2, kept.Count);
        Assert.DoesNotContain(kept, t => t.Kind == NavKind.Deposit);
        Assert.All(rows.Where(t => t.Kind != NavKind.Deposit), t => Assert.False(t.Selectable));
    }

    // ---- the HUD's zone against the simulation's governor --------------------------------------------------------------------

    private static SimWorld World() => SimWorld.CreateGalaxy(C, GameMode.Sandbox, 20261129UL, threats: false, stationRules: false, structures: true);

    private static void Go(SimWorld w, long x, long y, long z)
    {
        int ship = w.Network.ShipStructure(0);
        var s = w.Network.GetStructure(ship);
        var p = w.Network.GetPlayerInfo(0);
        w.Network.SetStructureOrigin(ship, x * Cell - (p.X - s.OriginX), y * Cell - (p.Y - s.OriginY), z * Cell - (p.Z - s.OriginZ));
        w.Step();
    }

    private static double AllowedMps(SimWorld w) => w.Network.CruiseAllowed(0) * (double)Units.TicksPerSecond / (1000.0 * Cell);

    [Fact]
    public void The_governor_of_the_hud_is_the_one_of_the_simulation_in_metres_and_seconds()
    {
        var g = SystemSpace.GovernorOf(B, C.World!.Scale!, 650_000);
        Assert.Equal(1e7, g.CapMps, 3);
        Assert.Equal(B.RadiusCells, g.BubbleRadius);
        Assert.Equal(B.Planets.ZoneCells, g.PlanetZone);
        Assert.True(g.SystemDecel > g.FieldDecel);
    }

    [Fact]
    public void The_zone_the_hud_names_gives_the_limit_the_simulation_applies()
    {
        var w = World();
        var gal = w.Network.Galaxy!;
        var sys = gal.Systems[0];
        var gov = SystemSpace.GovernorOf(B, C.World!.Scale!, w.Network.FieldRegionCells);
        var planets = gal.PlanetsOf(sys.Id).Select(i => gal.Planets[i]).ToList();
        Assert.NotEmpty(planets);
        var pl = planets[0];

        // points: along the line to the first planet at several distances from its surface, in the open, and near the heliopause
        var spots = new List<(long X, long Y, long Z)>();
        foreach (double f in new[] { 4.0, 1.5, 1.0, 0.5, 0.1, 0.01 })
        {
            long off = (long)(pl.Radius + gov.PlanetZone * f) ;
            long dx = pl.X - sys.X, dy = pl.Y - sys.Y, dz = pl.Z - sys.Z;
            double len = Math.Sqrt((double)dx * dx + (double)dy * dy + (double)dz * dz);
            double k = 1.0 + off / len;
            spots.Add((sys.X + (long)(dx * k), sys.Y + (long)(dy * k), sys.Z + (long)(dz * k)));
        }
        foreach (double r in new[] { 0.9, 0.97, 0.995 })
            spots.Add((sys.X + (long)(B.RadiusCells * r), sys.Y, sys.Z));

        foreach (var (x, y, z) in spots)
        {
            Go(w, x, y, z);
            if (!w.Network.InSystemRegime(0)) continue;
            var list = planets.Select(p => (Distance: Math.Sqrt(Math.Pow(x - p.X, 2) + Math.Pow(y - p.Y, 2) + Math.Pow(z - p.Z, 2)), Radius: (double)p.Radius)).ToList();
            double dAnchor = Math.Sqrt(Math.Pow(x - sys.X, 2) + Math.Pow(y - sys.Y, 2) + Math.Pow(z - sys.Z, 2));
            var zone = SystemSpace.Binding(gov, dAnchor, list);
            double sim = AllowedMps(w);
            Assert.True(Math.Abs(zone.AllowedMps - sim) <= Math.Max(2.0, sim * 0.002), $"at {x},{y},{z}: hud {zone.AllowedMps} sim {sim} ({zone.Kind})");
        }
    }

    [Fact]
    public void The_far_planets_brake_by_name_and_the_open_void_is_clear()
    {
        var gov = SystemSpace.GovernorOf(B, C.World!.Scale!, 650_000);
        var planets = new List<(double Distance, double Radius)> { (9e8, 8e6), (3e8, 2e6) };
        var open = SystemSpace.Binding(gov, 6e8, planets);
        Assert.Equal(SystemSpace.ZoneKind.None, open.Kind); // nothing is near enough to brake: the cap of the drive
        Assert.Equal(gov.CapMps, open.AllowedMps);
        var close = SystemSpace.Binding(gov, 6e8, new List<(double, double)> { (2.1e6, 2e6) });
        Assert.Equal(SystemSpace.ZoneKind.Planet, close.Kind);
        Assert.Equal(0, close.Planet);
        Assert.True(close.AllowedMps < gov.FieldMps + 1);
        var edge = SystemSpace.Binding(gov, 1.49e9, new List<(double, double)>());
        Assert.Equal(SystemSpace.ZoneKind.Heliopause, edge.Kind);
        Assert.True(edge.AllowedMps < gov.CapMps);
    }
}
