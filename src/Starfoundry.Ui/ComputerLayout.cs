namespace Starfoundry.Ui;

/// <summary>A rectangle in screen pixels (engine-free, so the placement of the ship computer can be tested).</summary>
public readonly record struct PanelRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
}

/// <summary>Where the ship computer's strip and page go, from the viewport.</summary>
/// <param name="Frame">Everything the computer occupies: the tab strip and the page under it.</param>
/// <param name="Strip">The tab strip, centred over the page and stuck to its top edge.</param>
/// <param name="Page">The page under the strip: the one rectangle every tab fills.</param>
public readonly record struct ComputerFrame(PanelRect Frame, PanelRect Strip, PanelRect Page);

/// <summary>
/// The one sizing and placement policy of the ship computer (Tab). The computer is the whole attention of the player while it is open, so it is a
/// large panel in the middle of the screen, not a column at the edge: a share of the viewport with a sane minimum and maximum, centred
/// horizontally and kept clear of the key panel at the bottom right. Every tab fills the same page rectangle, so the strip never moves when the
/// player changes tab. Pages with room to spare split into columns instead of scrolling (<see cref="SideBySide"/>, <see cref="Columns"/>).
/// </summary>
public static class ComputerLayout
{
    /// <summary>Space between the computer and the screen edge.</summary>
    public const float Margin = 10f;

    /// <summary>Space between the strip and the page.</summary>
    public const float StripGap = 4f;

    /// <summary>The computer takes this share of the viewport width and height (when the limits below allow it).</summary>
    public const float WidthShare = 0.88f, HeightShare = 0.94f;

    /// <summary>The smallest and the largest the frame gets: below the minimum the page uses the whole viewport, above the maximum it stays readable instead of stretching.</summary>
    public const float MinWidth = 700f, MaxWidth = 1760f, MaxHeight = 1040f;

    /// <summary>A page at least this wide lays its content out in columns (a list beside its detail, a map beside its list).</summary>
    public const float SideBySideFrom = 860f;

    /// <summary>The height at the bottom of the viewport the key panel (bottom right) needs at its tallest, by viewport height, plus its margin: the frame leaves it free.</summary>
    public static float KeyReserve(float viewportHeight) => viewportHeight < 800f ? 158f : viewportHeight < 1000f ? 186f : 206f;

    /// <summary>
    /// Places the computer. <paramref name="stripWidth"/> and <paramref name="stripHeight"/> are the tab strip's own size;
    /// <paramref name="reserveBottom"/> is the height at the bottom of the viewport that must stay free (the key panel).
    /// </summary>
    public static ComputerFrame Compute(float viewportWidth, float viewportHeight, float stripWidth, float stripHeight, float reserveBottom)
    {
        float availW = Math.Max(1f, viewportWidth - 2f * Margin);
        float regionH = Math.Max(1f, viewportHeight - reserveBottom - Margin);
        float minW = Math.Min(MinWidth, availW);
        float width = Math.Clamp(viewportWidth * WidthShare, minW, Math.Min(MaxWidth, availW));
        float minH = Math.Min(stripHeight + StripGap + 240f, regionH);
        float height = Math.Clamp(viewportHeight * HeightShare, minH, Math.Min(MaxHeight, regionH));
        float x = (viewportWidth - width) / 2f;
        float y = Margin + (regionH - height) / 2f;
        float sw = Math.Min(stripWidth, width);
        var strip = new PanelRect(x + (width - sw) / 2f, y, sw, stripHeight);
        float pageY = y + stripHeight + StripGap;
        var page = new PanelRect(x, pageY, width, Math.Max(1f, y + height - pageY));
        return new ComputerFrame(new PanelRect(x, y, width, height), strip, page);
    }

    /// <summary>True when a page of this width splits into columns.</summary>
    public static bool SideBySide(float pageWidth) => pageWidth >= SideBySideFrom;

    /// <summary>The width of the details beside the research tree on a wide page: the tree gets the rest.</summary>
    public static float ResearchDetailWidth(float pageWidth) => Math.Clamp(pageWidth * 0.32f, 340f, 560f);

    /// <summary>The largest and the smallest side of a cell of the classic designer's grid.</summary>
    public const float MaxCell = 46f, MinCell = 24f;

    /// <summary>The side of the square cells of a grid of <paramref name="columns"/> by <paramref name="rows"/> that fits an area, between <see cref="MinCell"/> (a larger grid then scrolls) and <see cref="MaxCell"/>.</summary>
    public static float GridCell(float width, float height, int columns, int rows, float gap)
    {
        float w = (width - gap * Math.Max(0, columns - 1)) / Math.Max(1, columns);
        float h = (height - gap * Math.Max(0, rows - 1)) / Math.Max(1, rows);
        return Math.Clamp(MathF.Floor(Math.Min(w, h)), MinCell, MaxCell);
    }

    /// <summary>How many columns of <paramref name="cell"/>-wide cells fit in <paramref name="width"/> with <paramref name="gap"/> between them (at least one).</summary>
    public static int Columns(float width, float cell, float gap) => Math.Max(1, (int)((width + gap) / (cell + gap)));
}
