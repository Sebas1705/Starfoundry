using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The engine-free half of the item hover card (ADR 0065): rows, units, shares of the hold and the on-screen placement.</summary>
[Collection("LocalisedText")]
public class ItemCardTests
{
    private static ItemCard Card(Language lang, int count = 180, int cell = -1, int stack = 100, int cap = 800, bool mass = true, bool take = false, string? hint = null)
    {
        Loc.Lang = lang;
        return ItemCards.Build("core:iron_ore", count, cell, stack, cap, mass, take, hint);
    }

    [Fact]
    public void The_card_has_the_title_category_and_all_the_rows()
    {
        var card = Card(Language.En);
        Assert.Equal("Iron ore", card.Title);
        Assert.Equal("Ores", card.Category);
        Assert.Equal(new[] { "In the hold", "Stacks", "Unit mass", "Total mass", "Of the hold" }, card.Rows.Select(r => r.Label));
        Assert.True(card.Rows.Count <= ItemCards.MaxRows);
    }

    [Fact]
    public void Quantity_stacks_and_masses_use_the_physical_units()
    {
        var card = Card(Language.En); // 180 iron ore at 30 kg, 100 per stack
        Assert.Equal("180", card.Rows[0].Value);
        Assert.Equal("2", card.Rows[1].Value); // 180 items fill two stacks of up to 100
        Assert.Equal("of up to 100 each", card.Rows[1].Detail);
        Assert.Equal("30 kg", card.Rows[2].Value);
        Assert.Equal("5.4 t", card.Rows[3].Value);
    }

    [Fact]
    public void A_mass_hold_shares_by_lots_of_the_reference_mass_and_a_count_hold_by_items()
    {
        var byMass = Card(Language.En, mass: true); // 5,400 kg is 216 lots of 25 kg of 800
        Assert.Equal("27 %", byMass.Rows[4].Value);
        Assert.Contains("216 of 800 lots", byMass.Rows[4].Detail);
        Assert.Contains("5.4 t of 20 t", byMass.Rows[4].Detail);
        var byCount = Card(Language.En, mass: false); // 180 of 800 items
        Assert.Equal("23 %", byCount.Rows[4].Value);
        Assert.Contains("180 of 800 lots", byCount.Rows[4].Detail);
        Assert.InRange(byCount.Rows[4].Fraction!.Value, 0.224f, 0.226f);
    }

    [Fact]
    public void A_pile_that_is_part_of_the_hold_says_so_and_a_whole_pile_does_not()
    {
        Assert.Equal("90 on this pile", Card(Language.En, cell: 90).Rows[0].Detail);
        Assert.Null(Card(Language.En, cell: 180).Rows[0].Detail);
        Assert.Null(Card(Language.En).Rows[0].Detail);
    }

    [Fact]
    public void Spanish_uses_the_decimal_comma_and_its_own_words()
    {
        var card = Card(Language.Es);
        Assert.Equal("Pilas", card.Rows[1].Label);
        Assert.Equal("5,4 t", card.Rows[3].Value);
        Assert.Equal("De la bodega", card.Rows[4].Label);
        Assert.StartsWith("Miner", card.Category);
        Loc.Lang = Language.En;
    }

    [Fact]
    public void An_item_on_the_ground_would_take_a_share_and_keeps_its_hint()
    {
        var card = Card(Language.En, count: 4, take: true, hint: "F to pick up");
        Assert.Equal("Would take", card.Rows[4].Label);
        Assert.Equal("F to pick up", card.Hint);
    }

    [Theory]
    [InlineData(0, 800, "0 %")]
    [InlineData(1, 800, "0.13 %")]
    [InlineData(1, 100000, "<0.1 %")]
    [InlineData(80, 800, "10 %")]
    [InlineData(800, 800, "100 %")]
    [InlineData(5, 0, "0 %")]
    public void Percent_reads_in_two_significant_digits(double part, double whole, string expected) =>
        Assert.Equal(expected, ItemCards.Percent(part, whole, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void An_empty_or_huge_quantity_never_breaks_the_rows()
    {
        var none = Card(Language.En, count: 0);
        Assert.Equal("0", none.Rows[0].Value);
        Assert.Equal("0", none.Rows[1].Value);
        var huge = Card(Language.En, count: 2_000_000, cap: 800);
        Assert.Equal(1f, huge.Rows[4].Fraction);
        Assert.EndsWith(" %", huge.Rows[4].Value);
    }

    [Theory]
    [InlineData(100, 100, 1920, 1080)]
    [InlineData(1900, 1060, 1920, 1080)]
    [InlineData(1900, 20, 1280, 720)]
    [InlineData(10, 700, 640, 360)]
    [InlineData(320, 180, 640, 360)]
    public void The_card_always_stays_on_screen(float ax, float ay, float sw, float sh)
    {
        var (x, y) = ItemCards.Place(ax, ay, 260, 300, sw, sh);
        Assert.InRange(x, 8f, Math.Max(8f, sw - 260 - 8));
        Assert.InRange(y, 8f, Math.Max(8f, sh - 300 - 8));
    }

    [Fact]
    public void The_card_sits_beside_the_crosshair_and_flips_at_the_edges()
    {
        var (x, y) = ItemCards.Place(960, 540, 260, 300, 1920, 1080);
        Assert.Equal((984f, 564f), (x, y));
        var (fx, fy) = ItemCards.Place(1800, 900, 260, 300, 1920, 1080);
        Assert.True(fx + 260 <= 1800 && fy + 300 <= 900); // to the left of and above the crosshair
    }

    [Fact]
    public void Every_card_text_has_both_languages()
    {
        foreach (var key in new[] { "card.held", "card.thisPile", "card.stacks", "card.stackOf", "card.unitMass", "card.totalMass", "card.share", "card.wouldTake", "card.shareOf", "card.pickUp" })
            Assert.True(Loc.Has(key), key);
    }

    private static ItemCard Scoped(Language lang, CardScope scope, int count = 30, int capacity = 0, int have = -1)
    {
        Loc.Lang = lang;
        return ItemCards.ForScope("core:iron_ore", scope, count, 100, capacity, have);
    }

    [Fact]
    public void A_hold_scope_is_the_same_card_as_a_hold_pile()
    {
        Loc.Lang = Language.En;
        var a = ItemCards.ForScope("core:iron_ore", CardScope.Hold, 180, 100, 800, massHold: true);
        var b = ItemCards.Build("core:iron_ore", 180, -1, 100, 800, true);
        Assert.Equal(b.Rows, a.Rows);
    }

    [Fact]
    public void A_bag_has_no_share_row_even_with_a_capacity()
    {
        var card = Scoped(Language.En, CardScope.Bag, 100, capacity: 800);
        Assert.Equal(new[] { "In your bag", "Stacks", "Unit mass", "Total mass" }, card.Rows.Select(r => r.Label));
    }

    [Theory]
    [InlineData(CardScope.Stock, "In the stock", "Of the stock")]
    [InlineData(CardScope.Reactor, "In the reactor", "Of the reactor")]
    [InlineData(CardScope.Machine, "In the machine", "Of the buffer")]
    public void A_container_scope_shows_its_share_only_when_it_has_a_capacity(CardScope scope, string quantity, string share)
    {
        var with = Scoped(Language.En, scope, 30, capacity: 60);
        Assert.Equal(quantity, with.Rows[0].Label);
        var last = with.Rows[^1];
        Assert.Equal(share, last.Label);
        Assert.Equal("50 %", last.Value);
        Assert.Equal("30 of 60 items", last.Detail);
        Assert.Equal(0.5f, last.Fraction);
        var without = Scoped(Language.En, scope, 30);
        Assert.DoesNotContain(without.Rows, r => r.Label == share);
        Assert.True(with.Rows.Count <= ItemCards.MaxRows);
    }

    [Fact]
    public void A_share_never_passes_a_hundred_percent()
    {
        var card = Scoped(Language.En, CardScope.Stock, 63, capacity: 60);
        Assert.Equal(1f, card.Rows[^1].Fraction);
    }

    [Fact]
    public void A_price_says_what_is_short_and_what_the_hold_has()
    {
        var card = Scoped(Language.En, CardScope.Need, 12, have: 5);
        Assert.Equal(new[] { "Needed", "In the hold", "Unit mass", "Total mass" }, card.Rows.Select(r => r.Label));
        Assert.Equal("7 short", card.Rows[0].Detail);
        Assert.Equal("5", card.Rows[1].Value);
        Assert.Null(Scoped(Language.En, CardScope.Need, 12, have: 20).Rows[0].Detail);
        Assert.DoesNotContain(Scoped(Language.En, CardScope.Need, 12).Rows, r => r.Label == "In the hold");
    }

    [Fact]
    public void An_amount_and_a_plain_item_have_nothing_to_compare_against()
    {
        var amount = Scoped(Language.En, CardScope.Amount, 4);
        Assert.Equal(new[] { "Amount", "Unit mass", "Total mass" }, amount.Rows.Select(r => r.Label));
        var plain = Scoped(Language.En, CardScope.Plain, 0);
        Assert.Equal(new[] { "Stack size", "Unit mass" }, plain.Rows.Select(r => r.Label));
        Assert.Equal("100", plain.Rows[0].Value);
    }

    [Fact]
    public void Scoped_cards_read_in_spanish_and_keep_the_notes()
    {
        Loc.Lang = Language.Es;
        var card = ItemCards.ForScope("core:iron_ore", CardScope.Stock, 38, 100, 60, notes: new[] { "nota" });
        Assert.DoesNotContain("⟦", string.Join("|", card.Rows.Select(r => r.Label + r.Value + r.Detail)));
        Assert.Equal(new[] { "nota" }, card.Notes);
        Loc.Lang = Language.En;
        var en = ItemCards.ForScope("core:iron_ore", CardScope.Stock, 38, 100, 60);
        Assert.NotEqual(en.Rows[0].Label, card.Rows[0].Label);
    }

    [Fact]
    public void Every_scoped_card_text_has_both_languages()
    {
        foreach (var key in new[] { "card.inBag", "card.inStock", "card.inReactor", "card.inMachine", "card.needed", "card.amount", "card.short", "card.stackSize", "card.shareStock", "card.shareReactor", "card.shareBuffer", "card.itemsOf" })
            foreach (var lang in new[] { Language.En, Language.Es })
            {
                Loc.Lang = lang;
                Assert.DoesNotContain("⟦", Loc.T(key, "1", "2", "3", "4"));
            }
        Loc.Lang = Language.En;
    }

    [Fact]
    public void Card_notes_name_the_fuel_burn_and_what_the_item_is_made_into()
    {
        Loc.Lang = Language.En;
        var c = TestContent.CoreFloor;
        Assert.Contains(InventoryView.CardNotes(c, c.ItemIndex("core:hydrogen"), 900), n => n.Contains("0:30"));
        Assert.Contains(InventoryView.CardNotes(c, c.ItemIndex("core:iron_ore"), 900), n => n.Contains(Loc.Name("item", "core:iron_ingot")));
        Assert.Contains(InventoryView.CardNotes(c, c.ItemIndex("core:ammo"), 900), n => n.Contains(Loc.Name("machine", "core:turret")));
    }
}