using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The system view of the map (ADR 0056): the bubble of the system the ship is in at gigametre scale. The star at the centre, the planets with their names and distances, rings every
/// 1-2-5 megametres or gigametres in the plane of the system, the heliopause, the ship with its nose and the directions of the other systems (a tick on the ring with the name and the
/// distance; click one to choose it as the jump destination). It uses the same orbit and zoom as the galaxy view; a button in the corner switches between the two.
/// </summary>
public partial class MapPanel
{
    /// <summary>What the system view draws, all in cells (metres) and in world coordinates.</summary>
    public sealed record SystemMapData(string SystemName, (long X, long Y, long Z) Anchor, long BubbleRadius, long RegionRadius,
        IReadOnlyList<(string Name, long X, long Y, long Z, long Radius, int Seed)> Planets, (long X, long Y, long Z) Ship, System.Numerics.Vector3 ShipForward,
        IReadOnlyList<(int Id, string Name, long X, long Y, long Z)> Others);

    private SystemMapData? _sys;
    private bool _systemView;
    private Button? _viewButton;

    /// <summary>True while the panel shows the system view instead of the galaxy.</summary>
    public bool SystemView => _systemView && _sys is not null;

    /// <summary>Gives the system view its data (null outside a bubble: the button then disappears and the galaxy view shows).</summary>
    public void ShowSystem(SystemMapData? data)
    {
        _sys = data;
        EnsureViewButton();
        _viewButton!.Visible = data is not null && !OreView; // the ore zone layer has its own chart: the galaxy and system switch waits behind it
        _viewButton.Text = _systemView ? Loc.T("map.galaxyView") : Loc.T("map.systemView");
        _viewButton.TooltipText = Loc.T("map.systemViewTip");
        QueueRedraw();
    }

    /// <summary>Switches between the galaxy view and the system view (a no-op without a system to show).</summary>
    public void ToggleSystemView()
    {
        if (_sys is null) { _systemView = false; return; }
        _systemView = !_systemView;
        if (_viewButton is not null) _viewButton.Text = _systemView ? Loc.T("map.galaxyView") : Loc.T("map.systemView");
        QueueRedraw();
    }

    /// <summary>Shows the system view without a click (the captures and the audit).</summary>
    public void SetSystemView(bool on) { _systemView = on && _sys is not null; QueueRedraw(); }

    private void EnsureViewButton()
    {
        if (_viewButton is not null) return;
        _viewButton = new Button { Flat = false, Visible = false, FocusMode = FocusModeEnum.None, Position = new Vector2(6f, 6f), CustomMinimumSize = new Vector2(0f, 24f) };
        _viewButton.AddThemeFontSizeOverride("font_size", 12);
        _viewButton.Pressed += ToggleSystemView;
        AddChild(_viewButton);
    }

    private static Vector3 Rel((long X, long Y, long Z) a, (long X, long Y, long Z) origin) => new(a.X - origin.X, a.Y - origin.Y, a.Z - origin.Z); // long subtraction, float last

    private void DrawSystem()
    {
        var sys = _sys!;
        var font = ThemeDB.FallbackFont;
        var view = ViewBasis();
        var ship = Rel(sys.Ship, sys.Anchor);
        float extent = (float)Math.Max(sys.BubbleRadius * 1.2, ship.Length() * 1.15);
        float scale = Mathf.Min(Size.X, Size.Y) / 2f / extent * _zoom * 0.92f;
        (Vector2 At, float Depth, float K) Project(Vector3 rel)
        {
            var v = view * rel;
            float depth = v.Z / extent;
            float k = 1f + depth * 0.18f;
            return (Size / 2f + new Vector2(v.X, -v.Y) * scale * k, depth, k);
        }
        // Labels keep inside the panel and off each other: a label that would overlap one already drawn slides down a line.
        var taken = new List<Rect2>();
        var pending = new List<(int Priority, string Text, Vector2 At, int Size, Color Colour)>();
        void Text(int priority, string text, Vector2 at, int size, Color colour) => pending.Add((priority, text, at, size, colour));
        void Flush()
        {
            foreach (var (_, text, at, size, colour) in pending.OrderBy(x => x.Priority)) Place(text, at, size, colour);
        }
        void Place(string text, Vector2 at, int size, Color colour)
        {
            bool right = false;
            float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
            var pos = at;
            if (right || pos.X + w > Size.X - 3f) pos.X = at.X - w - 8f;
            pos.X = Mathf.Clamp(pos.X, 3f, Mathf.Max(3f, Size.X - w - 3f));
            for (int guard = 0; guard < 12; guard++)
            {
                var r = new Rect2(pos.X - 1f, pos.Y - size, w + 2f, size + 3f);
                if (!taken.Exists(t => t.Intersects(r))) break;
                pos.Y += size + 2f;
            }
            pos.Y = Mathf.Clamp(pos.Y, size + 2f, Size.Y - 4f);
            taken.Add(new Rect2(pos.X - 1f, pos.Y - size, w + 2f, size + 3f));
            DrawString(font, pos + new Vector2(1f, 1f), text, HorizontalAlignment.Left, -1, size, new Color(0f, 0f, 0f, 0.75f));
            DrawString(font, pos, text, HorizontalAlignment.Left, -1, size, colour);
        }
        float Metres(double cells) => (float)Physical.Metres(cells);
        string Len(double cells) => Metric.Length(Metres(cells), Loc.Culture);

        // rings in the plane of the system, every 1-2-5 step, with their distance
        double step = SystemSpace.RingStep(extent);
        var ringColour = new Color(0.35f, 0.5f, 0.75f, 0.28f);
        for (int n = 1; n * step <= extent * 1.001; n++)
        {
            DrawRing(n * step, ringColour, 1f, Project);
            var tag = Project(new Vector3((float)(n * step), 0f, 0f)).At;
            Text(4, Len(n * step), tag + new Vector2(3f, -3f), 10, new Color(0.55f, 0.7f, 0.95f, 0.8f));
        }
        // the heliopause: where the bubble ends and the drive winds down
        DrawRing(sys.BubbleRadius, new Color(1f, 0.6f, 0.3f, 0.85f), 1.8f, Project);
        var helio = Project(new Vector3(0f, 0f, sys.BubbleRadius)).At;
        Text(2, Loc.T("map.heliopause") + " " + Len(sys.BubbleRadius), helio + new Vector2(4f, 14f), 11, new Color(1f, 0.7f, 0.45f));

        _hits.Clear();
        // the other systems: a tick on the heliopause ring in their direction
        foreach (var o in sys.Others)
        {
            var d = Rel((o.X, o.Y, o.Z), sys.Anchor);
            double dist = d.Length();
            if (dist < 1.0) continue;
            var dir = d / (float)dist;
            var at = Project(dir * (float)(sys.BubbleRadius * 1.08)).At;
            var inner = Project(dir * (float)(sys.BubbleRadius * 0.98)).At;
            float fade = SystemSpace.DistanceFade(dist, 40e9);
            DrawLine(inner, at, new Color(0.8f, 0.85f, 1f, 0.8f * fade), 1.5f, true);
            DrawCircle(at, 3f, new Color(0.8f, 0.85f, 1f, fade));
            Text(3, $"{o.Name} {Len(dist)}", at + new Vector2(6f, -4f), 10, new Color(0.75f, 0.8f, 0.95f, 0.55f + 0.45f * fade));
            _hits.Add((o.Id, at));
        }

        // the star
        var centre = Project(Vector3.Zero).At;
        DrawCircle(centre, 7f, new Color(1f, 0.85f, 0.45f));
        DrawArc(centre, 11f, 0f, Mathf.Tau, 20, new Color(1f, 0.85f, 0.45f, 0.4f), 1.5f);
        Text(0, sys.SystemName, centre + new Vector2(10f, 18f), 12, new Color(1f, 0.92f, 0.7f));

        // the planets, far ones first; a drop line to the plane shows the height
        var order = new List<(int I, Vector2 At, float Depth, float K)>();
        for (int i = 0; i < sys.Planets.Count; i++)
        {
            var p = sys.Planets[i];
            var pr = Project(Rel((p.X, p.Y, p.Z), sys.Anchor));
            order.Add((i, pr.At, pr.Depth, pr.K));
        }
        order.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        foreach (var (i, at, _, k) in order)
        {
            var p = sys.Planets[i];
            var flat = Project(new Vector3(p.X - sys.Anchor.X, 0f, p.Z - sys.Anchor.Z)).At;
            DrawLine(flat, at, new Color(0.5f, 0.65f, 0.9f, 0.3f), 1f);
            float r = Mathf.Clamp(p.Radius * scale * k, 3f, 14f);
            var (a, b, _, _, _, _) = PlanetLayer.LookOf(p.Seed, p.Radius);
            DrawCircle(at, r, a.Lerp(b, 0.35f));
            DrawArc(at, r + 1.5f, 0f, Mathf.Tau, 18, new Color(0.8f, 0.9f, 1f, 0.5f), 1f);
            double fromShip = Math.Max(0.0, Rel(sys.Ship, (p.X, p.Y, p.Z)).Length() - p.Radius);
            Text(1, $"{p.Name}  {Loc.T("map.away", Len(fromShip))}", at + new Vector2(r + 5f, -r + 2f), 10, new Color(0.85f, 0.92f, 1f, 0.95f));
        }

        // the ship, with its nose and its distance to the star
        var shipAt = Project(ship).At;
        var shipFlat = Project(new Vector3(ship.X, 0f, ship.Z)).At;
        DrawLine(shipFlat, shipAt, new Color(0.45f, 0.9f, 1f, 0.35f), 1f);
        var f = new Vector3(sys.ShipForward.X, sys.ShipForward.Y, sys.ShipForward.Z);
        var nose = Project(ship + f * extent * 0.12f).At;
        DrawLine(shipAt, nose, new Color(0.45f, 0.9f, 1f, 0.95f), 2f, true);
        var back = (shipAt - nose).Normalized();
        var side = new Vector2(-back.Y, back.X);
        DrawPolygon(new[] { nose, nose + back * 9f + side * 4.5f, nose + back * 9f - side * 4.5f }, new[] { new Color(0.45f, 0.9f, 1f) });
        DrawCircle(shipAt, 3.5f, Colors.White);
        Text(0, Loc.T("map.you") + "  " + Loc.T("map.fromStar", Len(ship.Length())), shipAt + new Vector2(8f, 16f), 11, Colors.White);
        Flush();
    }

    /// <summary>A circle of <paramref name="radius"/> cells in the plane of the system, projected.</summary>
    private void DrawRing(double radius, Color colour, float width, Func<Vector3, (Vector2 At, float Depth, float K)> project)
    {
        const int n = 72;
        var pts = new Vector2[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float a = i / (float)n * Mathf.Tau;
            pts[i] = project(new Vector3((float)(Math.Cos(a) * radius), 0f, (float)(Math.Sin(a) * radius))).At;
        }
        DrawPolyline(pts, colour, width, true);
    }
}
