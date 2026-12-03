using System;
using System.Collections.Generic;
using Godot;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The ore zone layer of the map (ADR 0063, addendum): a top-down chart of a slice through the rock field at the ship's height, out to the navigation range, coloured by zone
/// (thin, medium, rich loose rock; no rocks beyond the field), with the ship and its nose, the system anchor, the navigation and scanner ranges and a legend. It names no ore and
/// marks no rock. The button in the top right corner shows and hides it; dragging or the arrows turn it, the wheel zooms. The chart is a texture made again only when the sampled
/// squares change (<see cref="OreZoneCache"/>).
/// </summary>
public partial class MapPanel
{
    /// <summary>What the layer draws. Offsets are in cells from the centre of the chart (X and Z of the world).</summary>
    public sealed record OreMapData(OreCell[] Cells, int Version, OreChartSpec Spec, (double X, double Z) Ship, System.Numerics.Vector3 ShipForward,
        (double X, double Z)? Anchor, string AnchorName, long ScanCells, long NavCells, OreCell Here);

    private const float MinOreSide = 240f;

    private OreMapData? _ore;
    private bool _oreOn;
    private Button? _oreButton;
    private ImageTexture? _oreTexture;
    private int _oreTextureVersion = -1;

    /// <summary>Raised when the layer button is pressed.</summary>
    public event Action? OreZonesToggled;

    /// <summary>True while the panel shows the ore zone chart.</summary>
    public bool OreView => _oreOn && _ore is not null;

    /// <summary>Gives the layer its state: whether this world has ore zones (else the button hides), whether the player has it on, and the chart when it is on.</summary>
    public void ShowOreZones(bool available, bool on, OreMapData? data)
    {
        available &= Size.X >= MinOreSide && Size.Y >= MinOreSide; // the small map of the HUD has no room for the chart and its legend
        _oreOn = available && on;
        _ore = data;
        if (_oreButton is null)
        {
            _oreButton = new Button { ToggleMode = true, FocusMode = FocusModeEnum.None, Visible = false, CustomMinimumSize = new Vector2(0f, 24f) };
            _oreButton.AddThemeFontSizeOverride("font_size", 12);
            _oreButton.Pressed += () => OreZonesToggled?.Invoke();
            AddChild(_oreButton);
        }
        _oreButton.Visible = available;
        _oreButton.Text = Loc.T("map.ore");
        _oreButton.TooltipText = Loc.T("map.oreTip");
        _oreButton.SetPressedNoSignal(_oreOn);
        _oreButton.ResetSize();
        _oreButton.Position = new Vector2(Math.Max(6f, Size.X - _oreButton.Size.X - 6f), 6f);
        QueueRedraw();
    }

    private static Color OreColour(OreCell c) => c switch
    {
        OreCell.NoField => new Color(0.16f, 0.13f, 0.15f, 1f),
        OreCell.Thin => new Color(0.13f, 0.22f, 0.38f, 1f),
        OreCell.Medium => new Color(0.22f, 0.50f, 0.60f, 1f),
        OreCell.Rich => new Color(0.83f, 0.64f, 0.27f, 1f),
        _ => new Color(0f, 0f, 0f, 0f),
    };

    private void RefreshOreTexture(OreMapData data)
    {
        if (_oreTexture is not null && _oreTextureVersion == data.Version) return;
        int n = data.Spec.Size;
        var bytes = new byte[n * n * 4];
        for (int i = 0; i < data.Cells.Length; i++)
        {
            var c = OreColour(data.Cells[i]);
            bytes[i * 4] = (byte)c.R8; bytes[i * 4 + 1] = (byte)c.G8; bytes[i * 4 + 2] = (byte)c.B8; bytes[i * 4 + 3] = (byte)c.A8;
        }
        var image = Image.CreateFromData(n, n, false, Image.Format.Rgba8, bytes);
        if (_oreTexture is null || _oreTexture.GetWidth() != n) _oreTexture = ImageTexture.CreateFromImage(image);
        else _oreTexture.Update(image);
        _oreTextureVersion = data.Version;
    }

    private void DrawOreZones()
    {
        var data = _ore!;
        var font = ThemeDB.FallbackFont;
        const int small = 11;
        RefreshOreTexture(data);

        // The legend takes the bottom of the panel; its rows wrap to the width, so its height comes first and the chart gets the room above it.
        var keys = new (OreCell Cell, string Text)[] { (OreCell.Thin, Loc.T("map.ore.thin")), (OreCell.Medium, Loc.T("map.ore.medium")), (OreCell.Rich, Loc.T("map.ore.rich")), (OreCell.NoField, Loc.T("map.ore.noField")) };
        float width = Size.X - 16f;
        float Measure(string t, int size) => font.GetStringSize(t, HorizontalAlignment.Left, -1, size).X;
        var places = new List<(float X, int Row)>();
        float x = 0f;
        int row = 0;
        foreach (var (_, text) in keys)
        {
            float w = 16f + Measure(text, small) + 14f;
            if (x > 0f && x + w - 14f > width) { x = 0f; row++; }
            places.Add((x, row));
            x += w;
        }
        string here = Loc.T(data.Here switch { OreCell.Thin => "map.ore.hereThin", OreCell.Medium => "map.ore.hereMedium", OreCell.Rich => "map.ore.hereRich", _ => "map.ore.hereNone" });
        var lines = new (string Text, Color Colour)[] { (Loc.T("map.ore.title"), new Color(0.9f, 0.94f, 1f)), (here, Colors.White), (Loc.T("map.ore.note"), new Color(0.62f, 0.7f, 0.84f)) };
        float lineHeight = small + 5f;
        float TextHeight(string t) => font.GetMultilineStringSize(t, HorizontalAlignment.Left, width, small).Y + 2f;
        float legend = 10f + (row + 1) * lineHeight;
        foreach (var l in lines) legend += TextHeight(l.Text);
        const float top = 36f;
        var area = new Rect2(0f, top, Size.X, Math.Max(40f, Size.Y - top - legend));

        var centre = area.GetCenter();
        float scale = Math.Max(1f, Math.Min(area.Size.X, area.Size.Y) / 2f - 4f) / data.Spec.ReachCells * _zoom;
        float angle = _yaw - DefaultYaw; // north up (X right, Z down) until the player turns it
        Vector2 At(double cx, double cz) => centre + new Vector2((float)cx, (float)cz).Rotated(angle) * scale;

        float half = data.Spec.Half * scale;
        DrawSetTransform(centre, angle, Vector2.One);
        DrawTextureRect(_oreTexture!, new Rect2(-half, -half, 2f * half, 2f * half), false);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        var taken = new List<Rect2>();
        void Label(string text, Vector2 at, Color colour)
        {
            float w = Measure(text, small);
            var pos = new Vector2(Math.Clamp(at.X, 3f, Math.Max(3f, Size.X - w - 3f)), Math.Clamp(at.Y, area.Position.Y + small, area.End.Y - 3f));
            for (int guard = 0; guard < 6; guard++)
            {
                var r = new Rect2(pos.X - 1f, pos.Y - small, w + 2f, small + 3f);
                if (!taken.Exists(t => t.Intersects(r))) { taken.Add(r); break; }
                pos.Y += small + 3f;
            }
            DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, small, 4, new Color(0f, 0f, 0f, 0.85f));
            DrawString(font, pos, text, HorizontalAlignment.Left, -1, small, colour);
        }
        string Len(double cells) => Metric.Length(Physical.Metres(cells), Loc.Culture);

        var ship = At(data.Ship.X, data.Ship.Z);
        var navColour = new Color(0.65f, 0.8f, 1f, 0.9f);
        DrawArc(centre, data.Spec.ChartedRadius * scale, 0f, Mathf.Tau, 96, navColour, 1.2f, true);
        Label(Loc.T("map.ore.nav", Len(data.NavCells)), centre + new Vector2(6f, -data.Spec.ChartedRadius * scale + 14f), navColour);
        float scan = data.ScanCells * scale;
        if (data.ScanCells < data.NavCells && scan > 8f)
        {
            for (int i = 0; i < 24; i += 2) DrawArc(ship, scan, i * Mathf.Tau / 24f, (i + 1) * Mathf.Tau / 24f, 6, Colors.White with { A = 0.75f }, 1.2f, true);
            Label(Loc.T("map.ore.scan", Len(data.ScanCells)), ship + new Vector2(-30f, scan + 14f), new Color(1f, 1f, 1f, 0.9f));
        }
        if (data.Anchor is { } anchor)
        {
            var a = At(anchor.X, anchor.Z);
            if (area.HasPoint(a))
            {
                DrawCircle(a, 4.5f, new Color(0f, 0f, 0f, 0.8f));
                DrawCircle(a, 3.5f, new Color(1f, 0.85f, 0.45f));
                var offset = a.DistanceTo(ship) < 30f ? new Vector2(7f, 17f) : new Vector2(7f, -5f); // beside the ship its name drops below the nose and the "you" label
                Label(data.AnchorName, a + offset, new Color(1f, 0.92f, 0.7f));
            }
        }
        var nose = new Vector2(data.ShipForward.X, data.ShipForward.Z).Rotated(angle);
        if (nose.Length() > 0.2f) // a nose that points almost straight up or down has no heading on a top-down chart
        {
            var dir = nose.Normalized();
            var side = new Vector2(-dir.Y, dir.X);
            var tip = ship + dir * 18f;
            DrawLine(ship, tip, new Color(0f, 0f, 0f, 0.8f), 4f, true);
            DrawLine(ship, tip, new Color(0.45f, 0.95f, 1f), 2f, true);
            DrawPolygon(new[] { tip + dir * 4f, tip - dir * 5f + side * 4.5f, tip - dir * 5f - side * 4.5f }, new[] { new Color(0.45f, 0.95f, 1f) });
        }
        DrawCircle(ship, 4.5f, new Color(0f, 0f, 0f, 0.85f));
        DrawCircle(ship, 3f, Colors.White);
        Label(Loc.T("map.you"), ship + new Vector2(-24f, -7f), Colors.White);

        // The legend, on its own opaque strip so a zoomed chart never runs under its text.
        var strip = new Rect2(1f, area.End.Y, Size.X - 2f, Size.Y - area.End.Y - 1f);
        DrawRect(strip, new Color(0.02f, 0.03f, 0.06f, 0.97f));
        float y = strip.Position.Y + 6f;
        void Line(string text, Color colour)
        {
            DrawMultilineString(font, new Vector2(8f, y + small), text, HorizontalAlignment.Left, width, small, -1, colour);
            y += TextHeight(text);
        }
        Line(lines[0].Text, lines[0].Colour);
        for (int i = 0; i < keys.Length; i++)
        {
            var (cell, text) = keys[i];
            var p = new Vector2(8f + places[i].X, y + places[i].Row * lineHeight);
            DrawRect(new Rect2(p.X, p.Y + 2f, 11f, 11f), OreColour(cell));
            DrawRect(new Rect2(p.X, p.Y + 2f, 11f, 11f), new Color(0.75f, 0.82f, 0.95f, 0.7f), false, 1f);
            DrawString(font, new Vector2(p.X + 16f, p.Y + small + 1f), text, HorizontalAlignment.Left, -1, small, new Color(0.88f, 0.92f, 1f));
        }
        y += (row + 1) * lineHeight;
        Line(lines[1].Text, lines[1].Colour);
        Line(lines[2].Text, lines[2].Colour);
    }
}
