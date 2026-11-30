namespace Starfoundry.Ui;

/// <summary>One pile on a cargo floor: which cargo cell, which floor slot, the item, how many items it stands for and how many pieces are drawn.</summary>
public readonly record struct HoldPile(int Cell, int Slot, int Item, int Count, int Pieces);

/// <summary>The piles of a ship's hold (ADR 0065): every pile of every cargo cell, plus how many item kinds did not fit on a floor.</summary>
public sealed record HoldPlan(IReadOnlyList<HoldPile> Piles, int HiddenKinds)
{
    /// <summary>The number of pieces (mesh instances) the plan draws.</summary>
    public int TotalPieces => Piles.Sum(p => p.Pieces);
}

/// <summary>
/// Where the items of the hold lie on the floors of the cargo cells (ADR 0065), engine-free so it is tested without Godot. Each item kind is split evenly over the
/// cargo cells (the first cells take the remainder), one pile per kind and cell on a grid of floor slots, the biggest piles on the first slots. A pile of more items has
/// more pieces (see <see cref="PiecesFor"/>), and a cell shows at most <see cref="Slots"/> piles and the whole hold at most <see cref="MaxPieces"/> pieces, so the draw
/// cost is bounded however much the ship carries.
/// </summary>
public static class HoldLayout
{
    public const int Cols = 3, Rows = 8;
    public const int Slots = Cols * Rows;

    /// <summary>The most pieces drawn for the whole hold.</summary>
    public const int MaxPieces = 1200;

    /// <summary>The most pieces of one pile.</summary>
    public const int MaxPiecesPerPile = 8;

    // The free floor of a cargo cell in module units (8 x 8): the rack stands against the left wall, so the slots start at x = 3 (three columns, eight rows).
    private const float X0 = 3.0f, DX = 2.0f, Z0 = 0.9f, DZ = 0.9f;

    /// <summary>The floor position (x, z in module units, cell-local) of a slot.</summary>
    public static (float X, float Z) SlotPosition(int slot) => (X0 + slot % Cols * DX, Z0 + slot / Cols * DZ);

    /// <summary>Pieces drawn for a pile of <paramref name="count"/> items: 1 for one, up to <see cref="MaxPiecesPerPile"/> for four hundred or more.</summary>
    public static int PiecesFor(int count) =>
        count <= 0 ? 0 : count <= 1 ? 1 : count <= 3 ? 2 : count <= 9 ? 3 : count <= 24 ? 4 : count <= 59 ? 5 : count <= 149 ? 6 : count <= 399 ? 7 : MaxPiecesPerPile;

    /// <summary>The short text of a quantity chip: the count itself below a thousand, then <c>1.2k</c>, then <c>12k</c>.</summary>
    public static string Chip(int count) =>
        count < 1000 ? count.ToString() : count < 10000 ? $"{count / 1000}.{count % 1000 / 100}k" : $"{count / 1000}k";

    /// <summary>The share of <paramref name="count"/> items that cell <paramref name="cell"/> of <paramref name="cells"/> holds.</summary>
    public static int Share(int count, int cells, int cell) => cells <= 0 ? 0 : count / cells + (cell < count % cells ? 1 : 0);

    /// <summary>Lays out <paramref name="stock"/> (item index and count, in any order) over <paramref name="cells"/> cargo cells.</summary>
    public static HoldPlan Plan(IEnumerable<(int Item, int Count)> stock, int cells)
    {
        var kinds = stock.Where(s => s.Count > 0).OrderBy(s => s.Item).ToList();
        var piles = new List<HoldPile>();
        int hidden = 0;
        for (int cell = 0; cell < cells; cell++)
        {
            var mine = kinds.Select(k => (k.Item, Count: Share(k.Count, cells, cell))).Where(k => k.Count > 0)
                .OrderByDescending(k => k.Count).ThenBy(k => k.Item).ToList();
            for (int slot = 0; slot < mine.Count; slot++)
            {
                if (slot >= Slots) { hidden = Math.Max(hidden, mine.Count - Slots); break; }
                piles.Add(new HoldPile(cell, slot, mine[slot].Item, mine[slot].Count, PiecesFor(mine[slot].Count)));
            }
        }
        int total = piles.Sum(p => p.Pieces);
        if (total > MaxPieces)
            for (int i = 0; i < piles.Count; i++)
                piles[i] = piles[i] with { Pieces = Math.Max(1, (int)Math.Ceiling(piles[i].Pieces * (double)MaxPieces / total)) };
        return new HoldPlan(piles, hidden);
    }
}
