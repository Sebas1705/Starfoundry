using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>What a machine is doing, for the statistics panel (ADR 0075). Everything but <see cref="Working"/> costs production.</summary>
public enum StallState { Working, LowPower, NoPower, MissingInput, OutputFull, NoDeposit, DepositEmpty, NoBelt, StorageFull, NoResearch, Off, FilterBlocked, WrongItem }

/// <summary>How far back the statistics look.</summary>
public enum StatsWindow { Minute, FiveMinutes }

/// <summary>What was made and used of one item per minute, over the window.</summary>
public readonly record struct ItemRate(int Item, double Made, double Used)
{
    public double Net => Made - Used;

    /// <summary>More is used than made: the item runs out unless something is stored.</summary>
    public bool Short => Net < -0.05;
}

/// <summary>Machines of one type held up for one reason. <paramref name="Item"/> is the missing or blocked item, or -1.</summary>
/// <param name="Now">Machines of the type in this state at the last sample.</param>
/// <param name="Total">Machines of the type at the last sample.</param>
/// <param name="Share">The part of the window the type's machines spent in this state, 0 to 1.</param>
public readonly record struct StallRow(int Type, StallState State, int Item, int Now, int Total, double Share);

/// <summary>The figures of the statistics panel. <paramref name="Ticks"/> is the time they cover (0 while there is nothing to compare yet).</summary>
public sealed record ProductionReport(long Ticks, IReadOnlyList<ItemRate> Items, IReadOnlyList<StallRow> Stalls, int Machines, int Working)
{
    public static ProductionReport Empty { get; } = new(0, Array.Empty<ItemRate>(), Array.Empty<StallRow>(), 0, 0);
}

/// <summary>
/// Records what the world makes, uses and holds up over the last minutes (ADR 0075). It only reads the simulation: <see cref="Record"/> is
/// called after every step and takes a sample of the item totals once a second and of the machine states twice a second. A different world,
/// or a tick that is not the one after the last (a loaded save), starts the history again.
/// </summary>
public sealed class ProductionTracker
{
    /// <summary>Ticks between two samples of the item totals, and of the machine states.</summary>
    public const int TotalEvery = Units.TicksPerSecond, StateEvery = Units.TicksPerSecond / 2;

    /// <summary>The ticks a window covers.</summary>
    public static int WindowTicks(StatsWindow w) => (w == StatsWindow.Minute ? 60 : 300) * Units.TicksPerSecond;

    private readonly record struct Key(int Type, StallState State, int Item);

    private sealed record Totals(long Tick, long[] Made, long[] Used);

    private sealed record States(long Tick, Dictionary<Key, int> Count, Dictionary<int, int> PerType);

    private readonly List<Totals> _totals = new();
    private readonly List<States> _states = new();
    private BeltNetwork? _net;
    private long _last;

    public void Reset()
    {
        _totals.Clear();
        _states.Clear();
        _net = null;
        _last = 0;
    }

    public void Record(BeltNetwork net)
    {
        if (!ReferenceEquals(net, _net) || net.Tick < _last || net.Tick > _last + 1) Reset();
        _net = net;
        _last = net.Tick;
        if (net.Content is not { } content) return;
        long longest = WindowTicks(StatsWindow.FiveMinutes);

        if (_totals.Count == 0 || net.Tick - _totals[^1].Tick >= TotalEvery)
        {
            var made = new long[content.Items.Count];
            var used = new long[content.Items.Count];
            for (int i = 0; i < made.Length; i++) { made[i] = net.ProducedTotal(i); used[i] = net.UsedTotal(i); }
            _totals.Add(new Totals(net.Tick, made, used));
            // one sample at or before the start of the longest window stays, as its base
            while (_totals.Count > 1 && net.Tick - _totals[1].Tick >= longest) _totals.RemoveAt(0);
        }

        if (_states.Count == 0 || net.Tick - _states[^1].Tick >= StateEvery)
        {
            var count = new Dictionary<Key, int>();
            var perType = new Dictionary<int, int>();
            for (int id = 0; id < net.MachineIdLimit; id++)
            {
                if (!net.IsMachineAlive(id)) continue;
                var info = net.GetMachineInfo(id);
                if (Classify(net, info) is not { } c) continue;
                var key = new Key(info.Type, c.State, c.Item);
                count[key] = count.GetValueOrDefault(key) + 1;
                perType[info.Type] = perType.GetValueOrDefault(info.Type) + 1;
            }
            _states.Add(new States(net.Tick, count, perType));
            while (net.Tick - _states[0].Tick >= longest) _states.RemoveAt(0);
        }
    }

    /// <summary>The figures over a window, or over what has been recorded while that is shorter.</summary>
    public ProductionReport Report(StatsWindow window)
    {
        if (_totals.Count == 0 || _states.Count == 0) return ProductionReport.Empty;
        long span = WindowTicks(window);
        var now = _totals[^1];
        var states = _states[^1];

        var from = _totals[0];
        foreach (var t in _totals)
        {
            if (t.Tick > now.Tick - span) break;
            from = t;
        }
        long ticks = now.Tick - from.Tick;
        var items = new List<ItemRate>();
        if (ticks > 0)
        {
            double perMinute = 60.0 * Units.TicksPerSecond / ticks;
            for (int i = 0; i < now.Made.Length; i++)
            {
                long made = now.Made[i] - from.Made[i], used = now.Used[i] - from.Used[i];
                if (made != 0 || used != 0) items.Add(new ItemRate(i, made * perMinute, used * perMinute));
            }
        }

        var sum = new Dictionary<Key, int>();
        var perType = new Dictionary<int, int>();
        foreach (var s in _states)
        {
            if (states.Tick - s.Tick >= span) continue;
            foreach (var (k, n) in s.Count) sum[k] = sum.GetValueOrDefault(k) + n;
            foreach (var (type, n) in s.PerType) perType[type] = perType.GetValueOrDefault(type) + n;
        }
        // a type with no machine left drops out; a state that has passed stays while it is inside the window
        var stalls = sum.Where(p => p.Key.State != StallState.Working && states.PerType.ContainsKey(p.Key.Type))
            .Select(p => new StallRow(p.Key.Type, p.Key.State, p.Key.Item, states.Count.GetValueOrDefault(p.Key), states.PerType[p.Key.Type], p.Value / (double)perType[p.Key.Type]))
            .OrderByDescending(r => r.Share * r.Total).ThenBy(r => r.Type).ThenBy(r => r.State).ThenBy(r => r.Item).ToList();

        // items that run short come first: they are what holds the factory up
        var ordered = items.OrderByDescending(r => r.Short).ThenBy(r => r.Item).ToList();
        int machines = states.PerType.Values.Sum();
        int working = states.Count.Where(p => p.Key.State == StallState.Working).Sum(p => p.Value);
        return new ProductionReport(ticks, ordered, stalls, machines, working);
    }

    /// <summary>
    /// What one machine is doing, or null for a machine the statistics leave out (walls, depots, unloaders and the ship's own).
    /// The item is the one it lacks or cannot put out, or -1.
    /// </summary>
    public static (StallState State, int Item)? Classify(BeltNetwork net, MachineInfo m)
    {
        var content = net.Content!;
        var def = content.Machines[m.Type];
        if (def.Role is not (MachineRole.Crafter or MachineRole.Drill or MachineRole.Lab or MachineRole.Turret or MachineRole.Repairer or MachineRole.Storage))
            return null;
        if (def.Role == MachineRole.Storage)
            return def.Storage is { } store && m.OutputItems >= store.Capacity ? (StallState.StorageFull, -1) : (StallState.Working, -1);

        if (def.Role is MachineRole.Crafter or MachineRole.Drill && m.Recipe < 0) return (StallState.Off, -1);

        // turrets stop below half power; everything else slows down and stops only with none
        bool turretRole = def.Role == MachineRole.Turret;
        bool powered = turretRole || def.PowerUse > 0;
        int power = powered ? net.PowerStatus(m.Structure).SatisfactionPermille : PowerRules.FullSatisfaction;
        if (power < (turretRole ? PowerRules.TurretMinSatisfaction : 1)) return (StallState.NoPower, -1);
        var running = (!turretRole && power < PowerRules.FullSatisfaction ? StallState.LowPower : StallState.Working, -1);

        if (def.Turret is { } turret)
            return net.MachineInCount(m.Id, turret.AmmoItem) > 0 ? running : Starved(net, m.Id, turret.AmmoItem);
        if (def.Repairer is { } repairer)
            return net.MachineInCount(m.Id, repairer.Item) > 0 ? running : Starved(net, m.Id, repairer.Item);
        if (def.Role == MachineRole.Lab)
        {
            int node = net.CurrentResearch;
            if (node < 0) return (StallState.NoResearch, -1);
            if (net.HasItemsOnFeedingBelt(m.Id)) return running;
            foreach (var c in net.ResearchCost(node))
                if (net.ResearchProgress(node, c.Item) < c.Count) return Starved(net, m.Id, c.Item);
            return running;
        }

        if (m.Crafting) return running;
        var recipe = content.Recipes[m.Recipe];
        foreach (var o in recipe.Outputs)
            if (net.MachineOutCount(m.Id, o.Item) + o.Count > 2 * o.Count)
                return net.FilterDeadEndItem(m.Id) is var held and >= 0 ? (StallState.FilterBlocked, held) : (StallState.OutputFull, o.Item);
        foreach (var i in recipe.Inputs)
            if (net.MachineInCount(m.Id, i.Item) < i.Count) return Starved(net, m.Id, i.Item);
        if (def.Role == MachineRole.Drill)
        {
            if (m.Deposit < 0) return (StallState.NoDeposit, -1);
            if (net.DepositRemaining(m.Deposit) < recipe.Outputs[0].Count) return (StallState.DepositEmpty, recipe.Outputs[0].Item);
        }
        return running; // everything is there: it starts on the next working tick
    }

    private static (StallState, int) Starved(BeltNetwork net, int machine, int item) =>
        net.FeedingSegmentCount(machine) == 0 ? (StallState.NoBelt, item)
        : net.WaitingInputItem(machine) is var wrong and >= 0 && wrong != item && !Takes(net, machine, wrong) ? (StallState.WrongItem, wrong) // a mixed belt jams the input (ADR 0072)
        : (StallState.MissingInput, item);

    private static bool Takes(BeltNetwork net, int machine, int item)
    {
        var content = net.Content!;
        var m = net.GetMachineInfo(machine);
        var def = content.Machines[m.Type];
        if (def.Turret is { } t) return t.AmmoItem == item;
        if (def.Repairer is { } r) return r.Item == item;
        return m.Recipe < 0 || content.Recipes[m.Recipe].Inputs.Any(i => i.Item == item);
    }
}
