using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>One row of the queue as the panel lists it.</summary>
/// <param name="Place">1 for the research in progress, then 2, 3...</param>
public sealed record ResearchQueueRow(int Place, QueuedResearch Entry, string Id, string Name, ResearchField Field, bool CanUp, bool CanDown);

/// <summary>The texts of the research queue (ADR 0067): the rows of the panel, the heading, the HUD lines and the lists of the toasts. Pure logic, tested without the engine.</summary>
public static class ResearchQueueView
{
    /// <summary>Most names a toast lists before it counts the rest.</summary>
    public const int ToastNames = 3;

    /// <summary>The name of a queued entry, with the level it is to reach for a repeatable node.</summary>
    public static string Name(ContentDb content, QueuedResearch e)
    {
        var def = content.Research[e.Node];
        string name = Loc.Name("research", def.Id);
        return def.MaxLevels <= 1 ? name : Loc.T("hud.level", name, e.Level, def.MaxLevels);
    }

    public static IReadOnlyList<ResearchQueueRow> Rows(ContentDb content, BeltNetwork net, ResearchQueue queue) =>
        queue.Entries.Select((e, i) => new ResearchQueueRow(i + 1, e, content.Research[e.Node].Id, Name(content, e), content.Research[e.Node].Field,
            queue.CanMove(net, i, -1), queue.CanMove(net, i, 1))).ToList();

    /// <summary>Several entries as one list ("A, B, C and 4 more").</summary>
    public static string List(ContentDb content, IReadOnlyList<QueuedResearch> entries)
    {
        string names = string.Join(", ", entries.Take(ToastNames).Select(e => Name(content, e)));
        return entries.Count <= ToastNames ? names : Loc.T("research.queue.more", names, entries.Count - ToastNames);
    }

    /// <summary>The research in progress as shown: the first of the queue, else what the world works on; null when nothing.</summary>
    private static (string Name, int Percent)? InProgress(ContentDb content, BeltNetwork net, ResearchQueue queue)
    {
        QueuedResearch e;
        if (queue.Count > 0) e = queue.Entries[0];
        else if (queue.Current(net) is int node && node >= 0) e = new QueuedResearch(node, net.ResearchLevel(node) + 1);
        else return null;
        long needed = 0, delivered = 0;
        foreach (var c in net.ResearchCost(e.Node))
        {
            needed += c.Count;
            delivered += Math.Min(c.Count, net.ResearchProgress(e.Node, c.Item));
        }
        return (Name(content, e), needed == 0 ? 0 : (int)(delivered * 100 / needed));
    }

    /// <summary>The line beside the panel's title: what is in progress and what comes next.</summary>
    public static string Heading(ContentDb content, BeltNetwork net, ResearchQueue queue)
    {
        if (InProgress(content, net, queue) is not { } now) return Loc.T("research.currentNone");
        string current = $"{now.Name} ({now.Percent}%)";
        return queue.Count > 1 ? Loc.T("research.queue.currentNext", current, Name(content, queue.Entries[1])) : Loc.T("research.current", current);
    }

    /// <summary>The two HUD lines (current, next), or none while nothing is researched.</summary>
    public static IReadOnlyList<string> HudLines(ContentDb content, BeltNetwork net, ResearchQueue queue) =>
        InProgress(content, net, queue) is { } now ? new[] { Loc.T("hud.queue.current", now.Name, now.Percent), NextLine(content, queue) } : Array.Empty<string>();

    /// <summary>What comes after the research in progress, with how many more are behind it.</summary>
    public static string NextLine(ContentDb content, ResearchQueue queue) => queue.Count switch
    {
        <= 1 => Loc.T("hud.queue.nothing"),
        2 => Loc.T("hud.queue.next", Name(content, queue.Entries[1])),
        _ => Loc.T("hud.queue.nextMore", Name(content, queue.Entries[1]), queue.Count - 2),
    };

    /// <summary>The toast when research leaves the queue because it is finished.</summary>
    public static string FinishedToast(ContentDb content, ResearchQueue queue, IReadOnlyList<QueuedResearch> finished)
    {
        string done = List(content, finished);
        return queue.Count > 0 ? Loc.T("research.queue.finishedNext", done, Name(content, queue.Entries[0])) : Loc.T("research.queue.finishedLast", done);
    }
}
