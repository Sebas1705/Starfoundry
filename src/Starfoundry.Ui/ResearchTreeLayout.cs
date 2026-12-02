using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>Where a research node sits in the tree: its column (the depth of its longest requirement chain), its row inside its field's band and the band.</summary>
public readonly record struct TreeSlot(int Index, int Column, int Row, int Band, ResearchField Field);

/// <summary>
/// Lays the research nodes out as a tree: one horizontal band per science field (the basic tier first, then the fields that have nodes), the column
/// of a node is the length of its longest chain of requirements, and nodes of the same band and column stack in content order. Pure logic over the
/// entries, tested without the engine; the panel draws the slots and the lines between a node and what it requires.
/// </summary>
public static class ResearchTreeLayout
{
    public static IReadOnlyList<TreeSlot> Layout(IReadOnlyList<ResearchEntry> entries)
    {
        var byIndex = entries.ToDictionary(e => e.Index);
        var depth = new Dictionary<int, int>();
        int Depth(int index, int guard = 0)
        {
            if (depth.TryGetValue(index, out int d)) return d;
            if (!byIndex.TryGetValue(index, out var e) || guard > 64) return 0;
            int result = 0;
            foreach (var r in e.Requires) result = Math.Max(result, Depth(r.Index, guard + 1) + 1);
            return depth[index] = result;
        }

        var slots = new List<TreeSlot>();
        int band = 0;
        foreach (var field in ResearchView.Fields)
        {
            var nodes = entries.Where(e => e.Field == field).OrderBy(e => e.Index).ToList();
            if (nodes.Count == 0) continue;
            var rowOfColumn = new Dictionary<int, int>();
            foreach (var n in nodes)
            {
                int column = Depth(n.Index);
                int row = rowOfColumn.GetValueOrDefault(column);
                rowOfColumn[column] = row + 1;
                slots.Add(new TreeSlot(n.Index, column, row, band, field));
            }
            band++;
        }
        return slots;
    }

    /// <summary>Rows each band needs (the tallest column of the band), in band order.</summary>
    public static IReadOnlyList<int> BandRows(IReadOnlyList<TreeSlot> slots) =>
        slots.GroupBy(s => s.Band).OrderBy(g => g.Key).Select(g => g.Max(s => s.Row) + 1).ToList();

    public static int Columns(IReadOnlyList<TreeSlot> slots) => slots.Count == 0 ? 0 : slots.Max(s => s.Column) + 1;

    /// <summary>Where a band goes once the bands are wrapped into column groups: the group (left to right) and the top inside it.</summary>
    public readonly record struct BandPlace(int Group, float Y);

    /// <summary>The result of <see cref="Wrap"/>: where each band goes, how many groups there are and the height the tallest group needs.</summary>
    public readonly record struct Wrapped(IReadOnlyList<BandPlace> Bands, int Groups, float Height);

    /// <summary>
    /// Stacks the bands top to bottom and, when a band would end below <paramref name="maxHeight"/>, starts a new group to the right of the previous one,
    /// so a tall tree uses the width of a large page instead of scrolling. The groups only wrap when they all fit in <paramref name="maxGroups"/>
    /// (the room to the side); otherwise the bands stay in one tall group that scrolls. <paramref name="bandHeight"/> gives the height of each band.
    /// </summary>
    public static Wrapped Wrap(IReadOnlyList<float> bandHeight, float pad, float maxHeight, int maxGroups)
    {
        Wrapped Single()
        {
            var places = new List<BandPlace>();
            float y = pad;
            foreach (float h in bandHeight) { places.Add(new BandPlace(0, y)); y += h; }
            return new Wrapped(places, 1, y);
        }

        if (maxGroups <= 1 || bandHeight.Count == 0) return Single();
        var bands = new List<BandPlace>();
        int group = 0;
        float cursor = pad, tallest = pad;
        foreach (float h in bandHeight)
        {
            if (cursor > pad && cursor + h > maxHeight) { group++; cursor = pad; }
            bands.Add(new BandPlace(group, cursor));
            cursor += h;
            tallest = Math.Max(tallest, cursor);
        }
        return group + 1 > maxGroups ? Single() : new Wrapped(bands, group + 1, tallest);
    }
}
