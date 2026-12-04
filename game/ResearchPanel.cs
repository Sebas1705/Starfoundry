using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The research panel (T): the research tree (a band per science field, round nodes with icons, progress rings and lines to what they require) and,
/// under it, the selected node's name, state, description, progress, cost as icons with counts, requirements, what it unlocks and a Start button.
/// Arrows move the selection between nodes (they take the focus), hovering a node shows its details, Enter starts the selected research, Esc and T
/// close the panel (the game handles those two). Nodes can be queued (the queue button, Shift+Enter) and the column beside the tree can list the queue
/// to reorder or empty it (ADR 0067). The display model comes from <see cref="ResearchView"/> and <see cref="ResearchQueueView"/>; this class only draws it.
/// </summary>
public partial class ResearchPanel : Control
{
    private static readonly Color Muted = UiTheme.Muted;
    private static readonly Color Good = UiTheme.Good;
    private static readonly Color Bad = UiTheme.Bad;
    private static readonly Color Gold = UiTheme.Gold;

    private readonly Func<IReadOnlyList<ResearchEntry>> _entries;

    private PanelContainer _panel = null!;
    private ScrollContainer _treeScroll = null!;
    private BoxContainer _body = null!; // the tree and the details: side by side on a wide page, one above the other on a narrow one
    private VBoxContainer _detailCol = null!, _detailBox = null!, _root = null!;
    private ResearchTreeView _tree = null!;
    private Label _title = null!, _desc = null!, _howText = null!, _name = null!;
    private IconLabel _current = null!, _stateLine = null!;
    private IconRect _bigIcon = null!;
    private HBoxContainer _progressRow = null!;
    private GaugeBar _bar = null!;
    private Label _percent = null!;
    private Label _costHead = null!, _reqHead = null!, _unlockHead = null!;
    private HFlowContainer _costBox = null!, _reqBox = null!;
    private VBoxContainer _unlockBox = null!;
    private Button _start = null!, _queueButton = null!, _viewToggle = null!, _clear = null!;
    private HBoxContainer _actions = null!;
    private ScrollContainer _detailScroll = null!, _queueScroll = null!;
    private VBoxContainer _queueCol = null!, _queueRows = null!;
    private Label _queueHead = null!, _queueNote = null!;
    private readonly ContentDb _content;
    private readonly ResearchQueue _queue;
    private readonly Func<BeltNetwork> _net;
    private string _queueSignature = "";
    private readonly Queue<ResearchQueueRow> _pendingRows = new(); // rows of a long queue not built yet
    private const int RowsPerFrame = 20; // more than the list shows at once
    private QueuedResearch? _queueFocus; // the entry the keys act on in the queue view
    private int _queueFocusAt;
    private bool _queueView;
    private int _selected = -1;
    private string _detailSignature = "";
    private IReadOnlyList<ResearchEntry> _shown = Array.Empty<ResearchEntry>();

    /// <summary>The player asked to research this node (Start button or Enter).</summary>
    public event Action<int>? StartRequested;

    /// <summary>The player asked to queue this node, or its next level (the queue button or Shift+Enter).</summary>
    public event Action<int>? QueueRequested;

    /// <summary>The player asked to take this node out of the queue (the same button for a queued node, or Delete on the tree).</summary>
    public event Action<int>? UnqueueRequested;

    /// <summary>The player moved a queued entry one place (-1 up, 1 down).</summary>
    public event Action<QueuedResearch, int>? MoveRequested;

    public event Action<QueuedResearch>? RemoveRequested;

    public event Action? ClearRequested;

    /// <summary>True while the column beside the tree lists the queue instead of the selected node's details.</summary>
    public bool QueueView => _queueView;

    public event Action? CloseRequested;

    public int Selected => _selected;

    public ResearchPanel(ContentDb content, ResearchQueue queue, Func<BeltNetwork> net, Func<IReadOnlyList<ResearchEntry>> entries)
    {
        _content = content;
        _queue = queue;
        _net = net;
        _entries = entries;
        Visible = false;
        UiFx.Present(this); // fades and grows in instead of popping
        MouseFilter = MouseFilterEnum.Stop;
    }

    public override void _Ready()
    {
        // Docked at the right: the root only hosts the panel and lets every click outside it through to the game.
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        _panel.AddThemeStyleboxOverride("panel", UiTheme.Dock());
        AddChild(_panel);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(root);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        head.AddChild(new IconRect("tool:research", 24, UiTheme.Gold, tooltip: false));
        _title = UiKit.Text(UiTheme.Title - 2, Colors.White);
        head.AddChild(_title);
        // what the lab works on sits beside the title: the height it saves goes to the tree
        _current = new IconLabel(UiTheme.Small + 1, 16, Gold) { ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _current.SetIcon("status:research", Gold);
        head.AddChild(_current);
        _viewToggle = UiKit.Button("", ToggleQueueView, 13);
        _viewToggle.FocusMode = FocusModeEnum.None;
        _viewToggle.Name = "QueueViewButton";
        head.AddChild(_viewToggle);
        var close = UiKit.Button("", () => CloseRequested?.Invoke(), 13);
        close.Icon = Icons.Get("tool:close", 16);
        close.ExpandIcon = false;
        close.AddThemeColorOverride("icon_normal_color", UiTheme.Muted);
        close.FocusMode = FocusModeEnum.None;
        close.Name = "CloseButton";
        head.AddChild(close);
        root.AddChild(head);
        root.AddChild(UiTheme.Rule());

        // The tree and the selected node's details: side by side when the page is wide, the tree on top when it is narrow.
        _root = root;
        _body = new BoxContainer { Vertical = true, SizeFlagsVertical = SizeFlags.ExpandFill };
        _body.AddThemeConstantOverride("separation", 12);
        root.AddChild(_body);
        _treeScroll = new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Auto, VerticalScrollMode = ScrollContainer.ScrollMode.Auto, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _tree = new ResearchTreeView { PlaceOf = node => _queue.IndexOf(node) + 1 };
        _tree.NodeFocused += Select;
        _tree.NodeClicked += i => { Select(i); };
        _treeScroll.AddChild(_tree);
        _treeScroll.Resized += () => _tree.SetRoom(_treeScroll.Size.X, _treeScroll.Size.Y); // the tree is placed for the box it really got
        _body.AddChild(_treeScroll);
        _detailCol = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _detailCol.AddThemeConstantOverride("separation", 6);
        _body.AddChild(_detailCol);

        var detailScroll = _detailScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        var detail = _detailBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        detail.AddThemeConstantOverride("separation", 5);
        detailScroll.AddChild(detail);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 10);
        _bigIcon = new IconRect("generic", 40, null, tooltip: false) { SizeFlagsVertical = SizeFlags.ShrinkBegin };
        top.AddChild(_bigIcon);
        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        _name = UiKit.Text(UiTheme.Heading + 2, Colors.White);
        _name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _stateLine = new IconLabel(UiTheme.Body, 16, Muted);
        _stateLine.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        titleCol.AddChild(_name);
        titleCol.AddChild(_stateLine);
        top.AddChild(titleCol);
        detail.AddChild(top);

        _desc = UiKit.Text(UiTheme.Body);
        _desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        detail.AddChild(_desc);

        _progressRow = new HBoxContainer();
        _progressRow.AddThemeConstantOverride("separation", 8);
        _bar = new GaugeBar(120f, 10f);
        _percent = UiKit.Text(UiTheme.Body, Muted);
        _percent.CustomMinimumSize = new Vector2(44, 0); // "100%" fits in any face
        _progressRow.AddChild(_bar);
        _progressRow.AddChild(_percent);
        detail.AddChild(_progressRow);

        _costHead = Head(detail);
        _costBox = Flow(detail);
        _reqHead = Head(detail);
        _reqBox = Flow(detail);
        _unlockHead = Head(detail);
        _unlockBox = new VBoxContainer();
        _unlockBox.AddThemeConstantOverride("separation", 2);
        detail.AddChild(_unlockBox);
        _howText = UiKit.Text(UiTheme.Small, Muted);
        _howText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        detail.AddChild(_howText);
        _detailCol.AddChild(detailScroll);
        BuildQueueColumn();

        _actions = new HBoxContainer();
        _actions.AddThemeConstantOverride("separation", ActionGap);
        _start = ActionButton("StartButton", StartSelected);
        _queueButton = ActionButton("QueueButton", QueueSelected);
        _detailCol.AddChild(_actions);
        ApplyDock();
    }

    private const int ActionGap = 6, ActionFont = 15, ActionFontMin = 11;

    private Button ActionButton(string name, Action pressed)
    {
        var b = UiKit.Button("", pressed, ActionFont);
        b.FocusMode = FocusModeEnum.None;
        b.Name = name;
        b.CustomMinimumSize = new Vector2(0, 38);
        b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _actions.AddChild(b);
        return b;
    }

    private void BuildQueueColumn()
    {
        _queueCol = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false, Name = "QueueColumn" };
        _queueCol.AddThemeConstantOverride("separation", 5);
        _queueHead = UiKit.Text(UiTheme.Heading, Colors.White);
        _queueCol.AddChild(_queueHead);
        _queueNote = UiKit.Text(UiTheme.Small, Muted);
        _queueNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _queueCol.AddChild(_queueNote);
        _queueScroll = new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        _queueRows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _queueRows.AddThemeConstantOverride("separation", 2);
        _queueScroll.AddChild(_queueRows);
        _queueCol.AddChild(_queueScroll);
        _clear = UiKit.Button("", () => ClearRequested?.Invoke(), 14);
        _clear.FocusMode = FocusModeEnum.None;
        _clear.Name = "ClearQueueButton";
        _queueCol.AddChild(_clear);
        _detailCol.AddChild(_queueCol);
    }

    /// <summary>Switches the column beside the tree between the node's details and the queue (the header button or its key).</summary>
    public void ToggleQueueView() => ShowQueueView(!_queueView, focus: true);

    private void ShowQueueView(bool on, bool focus)
    {
        _queueView = on;
        _queueCol.Visible = on;
        _detailScroll.Visible = !on;
        _actions.Visible = !on;
        _queueSignature = "";
        if (on) _queueFocus = _queue.Count > 0 ? _queue.Entries[Math.Max(0, _queue.IndexOf(_selected))] : null;
        Refresh(Size);
        if (!focus) return;
        if (on) FocusQueueRow();
        else _tree.Node(_selected)?.GrabFocus();
    }

    private static Label Head(VBoxContainer parent)
    {
        var l = UiKit.Text(UiTheme.Small, UiTheme.Muted);
        parent.AddChild(l);
        return l;
    }

    private static HFlowContainer Flow(VBoxContainer parent)
    {
        var f = new HFlowContainer { MouseFilter = MouseFilterEnum.Pass };
        f.AddThemeConstantOverride("h_separation", 14);
        f.AddThemeConstantOverride("v_separation", 3);
        parent.AddChild(f);
        return f;
    }

    /// <summary>The rectangle the panel fills: a right-hand column set by the game from the viewport and the key panel below it.</summary>
    public Rect2 Dock
    {
        get => _dock;
        set
        {
            if (_dock == value) return;
            _dock = value;
            ApplyDock();
        }
    }

    private Rect2 _dock = new(0, 0, 480, 600);

    private void ApplyDock()
    {
        if (_panel is null) return;
        _panel.CustomMinimumSize = _dock.Size;
        _panel.Position = _dock.Position;
        _panel.Size = _dock.Size;
        bool side = ComputerLayout.SideBySide(_dock.Size.X);
        _body.Vertical = !side;
        // The delivery hint is a long paragraph: on a wide page it runs under both columns, so the details beside the tree do not scroll.
        Node howParent = side ? _root : _detailBox;
        if (_howText.GetParent() != howParent) { _howText.GetParent().RemoveChild(_howText); howParent.AddChild(_howText); }
        if (side)
        {
            _detailCol.CustomMinimumSize = new Vector2(ComputerLayout.ResearchDetailWidth(_dock.Size.X), 0);
            _detailCol.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            _treeScroll.CustomMinimumSize = Vector2.Zero;
        }
        else
        {
            _detailCol.CustomMinimumSize = Vector2.Zero;
            _detailCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _treeScroll.CustomMinimumSize = new Vector2(0, Math.Clamp(_dock.Size.Y * 0.46f, 130f, 420f));
        }
        int bump = side ? 2 : 0; // the page is the focus: the details read bigger
        _desc.AddThemeFontSizeOverride("font_size", UiTheme.Body + bump);
        _howText.AddThemeFontSizeOverride("font_size", UiTheme.Small);
        _name.AddThemeFontSizeOverride("font_size", UiTheme.Heading + 2 + bump);
    }

    /// <summary>Shows the panel with the most useful node selected and focused.</summary>
    public void Open()
    {
        UiFx.Cancel(this);
        Visible = true;
        _detailSignature = "";
        _selected = -1;
        ShowQueueView(false, focus: false);
        var shown = _shown;
        int pick = shown.FirstOrDefault(e => e.State == ResearchState.Researching)?.Index
            ?? shown.FirstOrDefault(e => e.State == ResearchState.Available)?.Index
            ?? shown.FirstOrDefault()?.Index ?? -1;
        Select(pick);
        if (_tree.Node(pick) is { } b) GrabLater(b);
    }

    public void Close() => UiFx.Dismiss(this);

    /// <summary>Selects a node and shows its details (a focused or hovered node calls this too).</summary>
    public void Select(int node)
    {
        _selected = node;
        _tree.SetSelected(node);
        FillDetail();
    }

    /// <summary>Re-reads the world: refreshes the tree (rebuilding it only when the node set changed) and the details.</summary>
    public void Refresh(Vector2 viewport)
    {
        if (!Visible) return;
        _shown = _entries();
        _title.Text = Loc.T("research.title");
        ((Button)_panel.FindChild("CloseButton", true, false)!).TooltipText = Loc.T("research.close");
        _howText.Text = Loc.T("research.how");
        _tree.Set(_shown);
        _current.Text = ResearchQueueView.Heading(_content, _net(), _queue);
        _current.TooltipText = _current.Text;
        string key = InputActions.PrimaryCap("researchQueue");
        _viewToggle.Text = _queueView ? Loc.T("research.queue.back", key) : Loc.T("research.queue.button", _queue.Count, key);
        FillDetail();
        FillQueue();
    }

    private void FillQueue()
    {
        if (!_queueView) return;
        string signature = Loc.Lang + "|" + _queue.Serialize(); // the rows are worked out only when the queue changed: this runs every frame
        if (signature == _queueSignature) return;
        _queueSignature = signature;
        var rows = ResearchQueueView.Rows(_content, _net(), _queue);
        bool hadFocus = GetViewport()?.GuiGetFocusOwner() is { } owner && _queueRows.IsAncestorOf(owner);
        _queueHead.Text = Loc.T("research.queue.title");
        _queueNote.Text = Loc.T(rows.Count == 0 ? "research.queue.empty" : "research.queue.order");
        _clear.Text = Loc.T("research.queue.clear");
        _clear.Disabled = rows.Count == 0;
        foreach (var c in _queueRows.GetChildren()) { _queueRows.RemoveChild(c); c.QueueFree(); }
        _pendingRows.Clear();
        foreach (var row in rows) _pendingRows.Enqueue(row);
        // the visible rows (and the one the keys are on) at once, the rest over the next frames: a queue can hold the whole tree
        int at = _queueFocus is { } f ? _queue.Entries.ToList().IndexOf(f) : -1;
        BuildRows(Math.Max(RowsPerFrame, Math.Max(at, _queueFocusAt) + 2));
        if (hadFocus) FocusQueueRow();
    }

    private void BuildRows(int count)
    {
        while (count-- > 0 && _pendingRows.TryDequeue(out var row)) _queueRows.AddChild(QueueRow(row));
    }

    public override void _Process(double delta)
    {
        if (Visible && _queueView) BuildRows(RowsPerFrame);
    }

    private Control QueueRow(ResearchQueueRow row)
    {
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 3);
        var name = UiKit.Button($"{row.Place}. {row.Name}", () => { }, 14);
        name.Alignment = HorizontalAlignment.Left;
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.TooltipText = $"{row.Place}. {row.Name}";
        name.Icon = Icons.Get(IconCatalog.ForResearch(row.Id), 16);
        name.AddThemeColorOverride("icon_normal_color", Icons.FieldTint(row.Field));
        if (row.Place == 1) name.AddThemeColorOverride("font_color", Gold);
        name.Name = "QueueEntry";
        var entry = row.Entry;
        name.FocusEntered += () =>
        {
            _queueFocus = entry;
            _queueFocusAt = row.Place - 1;
            Select(entry.Node);
        };
        line.AddChild(name);
        line.AddChild(Small("↑", row.CanUp ? "research.queue.up" : "research.queue.blocked", !row.CanUp, () => Move(entry, -1)));
        line.AddChild(Small("↓", row.CanDown ? "research.queue.down" : "research.queue.blocked", !row.CanDown, () => Move(entry, 1)));
        var remove = Small("", "research.queue.delete", false, () => RemoveRequested?.Invoke(entry));
        remove.Icon = Icons.Get("tool:close", 14);
        remove.AddThemeColorOverride("icon_normal_color", UiTheme.Muted);
        line.AddChild(remove);
        return line;
    }

    private static Button Small(string text, string tip, bool disabled, Action pressed)
    {
        var b = UiKit.Button(text, pressed, 14);
        b.FocusMode = FocusModeEnum.None;
        b.CustomMinimumSize = new Vector2(28, 0);
        b.Disabled = disabled;
        b.TooltipText = Loc.T(tip);
        return b;
    }

    private void Move(QueuedResearch entry, int delta)
    {
        _queueFocus = entry;
        MoveRequested?.Invoke(entry, delta);
    }

    /// <summary>Puts the focus back on the entry the keys were on, or on the one that took its place.</summary>
    private void FocusQueueRow()
    {
        var names = _queueRows.GetChildren().Select(c => (Button)c.GetChild(0)).ToList();
        if (names.Count == 0) return;
        int at = _queueFocus is { } f ? _queue.Entries.ToList().IndexOf(f) : -1;
        if (at < 0) at = Math.Clamp(_queueFocusAt, 0, names.Count - 1);
        GrabLater(names[Math.Min(at, names.Count - 1)]);
    }

    /// <summary>Focuses a control at the end of the frame, unless it was rebuilt before then.</summary>
    private static void GrabLater(Control c) => Callable.From(() => { if (IsInstanceValid(c) && c.IsInsideTree()) c.GrabFocus(); }).CallDeferred();

    private static Color StateColor(ResearchState s) => s switch
    {
        ResearchState.Researching => Gold,
        ResearchState.Available => Good,
        ResearchState.Locked => new Color(0.7f, 0.72f, 0.8f),
        _ => new Color(0.55f, 0.75f, 0.95f),
    };

    private static string StateIcon(ResearchState s) => s switch
    {
        ResearchState.Researching => "status:research",
        ResearchState.Available => "tool:start",
        ResearchState.Locked => "status:locked",
        _ => "status:check",
    };

    private void FillDetail()
    {
        var e = _shown.FirstOrDefault(x => x.Index == _selected);
        int place = e is null ? 0 : _queue.IndexOf(e.Index) + 1;
        bool canAdd = e is not null && _queue.CanAdd(_net(), e.Index);
        string sig = e is null ? "none" + Loc.Lang + _shown.Count : $"{place}|{canAdd}|{_dock.Size.X}|{e.Index}|{e.State}|{(int)(e.Progress * 1000)}|{e.Level}|{Loc.Lang}|" + string.Join(",", e.Cost.Select(c => c.Delivered + "/" + c.InHold)) + string.Join(",", e.Requires.Select(r => r.Done));
        if (sig == _detailSignature) return;
        _detailSignature = sig;
        foreach (var box in new Container[] { _costBox, _reqBox, _unlockBox }) foreach (var c in box.GetChildren()) { box.RemoveChild(c); c.QueueFree(); }
        if (e is null)
        {
            _name.Text = "";
            _stateLine.Text = "";
            _stateLine.SetIcon("");
            _desc.Text = _shown.Count == 0 ? Loc.T("research.empty") : "";
            _progressRow.Visible = false;
            _costHead.Text = _reqHead.Text = _unlockHead.Text = "";
            _bigIcon.Visible = false;
            _start.Disabled = _queueButton.Disabled = true;
            _start.Text = _queueButton.Text = "";
            return;
        }
        var field = Icons.FieldTint(e.Field);
        _bigIcon.Visible = true;
        _bigIcon.Set(IconCatalog.ForResearch(e.Id), e.State == ResearchState.Locked ? new Color(0.5f, 0.55f, 0.66f) : field);
        _name.Text = ResearchView.Name(e);
        var sc = StateColor(e.State);
        _stateLine.Text = ResearchView.StateName(e.State) + (e.State == ResearchState.Locked ? "  -  " + ResearchView.LockedReason(e) : "")
            + (place > 0 ? "  -  " + Loc.T("research.queue.place", place) : "");
        _stateLine.AddThemeColorOverride("font_color", sc);
        _stateLine.SetIcon(StateIcon(e.State), sc);
        _desc.Text = Loc.T(e.DescriptionKey);

        bool showProgress = e.State == ResearchState.Researching || (e.Progress > 0 && e.State != ResearchState.Done);
        _progressRow.Visible = showProgress;
        _bar.Set((float)e.Progress, e.State == ResearchState.Researching ? Gold : field);
        _percent.Text = $"{(int)Math.Round(e.Progress * 100)}%";

        // Cost: an icon and delivered/needed per item; red when the hold cannot cover what is still missing.
        _costHead.Text = e.State == ResearchState.Done ? "" : Loc.T("research.cost");
        if (e.State != ResearchState.Done)
            foreach (var c in e.Cost)
            {
                var ic = new IconCount(IconCatalog.ForItem(c.ItemId), 20, UiTheme.Body);
                bool missing = !c.Have && c.InHold < c.Needed - c.Delivered;
                ic.SetText(IconCatalog.ForItem(c.ItemId), $"{c.Delivered}/{c.Needed}", c.Have ? Good : missing ? Bad : UiTheme.Text,
                    Icons.Name(IconCatalog.ForItem(c.ItemId)) + ": " + Loc.T("research.costHold", ResearchView.CostLineText(c), c.InHold));
                ic.Card = new ItemCardSpec(CardScope.Need, Math.Max(0, c.Needed - c.Delivered), 0, c.InHold);
                _costBox.AddChild(ic);
            }

        // Requirements as chips: the node's icon, its name and a tick or a cross.
        _reqHead.Text = Loc.T("research.requires");
        if (e.Requires.Count == 0) _reqBox.AddChild(Chip("status:check", Loc.T("research.requiresNone"), Muted, Muted));
        foreach (var r in e.Requires)
        {
            var other = _shown.FirstOrDefault(x => x.Index == r.Index);
            var tint = r.Done ? Good : Bad;
            var chip = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass, TooltipText = Loc.Name("research", r.Id) };
            chip.AddThemeConstantOverride("separation", 4);
            chip.AddChild(new IconRect(IconCatalog.ForResearch(r.Id), 18, other is null ? tint : Icons.FieldTint(other.Field), tooltip: false));
            var l = UiKit.Text(UiTheme.Body, tint);
            l.Text = Loc.Name("research", r.Id);
            chip.AddChild(l);
            chip.AddChild(new IconRect(r.Done ? "status:check" : "status:cross", 14, tint, tooltip: false));
            _reqBox.AddChild(chip);
        }

        _unlockHead.Text = e.Unlocks.Count > 0 ? Loc.T("research.unlocks") : "";
        foreach (var u in e.Unlocks)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            row.AddChild(new IconRect(UnlockIcon(u), 18, UnlockTint(u), tooltip: false));
            var l = UiKit.Text(UiTheme.Body);
            l.Text = ResearchView.UnlockText(u);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(l);
            _unlockBox.AddChild(row);
        }

        float half = (ColumnWidth - ActionGap) / 2f;
        _start.TooltipText = _queueButton.TooltipText = "";
        _start.Disabled = !e.CanStart;
        UiFit.ShrinkButton(_start, e.State switch
        {
            ResearchState.Available => Loc.T("research.start"),
            ResearchState.Researching => Loc.T("research.startCurrent"),
            ResearchState.Locked => Loc.T("research.startLocked"),
            _ => Loc.T("research.startDone"),
        }, half, ActionFont, ActionFontMin);
        bool unqueue = place > 0 && !canAdd;
        _queueButton.Disabled = !canAdd && !unqueue;
        UiFit.ShrinkButton(_queueButton, Loc.T(unqueue ? "research.queue.remove" : "research.queue.add"), half, ActionFont, ActionFontMin);
        _queueButton.TooltipText = Loc.T(unqueue ? "research.queue.removeTip" : "research.queue.addTip");
    }

    /// <summary>The width of the column beside the tree (or under it on a narrow page).</summary>
    private float ColumnWidth => ComputerLayout.SideBySide(_dock.Size.X) ? ComputerLayout.ResearchDetailWidth(_dock.Size.X) : _dock.Size.X - 24f;

    private void QueueSelected()
    {
        if (_selected < 0) return;
        if (_queue.CanAdd(_net(), _selected)) QueueRequested?.Invoke(_selected);
        else if (_queue.IndexOf(_selected) >= 0) UnqueueRequested?.Invoke(_selected);
    }

    private static Control Chip(string icon, string text, Color iconTint, Color textColour)
    {
        var chip = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        chip.AddThemeConstantOverride("separation", 4);
        chip.AddChild(new IconRect(icon, 16, iconTint, tooltip: false));
        var l = UiKit.Text(UiTheme.Body, textColour);
        l.Text = text;
        chip.AddChild(l);
        return chip;
    }

    private string UnlockIcon(ResearchUnlock u) => u.Kind switch
    {
        ResearchUnlockKind.Machine => IconCatalog.ForMachine(u.Id),
        ResearchUnlockKind.Recipe => "tool:recipe",
        ResearchUnlockKind.Belt => "belt:" + u.Id,
        ResearchUnlockKind.Ability => u.Id switch
        {
            "jump" => "tool:jump",
            "shield" => "module:shield",
            "sensor" => "module:sensor",
            "reactor_mk2" => "module:reactor_mk2",
            _ => "module:drone_bay",
        },
        _ => "tool:boost",
    };

    private static Color? UnlockTint(ResearchUnlock u) => u.Kind == ResearchUnlockKind.Bonus ? UiTheme.Gold : null;

    private void StartSelected()
    {
        var e = _shown.FirstOrDefault(x => x.Index == _selected);
        if (e is { CanStart: true }) StartRequested?.Invoke(e.Index);
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible || ev is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false, AltPressed: false } k) return;
        var entry = _queueView && GetViewport().GuiGetFocusOwner() is { } owner && _queueRows.IsAncestorOf(owner) ? _queueFocus : null;
        switch (k.Keycode)
        {
            case Key.Enter or Key.KpEnter:
                if (!_queueView)
                {
                    if (k.ShiftPressed) { if (_queue.CanAdd(_net(), _selected)) QueueRequested?.Invoke(_selected); }
                    else StartSelected();
                }
                break;
            case Key.Delete:
                if (entry is { } gone) RemoveRequested?.Invoke(gone);
                else if (!_queueView && _queue.IndexOf(_selected) >= 0) UnqueueRequested?.Invoke(_selected);
                break;
            case Key.Up or Key.Down when k.ShiftPressed && entry is { } moved:
                Move(moved, k.Keycode == Key.Up ? -1 : 1);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }
}
