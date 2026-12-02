using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The key rebinding page (docs/prototypes/key-rebinding.md): every action of <see cref="InputActions"/> grouped by what the player is doing,
/// with its icon, name, key cap and Rebind, Clear and Reset buttons, a search box and Reset all. The rules (reserved keys, conflicts, swap,
/// optional actions) live in the engine-free <see cref="KeyBindingEditor"/>; this class draws them and runs the capture dialog.
/// It is built inside <see cref="MenuScreen"/> for the main menu, the pause menu and the Settings tab of the ship computer.
/// </summary>
public partial class KeyBindingsPage : VBoxContainer
{
    private static readonly Color Muted = new(0.65f, 0.72f, 0.85f);
    private static readonly Color Gold = new(1f, 0.9f, 0.5f);
    private static readonly Color PanelBg = new(0.05f, 0.07f, 0.11f, 0.97f);
    private static readonly Color PanelEdge = new(0.35f, 0.45f, 0.65f, 0.9f);

    /// <summary>True while a dialog of this page is open: the game ignores its own keys (Tab, Esc and the actions) so a key press is only a candidate for the binding.</summary>
    public static bool Capturing { get; private set; }

    private enum Mode { None, Capture, Dialog }

    private sealed record Row(Control Node, string Search, int Section);

    private KeyBindingEditor Editor => KeyBindingStore.Editor;
    private readonly List<Row> _rows = new();
    private readonly List<(Control Node, int Section)> _headers = new();
    private readonly Queue<Action> _pending = new();
    private const int RowsPerFrame = 8;
    private VBoxContainer _list = null!;
    private GridContainer _group = null!; // the rows of the section being built
    private int _columns = 1;
    private ScrollContainer _scroll = null!;
    private LineEdit _search = null!;
    private Label _status = null!, _noMatch = null!;
    private TextureRect _fadeTop = null!, _fadeBottom = null!;
    private Button _resetAll = null!;
    private CanvasLayer _layer = null!;
    private Control _overlay = null!;
    private Label _dialogTitle = null!, _dialogBody = null!;
    private HBoxContainer _dialogButtons = null!;
    private Mode _mode = Mode.None;
    private KeySlot _target;
    private string _focusName = "";
    private string _statusText = "";
    private bool _compact;
    private const float CompactBelow = 660f;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;

        var intro = UiKit.Text(12, Muted);
        intro.Text = Loc.T("controls.intro");
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        intro.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        intro.CustomMinimumSize = new Vector2(100, 0);
        AddChild(intro);

        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 8);
        _search = new LineEdit { Name = "KeySearch", PlaceholderText = Loc.T("controls.search"), ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(120, 32) };
        _search.TextChanged += _ => ApplyFilter();
        bar.AddChild(_search);
        _resetAll = UiKit.Button(Loc.T("controls.resetAll"), () => { Editor.ResetAll(); SetStatus(Loc.T("controls.resetAll")); }, 13);
        _resetAll.Name = "KeyResetAll";
        _resetAll.CustomMinimumSize = new Vector2(150, 32);
        _resetAll.TooltipText = Loc.T("controls.tip.resetAll");
        bar.AddChild(_resetAll);
        AddChild(bar);

        var host = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(100, 120), ClipContents = true };
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, Name = "KeyScroll" };
        _scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 3);
        _scroll.AddChild(_list);
        host.AddChild(_scroll);
        _fadeTop = Fade(host, top: true);
        _fadeBottom = Fade(host, top: false);
        AddChild(host);

        _noMatch = UiKit.Text(13, Muted);
        _noMatch.Text = Loc.T("controls.noMatch");
        _noMatch.HorizontalAlignment = HorizontalAlignment.Center;
        _noMatch.Visible = false;
        AddChild(_noMatch);

        _status = UiKit.Text(12, new Color(0.6f, 0.9f, 0.65f));
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.Text = _statusText;
        AddChild(_status);

        BuildOverlay();
        Editor.Changed += OnEditorChanged;
        Resized += () =>
        {
            if (Size.X <= 0) return;
            bool compact = Size.X < CompactBelow;
            int columns = ComputerLayout.SideBySide(Size.X) ? 2 : 1; // a wide page (the ship computer) lists the actions in two columns and scrolls half as much
            if (compact == _compact && columns == _columns) return;
            _compact = compact;
            _columns = columns;
            CallDeferred(MethodName.Reflow);
        };
        BuildRows(gradual: true);
    }

    public override void _ExitTree()
    {
        Editor.Changed -= OnEditorChanged;
        Capturing = false;
    }

    private void OnEditorChanged() { if (IsInsideTree()) CallDeferred(MethodName.RebuildKeepingView); }

    private TextureRect Fade(Control host, bool top)
    {
        var grad = new Gradient { Colors = new[] { new Color(PanelBg, top ? 1f : 0f), new Color(PanelBg, top ? 0f : 1f) }, Offsets = new[] { 0f, 1f } };
        var tex = new GradientTexture2D { Gradient = grad, FillFrom = new Vector2(0, 0), FillTo = new Vector2(0, 1), Width = 4, Height = 24 };
        var rect = new TextureRect { Texture = tex, StretchMode = TextureRect.StretchModeEnum.Scale, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore, Visible = false, CustomMinimumSize = new Vector2(0, 24) };
        rect.SetAnchorsAndOffsetsPreset(top ? LayoutPreset.TopWide : LayoutPreset.BottomWide);
        rect.OffsetTop = top ? 0 : -24;
        rect.OffsetBottom = top ? 24 : 0;
        host.AddChild(rect);
        return rect;
    }

    public override void _Process(double delta)
    {
        if (_pending.Count > 0) Drain(RowsPerFrame);
        var bar = _scroll.GetVScrollBar();
        float max = (float)(bar.MaxValue - bar.Page);
        _fadeTop.Visible = _scroll.ScrollVertical > 3;
        _fadeBottom.Visible = max > 3 && _scroll.ScrollVertical < max - 3;
    }

    // ---- rows ------------------------------------------------------------------------------------------------

    private static string GroupKey(InputAction a) =>
        a.Contexts == InputContext.Docked ? "docked" : a.Group switch
        {
            HelpGroup.Ship or HelpGroup.Weapons => "ship",
            HelpGroup.Build => "build",
            HelpGroup.Computer => "computer",
            HelpGroup.Blueprint => "blueprint",
            _ => "system",
        };

    private static readonly string[] GroupOrder = { "ship", "build", "computer", "blueprint", "docked", "system" };

    private static string CapText(string key) => key == KeyRules.Unbound ? "–" : InputActions.Cap(key) is { } c && c.StartsWith('@') ? Loc.T("key.cap." + c[1..]) : InputActions.Cap(key);

    private static string ContextText(InputAction a)
    {
        var parts = new List<string>();
        foreach (var (flag, id) in new[] { (InputContext.Flying, "flying"), (InputContext.Walking, "walking"), (InputContext.Build, "build"), (InputContext.Computer, "computer"), (InputContext.Docked, "docked"), (InputContext.Global, "global"), (InputContext.Menu, "menu"), (InputContext.Blueprint, "blueprint") })
            if ((a.Contexts & flag) != 0) parts.Add(Loc.T("controls.ctx." + id));
        return string.Join(" · ", parts);
    }

    /// <summary>The name of one slot: "Move · forward", or just the action name when it has a single key.</summary>
    private static string SlotName(InputAction a, int slot)
    {
        string name = Loc.T(a.NameKey);
        if (a.Keys.Length <= 1) return name;
        string slotKey = $"act.{a.Id}.slot.{slot}";
        return Loc.Has(slotKey) ? $"{name} · {Loc.T(slotKey)}" : Loc.T("controls.slotOf", name, slot + 1, a.Keys.Length);
    }

    /// <summary>Rebuilds the rows. The first call after the page opens builds a few rows per frame (the page appears at once); later rebuilds are immediate so focus can be restored.</summary>
    private void BuildRows(bool gradual = false)
    {
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        _rows.Clear();
        _headers.Clear();
        _pending.Clear();
        _rowIndex = 0;
        for (int g = 0; g < GroupOrder.Length; g++)
        {
            int section = g;
            var actions = InputActions.All.Where(a => GroupKey(a) == GroupOrder[section]).ToList();
            if (actions.Count == 0) continue;
            _pending.Enqueue(() =>
            {
                var header = UiKit.Text(13, new Color(0.55f, 0.8f, 1f));
                header.Text = Loc.T("controls.group." + GroupOrder[section]).ToUpperInvariant();
                header.CustomMinimumSize = new Vector2(0, 34);
                header.VerticalAlignment = VerticalAlignment.Bottom;
                _list.AddChild(header);
                _headers.Add((header, section));
                _group = new GridContainer { Columns = _columns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                _group.AddThemeConstantOverride("h_separation", 12);
                _group.AddThemeConstantOverride("v_separation", 3);
                _list.AddChild(_group);
            });
            foreach (var a in actions)
            {
                var action = a;
                if (KeyRules.IsRebindable(action))
                    for (int slot = 0; slot < action.Keys.Length; slot++) { int sl = slot; _pending.Enqueue(() => AddRow(action, sl, section)); }
                else _pending.Enqueue(() => AddFixedRow(action, section));
            }
        }
        Drain(gradual ? RowsPerFrame : int.MaxValue);
    }

    private void Drain(int count)
    {
        while (count-- > 0 && _pending.Count > 0) _pending.Dequeue()();
        ApplyFilter();
    }

    private static readonly Color RowEven = new(0.09f, 0.12f, 0.18f, 0.55f), RowOdd = new(0.07f, 0.09f, 0.14f, 0.35f), RowCustom = new(0.2f, 0.17f, 0.08f, 0.5f), RowHover = new(0.14f, 0.2f, 0.32f, 0.75f);
    private const float RowHeight = 40f, CapWidth = 80f, IconButton = 30f;
    private int _rowIndex;
    private static float _slotWidth;

    /// <summary>The real width of an icon button (the theme's padding can make it wider than <see cref="IconButton"/>), so the empty slots keep the key caps in one column.</summary>
    private static float SlotWidth
    {
        get
        {
            if (_slotWidth <= 0f) { var probe = IconBtn("tool:close", "", () => { }, "probe"); _slotWidth = Math.Max(IconButton, probe.GetCombinedMinimumSize().X); probe.Free(); }
            return _slotWidth;
        }
    }

    private static StyleBoxFlat Band(Color bg)
    {
        var box = UiKit.Box(bg, null, 6, 0f);
        box.ContentMarginLeft = 10f; box.ContentMarginRight = 8f; box.ContentMarginTop = box.ContentMarginBottom = 3f;
        return box;
    }

    /// <summary>One row of the list: a tinted band with the action's icon, its name and where it applies. The key cap and the buttons are added by the caller.</summary>
    private HBoxContainer NewRow(InputAction a, string name, string context, int section, string caps, bool custom)
    {
        var band = new PanelContainer { CustomMinimumSize = new Vector2(0, RowHeight), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var normal = Band(custom ? RowCustom : _rowIndex++ % 2 == 0 ? RowEven : RowOdd);
        var hover = Band(RowHover);
        band.AddThemeStyleboxOverride("panel", normal);
        band.MouseEntered += () => band.AddThemeStyleboxOverride("panel", hover);
        band.MouseExited += () => band.AddThemeStyleboxOverride("panel", normal);
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 10);
        band.AddChild(row);
        var icon = new TextureRect { Texture = Icons.Get(a.Icon, 22), CustomMinimumSize = new Vector2(22, 22), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter, SelfModulate = custom ? Gold : Muted };
        row.AddChild(icon);
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 0);
        var title = UiKit.Text(14, custom ? Gold : Colors.White);
        title.Text = name;
        title.ClipText = true;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        band.TooltipText = name + "\n" + Loc.T(a.HintKey);
        text.AddChild(title);
        if (_compact) band.TooltipText += "\n" + context; // a narrow page has no room for the contexts under the name
        else
        {
            var ctx = UiKit.Text(10, Muted);
            ctx.Text = context;
            ctx.ClipText = true;
            ctx.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            text.AddChild(ctx);
        }
        row.AddChild(text);
        _group.AddChild(band);
        _rows.Add(new Row(band, (name + " " + context + " " + caps + " " + Loc.T(a.HintKey)).ToLowerInvariant(), section));
        return row;
    }

    /// <summary>A key that cannot be changed: a muted cap, no buttons.</summary>
    private static Control FixedCap(string text)
    {
        var cap = KeyCaps.Make(text, 14, KeyCapLook.Info, padX: 10f, padY: 3f, minWidth: CapWidth - 20f);
        cap.CustomMinimumSize = new Vector2(CapWidth, 30);
        cap.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        cap.MouseFilter = MouseFilterEnum.Stop;
        cap.TooltipText = Loc.T("controls.tip.fixed");
        return cap;
    }

    /// <summary>A small square button with an icon only; its tooltip says what it does.</summary>
    private static Button IconBtn(string icon, string tip, Action pressed, string name)
    {
        var b = UiKit.Button("", pressed, 12);
        b.Name = name;
        b.Icon = Icons.Get(icon, 16);
        b.ExpandIcon = true;
        b.AddThemeConstantOverride("icon_max_width", 16); // the texture may be larger than 16: this keeps the button the size of its slot
        b.IconAlignment = HorizontalAlignment.Center;
        b.CustomMinimumSize = new Vector2(IconButton, IconButton);
        b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        b.TooltipText = tip;
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            if (b.GetThemeStylebox(state).Duplicate() is StyleBox sb) { sb.ContentMarginLeft = sb.ContentMarginRight = 2f; sb.ContentMarginTop = sb.ContentMarginBottom = 2f; b.AddThemeStyleboxOverride(state, sb); } // the theme's roomy padding would stretch the square past its size
        b.AddThemeColorOverride("icon_normal_color", Muted);
        b.AddThemeColorOverride("icon_hover_color", Colors.White);
        b.AddThemeColorOverride("icon_pressed_color", Colors.White);
        b.AddThemeColorOverride("icon_disabled_color", new Color(0.32f, 0.35f, 0.42f));
        return b;
    }

    private void AddRow(InputAction a, int slot, int section)
    {
        string key = Editor.KeyAt(a.Id, slot);
        bool custom = key != a.Keys[slot];
        string name = SlotName(a, slot);
        var row = NewRow(a, name, ContextText(a), section, CapText(key) + " " + key, custom);
        string id = a.Id;
        // The cap is the rebind button: click it, then press the new key.
        var cap = UiKit.Button(CapText(key), () => BeginCapture(new KeySlot(id, slot)), 14);
        cap.Name = $"rb_{id}_{slot}";
        KeyCaps.StyleButton(cap, key == KeyRules.Unbound ? KeyCapLook.Disabled : custom ? KeyCapLook.Custom : KeyCapLook.Normal, 14);
        cap.CustomMinimumSize = new Vector2(CapWidth, 30);
        cap.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        cap.ClipText = true;
        cap.TooltipText = Loc.T("controls.tip.rebind", name);
        row.AddChild(cap);
        if (KeyRules.IsOptional(id))
        {
            var clear = IconBtn("tool:close", Loc.T("controls.clear") + ": " + Loc.T("controls.tip.clear"), () => { Editor.Clear(id, slot); SetStatus(Loc.T("controls.cleared", name)); }, $"clr_{id}_{slot}");
            clear.Disabled = key == KeyRules.Unbound;
            row.AddChild(clear);
        }
        else row.AddChild(new Control { CustomMinimumSize = new Vector2(SlotWidth, 0), TooltipText = Loc.T("controls.tip.required") });
        if (Editor.IsCustom(id))
            row.AddChild(IconBtn("tool:undo", Loc.T("controls.reset") + ": " + Loc.T("controls.tip.reset"), () => { Editor.Reset(id); SetStatus(Loc.T("controls.reset") + ": " + Loc.T(a.NameKey)); }, $"rst_{id}_{slot}"));
        else row.AddChild(new Control { CustomMinimumSize = new Vector2(SlotWidth, 0) }); // a default key has nothing to reset: no button, same column
    }

    private void AddFixedRow(InputAction a, int section)
    {
        string caps = string.Join(" ", InputActions.Caps(a.Id).Select(c => c.StartsWith('@') ? Loc.T("key.cap." + c[1..]) : c));
        var row = NewRow(a, Loc.T(a.NameKey), ContextText(a), section, caps, custom: false);
        row.AddChild(FixedCap(caps));
        row.AddChild(new Control { CustomMinimumSize = new Vector2(SlotWidth * 2 + 10, 0), TooltipText = Loc.T("controls.tip.fixed") }); // the columns of the buttons stay in line
    }

    private void ApplyFilter()
    {
        string q = _search?.Text.Trim().ToLowerInvariant() ?? "";
        var shown = new HashSet<int>();
        foreach (var r in _rows)
        {
            bool on = q.Length == 0 || r.Search.Contains(q);
            r.Node.Visible = on;
            if (on) shown.Add(r.Section);
        }
        foreach (var (node, section) in _headers) node.Visible = shown.Contains(section);
        if (_pending.Count > 0) shown.Add(-1); // rows still coming: no "no match" yet
        if (_noMatch is not null) _noMatch.Visible = shown.Count == 0;
        if (_resetAll is not null) _resetAll.Disabled = Editor.Overrides.Count == 0;
    }

    /// <summary>The page changed width class (narrow or wide rows): rebuilds the rows a few per frame.</summary>
    private void Reflow() { if (IsInsideTree()) BuildRows(gradual: true); }

    private void RebuildKeepingView()
    {
        if (!IsInsideTree()) return;
        int scroll = _scroll.ScrollVertical;
        string focus = !string.IsNullOrEmpty(_focusName) ? _focusName : GetViewport().GuiGetFocusOwner()?.Name.ToString() ?? "";
        BuildRows();
        _scroll.ScrollVertical = scroll;
        Callable.From(() =>
        {
            if (!IsInsideTree() || _mode != Mode.None) return;
            _scroll.ScrollVertical = scroll;
            if (focus.Length > 0 && FindChild(focus, true, false) is Button b && !b.Disabled) b.GrabFocus();
        }).CallDeferred();
    }

    private void SetStatus(string text)
    {
        _statusText = text;
        if (_status is not null) _status.Text = text;
    }

    // ---- capture and dialogs ---------------------------------------------------------------------------------------------

    private void BuildOverlay()
    {
        _layer = new CanvasLayer { Layer = 80, Visible = false };
        _overlay = new Control { MouseFilter = MouseFilterEnum.Stop, Theme = UiTheme.Create() };
        _overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color(0f, 0f, 0.02f, 0.7f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _overlay.AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _overlay.AddChild(centre);
        var panel = new PanelContainer { Name = "KeyDialog" };
        panel.AddThemeStyleboxOverride("panel", UiKit.Box(PanelBg, PanelEdge, 8, 20f));
        centre.AddChild(panel);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(440, 0) };
        box.AddThemeConstantOverride("separation", 12);
        panel.AddChild(box);
        _dialogTitle = UiKit.Text(20, Gold);
        _dialogTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _dialogBody = UiKit.Text(15);
        _dialogBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _dialogBody.HorizontalAlignment = HorizontalAlignment.Center;
        _dialogBody.CustomMinimumSize = new Vector2(440, 0);
        _dialogButtons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _dialogButtons.AddThemeConstantOverride("separation", 12);
        box.AddChild(_dialogTitle);
        box.AddChild(_dialogBody);
        box.AddChild(_dialogButtons);
        _layer.AddChild(_overlay);
        AddChild(_layer);
    }

    private void ShowDialog(Mode mode, string title, string body, params (string Label, Action Run)[] buttons)
    {
        _mode = mode;
        Capturing = true;
        _dialogTitle.Text = title;
        _dialogBody.Text = body;
        foreach (var c in _dialogButtons.GetChildren()) { _dialogButtons.RemoveChild(c); c.QueueFree(); }
        foreach (var (label, run) in buttons)
        {
            var b = UiKit.Button(label, run, 15, 130);
            b.CustomMinimumSize = new Vector2(130, 36);
            b.Name = "Dlg" + _dialogButtons.GetChildCount();
            UiFit.ShrinkButton(b, label, 130, 15, 9);
            _dialogButtons.AddChild(b);
        }
        _layer.Visible = true;
        if (_dialogButtons.GetChildCount() > 0)
        {
            var first = (Button)_dialogButtons.GetChild(0);
            Callable.From(() => { if (IsInstanceValid(first) && first.IsInsideTree()) first.GrabFocus(); }).CallDeferred();
        }
    }

    private void CloseDialog()
    {
        _mode = Mode.None;
        Capturing = false;
        _layer.Visible = false;
        RebuildKeepingView();
    }

    /// <summary>Closes the open dialog, if any (screenshot and audit drivers).</summary>
    public void Dismiss() { if (_mode != Mode.None) CloseDialog(); }

    /// <summary>Scrolls the list to a pixel offset (screenshot drivers).</summary>
    public void ScrollTo(int pixels) => _scroll.ScrollVertical = pixels;

    /// <summary>Opens the "press the new key" dialog for one slot.</summary>
    public void BeginCapture(KeySlot slot)
    {
        _target = slot;
        _focusName = $"rb_{slot.ActionId}_{slot.Slot}";
        var a = InputActions.Get(slot.ActionId);
        ShowDialog(Mode.Capture, Loc.T("controls.capture.title"), Loc.T("controls.capture.body", SlotName(a, slot.Slot), CapText(Editor.KeyAt(slot.ActionId, slot.Slot))),
            (Loc.T("controls.cancelBtn"), CloseDialog));
    }

    public override void _Input(InputEvent e)
    {
        if (_mode == Mode.None || e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (_mode == Mode.Dialog)
        {
            if (k.Keycode == Key.Escape) { GetViewport().SetInputAsHandled(); CloseDialog(); }
            return; // other keys move the focus between the dialog's buttons
        }
        GetViewport().SetInputAsHandled();
        if (k.Keycode == Key.Escape) { CloseDialog(); return; }
        Key code = k.Keycode != Key.None ? k.Keycode : k.PhysicalKeycode;
        string name = code == Key.KpEnter ? "Enter" : code.ToString();
        if ((k.CtrlPressed || k.MetaPressed) && code is not (Key.Ctrl or Key.Meta)) name = "Ctrl"; // a chord is not a key
        HandleCaptured(name);
    }

    /// <summary>What the page does with a key name pressed while the capture dialog is open (also called by the screenshot and test drivers).</summary>
    public void HandleCaptured(string key)
    {
        var slot = _target;
        var a = InputActions.Get(slot.ActionId);
        string me = SlotName(a, slot.Slot);
        var result = Editor.Preview(slot.ActionId, slot.Slot, key);
        switch (result.Kind)
        {
            case AssignKind.Ok:
                Editor.Assign(slot.ActionId, slot.Slot, key);
                SetStatus(Loc.T("controls.assigned", me, CapText(key)));
                CloseDialog();
                break;
            case AssignKind.NoChange:
                CloseDialog();
                break;
            case AssignKind.Reserved:
                Notice(Loc.T("controls.reserved.title"), Loc.T("controls.reserved.body", CapText(key)));
                break;
            case AssignKind.Conflict:
                ShowConflict(slot, key, result, me);
                break;
            default:
                Notice(Loc.T("controls.invalid.title"), Loc.T("controls.invalid.body"));
                break;
        }
    }

    private void Notice(string title, string body) =>
        ShowDialog(Mode.Dialog, title, body, (Loc.T("controls.retry"), () => BeginCapture(_target)), (Loc.T("controls.cancelBtn"), CloseDialog));

    private void ShowConflict(KeySlot slot, string key, AssignResult result, string me)
    {
        string cap = CapText(key);
        string Describe(KeySlot s) => SlotName(InputActions.Get(s.ActionId), s.Slot);
        if (result.Conflicts.Count > 1)
        {
            Notice(Loc.T("controls.conflict.title"), Loc.T("controls.conflict.several", cap, string.Join(", ", result.Conflicts.Select(Describe))));
            return;
        }
        var other = result.Conflicts[0];
        string where = ContextText(InputActions.Get(other.ActionId));
        if (!result.CanSwap)
        {
            Notice(Loc.T("controls.conflict.title"), Loc.T("controls.conflict.noSwap", cap, Describe(other), where));
            return;
        }
        string mine = CapText(Editor.KeyAt(slot.ActionId, slot.Slot));
        ShowDialog(Mode.Dialog, Loc.T("controls.conflict.title"), Loc.T("controls.conflict.swap", cap, Describe(other), where, me, mine),
            (Loc.T("controls.swapBtn"), () =>
            {
                Editor.Swap(slot.ActionId, slot.Slot, key);
                SetStatus(Loc.T("controls.assigned", me, cap));
                CloseDialog();
            }),
            (Loc.T("controls.cancelBtn"), CloseDialog));
    }
}
