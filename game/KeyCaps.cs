using Godot;

namespace Starfoundry.Game;

/// <summary>How a key cap is painted: the default blue cap, a lit one (the action is on or chosen), a muted one (information or an unavailable action) and an alert.</summary>
public enum KeyCapLook { Normal, Active, Info, Disabled, Alert, Custom }

/// <summary>
/// The key cap of the whole interface: a small rounded box with a thicker lower edge (the side of a key) around the key's name in the mono
/// font. The key panel, the ship computer's tab buttons and the controls page all draw their caps here, so they look alike.
/// </summary>
public static class KeyCaps
{
    private static readonly Color Gold = new(1f, 0.9f, 0.5f);
    private static readonly Color Dim = new(0.5f, 0.53f, 0.6f);

    public static (Color Bg, Color Edge, Color Fg) Colours(KeyCapLook look) => look switch
    {
        KeyCapLook.Active => (new Color(0.5f, 0.38f, 0.1f, 0.95f), new Color(1f, 0.85f, 0.4f), Gold),
        KeyCapLook.Alert => (new Color(0.45f, 0.12f, 0.1f, 0.95f), new Color(1f, 0.45f, 0.4f), new Color(1f, 0.85f, 0.8f)),
        KeyCapLook.Disabled => (new Color(0.1f, 0.12f, 0.17f, 0.9f), new Color(0.3f, 0.34f, 0.44f), Dim),
        KeyCapLook.Info => (new Color(0.1f, 0.13f, 0.2f, 0.9f), new Color(0.32f, 0.4f, 0.55f), new Color(0.8f, 0.86f, 0.96f)),
        KeyCapLook.Custom => (new Color(0.13f, 0.16f, 0.24f, 0.97f), new Color(1f, 0.85f, 0.4f, 0.9f), Gold),
        _ => (new Color(0.16f, 0.22f, 0.34f, 0.97f), new Color(0.55f, 0.68f, 0.92f), Colors.White),
    };

    /// <summary>The box of a cap. <paramref name="padX"/> and <paramref name="padY"/> are the space between the text and the edge.</summary>
    public static StyleBoxFlat Box(KeyCapLook look, float padX = 6f, float padY = 1f, int radius = 4)
    {
        var (bg, edge, _) = Colours(look);
        var box = UiKit.Box(bg, edge, radius, 0f);
        box.ContentMarginLeft = box.ContentMarginRight = padX;
        box.ContentMarginTop = box.ContentMarginBottom = padY;
        box.BorderWidthBottom = 2; // a thicker lower edge reads as the side of a key
        return box;
    }

    /// <summary>A cap around <paramref name="text"/>. A single character gets a minimum width so the letter caps line up.</summary>
    public static PanelContainer Make(string text, int fontSize, KeyCapLook look = KeyCapLook.Normal, float padX = 6f, float padY = 1f, float minWidth = 0f)
    {
        var cap = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        cap.AddThemeStyleboxOverride("panel", Box(look, padX, padY));
        var label = UiKit.Text(fontSize, Colours(look).Fg);
        UiFonts.Num(label); // key names are data: the mono font keeps "F11", "PgUp" and "I" the same width in every row
        label.Text = text;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.CustomMinimumSize = new Vector2(minWidth > 0f ? minWidth : text.Length <= 1 ? fontSize : 0f, 0f);
        cap.AddChild(label);
        return cap;
    }

    /// <summary>Paints a button as a key cap (the controls page: click it, then press the new key): the cap look at rest, lighter on hover, blue while pressed.</summary>
    public static void StyleButton(Button b, KeyCapLook look, int fontSize, float padX = 10f, float padY = 3f)
    {
        var (_, _, fg) = Colours(look);
        b.AddThemeStyleboxOverride("normal", Box(look, padX, padY, 5));
        var hover = Box(look, padX, padY, 5);
        hover.BgColor = hover.BgColor.Lightened(0.18f);
        hover.BorderColor = UiTheme.Accent;
        b.AddThemeStyleboxOverride("hover", hover);
        var pressed = Box(KeyCapLook.Normal, padX, padY, 5);
        pressed.BgColor = new Color(0.15f, 0.34f, 0.58f, 0.98f);
        pressed.BorderColor = UiTheme.Accent;
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("hover_pressed", pressed);
        b.AddThemeStyleboxOverride("focus", UiTheme.FocusRing());
        b.AddThemeStyleboxOverride("disabled", Box(KeyCapLook.Disabled, padX, padY, 5));
        b.AddThemeColorOverride("font_color", fg);
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        UiFonts.Num(b);
    }
}
