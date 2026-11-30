using System;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// <c>--hold-shot=path</c> (ADR 0065): the hold is filled with a handful of items and the camera stands inside the first cargo module of the ship. <c>path</c> is the
/// first view, <c>path.more.png</c> the same view after more ore came aboard (the piles grew and the chips changed), <c>path.empty.png</c> the empty hold before anything is loaded,
/// <c>path.wide.png</c> a wider view from the door, <c>path.cells.png</c> after a second cargo cell was added beside the first (the piles spread over both), <c>path.card.png</c> and <c>path.card2.png</c> the crosshair on a pile with its hover card. A line starting with <c>HOLDSHOT</c> prints what the display drew (cells, pieces, chips).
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
        void Report(string tag) => GD.Print($"HOLDSHOT {tag} cells={_holdDisplay.CellsDrawn} pieces={_holdDisplay.PiecesDrawn} chips={_holdDisplay.ChipsDrawn} hold={Net.HoldTotal(Player)}/{Net.HoldCapacity(Player)} cargoCells={cargo.Count}");
        switch (_holdPhase)
        {
            case 0:
                if (_holdWait < 12) break;
                Cam(new Vector3(3.2f, 2.4f, 7.7f), new Vector3(4.8f, 0.2f, 3.4f));
                _holdPhase = 6; _holdWait = 0;
                break;
            case 6:
                if (_holdWait < 6) break;
                Report("empty"); Save(_holdShotPath + ".empty.png");
                _holdPhase = 7; _holdWait = 0;
                break;
            case 7:
                foreach (var (id, n) in new[] { ("core:iron_ore", 180), ("core:iron_ingot", 42), ("core:carbon", 12), ("core:ice", 7), ("core:titanium_plate", 3), ("core:hydrogen", 26), ("core:silicon", 1), ("core:circuit", 65) })
                    if (_content.ItemIndex(id) is var i && i >= 0) Net.GiveItems(Player, i, n);
                _holdPhase = 1; _holdWait = 0;
                break;
            case 1:
                if (_holdWait < 10) break;
                Cam(new Vector3(3.2f, 2.4f, 7.7f), new Vector3(4.8f, 0.2f, 3.4f));
                _holdPhase = 2; _holdWait = 0;
                break;
            case 2:
                if (_holdWait < 6) break;
                Report("first"); Save(_holdShotPath);
                Net.GiveItems(Player, _content.ItemIndex("core:iron_ore"), 300);
                Net.GiveItems(Player, _content.ItemIndex("core:silicon"), 20);
                _holdPhase = 3; _holdWait = 0;
                break;
            case 3:
                if (_holdWait < 6) break;
                Report("more"); Save(_holdShotPath + ".more.png");
                Cam(new Vector3(7.4f, 3.0f, 7.8f), new Vector3(3.5f, 0.0f, 3.0f));
                _holdPhase = 4; _holdWait = 0;
                break;
            case 4:
                if (_holdWait < 4) break;
                Save(_holdShotPath + ".wide.png");
                Report("wide");
                Net.AddStructureModuleUnchecked(ship, key.Mx + 1, key.My, key.Mz, ModuleKind.Cargo); // a second cargo cell: the hold spreads over both
                _holdPhase = 5; _holdWait = 0;
                break;
            case 5:
                if (_holdWait < 10) break;
                Cam(new Vector3(8f, 3.0f, 7.8f), new Vector3(8f, 0.0f, 3.0f));
                _holdPhase = 8; _holdWait = 0;
                break;
            case 8:
                if (_holdWait < 8) break;
                Report("two cells"); Save(_holdShotPath + ".cells.png");
                GD.Print($"HOLDSHOT capacity {Net.HoldCapacity(Player)} lots");
                _holdAim = true; _holdPhase = 9; _holdWait = 0;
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
                    _holdPhase++; _holdWait = 0;
                    if (slot == 1) GetTree().Quit();
                    break;
                }
        }
    }
}
