using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// One research node of the tree: a round token with the node's icon in its field's colour, a progress ring, a padlock when locked and a tick
/// when done. It is a button, so the arrows move the focus between nodes and a click or Enter reaches the panel; the focus and the selection are
/// drawn as rings. Its size follows the look the tree chose for its room.
/// </summary>
public partial class ResearchNode : Button
{
    public float Diameter { get; }

    public ResearchEntry Entry { get; set; } = null!;
    public bool IsSelected { get; set; }
    /// <summary>The node's place in the research queue (1 is in progress), or 0 when it is not queued.</summary>
    public int Place { get; set; }
    private bool _hover;

    public ResearchNode(float diameter)
    {
        Diameter = diameter;
        CustomMinimumSize = new Vector2(Diameter, Diameter);
        Flat = true;
        FocusMode = FocusModeEnum.All;
        var empty = new StyleBoxEmpty();
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" }) AddThemeStyleboxOverride(s, empty);
        MouseEntered += () => { _hover = true; QueueRedraw(); };
        MouseExited += () => { _hover = false; QueueRedraw(); };
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    public override void _Draw()
    {
        var e = Entry;
        if (e is null) return;
        var field = Icons.FieldTint(e.Field);
        bool locked = e.State == ResearchState.Locked, done = e.State == ResearchState.Done, active = e.State == ResearchState.Researching;
        var c = new Vector2(Diameter, Diameter) / 2f;
        float r = Diameter / 2f - 1.5f;

        var fill = done ? field.Darkened(0.78f) with { A = 0.95f } : new Color(0.06f, 0.08f, 0.13f, 0.96f);
        if (_hover || HasFocus()) fill = fill.Lightened(0.08f);
        DrawCircle(c, r, fill);
        var ring = locked ? new Color(0.45f, 0.5f, 0.62f, 0.45f) : done ? field with { A = 0.9f } : active ? UiTheme.Gold : field with { A = 0.85f };
        DrawArc(c, r, 0f, MathF.Tau, 56, ring with { A = ring.A * (done ? 1f : 0.55f) }, 2f, true);
        if (e.Progress > 0.001 && !done)
            DrawArc(c, r, -MathF.PI / 2f, -MathF.PI / 2f + MathF.Tau * (float)e.Progress, 56, active ? UiTheme.Gold : field, 3.5f, true);

        var tint = locked ? new Color(0.5f, 0.55f, 0.66f) : field;
        float icon = MathF.Round(Diameter * 0.57f);
        DrawTextureRect(Icons.Get(IconCatalog.ForResearch(e.Id), (int)icon), new Rect2(c - new Vector2(icon, icon) / 2f, new Vector2(icon, icon)), false, tint);

        float badge = Math.Clamp(Diameter * 0.18f, 6f, 8f);
        if (locked) Badge(new Vector2(Diameter - badge, Diameter - badge), badge, "status:locked", UiTheme.Warn);
        else if (done) Badge(new Vector2(Diameter - badge, Diameter - badge), badge, "status:check", UiTheme.Good);
        if (e.Repeatable && e.Level > 0 && !done)
        {
            var font = ThemeDB.FallbackFont;
            DrawString(font, new Vector2(1f, Diameter - 3f), e.Level.ToString(), HorizontalAlignment.Left, -1, 11, UiTheme.Text);
        }

        if (Place > 0)
        {
            float small = Math.Clamp(Diameter * 0.2f, 7f, 9f);
            var at = new Vector2(small, small);
            DrawCircle(at, small, new Color(0.03f, 0.04f, 0.07f, 0.95f));
            DrawArc(at, small - 0.5f, 0f, MathF.Tau, 20, UiTheme.Gold with { A = 0.95f }, 1.2f, true);
            DrawString(ThemeDB.FallbackFont, new Vector2(0f, small + 4f), Place.ToString(), HorizontalAlignment.Center, small * 2f, 10, UiTheme.Gold);
        }

        if (IsSelected) DrawArc(c, r + 3f, 0f, MathF.Tau, 56, new Color(1f, 1f, 1f, 0.55f), 1.5f, true);
        if (HasFocus()) DrawArc(c, r + 3.5f, 0f, MathF.Tau, 56, UiTheme.Gold, 2.5f, true);
    }

    private void Badge(Vector2 at, float radius, string icon, Color tint)
    {
        DrawCircle(at, radius, new Color(0.03f, 0.04f, 0.07f, 0.95f));
        DrawArc(at, radius - 0.5f, 0f, MathF.Tau, 20, tint with { A = 0.9f }, 1.2f, true);
        float side = radius * 1.375f;
        DrawTextureRect(Icons.Get(icon, (int)MathF.Round(side)), new Rect2(at - new Vector2(side, side) / 2f, new Vector2(side, side)), false, tint);
    }
}

/// <summary>
/// The research tree: a band per science field with the nodes in columns by depth (<see cref="ResearchTreeLayout"/>) and a line from each node to
/// what it requires (bright once that is done). It is placed for the room it has, splitting tall columns and shrinking the nodes so it does not
/// scroll; only a room too small for the most compact look makes the scroll container around it scroll.
/// </summary>
public partial class ResearchTreeView : Control
{
    private readonly Dictionary<int, ResearchNode> _nodes = new();
    private ResearchTreeLayout.TreeFit? _fit;
    private IReadOnlyList<ResearchEntry> _entries = Array.Empty<ResearchEntry>();
    private float _maxHeight, _maxWidth;
    private string _signature = "";
    private int _selected = -1;

    /// <summary>A node took the focus or the mouse.</summary>
    public event Action<int>? NodeFocused;

    /// <summary>A node was clicked.</summary>
    public event Action<int>? NodeClicked;

    public ResearchTreeView()
    {
        MouseFilter = MouseFilterEnum.Pass;
    }

    public ResearchNode? Node(int index) => _nodes.GetValueOrDefault(index);

    public IEnumerable<int> Indices => _nodes.Keys;

    /// <summary>The room the tree has (the box of the scroll around it).</summary>
    public void SetRoom(float width, float height)
    {
        if (width <= 1f || height <= 1f || (Math.Abs(width - _maxWidth) < 1f && Math.Abs(height - _maxHeight) < 1f)) return;
        _maxWidth = width;
        _maxHeight = height;
        if (_entries.Count > 0) Rebuild();
    }

    /// <summary>The place of a node in the research queue (0 when it is not queued), asked on every refresh.</summary>
    public Func<int, int> PlaceOf { get; set; } = _ => 0;

    /// <summary>Shows the entries: rebuilds the layout when the node set or the language changed, otherwise only refreshes states and progress.</summary>
    public void Set(IReadOnlyList<ResearchEntry> entries)
    {
        _entries = entries;
        // the entries come in state order; the tree does not depend on it
        string signature = string.Join(",", entries.Select(e => e.Index).OrderBy(i => i)) + Loc.Lang;
        if (signature != _signature)
        {
            _signature = signature;
            Rebuild();
        }
        else Apply();
    }

    private void Apply()
    {
        foreach (var e in _entries)
        {
            if (!_nodes.TryGetValue(e.Index, out var n)) continue;
            n.Entry = e;
            n.IsSelected = e.Index == _selected;
            n.Place = PlaceOf(e.Index);
            n.TooltipText = ResearchView.Name(e) + "\n" + ResearchView.StateName(e.State) + (e.State == ResearchState.Locked ? "  -  " + ResearchView.LockedReason(e) : "")
                + (n.Place > 0 ? "\n" + Loc.T("research.queue.place", n.Place) : "");
            n.QueueRedraw();
        }
        QueueRedraw();
    }

    public void SetSelected(int index)
    {
        _selected = index;
        foreach (var (i, n) in _nodes) { n.IsSelected = i == index; n.QueueRedraw(); }
    }

    private void Rebuild()
    {
        var focused = _nodes.Where(kv => kv.Value.HasFocus()).Select(kv => (int?)kv.Key).FirstOrDefault();
        foreach (var n in _nodes.Values) { RemoveChild(n); n.QueueFree(); }
        _nodes.Clear();
        var fit = _fit = ResearchTreeLayout.Fit(_entries, _maxWidth, _maxHeight);
        var byIndex = _entries.ToDictionary(e => e.Index);
        foreach (var placed in fit.Nodes)
        {
            int index = placed.Slot.Index;
            var node = new ResearchNode(fit.Style.Node) { Entry = byIndex[index], Position = new Vector2(placed.X, placed.Y), Size = new Vector2(fit.Style.Node, fit.Style.Node) };
            node.FocusEntered += () => NodeFocused?.Invoke(index);
            node.MouseEntered += () => NodeFocused?.Invoke(index);
            node.Pressed += () => NodeClicked?.Invoke(index);
            AddChild(node);
            _nodes[index] = node;
        }
        CustomMinimumSize = new Vector2(fit.Width, fit.Height);
        Apply();
        if (focused is { } f && _nodes.TryGetValue(f, out var again)) again.GrabFocus();
    }

    public override void _Draw()
    {
        if (_fit is not { } fit) return;
        var font = ThemeDB.FallbackFont;
        var byIndex = _entries.ToDictionary(e => e.Index);
        float pad = ResearchTreeLayout.Pad;
        foreach (var band in fit.Bands)
        {
            var tint = Icons.FieldTint(band.Field);
            float icon = fit.Style.Header - 6f;
            DrawTextureRect(Icons.Get(IconCatalog.ForField(band.Field), (int)icon), new Rect2(pad, band.Y + 2f, icon, icon), false, tint);
            DrawString(font, new Vector2(pad + icon + 6f, band.Y + fit.Style.Header - 6f), ResearchView.FieldName(band.Field).ToUpperInvariant(), HorizontalAlignment.Left, -1, 11, tint);
            DrawLine(new Vector2(pad, band.Y + fit.Style.Header - 2f), new Vector2(fit.Width - pad, band.Y + fit.Style.Header - 2f), tint with { A = 0.25f }, 1f);
        }
        var placed = fit.Nodes.ToDictionary(n => n.Slot.Index);
        foreach (var to in fit.Nodes)
        {
            if (!byIndex.TryGetValue(to.Slot.Index, out var e)) continue;
            foreach (var req in e.Requires)
            {
                if (!placed.TryGetValue(req.Index, out var from)) continue;
                var tint = Icons.FieldTint(from.Slot.Field);
                var colour = req.Done ? tint with { A = 0.85f } : tint with { A = 0.28f };
                var line = ResearchTreeLayout.Route(fit, from, to).Select(p => new Vector2(p.X, p.Y)).ToArray();
                DrawPolyline(line, colour, req.Done ? 2.2f : 1.5f, true);
            }
        }
    }
}
