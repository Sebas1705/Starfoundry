using System;
using System.Collections.Generic;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The marks on rocks and deposits (off by default, J toggles, X peeks while held) and the one distance every rock readout uses: the gap from the
/// ship's hull to the rock's surface (<see cref="RockRange"/>). The marker, the target card, the selected-deposit line, the navigation page and the
/// hazard warning all call <see cref="RockGap"/>, so they cannot disagree.
/// </summary>
public partial class Play
{
    /// <summary>The rock key is held past a tap with nothing open: the rock marks show for as long as it is down.</summary>
    private bool _rockPeek;

    /// <summary>When the rock key went down (seconds), or -1 while it is up.</summary>
    private double _rockKeyDownAt = -1;

    /// <summary>A press shorter than this is a tap (toggle); a longer one is a peek.</summary>
    private const double RockTapSeconds = 0.28;

    private Button _btnRockMarks = null!;

    /// <summary>Set by <c>--rock-marks=on|off</c> for a picture: the marks shown or hidden whatever the saved setting says (nothing is written to the settings).</summary>
    private bool? _rockMarksShot;

    private bool RockMarksOn => _rockMarksShot ?? SettingsStore.Current.RockMarks;

    /// <summary>Whether the rock and deposit marks are drawn this frame: the setting, or the peek key.</summary>
    private bool RockMarksNow => RockMarksOn || _rockPeek;

    /// <summary>
    /// One key, two gestures: a tap toggles the marks (remembered in the settings), holding it shows them for as long as it is down. Read by polling
    /// each frame, like the other held keys, so a rebound key works the same.
    /// </summary>
    private void UpdateRockPeek()
    {
        bool allowed = !_demo && !_paused && !PanelOpen() && !_mapOpen && _uiFocusFree() && !KeyBindingsPage.Capturing;
        bool down = allowed && HeldKeys.Down("rockMarks", 0);
        double now = Time.GetTicksMsec() / 1000.0;
        if (down && _rockKeyDownAt < 0) _rockKeyDownAt = now;
        else if (!down && _rockKeyDownAt >= 0)
        {
            if (allowed && now - _rockKeyDownAt < RockTapSeconds) ToggleRockMarks();
            _rockKeyDownAt = -1;
        }
        _rockPeek = down && now - _rockKeyDownAt >= RockTapSeconds;
        if (_btnRockMarks is not null) _btnRockMarks.SetPressedNoSignal(RockMarksNow);
    }

    /// <summary>The small HUD toggle under the speed readout: lit while the rock marks show.</summary>
    private void BuildRockMarksButton(Container parent)
    {
        _btnRockMarks = MakeButton("", ToggleRockMarks, toggle: true);
        _btnRockMarks.AddThemeFontSizeOverride("font_size", 11);
        _btnRockMarks.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _btnRockMarks.CustomMinimumSize = new Vector2(0f, 20f);
        parent.AddChild(_btnRockMarks);
    }

    /// <summary>Text and tooltip of the toggle in the current language (called when the HUD text refreshes).</summary>
    private void UpdateRockMarksButtonText()
    {
        if (_btnRockMarks is null) return;
        _btnRockMarks.Text = $"{L("hud.marks")} [{InputActions.PrimaryCap("rockMarks")}]";
        _btnRockMarks.TooltipText = L("act.rockMarks.hint");
    }

    /// <summary>J: the rock marks on or off, remembered in the settings.</summary>
    private void ToggleRockMarks()
    {
        bool on = !RockMarksOn;
        if (_rockMarksShot is not null) _rockMarksShot = on;
        else SettingsStore.Set(SettingsStore.Current with { RockMarks = on });
        Toast(L(on ? "toast.rockMarksOn" : "toast.rockMarksOff"), 2.5);
        _hudGate.Invalidate();
    }

    /// <summary>The module centres of the player's ship in world units (empty without a ship structure).</summary>
    private List<(long X, long Y, long Z)> HullCentres()
    {
        var list = new List<(long X, long Y, long Z)>();
        int ship = _structuresOn ? ShipStruct : -1;
        if (ship < 0) return list;
        foreach (var k in Net.GetStructure(ship).Modules.Keys) list.Add(Net.ModuleWorldCentre(ship, k.Mx, k.My, k.Mz));
        return list;
    }

    /// <summary>
    /// The gap in cells from the hull to the surface of a rock whose centre is at (<paramref name="cx"/>, <paramref name="cy"/>, <paramref name="cz"/>)
    /// world units and whose radius is <paramref name="rockRadiusUnits"/>. The hull is the nearest module box (the module centre less
    /// <see cref="RockRange.ModuleHalfCells"/>); a ship without modules is a point at its position. Differences are taken in whole units first, because a
    /// float of an absolute cell value loses its fraction far from home.
    /// </summary>
    private float RockGapFrom(IReadOnlyList<(long X, long Y, long Z)> hull, long cx, long cy, long cz, long rockRadiusUnits)
    {
        float cu = Units.CellUnits;
        var toRock = new List<Vec3>(Math.Max(1, hull.Count));
        foreach (var c in hull) toRock.Add(new Vec3((cx - c.X) / cu, (cy - c.Y) / cu, (cz - c.Z) / cu));
        float reach = RockRange.ModuleHalfCells;
        if (toRock.Count == 0)
        {
            var at = Net.GetPlayerInfo(Player);
            toRock.Add(new Vec3((cx - at.X) / cu, (cy - at.Y) / cu, (cz - at.Z) / cu));
            reach = 0f;
        }
        return RockRange.Surface(toRock, rockRadiusUnits / cu, reach);
    }

    /// <summary>The gap in cells from the ship's hull to the surface of deposit <paramref name="dep"/>: the one rock distance of every readout.</summary>
    private float RockGap(int dep)
    {
        var q = Net.DepositPosition(dep);
        long cu = Units.CellUnits;
        return RockGapFrom(HullCentres(), q.X * cu, q.Y * cu, q.Z * cu, Net.DepositRockRadius(dep));
    }

    /// <summary>The distance text of a rock: the gap, said as being to the surface.</summary>
    private string RockGapText(int dep) => L("mark.rockDist", Physical.Dist(RockGap(dep)));
}
