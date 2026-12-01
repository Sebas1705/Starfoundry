using System;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>What an item slot, price or list entry asks of its hover card: where it is shown (<see cref="Scope"/>), the quantity, the capacity of its container in items, how many the hold has (for a price) and an optional extra note line.</summary>
public readonly record struct ItemCardSpec(CardScope Scope, int Count = 0, int Capacity = 0, int Have = -1, string? Note = null);

/// <summary>
/// The one path every item hover goes through (ADR 0065): a slot of an inventory, a price in a menu, an amount in a recipe asks for its card here, and the answer is the
/// same <see cref="ItemCardView"/> the hold piles and ground stacks show, with the rows that fit where it was asked. The game binds the content and the world once; with
/// nothing bound (the main menu, the gallery) the callers fall back to their plain text tooltip. The card is the body of Godot's own tooltip popup, so it never takes the
/// mouse, appears after the usual hover delay and is kept inside the window by the engine.
/// </summary>
public static class ItemCardTip
{
    private static ContentDb? _content;
    private static Func<BeltNetwork>? _net;
    private static Func<int>? _player;

    /// <summary>Gives the cards the content and the world they read (the stack sizes, the capacity of the hold, the fuel burn).</summary>
    public static void Bind(ContentDb content, Func<BeltNetwork> net, Func<int> player)
    {
        _content = content;
        _net = net;
        _player = player;
    }

    public static bool Bound => _content is not null && _net is not null;

    /// <summary>The content id behind an item icon id ("item:core:iron_ore" is "core:iron_ore"), or null when the icon is not an item's.</summary>
    public static string? ItemOfIcon(string iconId) => iconId.StartsWith("item:", StringComparison.Ordinal) ? iconId[5..] : null;

    /// <summary>The card of an item of this content id, or null when nothing is bound or the id is unknown.</summary>
    public static ItemCard? Card(string itemId, ItemCardSpec spec)
    {
        if (_content is null || _net is null || itemId.Length == 0) return null;
        int item = IndexOf(itemId);
        if (item < 0) return null;
        var net = _net();
        int burn = net.BurnInterval(ModuleKind.Reactor);
        var notes = InventoryView.CardNotes(_content, item, burn);
        if (spec.Note is { Length: > 0 } extra) notes.Insert(0, extra);
        int capacity = spec.Scope == CardScope.Hold && spec.Capacity <= 0 ? net.HoldCapacity(_player?.Invoke() ?? 0) : spec.Capacity;
        return ItemCards.ForScope(itemId, spec.Scope, spec.Count, _content.StackSizeOf(item), capacity, spec.Have, net.MassHold, null, notes);
    }

    /// <summary>The tooltip body for an item: its card, drawn without its own frame (the tooltip popup has one). Null when there is no card to show.</summary>
    public static Control? View(string itemId, ItemCardSpec spec)
    {
        if (Card(itemId, spec) is not { } card) return null;
        return View(card);
    }

    /// <summary>The tooltip body of a ready card.</summary>
    public static Control View(ItemCard card)
    {
        var view = new ItemCardView(framed: false);
        view.Set(card);
        view.Visible = true;
        return view;
    }

    /// <summary>The tooltip body for the item behind an icon id, or null for a thing that is not an item (the caller keeps its text tooltip).</summary>
    public static Control? ViewForIcon(string iconId, ItemCardSpec? spec) =>
        ItemOfIcon(iconId) is { } id && spec is { } s ? View(id, s) : null;

    /// <summary>A short hand for lists of recipe or price stacks: the hold's count of an item (0 when nothing is bound).</summary>
    public static int HoldCountOf(string itemId)
    {
        if (_content is null || _net is null) return 0;
        int item = IndexOf(itemId);
        return item < 0 ? 0 : _net().HoldCount(_player?.Invoke() ?? 0, item);
    }

    private static int IndexOf(string itemId)
    {
        foreach (var item in _content!.Items) if (item.Id == itemId) return item.Index;
        return -1;
    }
}
