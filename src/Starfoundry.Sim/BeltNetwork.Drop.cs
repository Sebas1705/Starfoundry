namespace Starfoundry.Sim;

public sealed partial class BeltNetwork
{
    private bool ActorNearShip(Player p, long x, long y, long z)
    {
        var (hx, hy, hz) = NearestHullPoint(p, x, y, z);
        long dx = hx - x, dy = hy - y, dz = hz - z, r = FeelRules.DropActorReachUnits;
        return IntMath.Dist2(dx, dy, dz) <= r * r;
    }

    /// <summary>True when a world point is inside a module box of the structure or within <see cref="FeelRules.RideReachUnits"/> of one (ADR 0060).</summary>
    private bool OnHull(Structure s, long x, long y, long z)
    {
        long r = FeelRules.RideReachUnits;
        foreach (var key in s.ModuleMap.Keys)
            if (BoxToPoint(s, key, x, y, z).D2 <= r * r) return true;
        return false;
    }

    /// <summary>Drops items from the person's inventory or the hold onto the ground (ADR 0038).</summary>
    internal Reject DropItemsCore(int player, ContainerRef from, int slot, int count, long x, long y, long z)
    {
        if (Rules.LegacyInventory || Rules.LegacyFeel) return Reject.NotAllowedHere;
        if (Content is null) return Reject.NoContent;
        if (!_players.TryGetValue(player, out var p) || p.RespawnRemaining > 0 || p.ShipLost) return Reject.InvalidArgument;
        if (from.Kind is not (ContainerKind.Person or ContainerKind.Hold)) return Reject.InvalidArgument;
        long lim = WorldLimit * 2L;
        if (Math.Abs(x) > lim || Math.Abs(y) > lim || Math.Abs(z) > lim) return Reject.InvalidArgument;
        if (!SlotAddressOk(from, slot, target: false)) return Reject.InvalidArgument;
        if (!ActorNearShip(p, x, y, z)) return Reject.OutOfRange;
        if (!Peek(p, from, slot, out int item, out int have) || have <= 0) return Reject.NotEnoughItems;
        int n = count <= 0 ? have : count;
        if (n > have) return Reject.NotEnoughItems;

        // ADR 0060: a stack dropped on the ship's own hull rides with it, in the ship's frame
        int ride = -1; long lx = 0, ly = 0, lz = 0;
        if (!Rules.LegacyRidingStacks && _structures.TryGetValue(p.ShipStructure, out var ship) && OnHull(ship, x, y, z))
        {
            ride = ship.Id;
            (lx, ly, lz) = WorldToStructure(ship, x, y, z);
        }

        OrePickup? target = null;
        long m = FeelRules.DropMergeUnits;
        foreach (var k in _pickups)
        {
            if (!k.Dropped || k.Item != item || k.Ship != ride) continue;
            long dx = ride >= 0 ? k.Lx - lx : k.X - x, dy = ride >= 0 ? k.Ly - ly : k.Y - y, dz = ride >= 0 ? k.Lz - lz : k.Z - z;
            if (IntMath.Dist2(dx, dy, dz) <= m * m && (long)k.Count + n <= int.MaxValue / 2) { target = k; break; }
        }
        if (target is null && _pickups.Count >= FeelRules.MaxPickups) return Reject.NoRoom;

        Take(p, from, slot, item, n);
        if (target is not null) { target.Count += n; target.Life = FeelRules.DropLifeTicks; }
        else
        {
            var stack = new OrePickup { Id = _nextPickupId++, Item = item, Count = n, Source = -1, Dropped = true, Life = FeelRules.DropLifeTicks, X = x, Y = y, Z = z, Ship = ride, Lx = lx, Ly = ly, Lz = lz };
            if (ride >= 0) RideWithShip(stack);
            _pickups.Add(stack);
        }
        return Reject.None;
    }

    /// <summary>Picks a stack up by hand (ADR 0038): the person's inventory first, then the hold.</summary>
    internal Reject PickUpCore(int player, int entity, bool seated, long x, long y, long z)
    {
        if (Rules.LegacyInventory || Rules.LegacyFeel) return Reject.NotAllowedHere;
        if (Content is null) return Reject.NoContent;
        if (!_players.TryGetValue(player, out var p) || p.RespawnRemaining > 0 || p.ShipLost) return Reject.InvalidArgument;
        OrePickup? k = null;
        foreach (var q in _pickups) if (q.Id == entity) { k = q; break; }
        if (k is null) return Reject.InvalidArgument;

        if (seated)
        {
            var (hx, hy, hz) = NearestHullPoint(p, k.X, k.Y, k.Z);
            long dx = hx - k.X, dy = hy - k.Y, dz = hz - k.Z, r = FeelRules.TractorRangeUnits;
            if (IntMath.Dist2(dx, dy, dz) > r * r) return Reject.OutOfRange;
        }
        else
        {
            if (!ActorNearShip(p, x, y, z)) return Reject.OutOfRange;
            long dx = k.X - x, dy = k.Y - y, dz = k.Z - z, r = FeelRules.HandReachUnits;
            if (IntMath.Dist2(dx, dy, dz) > r * r) return Reject.OutOfRange;
        }

        int left = k.Count, taken = 0;
        int bag = Math.Max(0, RoomFor(p, ContainerRef.Person, InventoryRules.AnySlot, k.Item));
        int toBag = Math.Min(left, bag);
        if (toBag > 0) { Put(p, ContainerRef.Person, InventoryRules.AnySlot, k.Item, toBag); left -= toBag; taken += toBag; }
        if (left > 0)
        {
            int toHold = Math.Min(left, Math.Max(0, HoldCapacityOf(p) - p.HoldTotal - p.ShipReserved));
            if (toHold > 0) { AddToHold(p, k.Item, toHold); left -= toHold; taken += toHold; }
        }
        if (taken == 0) return Reject.NoRoom;
        k.Count = left;
        if (left == 0) _pickups.Remove(k);
        _pickupEvents.Add(new PickupEvent(PickupEventKind.Collected, k.Source, k.Item, taken));
        return Reject.None;
    }
}
