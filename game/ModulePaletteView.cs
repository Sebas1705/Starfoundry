using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>What one tile of the module palette shows.</summary>
/// <param name="NodeName">Name of the tile's button, so the headless checks and the agent harness can find it.</param>
public sealed record PaletteItem(PaletteEntry Entry, string NodeName, string Name, string Tooltip, ItemStack[] Cost);

/// <summary>
/// The module palette of the blueprint editor and of the classic ship designer: a search field, a tab per <see cref="ModuleGroup"/> and a grid of compact
/// tiles (icon, name and, when the tile is wide enough, the cost icons with their item cards). No tab needs scrolling; the scroll box under the tiles is
/// only the fallback of a very small window. Which tiles show is decided by <see cref="ModulePaletteModel"/>.
/// </summary>
public partial class ModulePaletteView : VBoxContainer
{
    private sealed record Tile(PaletteItem Item, Button Button, Control Costs);

    private readonly ContentDb _content;
    private readonly List<Tile> _tiles = new();
    private readonly Dictionary<ModuleGroup, Button> _tabs = new();
    private readonly LineEdit _search;
    private readonly HFlowContainer _tabRow;
    private readonly GridContainer _grid;
    private readonly ScrollWithHint _scroll;
    private readonly Label _none;
    private ModuleGroup _group = ModuleGroup.Systems;
    private PaletteEntry? _picked;

    /// <summary>A tile was clicked (or chosen with Enter in the search).</summary>
    public event Action<PaletteEntry>? Picked;

    public ModulePaletteView(ContentDb content, string name)
    {
        _content = content;
        Name = name;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", 4);

        _search = new LineEdit { Name = "ModuleSearch", ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 30) };
        _search.AddThemeFontSizeOverride("font_size", 13);
        _search.TextChanged += _ => Show();
        _search.TextSubmitted += _ => PickFirst();
        AddChild(_search);

        _tabRow = new HFlowContainer { Name = "ModuleTabs", MouseFilter = MouseFilterEnum.Pass };
        _tabRow.AddThemeConstantOverride("h_separation", 3);
        _tabRow.AddThemeConstantOverride("v_separation", 3);
        AddChild(_tabRow);

        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _grid = new GridContainer { Name = "PaletteList", Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _grid.AddThemeConstantOverride("h_separation", (int)ModulePaletteModel.Gap);
        _grid.AddThemeConstantOverride("v_separation", (int)ModulePaletteModel.Gap);
        box.AddChild(_grid);
        _none = UiKit.Text(UiTheme.Small, UiTheme.Muted);
        _none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _none.Visible = false;
        box.AddChild(_none);
        _scroll = new ScrollWithHint(box) { Name = "PaletteScroll" };
        _scroll.Resized += Reflow;
        AddChild(_scroll);
    }

    public IEnumerable<PaletteEntry> Entries => _tiles.Select(t => t.Item.Entry);

    public ModuleGroup Group => _group;

    /// <summary>True while the search field has the keyboard: the editor then leaves its own keys alone.</summary>
    public bool Searching => _search.IsVisibleInTree() && _search.HasFocus();

    /// <summary>Gives the keyboard back.</summary>
    public void ReleaseSearch() { if (_search.HasFocus()) _search.ReleaseFocus(); }

    /// <summary>Empties the search and gives the keyboard back.</summary>
    public void ClearSearch()
    {
        ReleaseSearch();
        if (_search.Text.Length == 0) return;
        _search.Text = "";
        Show();
    }

    /// <summary>Types in the search field (the headless check).</summary>
    public void Search(string text) { _search.Text = text; Show(); }

    private static string GroupName(ModuleGroup g) => Loc.T("bp.palette.group." + g.ToString().ToLowerInvariant());

    /// <summary>Rebuilds the tiles and the tabs for a catalogue.</summary>
    public void Fill(IReadOnlyList<PaletteItem> items)
    {
        foreach (var c in _grid.GetChildren()) { _grid.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _tabRow.GetChildren()) { _tabRow.RemoveChild(c); c.QueueFree(); }
        _tiles.Clear(); _tabs.Clear();
        _search.PlaceholderText = Loc.T("bp.palette.search");
        _none.Text = Loc.T("bp.palette.none");
        foreach (var item in items) _tiles.Add(MakeTile(item));
        var groups = ModulePaletteModel.Groups(Entries);
        foreach (var g in groups)
        {
            var group = g;
            var tab = new Button { Name = "ModuleTab_" + g, Text = GroupName(g), ToggleMode = true, FocusMode = FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 28) };
            UiTheme.StyleButton(tab);
            tab.AddThemeFontSizeOverride("font_size", 12);
            tab.Pressed += () => { _search.Text = ""; ReleaseSearch(); ShowGroup(group); };
            _tabRow.AddChild(tab);
            _tabs[g] = tab;
        }
        if (!groups.Contains(_group) && groups.Count > 0) _group = groups[0];
        _picked = null;
        Show();
    }

    private Tile MakeTile(PaletteItem item)
    {
        var kind = item.Entry.Kind;
        var b = new Button { Name = item.NodeName, ToggleMode = true, ExpandIcon = false, FocusMode = FocusModeEnum.All, SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = item.Tooltip };
        UiTheme.StyleButton(b);
        b.Pressed += () => { ReleaseSearch(); Picked?.Invoke(item.Entry); };
        var inner = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = AlignmentMode.Center };
        inner.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        inner.OffsetLeft = 6; inner.OffsetRight = -4; inner.OffsetTop = 3; inner.OffsetBottom = -3;
        inner.AddThemeConstantOverride("separation", 2);
        b.AddChild(inner);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 5);
        inner.AddChild(head);
        head.AddChild(new IconRect(IconCatalog.ForModule(kind), 22, ModuleModels.RoleColour(kind).Lightened(0.3f), tooltip: false) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var name = new FitLabel(2, 12, 9) { Name = "PaletteName_" + kind + (item.Entry.Size > 1 ? "_" + item.Entry.Size : ""), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        name.AddThemeColorOverride("font_color", Colors.White);
        name.SetFit(item.Name);
        head.AddChild(name);
        var costs = new HBoxContainer { Name = "Cost_" + kind + (item.Entry.Size > 1 ? "_" + item.Entry.Size : ""), MouseFilter = MouseFilterEnum.Ignore };
        costs.AddThemeConstantOverride("separation", 5);
        inner.AddChild(costs);
        foreach (var st in item.Cost)
        {
            var id = IconCatalog.ForItem(_content.Items[st.Item].Id);
            var ic = new IconCount(id, 14, UiTheme.Caption - 1);
            ic.SetText(id, st.Count.ToString(), UiTheme.Muted);
            ic.Card = new ItemCardSpec(CardScope.Need, st.Count);
            costs.AddChild(ic);
        }
        _grid.AddChild(b);
        return new Tile(item, b, costs);
    }

    /// <summary>Shows the tiles of a tab.</summary>
    public void ShowGroup(ModuleGroup group)
    {
        _group = group;
        Show();
    }

    /// <summary>Presses the tile of the module in hand; when it changes to one on another tab, that tab opens.</summary>
    public void SetPicked(PaletteEntry? picked)
    {
        if (picked != _picked)
        {
            _picked = picked;
            if (picked is { } p && _search.Text.Length == 0 && ModulePaletteModel.GroupOf(p) != _group && Entries.Contains(p)) { _group = ModulePaletteModel.GroupOf(p); Show(); }
        }
        foreach (var t in _tiles) t.Button.SetPressedNoSignal(t.Item.Entry == picked);
    }

    private IReadOnlyList<PaletteEntry> ShownEntries() => ModulePaletteModel.Shown(Entries, _group, _search.Text, e => _tiles.First(t => t.Item.Entry == e).Item.Name);

    private void Show()
    {
        var shown = ShownEntries();
        foreach (var t in _tiles) t.Button.Visible = shown.Contains(t.Item.Entry);
        bool searching = !string.IsNullOrWhiteSpace(_search.Text);
        foreach (var (g, tab) in _tabs) tab.SetPressedNoSignal(!searching && g == _group);
        _none.Visible = shown.Count == 0;
        _scroll.Scroll.ScrollVertical = 0;
        Reflow();
    }

    private void PickFirst()
    {
        ReleaseSearch();
        if (ShownEntries() is { Count: > 0 } shown) Picked?.Invoke(shown[0]);
    }

    private void Reflow()
    {
        float width = _scroll.Size.X > 1f ? _scroll.Size.X : Size.X;
        if (width <= 1f) return;
        var grid = ModulePaletteModel.Grid(width, _tiles.Count(t => t.Button.Visible), _scroll.Size.Y);
        _grid.Columns = grid.Columns;
        foreach (var t in _tiles)
        {
            t.Button.CustomMinimumSize = new Vector2(0, grid.TileHeight);
            t.Costs.Visible = grid.ShowCosts;
        }
    }
}
