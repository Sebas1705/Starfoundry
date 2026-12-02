using System;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The ship computer (Tab): one large panel in the middle of the screen (<see cref="ComputerLayout"/>) with a tab strip (map, research, inventory, build, info, designer, settings, systems). The
/// tabs reuse the panels that already existed, laid out in the page under the strip; this file owns which tab is open, the direct keys
/// (B, I, M), the two small pages that are new (Systems) or embedded (Settings), and the frame layout. The simulation keeps running while
/// it is open; the mouse is free while it is.
/// </summary>
public partial class Play
{
    private ComputerTab? _computerTab;
    private ShipComputerBar _computerBar = null!;
    private MenuScreen _settingsPage = null!;
    private PanelContainer _systemsPage = null!;
    private Label _sysDeposit = null!, _sysSpeed = null!, _sysAssist = null!;
    private Button _sysDrones = null!, _sysPause = null!;
    private readonly Button[] _sysScreens = new Button[3];
    private BoxContainer _sysColumns = null!;
    private ColorRect _computerDim = null!;
    private PanelContainer _computerBack = null!; // the backing of the tabs whose content is HUD cards (info, map)
    private int _computerFrame;
    private readonly System.Collections.Generic.List<(Control Node, string Key)> _sysStatic = new(); // labels and buttons with fixed text, re-read when the language changes

    private bool ComputerOpen => _computerTab is not null;

    private ComputerAvailability ComputerAvail => new(Net.Galaxy is not null, ShipyardDocked || DockedOwnStation >= 0 || _uiAudit);

    // ---- building -----------------------------------------------------------------------------------------------

    private void BuildComputer()
    {
        // The world behind the computer is dimmed so the page is the focus; the HUD stays on top of the dimming and readable around the page.
        _computerDim = new ColorRect { Color = new Color(0.01f, 0.02f, 0.05f, 0.5f), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Name = "ComputerDim" };
        _computerDim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _uiRoot.AddChild(_computerDim);
        _uiRoot.MoveChild(_computerDim, 0);
        _computerBack = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop, Name = "ComputerBack" };
        _computerBack.AddThemeStyleboxOverride("panel", UiTheme.Dock());
        _uiRoot.AddChild(_computerBack);

        _computerBar = new ShipComputerBar { Visible = false, Name = "ShipComputerBar" };
        _computerBar.TabChosen += SwitchComputerTab;
        _computerBar.CloseRequested += CloseComputer;
        _uiRoot.AddChild(_computerBar);

        _settingsPage = new MenuScreen("settings.title", dim: false) { Embedded = true, Visible = false, Name = "ComputerSettings" };
        _uiRoot.AddChild(_settingsPage);
        _settingsPage.Open(MenuScreen.Page.Settings);
        _settingsPage.Visible = false;

        BuildSystemsPage();
    }

    private static Label PageLabel(int size, Color? colour = null)
    {
        var l = UiKit.Text(size, colour ?? UiTheme.Text);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return l;
    }

    private void BuildSystemsPage()
    {
        _systemsPage = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop, Name = "ComputerSystems" };
        _systemsPage.AddThemeStyleboxOverride("panel", UiTheme.Dock());
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        // Two columns when the page is wide (the sections sit side by side and nothing scrolls), one when it is narrow.
        _sysColumns = new BoxContainer { Vertical = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _sysColumns.AddThemeConstantOverride("separation", 28);
        scroll.AddChild(_sysColumns);
        _systemsPage.AddChild(scroll);
        _uiRoot.AddChild(_systemsPage);

        VBoxContainer Column()
        {
            var c = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            c.AddThemeConstantOverride("separation", 10);
            _sysColumns.AddChild(c);
            return c;
        }
        Label Title(string key) { var t = PageLabel(UiTheme.Title - 2, UiTheme.Gold); t.Text = Loc.T(key); t.Name = key; _sysStatic.Add((t, key)); return t; }
        Button Big(string text, Action pressed) { var b = UiKit.Button(text, pressed, SysFont); b.CustomMinimumSize = new Vector2(0, 46); return b; }

        var left = Column();
        var right = Column();

        left.AddChild(Title("computer.systems.drones"));
        _sysDeposit = PageLabel(SysFont - 1, UiTheme.Muted);
        left.AddChild(_sysDeposit);
        _sysDrones = Big("", AssignDronesKey);
        _sysDrones.Name = "DronesButton";
        left.AddChild(_sysDrones);

        left.AddChild(UiTheme.Rule(UiTheme.Accent, 0.3f));
        left.AddChild(Title("computer.systems.displays"));
        for (int i = 0; i < 3; i++)
        {
            var screen = (CockpitScreen)i;
            var b = Big("", () => { CloseComputer(); SetFocus(screen); });
            b.Alignment = HorizontalAlignment.Left;
            b.Name = "Display" + screen;
            _sysScreens[i] = b;
            left.AddChild(b);
        }

        right.AddChild(Title("computer.systems.time"));
        _sysSpeed = PageLabel(SysFont);
        right.AddChild(_sysSpeed);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var slower = Big("", () => _speed = Math.Max(1, _speed - 1));
        var faster = Big("", () => _speed = Math.Min(10, _speed + 1));
        _sysStatic.Add((slower, "computer.systems.slower")); _sysStatic.Add((faster, "computer.systems.faster"));
        _sysPause = Big("", () => _paused = !_paused);
        slower.Name = "SlowerButton"; faster.Name = "FasterButton"; _sysPause.Name = "PauseButton";
        foreach (var b in new[] { slower, faster, _sysPause }) { b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; row.AddChild(b); }
        right.AddChild(row);

        right.AddChild(UiTheme.Rule(UiTheme.Accent, 0.3f));
        _sysAssist = PageLabel(SysFont);
        right.AddChild(_sysAssist);
        var assist = Big("", ToggleFlightAssist);
        assist.Name = "AssistButton";
        _sysStatic.Add((assist, "computer.systems.assistToggle"));
        right.AddChild(assist);
        var dump = Big("", DumpSpareOre);
        dump.Name = "DumpButton";
        _sysStatic.Add((dump, "computer.systems.dump"));
        right.AddChild(dump);
    }

    /// <summary>The text size of the systems page: larger than the HUD, since the page is the focus while it is open.</summary>
    private const int SysFont = 18;

    /// <summary>Per tick of the page: the texts that follow the world and the language.</summary>
    private void RefreshSystemsPage()
    {
        foreach (var (node, key) in _sysStatic)
        {
            if (node is Label l) l.Text = Loc.T(key);
            else if (node is Button b) { b.Text = Loc.T(key); if (key == "computer.systems.dump") b.TooltipText = Loc.T("computer.systems.dumpTip"); }
        }
        int bay = _structuresOn && Net.HasPlayer(Player) ? DroneStructure() : -1;
        int deposit = DepositUsable(_selectedDeposit) ? _selectedDeposit : -1;
        _sysDeposit.Text = deposit >= 0 ? Loc.T("computer.systems.deposit", ItemName(Net.DepositItem(deposit))) : Loc.T("computer.systems.depositNone");
        bool assigned = bay >= 0 && Net.AssignedDeposit(bay) >= 0;
        _sysDrones.Text = bay < 0 ? Loc.T("computer.systems.dronesNone") : assigned && (deposit < 0 || deposit == Net.AssignedDeposit(bay)) ? Loc.T("computer.systems.dronesStop") : Loc.T("computer.systems.dronesAssign");
        _sysDrones.Disabled = bay < 0;
        for (int i = 0; i < 3; i++)
        {
            var screen = (CockpitScreen)i;
            bool has = ConsoleReady && _cockpit is not null;
            string page = has ? Loc.T("cp.page." + _cockpit!.Pages.PageOn(screen).ToString().ToLowerInvariant()) : "";
            _sysScreens[i].Text = has ? Loc.T("computer.systems.focus", Loc.T("computer.screen." + screen.ToString().ToLowerInvariant()), page) : Loc.T("computer.systems.displaysNone");
            _sysScreens[i].Disabled = !has;
        }
        _sysSpeed.Text = Loc.T("computer.systems.speed", _speed);
        _sysPause.Text = _paused ? Loc.T("computer.systems.resume") : Loc.T("computer.systems.pause");
        _sysAssist.Text = Loc.T("computer.systems.assist", Loc.T(FlightAssistOn ? "computer.on" : "computer.off"));
    }

    // ---- opening, switching and closing ---------------------------------------------------------------------------

    /// <summary>Opens the computer on a tab, or switches to it when it is already open.</summary>
    private void OpenComputer(ComputerTab tab)
    {
        if (_demo || PauseOpen || SavesOpen || EndOpen || StoryOpen || _computerBar is null) return;
        if (!ComputerAvail.Has(tab))
        {
            Toast(Loc.T(ShipComputerTabs.WhyOff(tab, ComputerAvail)!), 4.0);
            return;
        }
        var old = _computerTab;
        if (old is { } was) HideComputerContent(was);
        else
        {
            _beltAnchor = null;
            _dragStart = null;
            _selMachine = -1;
        }
        _computerTab = tab;
        _helpOpen = false;
        if (tab is ComputerTab.Info or ComputerTab.Map)
        {
            // The cards of these two tabs are HUD nodes: they are drawn over the backing of the page, in this order.
            _uiRoot.MoveChild(_computerBack, -1);
            foreach (Control card in new Control[] { _statusPanel, _objectivesPanel, _map, _mapList, _btnJump }) _uiRoot.MoveChild(card, -1);
        }
        _uiRoot.MoveChild(_computerBar, -1);
        ShowComputerContent(tab);
    }

    private void SwitchComputerTab(ComputerTab tab) => OpenComputer(tab);

    private void CloseComputer()
    {
        if (_computerTab is not { } tab) return;
        HideComputerContent(tab);
        _computerTab = null;
        _computerBar.Visible = false;
        _computerDim.Visible = false;
        _computerBack.Visible = false;
        _wantCapture = true; // the mouse goes back to the view
    }

    private void ToggleComputer()
    {
        if (ComputerOpen) CloseComputer();
        else OpenComputer(ComputerAvail.Has(_lastComputerTab) ? _lastComputerTab : ComputerTab.Research);
    }

    private ComputerTab _lastComputerTab = ComputerTab.Research;

    /// <summary>A direct key (B, I, M) or a button: that tab, or closes the computer when it is already showing.</summary>
    private void ToggleComputerTab(ComputerTab tab)
    {
        if (_computerTab == tab) CloseComputer();
        else
        {
            OpenComputer(tab);
            if (tab == ComputerTab.Build) NoteBuildAboard();
        }
    }

    private static void HideNow(Control? c)
    {
        if (c is null) return;
        UiFx.Cancel(c);
        c.Visible = false;
    }

    private void HideComputerContent(ComputerTab tab)
    {
        _lastComputerTab = tab;
        switch (tab)
        {
            case ComputerTab.Map: _mapOpen = false; break;
            case ComputerTab.Research: HideNow(_researchPanel); break;
            case ComputerTab.Inventory: _inventory?.Close(); break;
            case ComputerTab.Build: HideNow(_buildMenu); break;
            case ComputerTab.Info: _detailsOpen = false; break;
            case ComputerTab.Designer: HideNow(_designer); break;
            case ComputerTab.Settings: _settingsPage.Visible = false; break;
            case ComputerTab.Systems: _systemsPage.Visible = false; break;
        }
    }

    private void ShowComputerContent(ComputerTab tab)
    {
        switch (tab)
        {
            case ComputerTab.Map: _mapOpen = true; break;
            case ComputerTab.Research: _researchPanel?.Open(); break;
            case ComputerTab.Inventory:
                if (_inventory is not null)
                {
                    var (target, machine) = InventoryAimTarget();
                    _inventory.Open(target, machine);
                }
                break;
            case ComputerTab.Build: _buildMenu?.Open(_tool == ToolMode.Build ? CategoryOfSelection() : null); break;
            case ComputerTab.Info: _detailsOpen = true; break;
            case ComputerTab.Designer:
                if (_blueprint is not null && UseBlueprintEditor) { CallDeferred(nameof(OpenBlueprintFromComputer)); break; } // the 3D plan takes over
                if (_designer is not null)
                {
                    SetLaser(false);
                    _designer.TopInset = DesignerTopInset();
                    _designer.Open();
                }
                break;
            case ComputerTab.Settings: _settingsPage.Open(MenuScreen.Page.Settings); break;
            case ComputerTab.Systems: _systemsPage.Visible = true; RefreshSystemsPage(); break;
        }
    }

    /// <summary>Opens the inventory tab on a given container (a reactor or a machine the crosshair is on).</summary>
    private void OpenInventoryOn(ContainerRef target, int machine = -1)
    {
        if (_inventory is null) return;
        OpenComputer(ComputerTab.Inventory);
        _inventory.Open(target, machine);
    }

    // ---- per frame ------------------------------------------------------------------------------------------------

    private const float InfoPad = 16f, CardChrome = 28f;

    /// <summary>On the info tab, the widths of the status text and of the steps card, so the two sit side by side in the page; null on every other tab.</summary>
    private (float Status, float Steps)? InfoPageWidths(Vector2 size)
    {
        if (_computerTab != ComputerTab.Info) return null;
        float pageW = DockRect(size).Size.X;
        float steps = Math.Clamp(pageW * 0.36f, 300f, 640f);
        float status = Math.Clamp(pageW - steps - 3f * InfoPad - 2f * CardChrome, 240f, 1000f);
        return (status, steps);
    }

    private const int InfoFont = 17, InfoFontMin = 12;
    private int _infoStatusFont = InfoFont;

    /// <summary>A long status block (a big station, a long language) steps its text down until the card ends inside the page instead of running under it.</summary>
    private void FitInfoStatus(Rect2 page, float width)
    {
        // The title and the gauges around the text, summed from the siblings: the card's own size lags a frame behind a new text size.
        var box = (Control)_statusLabel.GetParent();
        float rest = _statusPanel.GetThemeStylebox("panel").GetMinimumSize().Y;
        foreach (var child in box.GetChildren())
            if (child is Control { Visible: true } c && c != _statusLabel) rest += c.GetCombinedMinimumSize().Y + box.GetThemeConstant("separation");
        float room = page.Size.Y - 2f * InfoPad - rest;
        var font = _statusLabel.GetThemeFont("font");
        float spacing = _statusLabel.GetThemeConstant("line_spacing");
        int size = InfoFont;
        for (; size > InfoFontMin; size--)
        {
            float height = font.GetMultilineStringSize(_statusLabel.Text, HorizontalAlignment.Left, width, size).Y;
            float lines = MathF.Round(height / font.GetHeight(size));
            if (height + Math.Max(0f, lines - 1f) * spacing <= room) break;
        }
        _infoStatusFont = size;
    }

    /// <summary>The info and map tabs read bigger than the HUD cards they reuse: the page is the focus while it is open.</summary>
    private void SetInfoTextSize(bool big)
    {
        foreach (var l in new[] { _objectivesText, _goalLabel }) l.AddThemeFontSizeOverride("font_size", big ? InfoFont : 14);
        _statusLabel.AddThemeFontSizeOverride("font_size", big ? _infoStatusFont : 14);
        _mapList.AddThemeFontSizeOverride("font_size", ComputerOpen && _computerTab == ComputerTab.Map ? 16 : 10);
    }

    /// <summary>The cards of the info and map tabs inside the centred page; on the other tabs they keep their HUD place behind the page.</summary>
    private void LayoutComputerCards(Rect2 page, Vector2 objSize)
    {
        var size = GetViewport().GetVisibleRect().Size;
        if (_computerTab == ComputerTab.Info)
        {
            _statusPanel.Position = page.Position + new Vector2(InfoPad, InfoPad);
            _objectivesPanel.Position = new Vector2(page.End.X - objSize.X - InfoPad, page.Position.Y + InfoPad);
        }
        else _objectivesPanel.Position = new Vector2(size.X - objSize.X - 12f, 10f);
        if (_computerTab == ComputerTab.Map && _mapOpen && Net.Galaxy is not null)
        {
            _mapList.ResetSize();
            var listSize = _mapList.GetCombinedMinimumSize();
            var jumpSize = _btnJump.GetCombinedMinimumSize();
            float side = Math.Clamp(Math.Min(page.Size.Y - 2f * InfoPad, page.Size.X - listSize.X - 3f * InfoPad), 100f, 760f);
            _map.CustomMinimumSize = new Vector2(side, side);
            _map.Size = _map.CustomMinimumSize;
            _map.Position = page.Position + new Vector2(InfoPad, InfoPad);
            _mapList.Position = new Vector2(_map.Position.X + side + InfoPad, _map.Position.Y);
            _btnJump.Position = new Vector2(_mapList.Position.X, Math.Min(_mapList.Position.Y + listSize.Y + 10f, page.End.Y - jumpSize.Y - InfoPad));
        }
    }

    /// <summary>The designer takes the whole view under the strip.</summary>
    private float DesignerTopInset() => ComputerFrameFor(GetViewport().GetVisibleRect().Size).Strip.Bottom + 4f;

    /// <summary>Lays the strip, the dimming and the pages that are not panels of their own in the centred frame (<see cref="ComputerLayout"/>).</summary>
    private void UpdateComputer(Vector2 size)
    {
        if (_computerBar is null) return;
        bool open = ComputerOpen;
        _computerBar.Visible = open;
        if (!open) { _computerDim.Visible = false; _computerBack.Visible = false; return; }
        var frame = ComputerFrameFor(size);
        var page = DockRect(size);
        // The strip keeps one width and place whatever tab is open: tabs that move under the cursor when one is chosen make the next click land on another tab.
        _computerBar.Set(new Vector2(frame.Strip.X, frame.Strip.Y), _computerTab, ComputerAvail);
        _computerDim.Visible = _computerTab != ComputerTab.Designer;
        bool cards = _computerTab is ComputerTab.Info or ComputerTab.Map;
        _computerBack.Visible = cards;
        if (cards) { _computerBack.Position = page.Position; _computerBack.Size = page.Size; }
        if (_computerTab == ComputerTab.Settings) _settingsPage.Place(page);
        if (_computerTab == ComputerTab.Systems)
        {
            _systemsPage.Position = page.Position;
            _systemsPage.Size = page.Size;
            _sysColumns.Vertical = !ComputerLayout.SideBySide(page.Size.X);
            if (++_computerFrame % 6 == 0) RefreshSystemsPage();
        }
        if (_computerTab == ComputerTab.Designer && _designer is not null) _designer.TopInset = DesignerTopInset();
    }

    /// <summary>The wheel: the weapon group in flight, the build entries with a tool in hand.</summary>
    private void WheelStep(int step)
    {
        if (ComputerOpen || PanelOpen() || Standing && _tool != ToolMode.Build) return;
        if (_tool == ToolMode.Build)
        {
            int n = _palette.Count;
            for (int i = 1; i <= n; i++)
            {
                int index = ((_selected + step * i) % n + n) % n;
                if (_palette[index].IsModule || _palette[index].IsStation) continue;
                SelectBuild(index);
                return;
            }
            return;
        }
        ArsenalStep(step < 0 ? -1 : 1); // the wheel steps through the arsenal slots (inside the ship computer it zooms: WheelStep is not reached there)
    }
}
