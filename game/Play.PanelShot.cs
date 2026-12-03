using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// <c>--panel-shot=path</c>: the hover cards of the two station-first panels on real contents, and a large (2 x 2) cargo module, in the structures campaign.
/// A powered station beside the ship gets a real smelter that is fed with a real move command: the pointer is moved over the input slot of its panel and the
/// tooltip the engine opens is read (<c>path.machine.png</c>), then the same on the input slot of the workbench panel (<c>path.bench.png</c>). Then the ship gets a
/// 2 x 2 cargo module: the capacity of the hold, the piles and shelves of each of its cells (<c>path.cargo.png</c>) and the card of one pile of every cell.
/// Prints lines starting with <c>PANELSHOT</c>, one <c>check PASS|FAIL</c> per fact, and quits with code 1 when a check failed. A headless run does every check
/// and saves no picture (see <see cref="ShotFile"/>). Setup code builds the station and the modules and hands out the items; nothing is saved.
/// </summary>
public partial class Play
{
    private string? _panelShotPath;
    private int _panelPhase, _panelFrames, _panelFailed, _panelStation = -1, _panelMachine = -1, _panelCell;
    private ulong _panelSince;
    private readonly List<(int Mx, int My, int Mz)> _panelSquare = new();

    private void PanelShotSetup(string[] args) =>
        _panelShotPath = args.FirstOrDefault(a => a.StartsWith("--panel-shot="))?["--panel-shot=".Length..];

    private void PanelCheck(string name, bool ok, string detail)
    {
        if (!ok) _panelFailed++;
        GD.Print($"PANELSHOT check {(ok ? "PASS" : "FAIL")} {name}: {detail}");
    }

    private void PanelStep(int phase) { _panelPhase = phase; _panelFrames = 0; _panelSince = Time.GetTicksMsec(); }

    /// <summary>True after this many frames and milliseconds in the phase (a headless run draws far faster than the tooltip delay).</summary>
    private bool PanelWaited(int frames, ulong ms = 0) => _panelFrames >= frames && Time.GetTicksMsec() - _panelSince >= ms;

    private void PanelShotFrame()
    {
        if (_panelShotPath is not { } path || !_structuresOn || ShipStruct < 0) return;
        _wantCapture = false;
        _panelFrames++;
        switch (_panelPhase)
        {
            case 0:
                if (!PanelWaited(10)) break;
                PanelBuildStation();
                PanelStep(1);
                break;
            case 1: // the move is applied, then the smelter works until its first output (15 s at most); open its panel
                if (!PanelWaited(30) || (Net.GetMachineInfo(_panelMachine).OutputItems == 0 && !PanelWaited(30, 15000))) break;
                _selMachine = _panelMachine;
                PanelStep(2);
                break;
            case 2:
                if (!PanelWaited(12)) break;
                PanelCheck("machine panel", MachinePanelOpen && _machinePanel!.Machine == _panelMachine, $"open={MachinePanelOpen} input={Net.GetMachineInfo(_panelMachine).InputItems}");
                PanelHover(_machinePanel, "machine");
                PanelStep(3);
                break;
            case 3:
                if (!PanelWaited(10, 1500)) break;
                PanelReadTooltip("machine");
                ShotFile.Save(GetViewport(), path + ".machine.png", "PANELSHOT");
                PanelHover(null, "away");
                _selMachine = -1;
                Net.GiveItems(Player, _content.ItemIndex("core:iron_ore"), 40);
                Net.GiveItems(Player, _content.ItemIndex("core:carbon"), 20);
                Net.GiveItems(Player, _content.ItemIndex("core:iron_ingot"), 20);
                PanelStep(4);
                break;
            case 4:
                if (!PanelWaited(10)) break;
                OpenBenchPanel();
                Send(BenchView.QueueCommand(StationFirstWorld, _content.RecipeIndex("core:ship_press"), 3)); // a queued craft fills the input and output slots
                PanelStep(5);
                break;
            case 5:
                if (!PanelWaited(12)) break;
                PanelCheck("bench panel", BenchPanelOpen, $"open={BenchPanelOpen}");
                PanelHover(_benchPanel, "bench");
                PanelStep(6);
                break;
            case 6:
                if (!PanelWaited(10, 1500)) break;
                PanelReadTooltip("bench");
                ShotFile.Save(GetViewport(), path + ".bench.png", "PANELSHOT");
                PanelHover(null, "away");
                CloseBenchPanel();
                PanelBuildSquare();
                PanelStep(7);
                break;
            case 7:
                if (!PanelWaited(20)) break;
                PanelCheckShelves();
                PanelAim();
                PanelStep(11);
                break;
            case 11:
                if (!PanelWaited(8)) break;
                ShotFile.Save(GetViewport(), path + ".cargo.png", "PANELSHOT");
                _panelCell = 0;
                _holdAim = true;
                PanelStep(8);
                break;
            case 8: // one pile of every cell of the square under the crosshair
            {
                var piles = _holdDisplay.DrawnPiles().Where(p => p.Cell == _panelCell).OrderByDescending(p => p.Count).ThenBy(p => p.Item).ToList();
                if (piles.Count == 0) { PanelCheck($"hover cell {_panelCell}", false, "no pile"); PanelNextCell(path); break; }
                var pile = piles[0];
                _shotOutside = true;
                _shotCam = (pile.Centre + new Vector3(0.05f, 1.6f, 0.05f), pile.Centre); // from just above, so no other pile is nearer the ray
                if (!PanelWaited(8)) break;
                var card = _hover.Card;
                string name = Loc.Name("item", _content.Items[pile.Item].Id);
                PanelCheck($"hover cell {_panelCell}", card is not null && card.Title.Equals(name, StringComparison.OrdinalIgnoreCase) && _itemCard.Visible,
                    $"pile={name} x{pile.Count} card={card?.Title} shown={_itemCard.Visible} {string.Join(" | ", card?.Rows.Select(r => $"{r.Label}={r.Value}{(r.Detail is null ? "" : " (" + r.Detail + ")")}") ?? Array.Empty<string>())}");
                ShotFile.Save(GetViewport(), $"{path}.cargo.card{_panelCell}.png", "PANELSHOT");
                PanelNextCell(path);
                break;
            }
            case 9:
                GD.Print($"PANELSHOT {(_panelFailed == 0 ? "PASS" : $"FAIL ({_panelFailed})")}");
                GetTree().Quit(_panelFailed == 0 ? 0 : 1);
                PanelStep(10);
                break;
        }
    }

    private void PanelNextCell(string path)
    {
        _panelCell++;
        if (_panelCell < _holdDisplay.CellsDrawn) { PanelStep(8); return; }
        _holdAim = false;
        PanelStep(9);
    }

    /// <summary>A powered station just off the ship with a smelter whose input is filled by the same command a player's move sends.</summary>
    private void PanelBuildStation()
    {
        var o = Net.GetStructure(ShipStruct);
        int st = Net.CreateStructure(Player, StructureKind.Station, o.OriginX - (StationGrid.ModuleX + 4) * (long)Units.CellUnits, o.OriginY, o.OriginZ);
        Net.AddStructureModuleUnchecked(st, 0, 0, 0, ModuleKind.Core);
        Net.AddStructureModuleUnchecked(st, 0, 1, 0, ModuleKind.Reactor);
        Net.GiveStock(st, _content.ItemIndex("core:hydrogen"), 40);
        _panelStation = st;
        _panelMachine = Net.AddMachine(1, 0, 1, _content.MachineIndex("core:smelter"), _content.RecipeIndex("core:smelt_iron"), Player, st);
        int ore = _content.ItemIndex("core:iron_ore");
        Net.GiveInventory(Player, ore, 40);
        for (int slot = 0; slot < InventoryRules.Slots; slot++)
            if (Net.InventoryStack(Player, slot) is { } stack && stack.Item == ore)
            {
                Send(new MoveItems(ContainerRef.Person, slot, ContainerRef.MachineIn(_panelMachine), InventoryRules.AnySlot, Math.Min(stack.Count, Net.MachineInputCapacity(_panelMachine, ore))));
                break;
            }
    }

    private static IEnumerable<T> Under<T>(Node node) where T : Node
    {
        foreach (var child in node.GetChildren(true))
        {
            if (child is T t) yield return t;
            foreach (var deeper in Under<T>(child)) yield return deeper;
        }
    }

    private InventorySlot? _panelSlot;

    /// <summary>Moves the pointer of this viewport (never the mouse of the computer) over the first filled slot of a panel, or away from it.</summary>
    private void PanelHover(Control? panel, string tag)
    {
        _panelSlot = panel is null ? null : Under<InventorySlot>(panel).FirstOrDefault(s => s.IsVisibleInTree() && !s.Empty);
        if (panel is not null && _panelSlot is null) { PanelCheck($"{tag} slot", false, "no filled slot on the panel"); return; }
        var at = _panelSlot?.GetGlobalRect().GetCenter() ?? new Vector2(4f, 4f);
        // two motions: the tooltip timer starts when the pointer moves while it is over the control
        foreach (var offset in new[] { new Vector2(-2f, 0f), Vector2.Zero })
            GetViewport().PushInput(new InputEventMouseMotion { Position = at + offset, GlobalPosition = at + offset, Relative = new Vector2(2f, 0f) }, true);
    }

    /// <summary>Reads the card inside the tooltip popup the engine opened over the hovered slot.</summary>
    private void PanelReadTooltip(string tag)
    {
        if (_panelSlot is null) return;
        var card = Under<ItemCardView>(GetTree().Root).FirstOrDefault(v => v.IsVisibleInTree() && v.GetWindow() != GetTree().Root);
        var texts = card is null ? new List<string>() : Under<Label>(card).Where(l => l.IsVisibleInTree() && l.Text.Length > 0).Select(l => l.Text).ToList();
        string name = Loc.Name("item", _panelSlot.ItemId);
        PanelCheck($"{tag} hover card", texts.Any(t => t.Equals(name, StringComparison.OrdinalIgnoreCase)),
            $"slot={_panelSlot.ItemId} x{_panelSlot.Count} scope={_panelSlot.Card.Scope} popup={card is not null} texts={string.Join(" | ", texts)}");
    }

    /// <summary>Makes a 2 x 2 cargo module on the first free square that holds, or stands beside, a cargo cell of the ship, and fills the hold with several kinds.</summary>
    private void PanelBuildSquare()
    {
        var ship = Net.Structures().First(s => s.Id == ShipStruct);
        var squares = ship.Modules.Where(m => m.Value == ModuleKind.Cargo).Select(m => m.Key)
            .SelectMany(c => new[] { (c.Mx, c.My, c.Mz), (c.Mx - 1, c.My, c.Mz), (c.Mx, c.My, c.Mz - 1), (c.Mx - 1, c.My, c.Mz - 1), (c.Mx + 1, c.My, c.Mz - 1), (c.Mx - 2, c.My, c.Mz - 1) });
        foreach (var (x, y, z) in squares)
        {
            var cells = new[] { (x, y, z), (x + 1, y, z), (x, y, z + 1), (x + 1, y, z + 1) };
            if (!cells.All(c => !ship.Modules.TryGetValue(c, out var k) || k == ModuleKind.Cargo)) continue;
            int before = Net.HoldCapacity(Player), added = 0;
            foreach (var c in cells)
                if (!ship.Modules.ContainsKey(c)) { Net.AddStructureModuleUnchecked(ShipStruct, c.Item1, c.Item2, c.Item3, ModuleKind.Cargo); added++; }
            Net.AddSpanUnchecked(ShipStruct, x, y, z, 2);
            _panelSquare.AddRange(cells);
            int each = _content.Structures!.HoldCapacity(ModuleKind.Cargo, Net.RoomyHold);
            int bonus = 100 + Net.BonusPercent(BonusKind.HoldCapacity);
            int expected = before + added * each * bonus / 100;
            PanelCheck("large cargo capacity", added > 0 && Net.HoldCapacity(Player) == expected, $"square at {x},{y},{z} added={added} each={each} before={before} after={Net.HoldCapacity(Player)} expected={expected}");
            foreach (var (id, n) in new[] { ("core:iron_ore", 400), ("core:ice", 61), ("core:carbon", 122), ("core:iron_ingot", 42), ("core:titanium_plate", 3), ("core:silicon", 21), ("core:circuit", 65), ("core:quartz", 9), ("core:ammo", 30) })
                if (_content.ItemIndex(id) is var i and >= 0) Net.GiveItems(Player, i, n);
            return;
        }
        PanelCheck("large cargo capacity", false, "no free 2 x 2 square next to a cargo cell");
    }

    /// <summary>Every item of the hold lies on exactly one share of piles over the cargo cells, and every cell of the large module carries shelves for its piles.</summary>
    private void PanelCheckShelves()
    {
        var cargo = Net.Structures().First(s => s.Id == ShipStruct).Modules.Count(m => m.Value == ModuleKind.Cargo);
        var piles = _holdDisplay.DrawnPiles().ToList();
        var perCell = _holdDisplay.PerCell;
        PanelCheck("large cargo cells", _panelSquare.Count == 4 && _holdDisplay.CellsDrawn == cargo && cargo >= 4, $"cargoCells={cargo} drawn={_holdDisplay.CellsDrawn}");
        bool shelves = perCell.All(c => c.Tiles == (c.Piles + HoldLayout.TileSlots - 1) / HoldLayout.TileSlots);
        // each kind is split evenly: no cell has two items of a kind more than another
        bool even = piles.Select(p => p.Item).Distinct().All(item =>
        {
            var shares = Enumerable.Range(0, perCell.Count).Select(c => piles.Where(p => p.Cell == c && p.Item == item).Sum(p => p.Count)).ToList();
            return shares.Max() - shares.Min() <= 1;
        });
        PanelCheck("shelf distribution", shelves && even && perCell.Count > 0 && perCell.All(c => c.Piles > 0),
            "piles/shelves per cell " + string.Join(" ", perCell.Select(c => $"{c.Piles}/{c.Tiles}")) + $" even={even}");
        var wrong = Enumerable.Range(0, _content.Items.Count).Where(i => piles.Where(p => p.Item == i).Sum(p => p.Count) != Net.HoldCount(Player, i)).ToList();
        PanelCheck("every item of the hold is on a pile", wrong.Count == 0, wrong.Count == 0 ? $"piles={piles.Count} hold={Net.HoldTotal(Player)}/{Net.HoldCapacity(Player)}" : "differs: " + string.Join(", ", wrong.Select(i => _content.Items[i].Id)));
    }

    /// <summary>The view of the large module from high in one of its corners.</summary>
    private void PanelAim()
    {
        if (_panelSquare.Count == 0 || _stationView.StructureRoot(ShipStruct) is not { } root) return;
        var (x, y, z) = _panelSquare[0];
        var origin = new Vector3(x * StationGrid.ModuleX, y * StationGrid.ModuleY, z * StationGrid.ModuleZ);
        _shotOutside = true;
        _shotCam = (root.ToGlobal(origin + new Vector3(15.2f, 3.5f, 15.2f)), root.ToGlobal(origin + new Vector3(5f, 0f, 5f)));
    }
}
