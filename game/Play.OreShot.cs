using System;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// <c>--ore-shot=path</c> (ADR 0063 and 0064, addenda): a scripted run of the campaign with a station founded beside the ship and the rock marks shown. It saves the HUD at home
/// (<c>path.near.png</c>), the map page without the ore zone layer (<c>path.map.png</c>), with it (<c>path.ore.png</c>), turned (<c>path.turned.png</c>) and at the edge of the
/// rock field (<c>path.edge.png</c>), then the HUD ten gigametres from home looking back (<c>path.far.png</c>) and again with a destination and a deposit marked by hand
/// (<c>path.marked.png</c>). It prints every HUD mark of the HUD pictures and how often the chart was sampled, then quits. Nothing is written to the settings.
/// </summary>
public partial class Play
{
    private string? _oreShotPath;
    private int _oreShotPhase, _oreShotWait;
    private (long X, long Y, long Z) _oreShotHome;

    private void OreShotSetup(string[] args)
    {
        _oreShotPath = args.FirstOrDefault(a => a.StartsWith("--ore-shot="))?["--ore-shot=".Length..];
        if (_oreShotPath is null) return;
        _wantCapture = false;
        _rockMarksShot = false;
        _oreZonesShot = false;
    }

    /// <summary>Prints what sampling a whole chart afresh costs (it happens when the ship crosses a square, not every frame).</summary>
    private void TimeOreSampling()
    {
        var (px, py, pz) = ShipCells();
        var spec = OreZoneChart.SpecFor(px, py, pz, Net.NavRangeCells(Player));
        var cells = new OreCell[spec.Size * spec.Size];
        OreZoneChart.Sample(spec, OreZoneNumber, cells); // warm
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 5; i++) OreZoneChart.Sample(spec, OreZoneNumber, cells);
        GD.Print($"ORESHOT sampling {spec.Size}x{spec.Size} squares of {spec.Step} cells: {clock.Elapsed.TotalMilliseconds / 5:F1} ms");
    }

    private void OreShotFrame()
    {
        if (_oreShotPath is null || ShipStruct < 0 || !HasBubbles || !Net.HasPlayer(Player)) return;
        _wantCapture = false;
        bool Wait(int frames) { if (++_oreShotWait < frames) return true; _oreShotWait = 0; _oreShotPhase++; return false; }
        void Next() { _oreShotWait = 0; _oreShotPhase++; }
        void Save(string suffix)
        {
            ShotFile.Save(GetViewport(), _oreShotPath + suffix, "ORESHOT");
            var (px, py, pz) = ShipCells();
            GD.Print($"ORESHOT state {suffix} ship=({px},{py},{pz}) chartSamples={_oreCache.Version}");
        }
        void Marks(string when)
        {
            GD.Print($"ORESHOT marks {when}: {_markers.Current.Count} (visible={_markers.Visible})");
            foreach (var m in _markers.Current) GD.Print($"ORESHOT   {m.Text} [priority {m.Priority}, {Metric.Length(Physical.Metres(m.Place.Distance), Loc.Culture)}]");
        }
        switch (_oreShotPhase)
        {
            case 0:
            {
                var o = ShipCells();
                _oreShotHome = o;
                long cu = Units.CellUnits;
                int station = Net.CreateStructure(Player, StructureKind.Station, (o.X + 10) * cu, o.Y * cu, (o.Z - 60) * cu);
                Net.AddStructureModuleUnchecked(station, 0, 0, 0, ModuleKind.Core);
                _structureVersion = -1;
                _rockMarksShot = true;
                AimShipAt(o.X, o.Y, o.Z, o.X + 10, o.Y, o.Z - 60);
                Send(new Scan());
                Next();
                break;
            }
            case 1: if (Wait(60)) break; Marks("at home"); Save(".near.png"); OpenComputer(ComputerTab.Map); break;
            case 2: if (Wait(30)) break; Save(".map.png"); _oreZonesShot = true; break;
            case 3: if (Wait(30)) break; Save(".ore.png"); TimeOreSampling(); _map.Orbit(0.9f, 0f); break;
            case 4:
            {
                if (Wait(30)) break;
                Save(".turned.png");
                _map.ResetView();
                var sys = Net.Galaxy!.Systems[Math.Max(0, NearestAnchor(_oreShotHome.X, _oreShotHome.Y, _oreShotHome.Z).System)];
                TeleportShipToCells(sys.X + 520_000, sys.Y, sys.Z + 60_000);
                break;
            }
            case 5:
            {
                if (Wait(60)) break;
                Save(".edge.png");
                CloseComputer();
                var h = _oreShotHome;
                long x = h.X + 7_000_000_000, y = h.Y + 1_000_000_000, z = h.Z + 7_000_000_000;
                TeleportShipToCells(x, y, z);
                AimShipAt(x, y, z, h.X, h.Y, h.Z);
                break;
            }
            case 6:
            {
                if (Wait(60)) break;
                Marks("ten gigametres from home");
                Save(".far.png");
                MarkDeposit(_selectedDeposit);
                _selectedSystem = Math.Max(0, NearestAnchor(_oreShotHome.X, _oreShotHome.Y, _oreShotHome.Z).System);
                _systemChosenByPlayer = true;
                break;
            }
            case 7: if (Wait(60)) break; Marks("with a deposit and a destination marked"); Save(".marked.png"); GetTree().Quit(); break;
        }
    }
}
