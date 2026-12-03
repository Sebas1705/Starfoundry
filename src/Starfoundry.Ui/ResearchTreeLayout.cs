using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>Where a research node sits in the tree: its column (the depth of its longest requirement chain), its row inside its field's band and the band.</summary>
public readonly record struct TreeSlot(int Index, int Column, int Row, int Band, ResearchField Field);

/// <summary>
/// Lays the research nodes out as a tree (and places it for the room it has, <see cref="Fit"/>): one horizontal band per science field (the basic tier first, then the fields that have nodes), the column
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

    /// <summary>The sizes of one look of the tree: the step between columns and rows, the diameter of a node and the height of a band's header.</summary>
    public readonly record struct TreeStyle(float ColumnPitch, float RowPitch, float Node, float Header);

    /// <summary>The looks from the roomiest to the most compact; the first that fits the room is used.</summary>
    public static readonly TreeStyle[] Styles =
    {
        new(58f, 52f, 46f, 22f), new(54f, 48f, 42f, 20f), new(50f, 44f, 38f, 20f), new(46f, 40f, 36f, 18f), new(42f, 38f, 34f, 18f), new(40f, 36f, 32f, 18f), new(38f, 34f, 30f, 17f),
    };

    /// <summary>The space around the tree and between two bands.</summary>
    public const float Pad = 6f, BandGap = 4f;

    /// <summary>A node placed on the page: its slot (with the column after tall columns were split) and the top left corner of its circle.</summary>
    public readonly record struct TreeNode(TreeSlot Slot, float X, float Y);

    /// <summary>The header line of a band: its field and its top.</summary>
    public readonly record struct TreeBand(ResearchField Field, float Y);

    /// <summary>The tree placed for a room.</summary>
    /// <param name="Style">The look chosen.</param>
    /// <param name="MaxRows">Most nodes one visual column of a band holds; a longer column of a depth continues in the column beside it.</param>
    /// <param name="Fits">False when even the most compact look is larger than the room, so the tree scrolls.</param>
    public sealed record TreeFit(TreeStyle Style, int MaxRows, IReadOnlyList<TreeNode> Nodes, IReadOnlyList<TreeBand> Bands, float Width, float Height, bool Fits);

    /// <summary>
    /// Places the tree in a room so that it does not scroll: tall columns are split into columns side by side (never across a depth, so a node stays right of
    /// everything it requires) and the nodes shrink until the whole tree fits. A room of zero or less is unlimited. When nothing fits, the most compact look
    /// with the least height that fits the width is returned.
    /// </summary>
    public static TreeFit Fit(IReadOnlyList<ResearchEntry> entries, float width, float height)
    {
        var slots = Layout(entries);
        float w = width <= 0f ? float.MaxValue : width, h = height <= 0f ? float.MaxValue : height;
        int tallest = slots.Count == 0 ? 1 : slots.GroupBy(s => (s.Band, s.Column)).Max(g => g.Count());
        foreach (var style in Styles)
            for (int rows = tallest; rows >= 1; rows--)
            {
                var fit = Place(entries, slots, style, rows);
                if (fit.Width <= w && fit.Height <= h) return fit with { Fits = true };
            }
        var all = Enumerable.Range(1, tallest).Select(r => Place(entries, slots, Styles[^1], r)).ToList();
        return (all.Where(f => f.Width <= w).OrderBy(f => f.Height).FirstOrDefault() ?? all.OrderBy(f => f.Width).First()) with { Fits = false };
    }

    /// <summary>The tree in one look, with at most <paramref name="maxRows"/> nodes in a column of a band.</summary>
    public static TreeFit Place(IReadOnlyList<ResearchEntry> entries, IReadOnlyList<TreeSlot> slots, TreeStyle style, int maxRows)
    {
        if (slots.Count == 0) return new TreeFit(style, maxRows, Array.Empty<TreeNode>(), Array.Empty<TreeBand>(), 0f, 0f, true);
        var required = entries.SelectMany(e => e.Requires).Select(r => r.Index).ToHashSet();
        var cells = slots.GroupBy(s => (s.Band, s.Column)).ToList();
        int depths = Columns(slots);
        var first = new int[depths + 1]; // the first visual column of every depth
        for (int d = 0; d < depths; d++)
            first[d + 1] = first[d] + Math.Max(1, cells.Where(g => g.Key.Column == d).Select(g => (g.Count() + maxRows - 1) / maxRows).DefaultIfEmpty(1).Max());

        var placed = new List<(TreeSlot Slot, int Band)>();
        foreach (var g in cells)
        {
            // the nodes something requires go in the rightmost of the split columns, so their lines leave without running past a neighbour
            var ordered = g.OrderBy(s => required.Contains(s.Index)).ThenBy(s => s.Row).ToList();
            for (int i = 0; i < ordered.Count; i++)
                placed.Add((ordered[i] with { Column = first[g.Key.Column] + i / maxRows, Row = i % maxRows }, g.Key.Band));
        }

        var bands = new List<TreeBand>();
        var tops = new Dictionary<int, float>();
        float y = Pad;
        foreach (var band in placed.GroupBy(p => p.Band).OrderBy(g => g.Key))
        {
            bands.Add(new TreeBand(band.First().Slot.Field, y));
            tops[band.Key] = y;
            y += style.Header + (band.Max(p => p.Slot.Row) + 1) * style.RowPitch + BandGap;
        }
        float inset = (style.RowPitch - style.Node) / 2f;
        var nodes = placed.Select(p => new TreeNode(p.Slot, Pad + p.Slot.Column * style.ColumnPitch, tops[p.Band] + style.Header + p.Slot.Row * style.RowPitch + inset))
            .OrderBy(n => n.Slot.Index).ToList();
        float width = 2f * Pad + (first[depths] - 1) * style.ColumnPitch + style.Node;
        return new TreeFit(style, maxRows, nodes, bands, width, y - BandGap + Pad, true);
    }

    /// <summary>A point of a line of the tree.</summary>
    public readonly record struct TreePoint(float X, float Y);

    /// <summary>
    /// The line from a node to a node that requires it, made of level and upright pieces that never cross another node: upright pieces run in the gutters between
    /// columns, and a level piece that would pass behind a node in the way runs in the gap between two rows instead.
    /// </summary>
    public static IReadOnlyList<TreePoint> Route(TreeFit fit, TreeNode from, TreeNode to)
    {
        var s = fit.Style;
        float half = s.Node / 2f, gutter = (s.ColumnPitch - s.Node) / 2f;
        var a = new TreePoint(from.X + s.Node, from.Y + half);
        var b = new TreePoint(to.X, to.Y + half);
        float afterFrom = a.X + gutter, beforeTo = b.X - gutter;
        bool Clear(float y, float left, float right) =>
            !fit.Nodes.Any(n => y > n.Y && y < n.Y + s.Node && n.X < right - 0.01f && n.X + s.Node > left + 0.01f);
        if (Clear(a.Y, a.X, beforeTo)) return new[] { a, new TreePoint(beforeTo, a.Y), new TreePoint(beforeTo, b.Y), b };
        if (Clear(b.Y, afterFrom, b.X)) return new[] { a, new TreePoint(afterFrom, a.Y), new TreePoint(afterFrom, b.Y), b };
        float inset = (s.RowPitch - s.Node) / 2f;
        float gap = a.Y < b.Y ? to.Y - inset : to.Y + s.Node + inset; // the boundary between the target's row and the row on the source's side
        return new[] { a, new TreePoint(afterFrom, a.Y), new TreePoint(afterFrom, gap), new TreePoint(beforeTo, gap), new TreePoint(beforeTo, b.Y), b };
    }
}
