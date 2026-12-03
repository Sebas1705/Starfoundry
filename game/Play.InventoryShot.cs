using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// <c>--inventory-shot=path</c>: the personal inventory (ADR 0035) in the structures campaign. At 1280x720 and at 1920x1080, in Spanish and in English, with the reactor
/// panel open (fuel in its slot, the auto-feed selector on "hold, then inventory"): <c>path.1280x720.es.reactor.png</c> and so on. At 1280x720 in English it also shows the
/// hold beside the bag with the ore filter on (<c>path.1280x720.en.hold.png</c>), a machine's input and output (<c>.machine.png</c>) and the bin's question (<c>.bin.png</c>).
/// Seed fixed, nothing is saved. Items are handed out by setup code before the first shot; the moves into the reactor are real commands.
/// </summary>
public partial class Play
{
    private string? _inventoryShotPath;
    private int _invShotFrame;
    private readonly List<(int Frame, Action Do)> _invShotPlan = new();

    private void InventoryShotSetup(string[] args)
    {
        _wantCapture = false;
        if (args.Contains("--ui-lang=es")) Loc.Lang = Language.Es;
        if (args.Contains("--ui-lang=en")) Loc.Lang = Language.En;
        if (!_structuresOn || ShipStruct < 0) { GD.Print("INVSHOT no structure world"); return; }
        string path = _inventoryShotPath!;
        int at = 3;
        void Plan(int gap, Action a) { at += gap; _invShotPlan.Add((at, a)); }
        void Shot(string size, string lang, string name) => Plan(14, () =>
        {
            ShotFile.Save(GetViewport(), $"{path}.{size}.{lang}.{name}.png", "INVSHOT");
            var wanted = size.Split('x');
            if (ShotFile.WrongSize(GetViewport(), int.Parse(wanted[0]), int.Parse(wanted[1]))) GD.PushError($"INVSHOT {name}: the picture is not {size}");
        });
        void Size(int w, int h) => Plan(2, () => SetWindowSize(GetWindow(), w, h));
        void Lang(Language l) => Plan(2, () => Loc.Lang = l);

        Plan(3, InventoryShotItems);
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080) })
        {
            string size = $"{w}x{h}";
            Size(w, h);
            Plan(3, () => { InventoryShotOpenReactor(); });
            Plan(4, InventoryShotFeed);
            foreach (var (lang, tag) in new[] { (Language.Es, "es"), (Language.En, "en") })
            {
                Lang(lang);
                Shot(size, tag, "reactor");
                if (w == 1280)
                {
                    Plan(2, () => InventoryShotTooltips(false, (ContainerKind.Reactor, "core:fuel_cell")));
                    Shot(size, tag, "reactor.tooltip");
                    Plan(2, () => ClearTooltipShot());
                }
            }
            if (w != 1280) continue;
            Plan(2, () => { _inventory!.Open(ContainerRef.Hold); _inventory.SetFilter(ItemCategory.Ore); });
            Plan(4, () => _inventory!.SelectSlot(_inventory.FindSlot(ContainerRef.Person, _content.ItemIndex("core:iron_ore"))));
            Shot(size, "en", "hold");
            Plan(2, () => InventoryShotTooltips(false, (ContainerKind.Person, "core:iron_ore"), (ContainerKind.Hold, "core:hydrogen")));
            Shot(size, "en", "tooltip");
            Plan(2, () => Loc.Lang = Language.Es);
            Shot(size, "es", "tooltip");
            Plan(2, () => { Loc.Lang = Language.En; ClearTooltipShot(); });
            Plan(2, () => { _inventory!.SetFilter(ItemCategory.All); if (InventoryShotMachine() is { } m) _inventory.Open(ContainerRef.MachineIn(m), m); });
            Shot(size, "en", "machine");
            // a station with a stock (and a machine buffer and a price, on made-up slots): the hover cards that are not the bag's or the hold's
            Plan(2, () => { InventoryShotStation(); _inventory!.Open(ContainerRef.Stock(_invShotStation)); });
            Plan(4, () => InventoryShotTooltips(false, (ContainerKind.Stock, "core:iron_ore"), (ContainerKind.Person, "core:iron_plate")));
            Shot(size, "en", "stock.tooltip");
            Plan(2, () => Loc.Lang = Language.Es);
            Shot(size, "es", "stock.tooltip");
            Plan(2, () => { Loc.Lang = Language.En; InventoryShotTooltips(true); });
            Shot(size, "en", "other.tooltip");
            Plan(2, () => ClearTooltipShot());
            Plan(2, () =>
            {
                _inventory!.Open(ContainerRef.Hold);
                if (_inventory.FindSlot(ContainerRef.Person, _content.ItemIndex("core:iron_ore")) is { } s) _inventory.AskBinFor(s);
            });
            Shot(size, "en", "bin");
        }
        Plan(2, () => GetTree().Quit());
    }

    private CanvasLayer? _tooltipShotLayer;

    private void ClearTooltipShot()
    {
        if (_tooltipShotLayer is { } l && GodotObject.IsInstanceValid(l)) l.QueueFree();
        _tooltipShotLayer = null;
    }

    /// <summary>
    /// Puts the hover cards the slots (and a price and an amount) show on screen, beside the slots they belong to, drawn the way the tooltip popup draws them: the real
    /// <c>_MakeCustomTooltip</c> of each slot, so the capture checks the path the game takes on hover (ADR 0065), not a copy of it.
    /// </summary>
    private void InventoryShotTooltips(bool others, params (ContainerKind Kind, string ItemId)[] wanted)
    {
        if (_tooltipShotLayer is { } old && GodotObject.IsInstanceValid(old)) old.QueueFree();
        _tooltipShotLayer = new CanvasLayer { Layer = 90 };
        var screen = GetViewport().GetVisibleRect().Size;
        var placed = new List<Rect2>();
        void Put(Control body, Vector2 anchor)
        {
            var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            panel.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0.03f, 0.04f, 0.07f, 0.97f), UiTheme.Accent, 5, 7f));
            panel.AddChild(body);
            _tooltipShotLayer.AddChild(panel);
            var size = panel.GetCombinedMinimumSize();
            var (x, y) = ItemCards.Place(anchor.X, anchor.Y, size.X, size.Y, screen.X, screen.Y, 12f);
            panel.Position = new Vector2(x, y);
            placed.Add(new Rect2(x, y, size.X, size.Y));
        }
        foreach (var (kind, id) in wanted)
        {
            var slot = _inventory!.Slots.FirstOrDefault(s => s.Container.Kind == kind && s.ItemId == id);
            if (slot is null) { GD.Print($"INVSHOT no slot {kind} {id}"); continue; }
            if (slot._MakeCustomTooltip(slot._GetTooltip(Vector2.Zero)) is Control body) Put(body, slot.GetGlobalRect().GetCenter());
            GD.Print($"INVSHOT card {kind} {id} {slot.Card}");
        }
        if (others) // a machine buffer (a made-up display slot, as in the machine panel), a price that is short, an amount and an item alone
        {
            var buffer = new InventorySlot(44);
            buffer.Set(_content.ItemIndex("core:iron_ore"), 30, 0, "core:iron_ore", "Iron ore: 30/60", false, new ItemCardSpec(CardScope.Machine, 30, 60));
            int x = 8;
            Control?[] bodies =
            {
                buffer._MakeCustomTooltip("Iron ore") as Control,
                ItemCardTip.View("core:circuit", new ItemCardSpec(CardScope.Need, 12, 0, 5)),
                ItemCardTip.View("core:iron_plate", new ItemCardSpec(CardScope.Amount, 4)),
                ItemCardTip.View("core:iron_ore", new ItemCardSpec(CardScope.Plain)),
            };
            foreach (var body in bodies) if (body is not null) { Put(body, new Vector2(x, 24f)); x += (int)screen.X / 4 - 2; }
        }
        AddChild(_tooltipShotLayer);
    }
    private int _invShotStation = -1;

    /// <summary>A small station next to the ship with some stock, so the stock tab of the inventory has something to show.</summary>
    private void InventoryShotStation()
    {
        long cu = Units.CellUnits;
        var o = Net.GetStructure(ShipStruct);
        int st = Net.CreateStructure(Player, StructureKind.Station, o.OriginX - 14 * cu, o.OriginY, o.OriginZ);
        Net.AddStructureModuleUnchecked(st, 0, 0, 0, ModuleKind.Core);
        foreach (var (id, n) in new[] { ("core:iron_ore", 38), ("core:iron_plate", 12), ("core:circuit", 5), ("core:hydrogen", 8) }) Net.GiveStock(st, _content.ItemIndex(id), n);
        _invShotStation = st;
    }

    private bool _invAuditFed;

    /// <summary>Fills the bag once for the UI audit, so the panel is audited with items in it.</summary>
    private void InventoryAuditFeed()
    {
        if (_invAuditFed) return;
        _invAuditFed = true;
        InventoryShotItems();
    }

    private int? InventoryShotMachine()
    {
        foreach (int m in _machineIds)
            if (Net.IsMachineAlive(m)) return m;
        return null;
    }

    private void InventoryShotItems()
    {
        int Item(string id) => _content.ItemIndex(id);
        foreach (var (id, n) in new[] { ("core:iron_ore", 100), ("core:iron_ore", 62), ("core:iron_plate", 45), ("core:carbon", 30), ("core:ammo", 40), ("core:hydrogen", 12),
                     ("core:fuel_cell", 20), ("core:fuel_cell", 7), ("core:titanium_ingot", 18), ("core:circuit", 9), ("core:ice", 25), ("core:quartz", 5) })
            Net.GiveInventory(Player, Item(id), n);
        _world.Step(30);
    }

    private void InventoryShotOpenReactor()
    {
        var s = Net.GetStructure(ShipStruct);
        var key = s.Modules.First(kv => ModuleKindIds.IsReactor(kv.Value)).Key;
        _inventory!.Open(ContainerRef.Reactor(ShipStruct, key.Mx, key.My, key.Mz));
    }

    private void InventoryShotFeed()
    {
        var o = _inventory!.Other;
        if (o.Kind != ContainerKind.Reactor) return;
        Send(new MoveItems(ContainerRef.Person, FirstSlotOf("core:fuel_cell"), o, InventoryRules.ReactorSlot, 12));
        Send(new SetFeedSource(o.Id, o.Mx, o.My, o.Mz, FeedSource.HoldThenInventory));
    }

    private int FirstSlotOf(string id)
    {
        int item = _content.ItemIndex(id);
        for (int i = 0; i < InventoryRules.Slots; i++)
            if (Net.InventoryStack(Player, i) is { } st && st.Item == item) return i;
        return 0;
    }

    private void InventoryShotFrame()
    {
        if (_inventoryShotPath is null) return;
        _invShotFrame++;
        _wantCapture = false;
        foreach (var (frame, action) in _invShotPlan)
            if (frame == _invShotFrame) action();
    }
}
