using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>Layout and text of the statistics panel (ADR 0075), engine-free: how many rows fit a page, which rows a page shows and how figures read.</summary>
public static class ProductionView
{
    /// <summary>The heights of an item row and of a stalled-machine entry (two lines), in pixels.</summary>
    public const float ItemRow = 22f, StallRowHeight = 40f;

    /// <summary>How many rows of a height fit in a space, at least one.</summary>
    public static int RowsFor(float space, float row) => Math.Max(1, (int)(space / row));

    /// <summary>The pages needed for both lists, at least one.</summary>
    public static int Pages(int items, int itemsPerPage, int stalls, int stallsPerPage) =>
        Math.Max(1, Math.Max(Ceil(items, itemsPerPage), Ceil(stalls, stallsPerPage)));

    private static int Ceil(int n, int per) => (n + per - 1) / per;

    /// <summary>The rows of a list on a page. A list shorter than the other one stays on its last page instead of going blank.</summary>
    public static (int From, int Count) Slice(int total, int perPage, int page)
    {
        if (total <= 0) return (0, 0);
        int at = Math.Clamp(page, 0, Ceil(total, perPage) - 1) * perPage;
        return (at, Math.Min(perPage, total - at));
    }

    /// <summary>A rate per minute: one decimal below ten, none above.</summary>
    public static string Rate(double perMinute) => MachineView.PerMinuteText(perMinute);

    /// <summary>The balance of an item with its sign.</summary>
    public static string Balance(double net) => Math.Abs(net) < 0.05 ? "0" : (net > 0 ? "+" : "-") + MachineView.PerMinuteText(Math.Abs(net));

    /// <summary>The Loc key of a reason. Keys that name an item take it as {0}.</summary>
    public static string ReasonKey(StallState state) => "stats.why." + char.ToLowerInvariant(state.ToString()[0]) + state.ToString()[1..];

    /// <summary>A share of the window as a whole percentage, never 0 for something that happened.</summary>
    public static int Percent(double share) => share <= 0 ? 0 : Math.Clamp((int)Math.Round(share * 100), 1, 100);

    /// <summary>The time the figures cover: "45 s", "1 min", "4.5 min".</summary>
    public static string Span(long ticks)
    {
        double s = ticks / (double)Units.TicksPerSecond;
        return s < 60 ? Math.Floor(s).ToString("0", Loc.Culture) + " s" : (s / 60).ToString("0.#", Loc.Culture) + " min";
    }
}
