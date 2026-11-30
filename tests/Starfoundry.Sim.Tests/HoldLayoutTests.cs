using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The engine-free layout of the hold piles (ADR 0065).</summary>
public class HoldLayoutTests
{
    [Fact]
    public void An_empty_hold_has_no_piles() =>
        Assert.Empty(HoldLayout.Plan(Array.Empty<(int, int)>(), 2).Piles);

    [Fact]
    public void No_cargo_cell_means_no_piles() =>
        Assert.Empty(HoldLayout.Plan(new[] { (0, 100) }, 0).Piles);

    [Fact]
    public void Pieces_grow_with_the_count_and_stay_capped()
    {
        int last = 0;
        foreach (int c in new[] { 1, 2, 4, 10, 25, 60, 150, 400, 5000, 1_000_000 })
        {
            int p = HoldLayout.PiecesFor(c);
            Assert.InRange(p, last, HoldLayout.MaxPiecesPerPile);
            last = p;
        }
        Assert.Equal(1, HoldLayout.PiecesFor(1));
        Assert.Equal(HoldLayout.MaxPiecesPerPile, HoldLayout.PiecesFor(10_000));
        Assert.Equal(0, HoldLayout.PiecesFor(0));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(1000, "1.0k")]
    [InlineData(1250, "1.2k")]
    [InlineData(9999, "9.9k")]
    [InlineData(12000, "12k")]
    public void A_chip_is_short(int count, string text) => Assert.Equal(text, HoldLayout.Chip(count));

    [Theory]
    [InlineData(100, 1)]
    [InlineData(101, 2)]
    [InlineData(7, 3)]
    [InlineData(2, 4)]
    [InlineData(0, 3)]
    public void Cells_share_every_item_and_lose_none(int count, int cells)
    {
        int sum = 0;
        for (int c = 0; c < cells; c++) sum += HoldLayout.Share(count, cells, c);
        Assert.Equal(count, sum);
    }

    [Fact]
    public void Two_cells_split_the_hold_and_the_piles_add_up()
    {
        var plan = HoldLayout.Plan(new[] { (3, 101), (1, 40) }, 2);
        Assert.Equal(4, plan.Piles.Count);
        Assert.Equal(141, plan.Piles.Sum(p => p.Count));
        Assert.Equal(0, plan.HiddenKinds);
        // the biggest pile of each cell is on the first slot
        Assert.All(plan.Piles.Where(p => p.Slot == 0), p => Assert.Equal(3, p.Item));
    }

    [Fact]
    public void Slots_are_unique_per_cell_and_on_the_floor()
    {
        var stock = Enumerable.Range(0, 20).Select(i => (i, 10 + i * 7)).ToList();
        var plan = HoldLayout.Plan(stock, 3);
        foreach (var g in plan.Piles.GroupBy(p => p.Cell)) Assert.Equal(g.Count(), g.Select(p => p.Slot).Distinct().Count());
        foreach (var p in plan.Piles)
        {
            var (x, z) = HoldLayout.SlotPosition(p.Slot);
            Assert.InRange(x, 0.5f, 7.5f);
            Assert.InRange(z, 0.5f, 7.5f);
        }
    }

    [Fact]
    public void More_kinds_than_slots_are_counted_as_hidden_and_never_drawn()
    {
        var plan = HoldLayout.Plan(Enumerable.Range(0, 40).Select(i => (i, 50)), 1);
        Assert.Equal(HoldLayout.Slots, plan.Piles.Count);
        Assert.Equal(40 - HoldLayout.Slots, plan.HiddenKinds);
    }

    [Fact]
    public void The_piece_budget_caps_the_instances_for_any_hold()
    {
        var stock = Enumerable.Range(0, 30).Select(i => (i, 1_000_000)).ToList();
        var plan = HoldLayout.Plan(stock, 20);
        Assert.True(plan.TotalPieces <= HoldLayout.MaxPieces + plan.Piles.Count, $"pieces {plan.TotalPieces}");
        Assert.All(plan.Piles, p => Assert.True(p.Pieces >= 1));
    }

    [Fact]
    public void The_plan_is_deterministic_and_ignores_the_order_of_the_stock()
    {
        var a = HoldLayout.Plan(new[] { (5, 30), (2, 30), (9, 3) }, 2);
        var b = HoldLayout.Plan(new[] { (9, 3), (2, 30), (5, 30) }, 2);
        Assert.Equal(a.Piles, b.Piles);
    }

    [Fact]
    public void One_item_is_one_piece()
    {
        var plan = HoldLayout.Plan(new[] { (4, 1) }, 2);
        Assert.Single(plan.Piles);
        Assert.Equal(1, plan.Piles[0].Pieces);
    }

    [Fact]
    public void An_empty_hold_shows_no_shelf_at_all()
    {
        var plan = HoldLayout.Plan(Array.Empty<(int, int)>(), 2);
        Assert.Equal(0, HoldLayout.TilesUsed(plan, 0));
        Assert.Equal(0, HoldLayout.TilesUsed(plan, 1));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 1)]   // a tile is full at four kinds
    [InlineData(5, 2)]   // the fifth kind opens a new tile and its shelf
    [InlineData(8, 2)]
    [InlineData(9, 3)]
    [InlineData(24, 6)]
    public void Tiles_appear_one_by_one_as_the_kinds_fill_the_slots(int kinds, int tiles)
    {
        var plan = HoldLayout.Plan(Enumerable.Range(0, kinds).Select(i => (i, 100 - i)), 1);
        Assert.Equal(tiles, HoldLayout.TilesUsed(plan, 0));
        // the slots are filled in order: no gap, so every tile but the last is full
        Assert.Equal(Enumerable.Range(0, kinds), plan.Piles.Select(p => p.Slot).OrderBy(s => s));
    }

    [Fact]
    public void Overflowing_every_tile_hides_the_rest_and_never_opens_a_seventh_tile()
    {
        var plan = HoldLayout.Plan(Enumerable.Range(0, 40).Select(i => (i, 50)), 1);
        Assert.Equal(HoldLayout.TilesPerCell, HoldLayout.TilesUsed(plan, 0));
        Assert.All(plan.Piles, p => Assert.True(HoldLayout.TileOf(p.Slot) < HoldLayout.TilesPerCell));
    }

    [Fact]
    public void Each_cell_gets_its_own_shelves_for_its_own_share()
    {
        // 6 kinds over two cells: both cells carry every kind, so each needs two tiles; with 2 kinds one tile each
        var six = HoldLayout.Plan(Enumerable.Range(0, 6).Select(i => (i, 10)), 2);
        Assert.Equal(2, HoldLayout.TilesUsed(six, 0));
        Assert.Equal(2, HoldLayout.TilesUsed(six, 1));
        var two = HoldLayout.Plan(new[] { (0, 10), (1, 10) }, 2);
        Assert.Equal(1, HoldLayout.TilesUsed(two, 0));
        // a lone item goes to the first cell only: the second cell stays bare
        var one = HoldLayout.Plan(new[] { (0, 1) }, 2);
        Assert.Equal(1, HoldLayout.TilesUsed(one, 0));
        Assert.Equal(0, HoldLayout.TilesUsed(one, 1));
    }

    [Fact]
    public void Tiles_stay_on_the_floor_apart_and_leave_an_aisle()
    {
        for (int a = 0; a < HoldLayout.TilesPerCell; a++)
        {
            var (ax, az) = HoldLayout.TileCentre(a);
            Assert.InRange(ax - HoldLayout.TileW / 2, 0.3f, 8f);
            Assert.InRange(ax + HoldLayout.TileW / 2, 0f, 7.7f);
            Assert.InRange(az - HoldLayout.TileD / 2, 0.3f, 8f);
            Assert.InRange(az + HoldLayout.TileD / 2, 0f, 7.7f);
            for (int b = a + 1; b < HoldLayout.TilesPerCell; b++)
            {
                var (bx, bz) = HoldLayout.TileCentre(b);
                Assert.True(Math.Abs(ax - bx) >= HoldLayout.TileW || Math.Abs(az - bz) >= HoldLayout.TileD, $"tiles {a} and {b} overlap");
            }
        }
        // the aisle between the two rows is at least two units wide
        float gap = HoldLayout.TileCentre(HoldLayout.GridCols).Z - HoldLayout.TileCentre(0).Z - HoldLayout.TileD;
        Assert.True(gap >= 2f, $"aisle {gap}");
    }

    [Fact]
    public void Slots_of_a_tile_are_inside_it_and_apart()
    {
        for (int slot = 0; slot < HoldLayout.Slots; slot++)
        {
            var (cx, cz) = HoldLayout.TileCentre(HoldLayout.TileOf(slot));
            var (x, z) = HoldLayout.SlotPosition(slot);
            Assert.InRange(Math.Abs(x - cx), 0f, HoldLayout.TileW / 2 - 0.4f);
            Assert.InRange(Math.Abs(z - cz), 0f, HoldLayout.TileD / 2 - 0.4f);
        }
        Assert.Equal(HoldLayout.Slots, Enumerable.Range(0, HoldLayout.Slots).Select(HoldLayout.SlotPosition).Distinct().Count());
        Assert.Equal(-1, HoldLayout.TileBack(0));
        Assert.Equal(1, HoldLayout.TileBack(HoldLayout.GridCols));
    }}
