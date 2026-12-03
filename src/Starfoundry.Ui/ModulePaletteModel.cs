using System.Globalization;
using System.Text;
using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>The tabs of the module palette of the ship editors, in the order they are shown.</summary>
public enum ModuleGroup { Systems, Hull, Weapons, Support, Large }

/// <summary>One tile of the module palette: a module kind and its side in cells (1 for an ordinary module, 2 or 3 for a large one).</summary>
public readonly record struct PaletteEntry(ModuleKind Kind, int Size = 1);

/// <summary>How the tiles are laid in the room the palette has.</summary>
/// <param name="Columns">Tiles side by side.</param>
/// <param name="TileWidth">Width of one tile.</param>
/// <param name="TileHeight">Height of one tile.</param>
/// <param name="ShowCosts">True when a tile is wide enough to carry its cost icons; otherwise the cost is in the tooltip.</param>
public readonly record struct PaletteGrid(int Columns, float TileWidth, float TileHeight, bool ShowCosts);

/// <summary>
/// The module palette of the blueprint editor and of the classic ship designer: the catalogue split into tabs so no tab needs scrolling, a search over
/// every tab, and the grid of compact tiles. Pure logic, tested without the engine; the game only draws it.
/// </summary>
public static class ModulePaletteModel
{
    public const float Gap = 4f;
    public const float MinTile = 96f, CostTile = 124f;
    public const float PlainHeight = 44f, CostHeight = 58f;
    public const int MaxColumns = 3;

    public static ModuleGroup GroupOf(PaletteEntry entry) => entry.Size > 1 ? ModuleGroup.Large : entry.Kind switch
    {
        ModuleKind.Core or ModuleKind.Cockpit or ModuleKind.Engine or ModuleKind.Reactor or ModuleKind.ReactorMk2 or ModuleKind.Shipyard or ModuleKind.Dock => ModuleGroup.Systems,
        ModuleKind.Hull or ModuleKind.Cargo or ModuleKind.Workshop or ModuleKind.DroneBay => ModuleGroup.Hull,
        ModuleKind.MiningLaser or ModuleKind.MiningLaserMk2 or ModuleKind.Gun or ModuleKind.GunMk2 or ModuleKind.GunHeavy or ModuleKind.Defence => ModuleGroup.Weapons,
        _ => ModuleGroup.Support,
    };

    /// <summary>The tiles of a catalogue: every kind, then every large size of the kinds that may be built large.</summary>
    public static IReadOnlyList<PaletteEntry> Entries(IEnumerable<ModuleKind> catalogue, Func<ModuleKind, int>? maxSpan = null)
    {
        var kinds = catalogue.ToList();
        var list = kinds.Select(k => new PaletteEntry(k)).ToList();
        if (maxSpan is not null)
            foreach (var k in kinds)
                for (int size = 2; size <= maxSpan(k); size++) list.Add(new PaletteEntry(k, size));
        return list;
    }

    /// <summary>The tabs that have something in them, in tab order.</summary>
    public static IReadOnlyList<ModuleGroup> Groups(IEnumerable<PaletteEntry> entries)
    {
        var used = entries.Select(GroupOf).ToHashSet();
        return Enum.GetValues<ModuleGroup>().Where(used.Contains).ToList();
    }

    /// <summary>Lower case without accents, so "laser" finds "Láser" and "canon" finds "Cañón".</summary>
    public static string Fold(string text)
    {
        var b = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
        return b.ToString();
    }

    /// <summary>True when every word of the query is in the name (case and accents ignored). An empty query matches everything.</summary>
    public static bool Matches(string query, string name)
    {
        var folded = Fold(name);
        return Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(folded.Contains);
    }

    /// <summary>The tiles on show: the ones of the open tab, or, while something is typed in the search, the matches of every tab.</summary>
    public static IReadOnlyList<PaletteEntry> Shown(IEnumerable<PaletteEntry> entries, ModuleGroup group, string query, Func<PaletteEntry, string> name) =>
        string.IsNullOrWhiteSpace(query) ? entries.Where(e => GroupOf(e) == group).ToList() : entries.Where(e => Matches(query, name(e))).ToList();

    /// <summary>
    /// The grid for a palette of this width. When a height is given and that many tiles with cost icons would not fit it, but tiles without would, the cost
    /// icons are left out (the cost stays in the tooltip).
    /// </summary>
    public static PaletteGrid Grid(float width, int count = 0, float height = 0f)
    {
        int columns = width >= MaxColumns * CostTile + (MaxColumns - 1) * Gap ? MaxColumns : width >= 2 * MinTile + Gap ? 2 : 1;
        float tile = Math.Max(1f, (width - (columns - 1) * Gap) / columns);
        var roomy = new PaletteGrid(columns, tile, CostHeight, true);
        var plain = new PaletteGrid(columns, tile, PlainHeight, false);
        if (tile < CostTile) return plain;
        return height > 0f && Height(roomy, count) > height && Height(plain, count) <= height ? plain : roomy;
    }

    /// <summary>The height that many tiles take in a grid.</summary>
    public static float Height(PaletteGrid grid, int count)
    {
        int rows = (count + grid.Columns - 1) / grid.Columns;
        return rows == 0 ? 0f : rows * grid.TileHeight + (rows - 1) * Gap;
    }
}
