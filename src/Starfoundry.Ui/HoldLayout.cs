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
    /// <summary>A shelf tile ("baldosa") holds a 2 x 2 block of slots; a cargo cell has a 3 x 2 grid of tiles with a walking aisle between the two rows.</summary>
    public const int TileCols = 2, TileRows = 2, TileSlots = TileCols * TileRows;
    public const int GridCols = 3, GridRows = 2, TilesPerCell = GridCols * GridRows;
    public const int Slots = TilesPerCell * TileSlots;

    /// <summary>The footprint of a tile on the floor in module units (x, z), and the spacing of its slots.</summary>
    public const float TileW = 2.2f, TileD = 2.2f, SlotGap = 1.0f;

    /// <summary>The most pieces drawn for the whole hold.</summary>
    public const int MaxPieces = 1200;

    /// <summary>The most pieces of one pile.</summary>
    public const int MaxPiecesPerPile = 8;

    // The cell is 8 x 8 module units. Tile centres: three columns (x) and two rows (z) hugging the front and back walls, so a 2.6-unit aisle stays free.
    private const float GX0 = 1.7f, GDX = 2.3f, GZ0 = 1.7f, GDZ = 4.6f;

    /// <summary>The tile a slot belongs to (tiles fill one after the other, row by row).</summary>
    public static int TileOf(int slot) => slot / TileSlots;

    /// <summary>The floor centre (x, z in module units, cell-local) of a tile.</summary>
    public static (float X, float Z) TileCentre(int tile) => (GX0 + tile % GridCols * GDX, GZ0 + tile / GridCols % GridRows * GDZ);

    /// <summary>The wall a tile's shelf stands against: -1 for the wall at low z, +1 for the one at high z.</summary>
    public static int TileBack(int tile) => tile / GridCols % GridRows == 0 ? -1 : 1;

    /// <summary>The floor position (x, z in module units, cell-local) of a slot: its tile centre plus a 2 x 2 offset.</summary>
    public static (float X, float Z) SlotPosition(int slot)
    {
        var (cx, cz) = TileCentre(TileOf(slot));
        int s = slot % TileSlots;
        return (cx + (s % TileCols - 0.5f) * SlotGap, cz + (s / TileCols - 0.5f) * SlotGap);
    }

    /// <summary>How many tiles of cell <paramref name="cell"/> carry at least one pile: 0 for an empty cell (no shelf at all), one more each time the last one is full.</summary>
    public static int TilesUsed(HoldPlan plan, int cell)
    {
        int top = -1;
        foreach (var p in plan.Piles) if (p.Cell == cell && p.Slot > top) top = p.Slot;
        return top < 0 ? 0 : TileOf(top) + 1;
    }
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
