namespace Starfoundry.Sim;

public sealed partial class BeltNetwork
{
    // Read-only figures for the production statistics panel (ADR 0075). Nothing in the simulation reads them, so they are not part of
    // the state hash, of validation or of the command log: a replay rebuilds them as it goes.

    private long[]? _used;

    /// <summary>
    /// Units of an item used up so far: craft inputs (machines and the ship's workbench), research fed by labs, turret ammunition,
    /// repair items, reactor fuel and the ship guns. Items that only move (belts, unloaders, depots, hands) and building costs are not counted.
    /// </summary>
    public long UsedTotal(int item) => _used is { } u && (uint)item < (uint)u.Length ? u[item] : 0;

    /// <summary>True while a belt that feeds the machine carries any item.</summary>
    public bool HasItemsOnFeedingBelt(int machine)
    {
        foreach (int s in GetMachine(machine).InputsFrom)
            if (_segs[s]!.Count > 0) return true;
        return false;
    }

    private void CountUsed(int item, int count)
    {
        _used ??= new long[Content?.Items.Count ?? 0];
        if ((uint)item < (uint)_used.Length) _used[item] += count;
    }
}
