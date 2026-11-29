using System;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// <c>--system-shot=path</c> (ADR 0056): a scripted run that puts the ship in three places of the first system with bubbles and saves the cockpit view of each: beside the nearest
/// planet (<c>path.planet.png</c>, the planet is megametres away and drawn as an impostor), out in the void looking at a planet (<c>path.far.png</c>), at the edge of the
/// heliopause looking back at the star (<c>path.helio.png</c>), and the system view of the map (<c>path.map.png</c>, <c>path.map2.png</c> from another orbit angle). It prints what the
/// layers drew and the cruise hint, then quits.
/// </summary>
public partial class Play
{
    private string? _systemShotPath;
    private int _systemShotPhase, _systemShotWait;
    private int _systemShotPlanet = -1;

    private void SystemShotSetup(string[] args)
    {
        _systemShotPath = args.FirstOrDefault(a => a.StartsWith("--system-shot="))?["--system-shot=".Length..];
        if (_systemShotPath is not null) _wantCapture = false;
    }

    /// <summary>Points the ship's nose at a world position (in cells) from where it is.</summary>
    private void AimShipAt(double fromX, double fromY, double fromZ, double toX, double toY, double toZ)
    {
        var d = new Vector3((float)(toX - fromX), (float)(toY - fromY), (float)(toZ - fromZ)).Normalized();
        var up = Mathf.Abs(d.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        var q = Basis.LookingAt(d, up).GetRotationQuaternion();
        _shipQuat = new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W);
        _yaw = 0f; _pitch = 0f; // the pilot looks along the nose
    }

    private void SystemShotFrame()
    {
        if (_systemShotPath is null || !HasBubbles || ShipStruct < 0 || !Net.HasPlayer(Player)) return;
        void Save(string suffix)
        {
            string p = _systemShotPath + suffix;
            GetViewport().GetTexture().GetImage().SavePng(p);
            var (px, py, pz) = ShipCells();
            GD.Print($"SYSTEMSHOT saved {p} ship=({px},{py},{pz}) origin=({View.OriginX},{View.OriginY},{View.OriginZ}) planets={_planets?.PlanetsDrawn} stars={_planets?.StarsDrawn} " +
                     $"sun={Ambience.RealSunDirection.X:F2},{Ambience.RealSunDirection.Y:F2},{Ambience.RealSunDirection.Z:F2} hint=\"{CruiseHintText()}\" scan=\"{ScanVoidText()}\"");
        }
        bool Wait(int frames) { if (++_systemShotWait < frames) return true; _systemShotWait = 0; _systemShotPhase++; return false; }
        var g = Net.Galaxy!;
        var sys = g.Systems.FirstOrDefault(s => g.PlanetsOf(s.Id).Any()); // the first system with planets (a start system may have none)
        if (sys is null) { GD.Print("SYSTEMSHOT the galaxy has no planets"); GetTree().Quit(1); return; }
        if (_systemShotPlanet < 0) _systemShotPlanet = g.PlanetsOf(sys.Id).FirstOrDefault(-1);
        if (_systemShotPlanet < 0) { GD.Print("SYSTEMSHOT the first system has no planet"); GetTree().Quit(1); return; }
        var p0 = g.Planets[_systemShotPlanet];
        double ux = sys.X - p0.X, uy = sys.Y - p0.Y, uz = sys.Z - p0.Z, ul = Math.Sqrt(ux * ux + uy * uy + uz * uz);
        (ux, uy, uz) = (ux / ul, uy / ul, uz / ul);
        // a direction across the line to the star, so the planet shows a half phase
        double vx = -uz, vy = 0, vz = ux, vl = Math.Max(Math.Sqrt(vx * vx + vz * vz), 1e-9);
        (vx, vz) = (vx / vl, vz / vl);
        switch (_systemShotPhase)
        {
            case 0:
            {
                double r = p0.Radius * 3.0, k = 0.5;
                long x = (long)(p0.X + (ux * k + vx * 0.87) * r), y = (long)(p0.Y + (uy * k) * r), z = (long)(p0.Z + (uz * k + vz * 0.87) * r);
                TeleportShipToCells(x, y, z);
                AimShipAt(x, y, z, p0.X, p0.Y, p0.Z);
                _systemShotWait = 0; _systemShotPhase = 1;
                break;
            }
            case 1: if (Wait(60)) break; Save(".planet.png"); break;
            case 2:
            {
                double r = Net.Bubbles!.RadiusCells * 0.25;
                long x = (long)(sys.X + vx * r), y = (long)(sys.Y + 40_000_000), z = (long)(sys.Z + vz * r);
                TeleportShipToCells(x, y, z);
                AimShipAt(x, y, z, p0.X, p0.Y, p0.Z);
                _systemShotWait = 0; _systemShotPhase = 3;
                break;
            }
            case 3: if (Wait(60)) break; Save(".far.png"); break;
            case 4:
            {
                double r = Net.Bubbles!.RadiusCells * 0.97;
                long x = (long)(sys.X - vx * r), y = sys.Y, z = (long)(sys.Z - vz * r);
                TeleportShipToCells(x, y, z);
                AimShipAt(x, y, z, sys.X, sys.Y, sys.Z);
                _systemShotWait = 0; _systemShotPhase = 5;
                break;
            }
            case 5: if (Wait(60)) break; Save(".helio.png"); _mapOpen = true; break;
            case 6: _map.SetSystemView(true); if (Wait(30)) break; Save(".map.png"); _map.Orbit(1.2f, -0.5f); break;
            case 7: if (Wait(15)) break; Save(".map2.png"); GetTree().Quit(); break;
        }
    }
}
