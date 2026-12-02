using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The tab strip of the ship computer: one small icon button per tab, each with the key that opens it drawn as a key cap on its corner, and a
/// close button that carries the computer key. The name of a tab, its key and the reason a tab is off are the tooltip. It only reports clicks;
/// <see cref="Play"/> decides what each tab shows. Every size of the strip is a constant in <see cref="Metrics"/>, so making it smaller later
/// is one edit. <see cref="ComputerLayout"/> centres the strip over the page of the computer.
/// </summary>
public partial class ShipComputerBar : PanelContainer
{
    /// <summary>The sizes of the strip, in one place. Change <see cref="Button"/> to shrink or grow the whole strip.</summary>
    public static class Metrics
    {
        /// <summary>The side of a tab button (they are square).</summary>
        public const float Button = 42f;
        /// <summary>The icon inside a tab button.</summary>
        public const int Icon = 24;
        /// <summary>The font size of the key cap on a button's corner.</summary>
        public const int CapFont = 11;
        /// <summary>Space between the buttons.</summary>
        public const float Gap = 5f;
        /// <summary>Space between the buttons and the edge of the strip.</summary>
        public const float Pad = 5f;
        /// <summary>The space the border takes on each side.</summary>
        public const float Border = 1f;
    }

    /// <summary>The height of the strip; the pages under it start below this.</summary>
    public const float Height = Metrics.Button + 2f * (Metrics.Pad + Metrics.Border);

    /// <summary>The width of the strip: every tab, the close button, the gaps and the margins.</summary>
    public static float StripWidth => (ShipComputerTabs.All.Count + 1) * Metrics.Button + ShipComputerTabs.All.Count * Metrics.Gap + 2f * (Metrics.Pad + Metrics.Border);

    public event Action<ComputerTab>? TabChosen;
    public event Action? CloseRequested;

    private readonly Dictionary<ComputerTab, Button> _buttons = new();
    private Button _close = null!;
    private string _signature = "";

    public override void _Ready()
    {
        Theme = UiTheme.Create();
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Solid, UiTheme.EdgeStrong, 8, Metrics.Pad));
        MouseFilter = MouseFilterEnum.Stop;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", (int)Metrics.Gap);
        AddChild(row);
        foreach (var tab in ShipComputerTabs.All)
        {
            var t = tab;
            var b = IconButton(() => TabChosen?.Invoke(t));
            b.ToggleMode = true;
            b.Name = "Tab" + t;
            _buttons[t] = b;
            row.AddChild(b);
        }
        _close = IconButton(() => CloseRequested?.Invoke());
        _close.Name = "CloseComputer";
        _close.Icon = Icons.Get("tool:close", Metrics.Icon);
        row.AddChild(_close);
        CustomMinimumSize = new Vector2(StripWidth, Height);
    }

    /// <summary>A square button with a centred icon; its key cap is added by <see cref="Cap"/>.</summary>
    private static Button IconButton(Action pressed)
    {
        var b = UiKit.Button("", pressed, 12);
        b.ExpandIcon = false;
        b.IconAlignment = HorizontalAlignment.Center;
        b.VerticalIconAlignment = VerticalAlignment.Center;
        b.FocusMode = FocusModeEnum.None; // a key (or a click) changes tab; the pages keep the keyboard focus
        b.CustomMinimumSize = new Vector2(Metrics.Button, Metrics.Button);
        b.AddThemeConstantOverride("icon_max_width", Metrics.Icon);
        b.AddThemeColorOverride("icon_normal_color", UiTheme.Muted);
        b.AddThemeColorOverride("icon_pressed_color", Colors.White);
        b.AddThemeColorOverride("icon_hover_color", Colors.White);
        b.AddThemeColorOverride("icon_hover_pressed_color", Colors.White);
        b.AddThemeColorOverride("icon_disabled_color", new Color(0.4f, 0.43f, 0.5f));
        return b;
    }

    /// <summary>Sets (or replaces) the key cap on the bottom right corner of a button.</summary>
    private static void SetCap(Button b, string text, KeyCapLook look)
    {
        if (b.GetNodeOrNull("KeyCap") is { } old) { b.RemoveChild(old); old.QueueFree(); }
        var cap = KeyCaps.Make(text, Metrics.CapFont, look, padX: 3f, padY: 0f, minWidth: Metrics.CapFont);
        cap.Name = "KeyCap";
        cap.SetAnchorsPreset(LayoutPreset.BottomRight);
        cap.GrowHorizontal = GrowDirection.Begin;
        cap.GrowVertical = GrowDirection.Begin;
        cap.OffsetRight = -1f;
        cap.OffsetBottom = -1f;
        b.AddChild(cap);
    }

    /// <summary>Puts the strip with its top left corner at <paramref name="position"/> (<see cref="ComputerLayout"/> centres it over the page) and refreshes the buttons (the active tab, the tabs that are off, the keys, the language).</summary>
    public void Set(Vector2 position, ComputerTab? active, ComputerAvailability availability)
    {
        if (_close is null) return;
        string keys = string.Join(",", ShipComputerTabs.All.Select(ShipComputerTabs.KeyCap));
        string sig = $"{active}|{availability}|{Loc.Lang}|{keys}|{InputActions.PrimaryCap("computer")}";
        Position = position;
        if (sig == _signature) return;
        _signature = sig;
        foreach (var tab in ShipComputerTabs.All)
        {
            var b = _buttons[tab];
            string name = Loc.T(ShipComputerTabs.NameKey(tab));
            string cap = ShipComputerTabs.KeyCap(tab);
            bool on = availability.Has(tab);
            b.Icon = Icons.Get(ShipComputerTabs.Icon(tab), Metrics.Icon);
            b.Disabled = !on;
            b.SetPressedNoSignal(active == tab);
            b.TooltipText = name + "   [" + cap + "]   " + Loc.T("computer.tab.number", (int)tab + 1) + (ShipComputerTabs.WhyOff(tab, availability) is { } why ? "\n" + Loc.T(why) : "");
            SetCap(b, cap, !on ? KeyCapLook.Disabled : active == tab ? KeyCapLook.Active : KeyCapLook.Normal);
        }
        string tabKey = InputActions.PrimaryCap("computer");
        _close.TooltipText = Loc.T("computer.close") + "   [" + tabKey + "]";
        SetCap(_close, tabKey, KeyCapLook.Info);
        CustomMinimumSize = new Vector2(StripWidth, Height);
        ResetSize();
        Size = new Vector2(StripWidth, Height);
    }
}
