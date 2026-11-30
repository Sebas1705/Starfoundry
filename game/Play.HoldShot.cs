using System;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// <c>--hold-shot=path</c> (ADR 0065): the hold is filled step by step and the camera stands inside the first cargo module of the ship, up by the left wall looking across the shelves.
/// <c>path.empty.png</c> the empty hold (no shelf at all), <c>path.partial.png</c> two kinds on one tile, <c>path.tile.png</c> exactly one full tile, <c>path</c> eight kinds (a second shelf opened when the first was full),
/// <c>path.more.png</c> after more ore came aboard, <c>path.wide.png</c> a wider view from the door, <c>path.cells.png</c> after a second cargo cell was added beside the first (the hold spreads over both),
/// <c>path.card.png</c> and <c>path.card2.png</c> the crosshair on a pile with its hover card, <c>path.overflow.png</c> every item kind in the hold (all six tiles of each cell). A line starting with <c>HOLDSHOT</c> prints what the display drew (cells, shelves, pieces, chips).
/// </summary>
public partial class Play
{
    private string? _holdShotPath;
    private int _holdPhase, _holdWait;
    private bool _holdAim; // the crosshair is on (the item card shows) during the last two views

    private void HoldShotSetup(string[] args) =>
        _holdShotPath = args.FirstOrDefault(a => a.StartsWith("--hold-shot="))?["--hold-shot=".Length..];

    private void HoldShotFrame()
    {
        if (_holdShotPath is null || !_structuresOn || ShipStruct < 0) return;
        void Save(string p) { GetViewport().GetTexture().GetImage().SavePng(p); GD.Print("SHOT saved " + p); }
        _holdWait++;
        int ship = ShipStruct;
        var st = Net.Structures().First(s => s.Id == ship);
        var cargo = st.Modules.Where(m => m.Value == ModuleKind.Cargo).Select(m => m.Key).OrderBy(k => k.Mx).ThenBy(k => k.Mz).ToList();
        if (cargo.Count == 0) { GD.Print("HOLDSHOT no cargo module"); GetTree().Quit(); return; }
        var root = _stationView.StructureRoot(ship);
        if (root is null) return;
        var key = cargo[0];
        var origin = new Vector3(key.Mx * StationGrid.ModuleX, key.My * StationGrid.ModuleY, key.Mz * StationGrid.ModuleZ);
        void Cam(Vector3 eye, Vector3 at)
        {
            _shotOutside = true;
            _shotCam = (root.ToGlobal(origin + eye), root.ToGlobal(origin + at));
        }
        // Up by the right wall under the roof, looking along the aisle across both rows of shelves and the aisle (the old camera stood behind a shelf).
        void Overview() => Cam(new Vector3(7.3f, 3.4f, 4.4f), new Vector3(1.7f, 0.2f, 2.8f));
        void Give(string id, int n) { if (_content.ItemIndex(id) is var i && i >= 0) Net.GiveItems(Player, i, n); }
        void Report(string tag) => GD.Print($"HOLDSHOT {tag} cells={_holdDisplay.CellsDrawn} shelves={_holdDisplay.ShelvesDrawn} pieces={_holdDisplay.PiecesDrawn} chips={_holdDisplay.ChipsDrawn} hold={Net.HoldTotal(Player)}/{Net.HoldCapacity(Player)} cargoCells={cargo.Count}");
        void Step(int phase) { _holdPhase = phase; _holdWait = 0; }
        switch (_holdPhase)
        {
            case 0:
                if (_holdWait < 12) break;
                // the starter hydrogen goes too, so the first view is a truly empty hold
                Net.Pay(Player, Enumerable.Range(0, _content.Items.Count).Where(i => Net.HoldCount(Player, i) > 0).Select(i => new ItemStack(i, Net.HoldCount(Player, i))).ToArray());
                Overview(); Step(1);
                break;
            case 1:
                if (_holdWait < 6) break;
                Report("empty"); Save(_holdShotPath + ".empty.png");
                Give("core:iron_ore", 180); Give("core:ice", 7); // two kinds: one tile, half full
                Step(2);
                break;
            case 2:
                if (_holdWait < 8) break;
                Report("partial"); Save(_holdShotPath + ".partial.png");
                Give("core:carbon", 12); Give("core:hydrogen", 26); // four kinds: the first tile is exactly full
                Step(3);
                break;
            case 3:
                if (_holdWait < 8) break;
                Report("tile full"); Save(_holdShotPath + ".tile.png");
                foreach (var (id, n) in new[] { ("core:iron_ingot", 42), ("core:titanium_plate", 3), ("core:silicon", 1), ("core:circuit", 65) }) Give(id, n); // the fifth kind opens a second shelf
                Step(4);
                break;
            case 4:
                if (_holdWait < 8) break;
                Report("first"); Save(_holdShotPath);
                Give("core:iron_ore", 300); Give("core:silicon", 20);
                Step(5);
                break;
            case 5:
                if (_holdWait < 6) break;
                Report("more"); Save(_holdShotPath + ".more.png");
                Cam(new Vector3(7.4f, 3.0f, 7.8f), new Vector3(3.5f, 0.0f, 3.0f));
                Step(6);
                break;
            case 6:
                if (_holdWait < 4) break;
                Save(_holdShotPath + ".wide.png");
                Report("wide");
                Net.AddStructureModuleUnchecked(ship, key.Mx + 1, key.My, key.Mz, ModuleKind.Cargo); // a second cargo cell: the hold spreads over both
                Step(7);
                break;
            case 7:
                if (_holdWait < 10) break;
                Cam(new Vector3(8f, 3.0f, 7.8f), new Vector3(8f, 0.0f, 3.0f));
                Step(8);
                break;
            case 8:
                if (_holdWait < 8) break;
                Report("two cells"); Save(_holdShotPath + ".cells.png");
                GD.Print($"HOLDSHOT capacity {Net.HoldCapacity(Player)} lots");
                _holdAim = true; Step(9);
                break;
            case 9: // the crosshair on the biggest pile (iron ore): the hover card, half of the hold's ore on this pile
            case 10: // and on a smaller one (circuits)
                {
                    int slot = _holdPhase - 9;
                    if (OS.GetCmdlineUserArgs().Contains("--ui-lang=en")) Loc.Lang = Language.En; // the settings apply their language after the setup
                    int item = _content.ItemIndex(slot == 0 ? "core:iron_ore" : "core:circuit");
                    if (_holdDisplay.PileCentre(item) is not { } target) break;
                    var local = root.ToLocal(target) - origin;
                    Cam(local + new Vector3(0.6f, 1.7f, 4.6f), local);
                    if (_holdWait < 8) break;
                    var card = _hover.Card;
                    GD.Print($"HOLDSHOT card slot={slot} kind={_hover.Kind} title={card?.Title} rows={card?.Rows.Count} " + string.Join(" | ", card?.Rows.Select(r => $"{r.Label}={r.Value}{(r.Detail is null ? "" : " (" + r.Detail + ")")}") ?? Array.Empty<string>()));
                    Save(_holdShotPath + (slot == 0 ? ".card.png" : ".card2.png"));
                    Step(_holdPhase + 1);
                    if (slot == 1) { _holdAim = false; Step(11); }
                    break;
                }
            case 11: // every item kind: all six tiles of each cell open and the kinds beyond the slots are only counted
                for (int i = 0; i < _content.Items.Count; i++) Net.GiveItems(Player, i, 6);
                Cam(new Vector3(7.3f, 3.4f, 4.4f), new Vector3(1.7f, 0.2f, 2.8f));
                Step(12);
                break;
            case 12:
                if (_holdWait < 10) break;
                Report("overflow"); Save(_holdShotPath + ".overflow.png");
                GetTree().Quit();
                break;
        }
    }
}
