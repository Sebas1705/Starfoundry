using System;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The ore zone layer of the map on the client (ADR 0063, addendum). What it may show follows what the design lets the ship know: the zone class of the loose rock (never an
/// ore, never a rock), out to the navigation range, the same horizon the navigation page uses for the clusters it charts from the seed; a bigger antenna charts farther. The
/// chart is sampled only while the layer is on and the map is open, and only again when the ship has crossed a whole square.
/// </summary>
public partial class Play
{
    private readonly OreZoneCache _oreCache = new();

    /// <summary>Set by a picture run: the layer shown or hidden whatever the saved setting says (nothing is written to the settings).</summary>
    private bool? _oreZonesShot;

    private bool OreZonesOn => _oreZonesShot ?? SettingsStore.Current.OreZones;

    /// <summary>True in a world whose rock field has ore zones to draw.</summary>
    private bool OreZonesAvailable => Net.HasOreClouds && Net.HasPlayer(Player) && Net.Galaxy is not null && Net.EffectiveField is not null;

    /// <summary>The layer button: on or off, remembered in the settings.</summary>
    private void ToggleOreZones()
    {
        bool on = !OreZonesOn;
        if (_oreZonesShot is not null) _oreZonesShot = on;
        else SettingsStore.Set(SettingsStore.Current with { OreZones = on });
    }

    /// <summary>The zone of a point in cells: 0 thin, 1 medium, 2 rich, -1 where the field has no rocks.</summary>
    private int OreZoneNumber(long x, long y, long z)
    {
        if (SectorField.BeyondAnchors(Net.EffectiveField!, Net.Galaxy!.Systems, x, y, z)) return -1;
        long cu = Units.CellUnits;
        return Net.OreZoneAt(x * cu, y * cu, z * cu)?.Zone ?? -1;
    }

    /// <summary>The chart round the ship, or null while the layer is off or the world has no ore zones.</summary>
    private MapPanel.OreMapData? BuildOreMap(System.Numerics.Vector3 nose)
    {
        if (!OreZonesOn || !OreZonesAvailable) return null;
        var (px, py, pz) = ShipCells();
        long nav = Net.NavRangeCells(Player);
        var spec = OreZoneChart.SpecFor(px, py, pz, nav);
        var cells = _oreCache.Get(Net, spec, OreZoneNumber);
        var (system, _) = NearestAnchor(px, py, pz);
        (double X, double Z)? anchor = null;
        string anchorName = "";
        if (system >= 0)
        {
            var s = Net.Galaxy!.Systems[system];
            anchor = (s.X - spec.CentreX, s.Z - spec.CentreZ);
            anchorName = s.Name;
        }
        return new MapPanel.OreMapData(cells, _oreCache.Version, spec, (px - spec.CentreX, pz - spec.CentreZ), nose, anchor, anchorName,
            Net.ScanRangeCells(Player), spec.ReachCells, OreZoneChart.CellOf(OreZoneNumber(px, py, pz)));
    }
}
