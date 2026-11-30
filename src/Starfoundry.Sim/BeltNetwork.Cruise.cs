namespace Starfoundry.Sim;

/// <summary>
/// The cruise drive and its approach governor (ADR 0053, stage 2 slice). Cruise is a flight mode for the empty void between the systems and the rock clusters, kilometres wide: the engines spin up to
/// the cruise speed in seconds and the ship keeps its course. A governor keeps it from ever arriving fast: the allowed speed is a function of the position only, the braking curve to the edge of the
/// nearest <em>zone</em> (a system's radius, a cluster's reach plus a few field sectors), so with no zone nearby cruise speed is allowed and near one it drops to boost speed. Everything is integer maths.
/// </summary>
public sealed partial class BeltNetwork
{
    /// <summary>True when the player's cruise drive is engaged.</summary>
    public bool IsCruising(int player) => _players.TryGetValue(player, out var p) && p.Cruise;

    /// <summary>Engages or releases the cruise drive (see <see cref="SetCruise"/>). The caller checked <see cref="CanCruise"/>.</summary>
    public void SetCruise(int player, bool on)
    {
        var p = GetOrCreatePlayer(player);
        if (on == p.Cruise) return;
        p.Cruise = on;
        if (on) ClearMining(p); // a ship under way is not mining
    }

    /// <summary>True when the cruise drive may be engaged here and now: the world has the scale, the ship has inertia, and the governor allows at least the drop-out speed at this position.</summary>
    public bool CanCruise(int player)
    {
        if (_scale is null || !FlightInertia || !_players.TryGetValue(player, out var p)) return false;
        return CruiseAllowedMilli(p, _scale) >= (long)_scale.Cruise.DropUnitsPerTick * 1000;
    }

    /// <summary>The speed the governor allows the ship at its position, in thousandths of a unit per tick (the cruise speed far from every zone; 0 without the world scale).</summary>
    public long CruiseAllowed(int player) =>
        _scale is not null && _players.TryGetValue(player, out var p) ? CruiseAllowedMilli(p, _scale) : 0;

    /// <summary>The distance in units from a point to the edge of the nearest zone (0 inside one), or <see cref="long.MaxValue"/> when none is within <paramref name="horizonUnits"/>.</summary>
    public long ZoneEdgeDistance(long xUnits, long yUnits, long zUnits, long horizonUnits) =>
        _scale is null ? long.MaxValue : ZoneEdge(xUnits, yUnits, zUnits, horizonUnits, _scale);

    private long CruiseAllowedMilli(Player p, WorldScaleRules sc) => _bubbles is null ? FieldAllowedMilli(p, sc) : BubbleLimit(p, sc).Allowed;

    /// <summary>The governor of the field regime (and of every world without bubbles): the braking curve to the nearest system or cluster zone, with the field cruise speed as the cap.</summary>
    private long FieldAllowedMilli(Player p, WorldScaleRules sc)
    {
        long cap = (long)sc.Cruise.SpeedUnitsPerTick * 1000;
        long k = 2000 * sc.Cruise.CurveMilli;
        long horizon = cap * cap / k + 1;
        long d = ZoneEdge(p.X, p.Y, p.Z, horizon, sc);
        return d >= horizon ? cap : Math.Min(cap, IntMath.ISqrt(k * d));
    }

    private long ZoneEdge(long x, long y, long z, long horizon, WorldScaleRules sc)
    {
        long best = long.MaxValue, cu = Units.CellUnits;
        if (Galaxy is { } g)
        {
            long r = (long)g.Rules.SystemRadiusCells * cu;
            foreach (var s in g.Systems) best = Math.Min(best, SphereEdge(x, y, z, s.X * cu, s.Y * cu, s.Z * cu, r, horizon));
        }
        if (_clusters is not null && _field is not null && Galaxy is not null)
        {
            long zone = _rocks?.ZoneCells ?? (long)sc.Cruise.ZoneSectors * _field.SectorCells;
            long box = horizon / cu + 1 + _clusters.MaxReachCells + zone;
            long cx = x / cu, cy = y / cu, cz = z / cu;
            foreach (var p in ClusterField.ParentsInBox(_field, _clusters, Galaxy.Seed, cx - box, cx + box, cy - box, cy + box, cz - box, cz + box, Rules.LegacyResources ? 100 : Rules.ResourceDensityPercent, Galaxy.Systems))
            {
                if (ParentBeyondField(p)) continue;
                best = Math.Min(best, SphereEdge(x, y, z, p.X * cu + cu / 2, p.Y * cu + cu / 2, p.Z * cu + cu / 2, (p.Radius + zone) * cu, horizon));
            }
        }
        return best;
    }

    /// <summary>Distance from a point to the surface of a sphere (0 inside), or <see cref="long.MaxValue"/> when farther than the horizon. Checked by box first, so the squares stay small.</summary>
    private static long SphereEdge(long x, long y, long z, long cx, long cy, long cz, long r, long horizon)
    {
        long reach = r + horizon, dx = x - cx, dy = y - cy, dz = z - cz;
        if (Math.Abs(dx) > reach || Math.Abs(dy) > reach || Math.Abs(dz) > reach) return long.MaxValue;
        long d2 = IntMath.Dist2(dx, dy, dz);
        if (d2 <= r * r) return 0;
        long d = IntMath.ISqrt(d2) - r;
        return d > horizon ? long.MaxValue : d;
    }

    /// <summary>
    /// The speed update of the cruise drive inside <see cref="MoveInertial"/>: replaces the intent target while engaged and caps the speed to what the governor allows.
    /// Returns the cruise acceleration rate when the drive is pushing, 0 otherwise. Cruise drops out (and releases) when the governor leaves less than the drop-out speed, on a power brownout or without a course.
    /// </summary>
    private void CruiseTarget(Player p, Structure s, long full, ref long tx, ref long ty, ref long tz, out bool pushing)
    {
        pushing = false;
        if (_scale is not { } sc || !p.Cruise) return;
        long allowed = CruiseAllowedMilli(p, sc);
        if (allowed < (long)sc.Cruise.DropUnitsPerTick * 1000 || s.Satisfaction < PowerRules.FullSatisfaction) { p.Cruise = false; return; }
        long vx = p.VelX, vy = p.VelY, vz = p.VelZ;
        long ix = tx, iy = ty, iz = tz;
        if ((ix | iy | iz) == 0) { ix = vx; iy = vy; iz = vz; } // no key held: keep the course
        long len = IntMath.ISqrt((Int128)ix * ix + (Int128)iy * iy + (Int128)iz * iz);
        if (len == 0) return;
        tx = (long)((Int128)ix * allowed / len); ty = (long)((Int128)iy * allowed / len); tz = (long)((Int128)iz * allowed / len);
        pushing = true;
    }

    /// <summary>The hard cap of the governor: a speed above both the engines and the allowed speed is shed at the braking rate of the drive, keeping the heading. Position-only, so no flight can outrun the curve.</summary>
    private void CruiseCap(Player p, long full)
    {
        if (_scale is not { } sc) return;
        Int128 v2 = (Int128)p.VelX * p.VelX + (Int128)p.VelY * p.VelY + (Int128)p.VelZ * p.VelZ;
        if (v2 <= (Int128)full * full) return;
        long len = IntMath.ISqrt(v2), allowed, brake = sc.Cruise.BrakeMilli;
        if (_bubbles is { } b)
        {
            var (a, system) = BubbleLimit(p, sc);
            allowed = a;
            if (system) brake = b.BrakeMilli;
        }
        else allowed = FieldAllowedMilli(p, sc);
        long limit = Math.Max(full, allowed);
        if (len <= limit) return;
        long next = Math.Max(limit, len - brake);
        p.VelX = (long)((Int128)p.VelX * next / len); p.VelY = (long)((Int128)p.VelY * next / len); p.VelZ = (long)((Int128)p.VelZ * next / len);
    }

    // ---- the system regime (ADR 0056) -------------------------------------------------------------------------------------------------

    /// <summary>The system bubbles of this world (ADR 0056), or null: content without the block, a legacy world, or one without the rock scale.</summary>
    public BubbleRules? Bubbles => _bubbles;

    /// <summary>The cells around a system anchor within which the cruise governor is the field's: the field radius, the reach of a cluster and its zone. Beyond it the system regime applies. 0 without bubbles.</summary>
    public long FieldRegionCells => _regionUnits / Units.CellUnits;

    /// <summary>The squared distance in units from a point to the anchor of the nearest system, in 128 bits, and that system's index (-1 without a galaxy).</summary>
    private (Int128 D2, int System) NearestAnchor(long x, long y, long z)
    {
        Int128 best = Int128.MaxValue, cu = Units.CellUnits;
        int found = -1;
        if (Galaxy is not { } g) return (best, found);
        foreach (var s in g.Systems)
        {
            Int128 dx = s.X * cu - x, dy = s.Y * cu - y, dz = s.Z * cu - z, d = dx * dx + dy * dy + dz * dz;
            if (d < best) { best = d; found = s.Id; }
        }
        return (best, found);
    }

    /// <summary>True when the ship is in the system regime: a world with bubbles and the ship farther from every anchor than the rock field region.</summary>
    public bool InSystemRegime(int player) =>
        _bubbles is not null && _players.TryGetValue(player, out var p) && IsSystemRegime(p);

    private bool IsSystemRegime(Player p)
    {
        if (_bubbles is null) return false;
        var (d2, _) = NearestAnchor(p.X, p.Y, p.Z);
        return d2 > (Int128)_regionUnits * _regionUnits;
    }

    /// <summary>
    /// The speed the governor allows in a world with bubbles, in thousandths of a unit per tick, and whether the system regime is the one that applied. Near an anchor (the field region) it is the governor of
    /// ADR 0053. Beyond it the cap is the system cruise speed, and the position-only braking curve of every zone applies: the region of the nearest anchor, the planets, the structures of other ships and
    /// the heliopause. Around the region, a planet and a structure the curve ends at the field cruise speed (so the ship can arrive and fly on in the field regime); at the heliopause it ends at rest.
    /// </summary>
    private (long Allowed, bool System) BubbleLimit(Player p, WorldScaleRules sc)
    {
        var b = _bubbles!;
        var (d2, anchor) = NearestAnchor(p.X, p.Y, p.Z);
        if (d2 <= (Int128)_regionUnits * _regionUnits) return (FieldAllowedMilli(p, sc), false);

        long cu = Units.CellUnits, vf = (long)sc.Cruise.SpeedUnitsPerTick * 1000, cap = (long)b.SpeedUnitsPerTick * 1000;
        Int128 k = (Int128)2000 * b.CurveMilli, kField = (Int128)2000 * sc.Cruise.CurveMilli;
        long allowed = cap;
        long dAnchor = IntMath.ISqrt(d2);

        // the rock field region of the nearest anchor: the curve ends at the field cruise speed
        allowed = Math.Min(allowed, IntMath.ISqrt((Int128)vf * vf + k * (dAnchor - _regionUnits)));

        // the heliopause: the ship comes to rest at the edge of its bubble
        long edge = b.RadiusCells * cu;
        if (dAnchor < edge) allowed = Math.Min(allowed, IntMath.ISqrt(k * (edge - dAnchor)));

        var g = Galaxy!;
        long zone = b.Planets.ZoneCells * cu;
        foreach (var pl in g.Planets)
            allowed = Math.Min(allowed, ZoneAllowed(p, pl.X * cu, pl.Y * cu, pl.Z * cu, pl.Radius * cu, zone, vf, k, kField));
        long structZone = StructureZoneCells * cu, structSolid = StructureSolidCells * cu;
        foreach (var s in _structures.Values)
        {
            if (s.Id == p.ShipStructure) continue;
            allowed = Math.Min(allowed, ZoneAllowed(p, s.OriginX, s.OriginY, s.OriginZ, structSolid, structZone, vf, k, kField));
        }
        return (Math.Max(0, allowed), true);
    }

    /// <summary>Radius in cells of the solid sphere the governor keeps clear around a structure in the system regime (its modules reach a few hundred metres).</summary>
    internal const long StructureSolidCells = 400;

    /// <summary>Cells beyond a structure's solid sphere over which the field cruise speed applies in the system regime.</summary>
    internal const long StructureZoneCells = 20_000;

    /// <summary>
    /// The speed one sphere allows: out in the system regime the curve of the system drive ends at the field cruise speed at the edge of its zone, inside the zone the curve of the field drive ends at rest
    /// at the solid surface (all in thousandths of a unit per tick).
    /// </summary>
    private static long ZoneAllowed(Player p, long cx, long cy, long cz, long solid, long zone, long vf, Int128 k, Int128 kField)
    {
        Int128 dx = p.X - cx, dy = p.Y - cy, dz = p.Z - cz;
        long dist = IntMath.ISqrt(dx * dx + dy * dy + dz * dz);
        long toSolid = dist - solid, toZone = toSolid - zone;
        if (toSolid <= 0) return 0;
        if (toZone > 0) return IntMath.ISqrt((Int128)vf * vf + k * toZone);
        return Math.Min(vf, IntMath.ISqrt(kField * toSolid));
    }

    /// <summary>Units beyond a planet's surface a ship that flew into it is put back to.</summary>
    internal const long PlanetSkinUnits = 600;

    /// <summary>A planet is solid: a move that ends inside one ends on its surface instead, with the speed gone.</summary>
    private bool ClampToPlanets(ref long nx, ref long ny, ref long nz)
    {
        if (_bubbles is null || Galaxy is not { } g) return false;
        long cu = Units.CellUnits;
        foreach (var pl in g.Planets)
        {
            Int128 dx = nx - pl.X * cu, dy = ny - pl.Y * cu, dz = nz - pl.Z * cu, r = (Int128)pl.Radius * cu, d2 = dx * dx + dy * dy + dz * dz;
            if (d2 >= r * r) continue;
            long len = IntMath.ISqrt(d2), surface = pl.Radius * cu + PlanetSkinUnits;
            if (len == 0) { dx = 0; dy = surface; dz = 0; len = surface; } // the exact centre: up
            nx = pl.X * cu + (long)(dx * surface / len); ny = pl.Y * cu + (long)(dy * surface / len); nz = pl.Z * cu + (long)(dz * surface / len);
            return true;
        }
        return false;
    }

    /// <summary>Keeps a ship inside the heliopause of its bubble: a move that would leave the sphere ends on it, with the speed gone.</summary>
    private bool ClampToBubble(Player p, long ox, long oy, long oz, ref long nx, ref long ny, ref long nz)
    {
        if (_bubbles is not { } b || Galaxy is null) return false;
        var (d2o, anchor) = NearestAnchor(ox, oy, oz);
        long cu = Units.CellUnits, edge = b.RadiusCells * cu;
        if (anchor < 0 || d2o > (Int128)edge * edge) return false; // not in a bubble: nothing to keep it in
        var s = Galaxy.Systems[anchor];
        Int128 dx = nx - s.X * cu, dy = ny - s.Y * cu, dz = nz - s.Z * cu;
        Int128 d2 = dx * dx + dy * dy + dz * dz;
        if (d2 <= (Int128)edge * edge) return false;
        long len = IntMath.ISqrt(d2);
        nx = s.X * cu + (long)(dx * edge / len); ny = s.Y * cu + (long)(dy * edge / len); nz = s.Z * cu + (long)(dz * edge / len);
        return true;
    }
}
