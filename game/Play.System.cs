using System;
using System.Collections.Generic;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The system bubbles on the client (ADR 0056): the numbers of the cruise governor in metres and seconds, the planets of the system the ship is in,
/// the cruise hint of the HUD (what is braking the drive and how far the edge of its zone is) and the ship's position as exact cells.
/// </summary>
public partial class Play
{
    private Label? _cruiseHint;
    private readonly List<(double Distance, double Radius)> _planetScratch = new();

    /// <summary>True in a world with system bubbles.</summary>
    private bool HasBubbles => Net.Bubbles is not null && Net.Galaxy is not null && Net.Scale is not null;

    /// <summary>The cruise cap that applies at the ship in cells per second: the system cruise speed in the system regime, the field cruise speed elsewhere (0 without the world scale).</summary>
    private float CruiseCapCps()
    {
        if (Net.Scale is not { } sc) return 0f;
        int perTick = HasBubbles && Net.InSystemRegime(Player) ? Net.Bubbles!.SpeedUnitsPerTick : sc.Cruise.SpeedUnitsPerTick;
        return perTick * (float)Units.TicksPerSecond / Units.CellUnits;
    }

    /// <summary>The ship's place in cells (= metres), exact: the sim keeps units in 64 bits and a cell is 240 units.</summary>
    private (long X, long Y, long Z) ShipCells()
    {
        var pi = Net.GetPlayerInfo(Player);
        return (pi.X / Units.CellUnits, pi.Y / Units.CellUnits, pi.Z / Units.CellUnits);
    }

    /// <summary>The numbers of the bubble's governor in metres and seconds, from the content's rules.</summary>
    private SystemSpace.Governor? SystemGovernor()
    {
        if (Net.Bubbles is not { } b || Net.Scale is not { } sc) return null;
        return SystemSpace.GovernorOf(b, sc, Net.FieldRegionCells);
    }

    /// <summary>The system whose anchor is nearest to a point (in cells) and the distance to it, or (-1, 0) without a galaxy.</summary>
    private (int System, double Distance) NearestAnchor(long x, long y, long z)
    {
        if (Net.Galaxy is not { } g) return (-1, 0);
        int best = -1;
        double bestD = double.MaxValue;
        foreach (var s in g.Systems)
        {
            double dx = x - s.X, dy = y - s.Y, dz = z - s.Z, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d < bestD) { bestD = d; best = s.Id; }
        }
        return (best, best < 0 ? 0 : bestD);
    }

    /// <summary>Distance and radius of every planet of a system from a point in cells.</summary>
    private IReadOnlyList<(double Distance, double Radius)> PlanetDistances(int system, long x, long y, long z)
    {
        _planetScratch.Clear();
        if (Net.Galaxy is not { } g) return _planetScratch;
        foreach (int i in g.PlanetsOf(system))
        {
            var p = g.Planets[i];
            double dx = x - p.X, dy = y - p.Y, dz = z - p.Z;
            _planetScratch.Add((Math.Sqrt(dx * dx + dy * dy + dz * dz), p.Radius));
        }
        return _planetScratch;
    }

    /// <summary>What the system regime shows the pilot: the zone that is braking the drive and the limit it sets (the sim's own limit, named by the same curves).</summary>
    private string CruiseHintText()
    {
        if (!HasBubbles || !Net.InSystemRegime(Player) || SystemGovernor() is not { } gov) return "";
        var (px, py, pz) = ShipCells();
        var (system, dAnchor) = NearestAnchor(px, py, pz);
        if (system < 0) return "";
        double allowed = Net.CruiseAllowed(Player) * (double)Units.TicksPerSecond / (1000.0 * Units.CellUnits);
        string limit = Metric.Speed(Physical.MetresPerSecond(allowed), Loc.Culture);
        var zone = SystemSpace.Binding(gov, dAnchor, PlanetDistances(system, px, py, pz));
        bool braking = allowed < gov.CapMps * 0.98;
        if (!braking)
        {
            if (Net.IsCruising(Player) && _speedCps < allowed * 0.95)
                return L("hud.sys.spool", Metric.Speed(Physical.MetresPerSecond(_speedCps), Loc.Culture), limit, Math.Clamp((int)(100.0 * _speedCps / Math.Max(1.0, allowed)), 0, 100));
            return L("hud.sys.free", limit);
        }
        string edge = Metric.Length(Physical.Metres(Math.Max(0, zone.DistanceToEdge)), Loc.Culture);
        switch (zone.Kind)
        {
            case SystemSpace.ZoneKind.Planet:
                string name = SystemSpace.PlanetName(Net.Galaxy!.Systems[system].Name, zone.Planet);
                return zone.DistanceToEdge > 0 ? L("hud.sys.brakePlanet", name, edge, limit) : L("hud.sys.brakePlanetNear", name, limit);
            case SystemSpace.ZoneKind.Heliopause:
                return L("hud.sys.brakeHelio", edge, limit);
            default:
                return L("hud.sys.brakeField", edge, limit);
        }
    }

    /// <summary>
    /// The charted things of a system bubble for the nav display: the planets of the system the ship is in (inside its heliopause, with the star's name)
    /// and, beyond the rock field region, the anchor, so the pilot always has a heading home. Positions are relative to the view origin, exact.
    /// </summary>
    private void AddSystemNav(List<NavTarget> list, Vector3 ship, CameraBasis shipCam)
    {
        if (!HasBubbles || !Net.HasPlayer(Player)) return;
        var (px, py, pz) = ShipCells();
        var (system, dAnchor) = NearestAnchor(px, py, pz);
        if (system < 0) return;
        var g = Net.Galaxy!;
        var sys = g.Systems[system];
        double bubble = Net.Bubbles!.RadiusCells;
        if (dAnchor > Net.FieldRegionCells)
        {
            var v = View.FromCells(sys.X, sys.Y, sys.Z) - ship;
            list.Add(new NavTarget(NavKind.Anchor, system, L("nav.anchor", sys.Name), (float)dAnchor, NavFrame.TurnDegrees(V(v), shipCam), "status:gate", false, ShipLocal(v)));
        }
        if (dAnchor > bubble * 1.05) return; // beyond the heliopause the planets are not charted
        int n = 0;
        foreach (int i in g.PlanetsOf(system))
        {
            var p = g.Planets[i];
            var v = View.FromCells(p.X, p.Y, p.Z) - ship;
            double dx = px - p.X, dy = py - p.Y, dz = pz - p.Z;
            list.Add(new NavTarget(NavKind.Planet, i, SystemSpace.PlanetName(sys.Name, n++), (float)Math.Max(0.0, Math.Sqrt(dx * dx + dy * dy + dz * dz) - p.Radius), NavFrame.TurnDegrees(V(v), shipCam), "status:system", false, ShipLocal(v)));
        }
    }

    /// <summary>
    /// Per frame: the sun of the sky and the key light turn to the true direction of the star as the ship leaves the working area of its anchor, and the planets and the far
    /// stars are placed (ADR 0056). Inside the region of the anchor the seeded sun stays, so the field does not swing as the ship moves about.
    /// </summary>
    private void UpdateSystemSky(Vector3 eye)
    {
        if (_planets is null || !HasBubbles || !Net.HasPlayer(Player) || Net.Galaxy is not { } g) return;
        var (px, py, pz) = ShipCells();
        var (system, dAnchor) = NearestAnchor(px, py, pz);
        if (system < 0) return;
        var s = g.Systems[system];
        var toStar = View.FromCells(s.X, s.Y, s.Z) - eye;
        double region = Net.FieldRegionCells;
        Ambience.SetRealSun(toStar, SystemSpace.RealSunWeight(dAnchor, region * 1.5, Net.Bubbles!.RadiusCells * 0.35));
        _planets.Update(Net, eye, Net.Bubbles.RadiusCells * 1.6, Ambience.KeyTint);
    }

    /// <summary>
    /// What a scan that found nothing says in the system regime (ADR 0056): out there the scanner reaches kilometres and the nearest thing is megametres away, so "nothing new in range"
    /// is spelled out with the range (and, when the nav range is wider, what the navigation display charts instead). Null in the field regime.
    /// </summary>
    private string? ScanVoidText()
    {
        if (!HasBubbles || !Net.HasPlayer(Player) || !Net.InSystemRegime(Player)) return null;
        string scan = Metric.Length(Physical.Metres(Net.ScanRangeCells(Player)), Loc.Culture);
        long nav = Net.NavRangeCells(Player);
        string text = L("scan.void", scan);
        return nav == long.MaxValue ? text : text + " " + L("nav.rangeVoid", Metric.Length(Physical.Metres(nav), Loc.Culture));
    }

    /// <summary>What the system view of the map draws: the bubble the ship is in (null in a world without bubbles or outside every heliopause).</summary>
    private MapPanel.SystemMapData? BuildSystemMap(System.Numerics.Vector3 nose)
    {
        if (!HasBubbles || !Net.HasPlayer(Player)) return null;
        var (px, py, pz) = ShipCells();
        var (system, dAnchor) = NearestAnchor(px, py, pz);
        if (system < 0 || dAnchor > Net.Bubbles!.RadiusCells * 1.5) return null;
        var g = Net.Galaxy!;
        var sys = g.Systems[system];
        var planets = new List<(string Name, long X, long Y, long Z, long Radius, int Seed)>();
        int n = 0;
        foreach (int i in g.PlanetsOf(system))
        {
            var p = g.Planets[i];
            planets.Add((SystemSpace.PlanetName(sys.Name, n++), p.X, p.Y, p.Z, p.Radius, p.Seed));
        }
        var others = new List<(int Id, string Name, long X, long Y, long Z)>();
        foreach (var o in g.Systems)
            if (o.Id != system && Net.IsSystemKnown(o.Id)) others.Add((o.Id, o.Name, o.X, o.Y, o.Z));
        return new MapPanel.SystemMapData(sys.Name, (sys.X, sys.Y, sys.Z), Net.Bubbles.RadiusCells, Net.FieldRegionCells, planets, (px, py, pz), nose, others);
    }

    private void EnsureCruiseHint()
    {
        if (_cruiseHint is not null) return;
        _cruiseHint = new Label { Visible = false, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _cruiseHint.AddThemeColorOverride("font_color", new Color(0.70f, 0.82f, 0.95f));
        _cruiseHint.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.9f));
        _cruiseHint.AddThemeConstantOverride("outline_size", 5);
        _cruiseHint.AddThemeFontSizeOverride("font_size", 16);
        _cruiseHint.AnchorLeft = 0.3f; _cruiseHint.AnchorRight = 0.7f; _cruiseHint.OffsetTop = 136;
        _uiRoot.AddChild(_cruiseHint);
    }

    /// <summary>Per frame: the cruise hint of the system regime (hidden elsewhere and while a panel covers the top of the view).</summary>
    private void UpdateCruiseHint()
    {
        EnsureCruiseHint();
        string text = _demo || !Net.HasPlayer(Player) || _paused ? "" : CruiseHintText();
        _cruiseHint!.Visible = text.Length > 0 && !(_detailsOpen || PanelOpen());
        if (_cruiseHint.Text != text) _cruiseHint.Text = text;
    }
}
