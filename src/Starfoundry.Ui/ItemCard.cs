using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>One row of an item card: a label, a value (drawn in the mono number font), an optional dimmer detail and an optional 0..1 bar.</summary>
public readonly record struct CardRow(string Label, string Value, string? Detail = null, float? Fraction = null);

/// <summary>What the hover card of an item shows: the content id (for the 3D model), the title, the category chip, the rows, an optional action hint and optional dim note lines (fuel, what it is used for).</summary>
public sealed record ItemCard(string ItemId, string Title, string Category, IReadOnlyList<CardRow> Rows, string? Hint, IReadOnlyList<string>? Notes = null);

/// <summary>Where an item card is shown, which decides the rows that apply (ADR 0065): the hold shows its share of the hold, a stock its share of the stock, a price what is needed and what is held.</summary>
public enum CardScope
{
    /// <summary>The ship hold: quantity, stacks, masses and the share of the hold (the same card as a pile of the hold).</summary>
    Hold,
    /// <summary>The personal bag: quantity, stacks and masses (the bag has no capacity in lots).</summary>
    Bag,
    /// <summary>The stock of a station: quantity, stacks, masses and the share of the stock's capacity.</summary>
    Stock,
    /// <summary>The fuel slot of a reactor: quantity, stacks, masses and the share of the slot's capacity.</summary>
    Reactor,
    /// <summary>A machine buffer: quantity, stacks, masses and, when the buffer has a capacity, the share of it.</summary>
    Machine,
    /// <summary>A price or a recipe input: how many are needed, how many the hold has (when known) and the masses of the need.</summary>
    Need,
    /// <summary>A plain amount (a recipe output, a refund, a count in a list): the amount and its masses, with nothing to compare against.</summary>
    Amount,
    /// <summary>The item alone, with no count: stack size and unit mass.</summary>
    Plain,
}

/// <summary>
/// The hover card of an item in the hold or on the ground (ADR 0065). Engine-free: this builds the text (names, units of ADR 0052, shares of the hold) and the client
/// only draws it. The rows are the quantity held, how many stacks it takes, the mass of one and of all, and the share of the hold's capacity in lots and in mass.
/// </summary>
public static class ItemCards
{
    /// <summary>The most card rows (a guard for the layout tests).</summary>
    public const int MaxRows = 6;

    /// <summary>
    /// The card of <paramref name="count"/> items of <paramref name="itemId"/>. <paramref name="thisCell"/> is the part of them on the pile under the pointer when the
    /// hold spreads over several cargo cells (otherwise equal to <paramref name="count"/>). <paramref name="capacityLots"/> is the hold capacity in lots;
    /// <paramref name="massHold"/> says whether the hold is limited by mass (a lot of 25 kg) or by item count. <paramref name="wouldTake"/> turns the share row into
    /// "would take" (an item lying on the ground, not yet in the hold). <paramref name="hint"/> is an action line such as "F to pick up".
    /// </summary>
    public static ItemCard Build(string itemId, int count, int thisCell, int stackSize, int capacityLots, bool massHold, bool wouldTake = false, string? hint = null, IReadOnlyList<string>? notes = null)
    {
        var c = Loc.Culture;
        var phys = Physical.Table.Of(itemId);
        count = Math.Max(0, count);
        stackSize = Math.Max(1, stackSize);
        double kgOne = phys.Kg, kgAll = kgOne * count;
        var rows = new List<CardRow>();

        // quantity: the whole of it; when the hold has several cargo cells, the part on this pile too
        rows.Add(new CardRow(Loc.T("card.held"), count.ToString("N0", c),
            thisCell >= 0 && thisCell < count ? Loc.T("card.thisPile", thisCell.ToString("N0", c)) : null));

        // stacks: how many inventory slots of the item's stack size the quantity fills
        int stacks = (count + stackSize - 1) / stackSize;
        rows.Add(new CardRow(Loc.T("card.stacks"), stacks.ToString("N0", c), Loc.T("card.stackOf", stackSize.ToString("N0", c))));

        // masses: one item (with its volume, as the inventory tooltip) and the whole quantity
        rows.Add(new CardRow(Loc.T("card.unitMass"), Metric.Mass(kgOne, c), Metric.Volume(phys.VolumeM3, c)));
        rows.Add(new CardRow(Loc.T("card.totalMass"), Metric.Mass(kgAll, c)));

        // share of the hold: lots (a mass hold counts a lot as 25 kg, a count hold as one item) and mass against the nominal capacity
        double refLot = Math.Max(1e-9, Physical.Table.ReferenceLotKg);
        double lots = massHold ? kgAll / refLot : count;
        double fraction = capacityLots <= 0 ? 0.0 : Math.Clamp(lots / capacityLots, 0.0, 1.0);
        double capKg = Physical.NominalKg(capacityLots);
        string detail = Loc.T("card.shareOf", Metric.Number(lots, c), capacityLots.ToString("N0", c), Metric.Mass(kgAll, c), Metric.Mass(capKg, c));
        rows.Add(new CardRow(Loc.T(wouldTake ? "card.wouldTake" : "card.share"), Percent(lots, capacityLots, c), detail, (float)fraction));

        string category = Loc.T(InventoryView.CategoryKey(InventoryView.CategoryOf(itemId)));
        return new ItemCard(itemId, Capitalise(Loc.Name("item", itemId)), category, rows, hint, notes is { Count: > 0 } ? notes : null);
    }

    /// <summary>
    /// The card of an item shown somewhere other than a hold pile (ADR 0065): the same title, category chip and units, with the rows that apply to <paramref name="scope"/>.
    /// <paramref name="count"/> is the quantity the slot or price shows, <paramref name="capacity"/> the capacity of the container in items (stock, reactor, machine buffer; 0 for none),
    /// <paramref name="have"/> how many the hold has for a price (-1 when not known). For <see cref="CardScope.Hold"/> <paramref name="capacity"/> is the hold in lots.
    /// </summary>
    public static ItemCard ForScope(string itemId, CardScope scope, int count, int stackSize, int capacity = 0, int have = -1, bool massHold = false, string? hint = null, IReadOnlyList<string>? notes = null)
    {
        if (scope == CardScope.Hold) return Build(itemId, count, -1, stackSize, capacity, massHold, false, hint, notes);
        var c = Loc.Culture;
        var phys = Physical.Table.Of(itemId);
        count = Math.Max(0, count);
        stackSize = Math.Max(1, stackSize);
        var rows = new List<CardRow>();

        string? quantityKey = scope switch
        {
            CardScope.Bag => "card.inBag",
            CardScope.Stock => "card.inStock",
            CardScope.Reactor => "card.inReactor",
            CardScope.Machine => "card.inMachine",
            CardScope.Need => "card.needed",
            CardScope.Amount => "card.amount",
            _ => null,
        };
        string? shortBy = scope == CardScope.Need && have >= 0 && have < count ? Loc.T("card.short", (count - have).ToString("N0", c)) : null;
        if (quantityKey is not null) rows.Add(new CardRow(Loc.T(quantityKey), count.ToString("N0", c), shortBy));
        if (scope == CardScope.Need && have >= 0) rows.Add(new CardRow(Loc.T("card.held"), have.ToString("N0", c)));

        // stacks: how many slots a quantity fills, or (with no quantity) how many go on one
        if (scope is CardScope.Bag or CardScope.Stock or CardScope.Reactor or CardScope.Machine)
            rows.Add(new CardRow(Loc.T("card.stacks"), ((count + stackSize - 1) / stackSize).ToString("N0", c), Loc.T("card.stackOf", stackSize.ToString("N0", c))));
        else if (scope == CardScope.Plain)
            rows.Add(new CardRow(Loc.T("card.stackSize"), stackSize.ToString("N0", c)));

        rows.Add(new CardRow(Loc.T("card.unitMass"), Metric.Mass(phys.Kg, c), Metric.Volume(phys.VolumeM3, c)));
        if (scope != CardScope.Plain && count > 0) rows.Add(new CardRow(Loc.T("card.totalMass"), Metric.Mass(phys.Kg * count, c)));

        // share of the container: a count against its capacity in items (a stock, a fuel slot, a machine buffer)
        string? shareKey = scope switch { CardScope.Stock => "card.shareStock", CardScope.Reactor => "card.shareReactor", CardScope.Machine => "card.shareBuffer", _ => null };
        if (shareKey is not null && capacity > 0)
            rows.Add(new CardRow(Loc.T(shareKey), Percent(count, capacity, c), Loc.T("card.itemsOf", count.ToString("N0", c), capacity.ToString("N0", c)), (float)Math.Clamp(count / (double)capacity, 0.0, 1.0)));

        string category = Loc.T(InventoryView.CategoryKey(InventoryView.CategoryOf(itemId)));
        return new ItemCard(itemId, Capitalise(Loc.Name("item", itemId)), category, rows, hint, notes is { Count: > 0 } ? notes : null);
    }

    /// <summary>A share as text: "12 %", "0.5 %", "&lt;0.1 %" for a trace, "0 %" for none (two significant digits below 100 by <see cref="Metric.Number"/>).</summary>
    public static string Percent(double part, double whole, IFormatProvider? culture = null)
    {
        if (part <= 0 || whole <= 0) return "0 %";
        double pct = part / whole * 100.0;
        if (pct < 0.1) return "<" + 0.1.ToString("0.0", culture ?? Loc.Culture) + " %";
        return Metric.Number(pct, culture) + " %";
    }

    /// <summary>Where a card of <paramref name="size"/> goes so that it stays on a screen of <paramref name="screen"/> (all in pixels): beside the point, flipped to the other side when it would not fit, then clamped with a margin.</summary>
    public static (float X, float Y) Place(float anchorX, float anchorY, float cardW, float cardH, float screenW, float screenH, float gap = 24f, float margin = 8f)
    {
        float x = anchorX + gap, y = anchorY + gap;
        if (x + cardW > screenW - margin) x = anchorX - gap - cardW; // flip to the left of the crosshair
        if (y + cardH > screenH - margin) y = anchorY - gap - cardH; // flip above it
        x = Math.Clamp(x, margin, Math.Max(margin, screenW - cardW - margin));
        y = Math.Clamp(y, margin, Math.Max(margin, screenH - cardH - margin));
        return (x, y);
    }

    private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
