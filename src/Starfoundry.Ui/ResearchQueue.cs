using System.Globalization;
using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>One place in the research queue: a node and the level it is to reach (1 for an ordinary node, more for a repeatable one).</summary>
public readonly record struct QueuedResearch(int Node, int Level);

/// <summary>
/// The player's research queue (ADR 0067). It lives in the client: the simulation only ever knows the one node the labs work on, and the queue
/// chooses it with the ordinary <see cref="SetResearch"/> command, so a queued game replays from its command log like any other. The first entry is
/// the research in progress. Two invariants hold after every call: no entry is already finished, and every requirement of an entry is either
/// researched or earlier in the queue, so the first entry can always be researched.
/// <para>
/// Use: change the queue (<see cref="Add"/>, <see cref="Now"/>, <see cref="Remove"/>, <see cref="Move"/>, <see cref="Clear"/>), then submit what
/// <see cref="NextCommand"/> returns. After every simulation tick call <see cref="Stepped"/>, <see cref="Sync"/> and <see cref="NextCommand"/>.
/// </para>
/// </summary>
public sealed class ResearchQueue
{
    /// <summary>The longest saved form that is read back: far above every level of every node of the content.</summary>
    public const int MaxText = 8 * 1024;

    private readonly ContentDb _content;
    private List<QueuedResearch> _entries = new();
    private int? _requested; // the node of a command submitted and not applied yet (-1: stop)

    public ResearchQueue(ContentDb content) => _content = content;

    public IReadOnlyList<QueuedResearch> Entries => _entries;

    public int Count => _entries.Count;

    /// <summary>What the labs work on, counting a command that waits for the next tick; -1 for nothing.</summary>
    public int Current(BeltNetwork net) => _requested ?? net.CurrentResearch;

    /// <summary>The place of a node's first entry (0 is the research in progress), or -1.</summary>
    public int IndexOf(int node) => _entries.FindIndex(e => e.Node == node);

    /// <summary>How many levels of a node are queued.</summary>
    public int Queued(int node) => _entries.Count(e => e.Node == node);

    /// <summary>True when another level of the node can be queued: it has levels that are neither researched nor queued.</summary>
    public bool CanAdd(BeltNetwork net, int node) => _content.IsResearch(node) && net.ResearchLevel(node) + Queued(node) < _content.Research[node].MaxLevels;

    /// <summary>
    /// Brings the queue in step with the world: finished levels leave, requirements that went missing come back in front of what needs them, and a
    /// research the world works on that the queue does not know (an older save, a scripted run) is taken in at the front. Returns the entries that
    /// were finished.
    /// </summary>
    public IReadOnlyList<QueuedResearch> Sync(BeltNetwork net)
    {
        var finished = _entries.Where(e => _content.IsResearch(e.Node) && net.ResearchLevel(e.Node) >= e.Level).ToList();
        if (finished.Count > 0) _entries.RemoveAll(finished.Contains);
        Adopt(net);
        _entries = Ordered(net, _entries.Select(e => e.Node));
        return finished;
    }

    /// <summary>
    /// Queues the next level of a node at the end, after whatever it requires that is neither researched nor queued (requirements first). Returns what
    /// was added, in order; empty when every level of the node is researched or queued.
    /// </summary>
    public IReadOnlyList<QueuedResearch> Add(BeltNetwork net, int node)
    {
        Sync(net);
        if (!CanAdd(net, node)) return Array.Empty<QueuedResearch>();
        var before = _entries.ToHashSet();
        _entries = Ordered(net, _entries.Select(e => e.Node).Append(node));
        return _entries.Where(e => !before.Contains(e)).ToList();
    }

    /// <summary>
    /// Researches a node now: it moves to the front (queued first when it was not), behind only what it requires and is not researched yet. The rest of
    /// the queue keeps its order behind it. Does nothing for a finished node.
    /// </summary>
    public void Now(BeltNetwork net, int node)
    {
        Sync(net);
        if (!_content.IsResearch(node) || net.ResearchLevel(node) >= _content.Research[node].MaxLevels) return;
        var rest = _entries.Select(e => e.Node).ToList();
        var front = new List<int>();
        var seen = new HashSet<int>();
        void Pull(int n)
        {
            if (!seen.Add(n)) return;
            foreach (int r in _content.Research[n].Requires)
                if (net.ResearchLevel(r) == 0) Pull(r);
            rest.Remove(n); // the first queued level of it moves up; a node that was not queued is new at the front
            front.Add(n);
        }
        Pull(node);
        _entries = Ordered(net, front.Concat(rest));
    }

    /// <summary>
    /// Takes one entry out, and with it every entry that can no longer be researched without it. A repeatable node loses one level (the last one queued).
    /// Returns what left the queue, the entry asked for first.
    /// </summary>
    public IReadOnlyList<QueuedResearch> Remove(BeltNetwork net, int index)
    {
        if (index < 0 || index >= _entries.Count) return Array.Empty<QueuedResearch>();
        var before = _entries.ToList();
        var nodes = before.Select(e => e.Node).ToList();
        int removed = nodes[index];
        nodes.RemoveAt(index);
        for (bool again = true; again;)
        {
            again = false;
            for (int i = 0; i < nodes.Count; i++)
                if (_content.Research[nodes[i]].Requires.Any(r => net.ResearchLevel(r) == 0 && !nodes.Contains(r)))
                {
                    nodes.RemoveAt(i);
                    again = true;
                    break;
                }
        }
        _entries = Ordered(net, nodes);
        var kept = _entries.ToHashSet();
        return before.Where(e => !kept.Contains(e)).OrderByDescending(e => e.Node == removed).ToList();
    }

    /// <summary>Takes the last queued level of a node out (see <see cref="Remove"/>).</summary>
    public IReadOnlyList<QueuedResearch> RemoveNode(BeltNetwork net, int node)
    {
        Sync(net);
        return Remove(net, _entries.FindLastIndex(e => e.Node == node));
    }

    /// <summary>True when an entry can trade places with its neighbour (<paramref name="delta"/> -1 up, 1 down) without putting a node before something it requires.</summary>
    public bool CanMove(BeltNetwork net, int index, int delta)
    {
        int other = index + delta;
        if (delta is not (-1 or 1) || index < 0 || index >= _entries.Count || other < 0 || other >= _entries.Count) return false;
        if (_entries[index].Node == _entries[other].Node) return false; // two levels of one node: swapping them changes nothing
        var nodes = _entries.Select(e => e.Node).ToList();
        (nodes[index], nodes[other]) = (nodes[other], nodes[index]);
        return Valid(net, nodes);
    }

    /// <summary>Moves an entry one place; false when that is not allowed.</summary>
    public bool Move(BeltNetwork net, int index, int delta)
    {
        if (!CanMove(net, index, delta)) return false;
        var nodes = _entries.Select(e => e.Node).ToList();
        (nodes[index], nodes[index + delta]) = (nodes[index + delta], nodes[index]);
        _entries = Ordered(net, nodes);
        return true;
    }

    /// <summary>Empties the queue, the research in progress included (the labs keep what they were given).</summary>
    public void Clear() => _entries.Clear();

    /// <summary>
    /// The research to select now so that the labs work on the first entry (-1 to stop when the queue is empty), or null when they already do. The caller
    /// submits it as a <see cref="SetResearch"/> command; until <see cref="Stepped"/> it counts as done, so it is asked for only once.
    /// </summary>
    public int? NextCommand(BeltNetwork net)
    {
        int wanted = _entries.Count > 0 ? _entries[0].Node : -1;
        if (wanted == Current(net)) return null;
        _requested = wanted;
        return wanted;
    }

    /// <summary>A tick ran: every submitted command has been applied (or refused), so the world is the truth again.</summary>
    public void Stepped() => _requested = null;

    /// <summary>The saved form, <c>id@level</c> separated by commas (empty for an empty queue). Ids, not indices, so it reads back against the content it was saved with.</summary>
    public string Serialize() => string.Join(",", _entries.Select(e => _content.Research[e.Node].Id + "@" + e.Level.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// Replaces the queue with a saved one and fits it to the loaded world. Null (a save from before the queue) keeps whatever the world was researching;
    /// an empty text is a queue that was emptied, so <see cref="NextCommand"/> then stops a research the loaded world still has selected. Unknown nodes,
    /// levels already reached and damaged parts are ignored.
    /// </summary>
    public void Restore(string? text, BeltNetwork net)
    {
        _requested = null;
        _entries = new List<QueuedResearch>();
        if (text is null) { Sync(net); return; }
        if (text.Length > MaxText) text = text[..MaxText];
        var nodes = new List<int>();
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            int at = part.LastIndexOf('@');
            if (at <= 0 || !int.TryParse(part.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int level)) continue;
            int node = _content.Research.FirstOrDefault(r => r.Id == part[..at])?.Index ?? -1;
            if (node >= 0 && level > net.ResearchLevel(node) && level <= _content.Research[node].MaxLevels) nodes.Add(node);
        }
        _entries = Ordered(net, nodes);
    }

    private void Adopt(BeltNetwork net)
    {
        int current = Current(net);
        if (current >= 0 && IndexOf(current) < 0 && net.CanResearch(current))
            _entries.Insert(0, new QueuedResearch(current, net.ResearchLevel(current) + 1));
    }

    /// <summary>
    /// The nodes in the given order, made valid: a requirement that is not researched comes before what needs it (moved up when it is queued later, added
    /// when it is not queued), levels are numbered in order and levels beyond a node's last are dropped.
    /// </summary>
    private List<QueuedResearch> Ordered(BeltNetwork net, IEnumerable<int> order)
    {
        var pending = order.Where(_content.IsResearch).ToList();
        var result = new List<QueuedResearch>(pending.Count);
        var planned = new Dictionary<int, int>();
        var open = new HashSet<int>(); // guards against a cycle in the content
        int Planned(int n) => planned.TryGetValue(n, out int p) ? p : net.ResearchLevel(n);
        void Emit(int node)
        {
            if (Planned(node) >= _content.Research[node].MaxLevels || !open.Add(node)) return;
            foreach (int r in _content.Research[node].Requires)
            {
                if (Planned(r) > 0) continue;
                pending.Remove(r);
                Emit(r);
            }
            int level = Planned(node) + 1;
            planned[node] = level;
            result.Add(new QueuedResearch(node, level));
            open.Remove(node);
        }
        while (pending.Count > 0)
        {
            int next = pending[0];
            pending.RemoveAt(0);
            Emit(next);
        }
        return result;
    }

    private bool Valid(BeltNetwork net, IReadOnlyList<int> nodes)
    {
        var have = new HashSet<int>();
        foreach (int node in nodes)
        {
            if (_content.Research[node].Requires.Any(r => net.ResearchLevel(r) == 0 && !have.Contains(r))) return false;
            have.Add(node);
        }
        return true;
    }
}
