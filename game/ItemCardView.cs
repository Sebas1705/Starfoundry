using System;
using System.Linq;
using Godot;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The hover card of an item (ADR 0065): the item's own model turning slowly on top (<see cref="ItemPreview"/>, its own small world), the title in the display face
/// with a category chip, then one row per fact (label dim on the left, value in the mono number font on the right, a dimmer detail under it) and a thin bar for the
/// share of the hold. The text comes from the engine-free <see cref="ItemCards"/>; this node only draws it. It never takes the mouse and rebuilds only when the card changes.
/// </summary>
public partial class ItemCardView : PanelContainer
{
    private const int Width = 252;
    private readonly VBoxContainer _body = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly ItemPreview _preview = new(128);
    private string _signature = "";

    /// <param name="framed">True for the card the world shows by itself; false for the body of a tooltip popup, which has its own frame.</param>
    public ItemCardView(bool framed = true)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 20;
        if (framed)
        {
            var box = UiTheme.Card(UiTheme.EdgeStrong, 10f);
            box.BgColor = new Color(0.04f, 0.06f, 0.10f, 0.94f); // near opaque: the world behind must not fight the numbers
            AddThemeStyleboxOverride("panel", box);
        }
        else AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        CustomMinimumSize = new Vector2(Width, 0);
        _body.AddThemeConstantOverride("separation", 4);
        AddChild(_body);
        Visible = false;
    }

    /// <summary>Shows the card (rebuilds it only when its content changed).</summary>
    public void Set(ItemCard card)
    {
        string sig = Loc.Lang + "|" + card.ItemId + "|" + card.Title + "|" + card.Hint + "|" + string.Join(";", card.Rows.Select(r => r.Label + "/" + r.Value + "/" + r.Detail + "/" + r.Fraction)) + "|" + string.Join(";", card.Notes ?? Array.Empty<string>());
        if (sig == _signature) return;
        _signature = sig;
        if (_preview.GetParent() is { } oldParent) oldParent.RemoveChild(_preview); // the preview lives on across rebuilds
        foreach (var child in _body.GetChildren()) { _body.RemoveChild(child); child.QueueFree(); }

        // the model: centred on a soft round plate
        _preview.Show(card.ItemId);
        var stage = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        var plate = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0.08f, 0.11f, 0.18f, 0.9f), UiTheme.Edge with { A = 0.25f }, 8, 4f));
        plate.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stage.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stage.AddChild(_preview);
        plate.AddChild(stage);
        _body.AddChild(plate);

        // title and category chip
        var title = UiKit.Text(UiTheme.Heading + 2, UiTheme.Text);
        title.Text = card.Title;
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.AddChild(title);
        var chip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        var chipBox = UiTheme.Box(new Color(0.12f, 0.17f, 0.27f, 0.95f), UiTheme.Edge, 9, 2f);
        chipBox.ContentMarginLeft = chipBox.ContentMarginRight = 9f;
        chip.AddThemeStyleboxOverride("panel", chipBox);
        var chipText = UiKit.Text(UiTheme.Caption, UiTheme.Muted);
        chipText.Text = card.Category.ToUpperInvariant();
        chip.AddChild(chipText);
        _body.AddChild(chip);
        _body.AddChild(UiTheme.Rule());

        // the rows
        foreach (var row in card.Rows)
        {
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", 8);
            var label = UiKit.Text(UiTheme.Small, UiTheme.Muted);
            label.Text = row.Label;
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AddChild(label);
            var value = UiFonts.Num(UiKit.Text(UiTheme.Body, UiTheme.Text));
            value.Text = row.Value;
            value.HorizontalAlignment = HorizontalAlignment.Right;
            line.AddChild(value);
            _body.AddChild(line);
            if (row.Fraction is { } f)
            {
                var bar = new ProgressBar { MinValue = 0, MaxValue = 1, Value = f, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore };
                bar.AddThemeStyleboxOverride("fill", UiTheme.Box(f >= 0.9f ? UiTheme.Warn : UiTheme.Accent, null, 3, 0f));
                _body.AddChild(bar);
            }
            if (row.Detail is { Length: > 0 } detail)
            {
                var d = UiFonts.Num(UiKit.Text(UiTheme.Caption, UiTheme.Dim));
                d.Text = detail;
                d.HorizontalAlignment = HorizontalAlignment.Right;
                d.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                d.CustomMinimumSize = new Vector2(Width - 28, 0);
                _body.AddChild(d);
            }
        }
        if (card.Notes is { Count: > 0 } notes)
        {
            _body.AddChild(UiTheme.Rule());
            foreach (var note in notes)
            {
                var n = UiKit.Text(UiTheme.Caption, UiTheme.Dim);
                n.Text = note;
                n.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                n.CustomMinimumSize = new Vector2(Width - 28, 0);
                _body.AddChild(n);
            }
        }
        if (card.Hint is { Length: > 0 } hint)
        {
            _body.AddChild(UiTheme.Rule());
            var h = UiKit.Text(UiTheme.Small, UiTheme.Gold);
            h.Text = hint;
            h.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _body.AddChild(h);
        }
        ResetSize();
    }

    /// <summary>Puts the card beside <paramref name="anchor"/> (the crosshair) so that it stays inside a screen of <paramref name="screen"/>.</summary>
    public void PlaceBeside(Vector2 anchor, Vector2 screen)
    {
        ResetSize();
        var size = GetCombinedMinimumSize();
        var (x, y) = ItemCards.Place(anchor.X, anchor.Y, size.X, size.Y, screen.X, screen.Y);
        Position = new Vector2(x, y);
    }
}
