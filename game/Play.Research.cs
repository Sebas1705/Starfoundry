using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The research queue in the running game (ADR 0067): the queue itself is the engine-free <see cref="ResearchQueue"/>; this part submits the research
/// it asks for as ordinary commands (after every tick and after every change), says what finished and keeps it with the save slot.
/// </summary>
public partial class Play
{
    private ResearchQueue? _researchQueue;

    private ResearchQueue Research => _researchQueue ??= new ResearchQueue(_content);

    /// <summary>Submits the research the queue wants the labs on, if they are not on it already.</summary>
    private void DispatchResearch()
    {
        if (Research.NextCommand(Net) is { } node) Send(new SetResearch(node));
    }

    /// <summary>After every tick: finished research leaves the queue and the next one starts with the following tick, before the belts move.</summary>
    private void PumpResearch()
    {
        if (_demo) return; // the scripted overview picks its own research
        Research.Stepped();
        var finished = Research.Sync(Net);
        if (finished.Count > 0) ToastProduction(ResearchQueueView.FinishedToast(_content, Research, finished));
        DispatchResearch();
    }

    /// <summary>A loaded slot brings its queue (a save from before the queue keeps whatever it was researching).</summary>
    private void RestoreResearchQueue(string? saved)
    {
        Research.Restore(saved, Net);
        DispatchResearch();
    }

    private void ResearchNow(int node)
    {
        Research.Now(Net, node);
        QueueChanged(L("research.nowLab", Loc.Name("research", _content.Research[node].Id)));
    }

    private void QueueResearch(int node)
    {
        var added = Research.Add(Net, node);
        if (added.Count > 0) QueueChanged(L("research.queue.added", ResearchQueueView.List(_content, added)));
    }

    private void UnqueueResearch(int node)
    {
        var removed = Research.RemoveNode(Net, node);
        if (removed.Count > 0) QueueChanged(L("research.queue.removed", ResearchQueueView.List(_content, removed)));
    }

    private void RemoveQueued(QueuedResearch entry)
    {
        Research.Sync(Net);
        var removed = Research.Remove(Net, IndexOfQueued(entry));
        if (removed.Count > 0) QueueChanged(L("research.queue.removed", ResearchQueueView.List(_content, removed)));
    }

    private void MoveQueued(QueuedResearch entry, int delta)
    {
        Research.Sync(Net);
        if (Research.Move(Net, IndexOfQueued(entry), delta)) QueueChanged(null);
    }

    private void ClearResearchQueue()
    {
        Research.Sync(Net);
        if (Research.Count == 0) return;
        Research.Clear();
        QueueChanged(L("research.queue.cleared"));
    }

    private int IndexOfQueued(QueuedResearch entry)
    {
        for (int i = 0; i < Research.Count; i++)
            if (Research.Entries[i] == entry) return i;
        return -1; // it finished in the meantime
    }

    private void QueueChanged(string? toast)
    {
        DispatchResearch();
        if (toast is not null) ToastProduction(toast);
        _researchPanel?.Refresh(GetViewport().GetVisibleRect().Size);
    }
}
