using System;
using Godot;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The Statistics page of the ship computer (ADR 0075): what was made and used of each item per minute over the last minute or five, beside the
/// machines that are held up and why. The two lists never scroll: they show the rows that fit and turn pages together (PgUp, PgDn); R changes the time
/// span. It only shows a <see cref="ProductionReport"/>; the figures are <see cref="ProductionTracker"/>'s and the layout rules <see cref="ProductionView"/>'s.
/// </summary>
public partial class StatsPanel : PanelContainer
{
    private const int Font = 15, Small = 13;
    private const float Figure = 62f;

    private readonly Func<int, string> _itemName, _itemId, _machineName;
    private Label _title = null!, _pageText = null!, _colItem = null!, _colMade = null!, _colUsed = null!, _colNet = null!, _stallHead = null!, _stallSum = null!, _noItems = null!, _noStalls = null!;
    private Button _window = null!, _prev = null!, _next = null!;
    private VBoxContainer _itemBox = null!, _stallBox = null!;
    private Control _itemArea = null!, _stallArea = null!;
    private int _page, _pages = 1;

    public StatsWindow Window { get; private set; } = StatsWindow.Minute;

    public StatsPanel(Func<int, string> itemName, Func<int, string> itemId, Func<int, string> machineName)
    {
        _itemName = itemName;
        _itemId = itemId;
        _machineName = machineName;
        Name = "StatsPanel";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.Dock());
        Build();
    }

    public void ToggleWindow()
    {
        Window = Window == StatsWindow.Minute ? StatsWindow.FiveMinutes : StatsWindow.Minute;
        _page = 0;
    }

    /// <summary>Turns the page, wrapping round.</summary>
    public void Turn(int step) => _page = ((_page + step) % _pages + _pages) % _pages;

    /// <summary>A one-line label that gives up its width and ends in an ellipsis when a name is longer than its column.</summary>
    private static Label Cell(int size, Color colour, float width = 0f, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = UiKit.Text(size, colour);
        l.HorizontalAlignment = align;
        l.ClipText = true;
        l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        l.CustomMinimumSize = new Vector2(Math.Max(10f, width), 0);
        if (width == 0f) l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    private static HBoxContainer Line(int gap = 8)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", gap);
        return row;
    }

    private void Build()
    {
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        var head = Line();
        _title = Cell(UiTheme.Heading, UiTheme.Gold);
        head.AddChild(_title);
        _window = UiKit.Button("", ToggleWindow, Small, 96);
        _prev = UiKit.Button("<", () => Turn(-1), Small, 30);
        _pageText = UiKit.Text(Small, UiTheme.Muted);
        _next = UiKit.Button(">", () => Turn(1), Small, 30);
        _window.Name = "StatsWindowButton";
        _prev.Name = "StatsPrevButton";
        _next.Name = "StatsNextButton";
        foreach (var c in new Control[] { _window, _prev, _pageText, _next })
        {
            if (c is Button b) b.FocusMode = FocusModeEnum.None; // the keys do this; the focus stays with the computer
            head.AddChild(c);
        }
        root.AddChild(head);
        root.AddChild(UiTheme.Rule());

        var columns = Line(24);
        columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(columns);

        VBoxContainer Column(float share)
        {
            var c = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = share };
            c.AddThemeConstantOverride("separation", 4);
            columns.AddChild(c);
            return c;
        }
        // A list sits in a plain control: its rows never push the page taller than the computer gave it, and its height says how many rows fit.
        (Control, VBoxContainer) List(VBoxContainer column)
        {
            var area = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 0);
            box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            area.AddChild(box);
            column.AddChild(area);
            return (area, box);
        }

        var left = Column(1.15f);
        var cols = Line();
        var gutter = new Control { CustomMinimumSize = new Vector2(18, 0), MouseFilter = MouseFilterEnum.Ignore }; // over the item icons
        cols.AddChild(gutter);
        _colItem = Cell(Small, UiTheme.Muted);
        _colMade = Cell(Small, UiTheme.Muted, Figure, HorizontalAlignment.Right);
        _colUsed = Cell(Small, UiTheme.Muted, Figure, HorizontalAlignment.Right);
        _colNet = Cell(Small, UiTheme.Muted, Figure, HorizontalAlignment.Right);
        _colItem.MouseFilter = _colUsed.MouseFilter = MouseFilterEnum.Pass;
        foreach (var l in new[] { _colItem, _colMade, _colUsed, _colNet }) cols.AddChild(l);
        left.AddChild(cols);
        _noItems = UiKit.Text(Font, UiTheme.Muted);
        _noItems.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        left.AddChild(_noItems);
        (_itemArea, _itemBox) = List(left);

        var right = Column(1f);
        var stallTitle = Line();
        _stallHead = Cell(Small, UiTheme.Muted);
        _stallSum = UiKit.Text(Small, UiTheme.Muted);
        stallTitle.AddChild(_stallHead);
        stallTitle.AddChild(_stallSum);
        right.AddChild(stallTitle);
        _noStalls = UiKit.Text(Font, UiTheme.Muted);
        _noStalls.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_noStalls);
        (_stallArea, _stallBox) = List(right);
    }

    private static void SetText(Label l, string text)
    {
        if (l.Text != text) l.Text = text;
    }

    /// <summary>Shows a report in the page's current size, with the texts in the current language and keys.</summary>
    public void Show(ProductionReport report)
    {
        SetText(_title, report.Ticks > 0 ? Loc.T("stats.title", ProductionView.Span(report.Ticks)) : Loc.T("stats.collecting"));
        _window.Text = Loc.T(Window == StatsWindow.Minute ? "stats.window.minute" : "stats.window.five", InputActions.PrimaryCap("statsWindow"));
        _window.TooltipText = Loc.T("stats.window.tip");
        var pageKeys = InputActions.Caps("statsPage");
        _prev.TooltipText = Loc.T("stats.page.prevTip", pageKeys[0]);
        _next.TooltipText = Loc.T("stats.page.nextTip", pageKeys[^1]);
        SetText(_colItem, Loc.T("stats.col.item"));
        SetText(_colMade, Loc.T("stats.col.made"));
        SetText(_colUsed, Loc.T("stats.col.used"));
        SetText(_colNet, Loc.T("stats.col.net"));
        _colItem.TooltipText = _colUsed.TooltipText = Loc.T("stats.col.tip");
        SetText(_stallHead, Loc.T("stats.stalls.title"));
        SetText(_stallSum, report.Machines > 0 ? Loc.T("stats.stalls.working", report.Working, report.Machines) : "");
        _noItems.Visible = report.Ticks > 0 && report.Items.Count == 0;
        SetText(_noItems, Loc.T("stats.items.none"));
        _noStalls.Visible = report.Stalls.Count == 0;
        SetText(_noStalls, Loc.T(report.Machines == 0 ? "stats.stalls.noMachines" : "stats.stalls.none"));

        int perItems = ProductionView.RowsFor(_itemArea.Size.Y, ProductionView.ItemRow);
        int perStalls = ProductionView.RowsFor(_stallArea.Size.Y, ProductionView.StallRowHeight);
        _pages = ProductionView.Pages(report.Items.Count, perItems, report.Stalls.Count, perStalls);
        _page = Math.Clamp(_page, 0, _pages - 1);
        SetText(_pageText, Loc.T("stats.page", _page + 1, _pages));
        _prev.Visible = _next.Visible = _pageText.Visible = _pages > 1;

        var (from, count) = ProductionView.Slice(report.Items.Count, perItems, _page);
        Fill(_itemBox, count, ItemLine);
        for (int i = 0; i < count; i++) SetItem((HBoxContainer)_itemBox.GetChild(i), report.Items[from + i]);
        (from, count) = ProductionView.Slice(report.Stalls.Count, perStalls, _page);
        Fill(_stallBox, count, StallLine);
        for (int i = 0; i < count; i++) SetStall((HBoxContainer)_stallBox.GetChild(i), report.Stalls[from + i]);
    }

    private static void Fill(VBoxContainer box, int count, Func<Control> make)
    {
        while (box.GetChildCount() > count)
        {
            var last = box.GetChild(box.GetChildCount() - 1);
            box.RemoveChild(last);
            last.QueueFree();
        }
        while (box.GetChildCount() < count) box.AddChild(make());
    }

    private Control ItemLine()
    {
        var row = Line();
        row.CustomMinimumSize = new Vector2(0, ProductionView.ItemRow);
        row.AddChild(new IconRect("tool:stats", 18, tooltip: false));
        row.AddChild(Cell(Font, UiTheme.Text));
        for (int i = 0; i < 3; i++) row.AddChild(Cell(Font, UiTheme.Text, Figure, HorizontalAlignment.Right));
        return row;
    }

    private void SetItem(HBoxContainer row, ItemRate rate)
    {
        ((IconRect)row.GetChild(0)).Set("item:" + _itemId(rate.Item));
        SetText((Label)row.GetChild(1), _itemName(rate.Item));
        SetText((Label)row.GetChild(2), ProductionView.Rate(rate.Made));
        SetText((Label)row.GetChild(3), ProductionView.Rate(rate.Used));
        var net = (Label)row.GetChild(4);
        SetText(net, ProductionView.Balance(rate.Net));
        net.AddThemeColorOverride("font_color", rate.Short ? UiTheme.Bad : UiTheme.Text);
    }

    private Control StallLine()
    {
        var row = Line();
        row.CustomMinimumSize = new Vector2(0, ProductionView.StallRowHeight);
        row.AddChild(new IconRect("status:warning", 22, tooltip: false));
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 0);
        text.AddChild(Cell(Font, UiTheme.Gold));
        text.AddChild(Cell(Small, UiTheme.Muted));
        row.AddChild(text);
        return row;
    }

    private void SetStall(HBoxContainer row, StallRow stall)
    {
        string icon = stall.Item >= 0 ? "item:" + _itemId(stall.Item)
            : stall.State is StallState.NoPower or StallState.LowPower ? "status:power" : "status:warning";
        ((IconRect)row.GetChild(0)).Set(icon);
        var text = row.GetChild(1);
        SetText((Label)text.GetChild(0), Loc.T(ProductionView.ReasonKey(stall.State), stall.Item >= 0 ? _itemName(stall.Item) : ""));
        SetText((Label)text.GetChild(1), Loc.T("stats.row", _machineName(stall.Type), stall.Now, stall.Total, ProductionView.Percent(stall.Share)));
    }
}
