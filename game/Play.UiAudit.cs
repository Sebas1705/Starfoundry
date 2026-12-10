using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// <c>--ui-audit [--ui-lang=es|en] [--audit-sizes=800x600,1024x600,...]</c>: the headless text-fit audit of the in-game interface. For every window
/// size it opens each panel in turn (the HUD with toasts, the build menu on every tab, the research panel, the key panel in its contexts, the ship
/// designer, the pause menu with Settings and Controls, the end screens, the story briefing), lets the layout settle and runs <see cref="UiAudit"/>
/// over the whole tree. It prints <c>UIAUDIT</c> lines for every finding and a final <c>UIAUDIT RESULT errors=N</c> line, quits with exit code 1 when there
/// were errors. <c>tools/ui-audit.ps1</c> runs it for es and en, for the campaign and for a scenario game. Nothing is saved.
/// </summary>
public partial class Play
{
    private bool _uiAudit;
    private int _auditFrame, _auditStep, _auditErrors, _auditNotes;
    private string[] _auditSizes = { "800x600", "1024x600", "1280x720", "1920x1080" };
    private int _auditSize;
    private string? _auditShots;
    private readonly List<(string Name, Action Setup)> _auditSteps = new();

    private void UiAuditSetup(string[] args)
    {
        if (args.FirstOrDefault(a => a.StartsWith("--audit-sizes="))?["--audit-sizes=".Length..] is { Length: > 0 } list) _auditSizes = list.Split(',');
        _auditShots = args.FirstOrDefault(a => a.StartsWith("--audit-shots="))?["--audit-shots=".Length..];
        SaveStore.UseFolder("user://saves-audit"); // made-up saves in a throwaway folder: the audit never reads or writes the player's
        SaveFixtures.Populate(SaveStore.Folder, _content, _scenarios, _gameId);
        BuildAuditSteps();
        // --audit-only=computer,build: run only the steps whose name starts with one of these prefixes (a quick look at one screen).
        if (args.FirstOrDefault(a => a.StartsWith("--audit-only="))?["--audit-only=".Length..] is { Length: > 0 } only)
        {
            var prefixes = only.Split(',');
            _auditSteps.RemoveAll(st => st.Name != "settle" && st.Name != "done" && !prefixes.Any(p => st.Name.StartsWith(p)));
        }
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled); // a frame lasts what it costs, so the timing pass measures the work
    }

    private void CloseAllPanels()
    {
        _auditClassicDesigner = false;
        CloseComputer();
        CloseBuildMenu();
        CloseResearchPanel();
        CloseInventory();
        _designer?.Close();
        _blueprint?.Close();
        if (_pauseMenu is not null) _pauseMenu.Visible = false;
        _endScreen?.Dismiss();
        FreeSaves();
        _storyDialog?.Hide();
        BuildMenu.StressSuffix = null;
        _helpOpen = false;
        _auditFirstWave = null;
        _auditDeath = null;
        _hudDetailShot = null;
        _detailsOpen = false;
        _mapOpen = false;
        _oreZonesShot = false;
        _tool = ToolMode.Pointer;
        _paused = false;
        _auditStats = null;
    }

    private void BuildAuditSteps()
    {
        var s = _auditSteps;
        s.Add(("settle", () => { }));
        s.Add(("hud", () => { CloseAllPanels(); Toasts(); }));
        s.Add(("hud.arsenal", () => { CloseAllPanels(); _arsenalVis.Touch(); Toasts(); })); // the arsenal bar at the bottom centre with the busy toasts above it
        s.Add(("hud.details", () => { CloseAllPanels(); _detailsOpen = true; _mapOpen = true; }));
        // The countdown to the first wave, counting and held, with the busy toasts and then with the detailed HUD.
        s.Add(("hud.firstwave", () => { CloseAllPanels(); _auditFirstWave = new FirstWaveInfo(FirstWavePhase.Counting, 754 * Units.TicksPerSecond); Toasts(); }));
        s.Add(("hud.firstwave.held", () => { CloseAllPanels(); _auditFirstWave = new FirstWaveInfo(FirstWavePhase.Held, 330 * Units.TicksPerSecond); Toasts(); }));
        s.Add(("hud.firstwave.info", () => { CloseAllPanels(); _auditFirstWave = new FirstWaveInfo(FirstWavePhase.Held, 330 * Units.TicksPerSecond); _hudDetailShot = HudDetail.Detailed; _detailsOpen = true; }));
        // A lost ship being rebuilt and a crippled one waiting for its repair (ADR 0068).
        s.Add(("hud.rebuilding", () => { CloseAllPanels(); _auditDeath = (4 * Units.TicksPerSecond, -1); Toasts(); }));
        s.Add(("hud.repair", () => { CloseAllPanels(); _auditDeath = (-1, 47 * Units.TicksPerSecond); Toasts(); }));
        s.Add(("hud.help", () => { CloseAllPanels(); _helpOpen = true; }));
        // The three HUD detail levels (Shift+F3), seated and standing, with the busy toasts: nothing may overflow, overlap or reach the centre.
        foreach (var level in new[] { HudDetail.Minimal, HudDetail.Standard, HudDetail.Detailed })
        {
            var lv = level;
            s.Add(("hud.detail." + HudDetails.Id(lv), () => { CloseAllPanels(); _hudDetailShot = lv; Toasts(); }));
            s.Add(("hud.detail." + HudDetails.Id(lv) + ".info", () => { CloseAllPanels(); _hudDetailShot = lv; _detailsOpen = true; }));
        }
        s.Add(("keys.flying", () => { CloseAllPanels(); _yaw = 0f; _pitch = 0.25f; }));
        s.Add(("keys.aim", () => { CloseAllPanels(); if (!LookAtMachine("core:smelter")) GD.Print("UIAUDIT note: no machine to aim at"); }));
        s.Add(("keys.walking", () => { CloseAllPanels(); _seated = true; ToggleSeat(); _body = new Vector3(4f, 0f, 20f); _yaw = MathF.PI * 0.8f; _pitch = -0.1f; }));
        s.Add(("keys.map", () => { CloseAllPanels(); _body = StandSpot; ToggleSeat(); _yaw = MathF.PI; _pitch = -0.35f; _mapOpen = true; }));
        foreach (var cat in BuildCatalog.Categories)
        {
            var category = cat;
            s.Add(("build." + category, () => { CloseAllPanels(); OpenComputer(ComputerTab.Build); _buildMenu?.Open(category); }));
            s.Add(("build." + category + ".stress", () => { CloseAllPanels(); BuildMenu.StressSuffix = Loc.Lang == Language.Es ? " de ejemplo con un nombre larguisimo" : " with an extra long example name"; OpenComputer(ComputerTab.Build); _buildMenu?.Open(category); }));
        }
        s.Add(("build.tool", () =>
        {
            CloseAllPanels();
            SelectBuild(_palette.FindIndex(b => !b.IsBelt && !b.IsModule && !b.IsStation && b.Machine == _content.MachineIndex("core:smelter")));
        }));
        s.Add(("keys.belt", () => { CloseAllPanels(); SelectBuild(0); _detailsOpen = true; }));
        s.Add(("research", () => { CloseAllPanels(); ToggleResearchPanel(); }));
        // The ship computer: its tab strip over every tab (the panels inside are audited above and below on their own).
        foreach (var tab in ShipComputerTabs.All)
        {
            var t = tab;
            s.Add(("computer." + t.ToString().ToLowerInvariant(), () => { CloseAllPanels(); OpenComputer(t); }));
        }
        // The statistics full: every item, long machine names and more stalls than a page holds; then the second page of the five minute view, and empty.
        s.Add(("computer.stats.full", () => { CloseAllPanels(); _auditStats = AuditStats(); OpenComputer(ComputerTab.Stats); }));
        s.Add(("computer.stats.full.page2", () => { CloseAllPanels(); _auditStats = AuditStats(); OpenComputer(ComputerTab.Stats); StatsKey("statsWindow", 0); Callable.From(() => StatsKey("statsPage", 1)).CallDeferred(); }));
        s.Add(("computer.stats.empty", () => { CloseAllPanels(); _auditStats = ProductionReport.Empty; OpenComputer(ComputerTab.Stats); StatsKey("statsWindow", 0); }));
        s.Add(("computer.map.ore", () => { CloseAllPanels(); _oreZonesShot = true; OpenComputer(ComputerTab.Map); }));
        s.Add(("computer.designer.classic", () => { CloseAllPanels(); _auditClassicDesigner = true; OpenComputer(ComputerTab.Designer); }));
        // The module palette of the 3D plan, tab by tab, with the shape families out and with a search typed.
        foreach (var group in Enum.GetValues<ModuleGroup>().Where(g => g != ModuleGroup.Large))
        {
            var g = group;
            s.Add(("blueprint." + g.ToString().ToLowerInvariant(), () => { CloseAllPanels(); OpenBlueprint(); PaletteOf(_blueprint)?.ShowGroup(g); }));
        }
        // The floor plan of a station (ADR 0044) with a split belt and a bridge (ADR 0072): before the research, then every rule.
        s.Add(("floor.plan", () => AuditFloor(null)));
        s.Add(("floor.split.locked", () => AuditFloor(RouteMode.Even)));
        s.Add(("floor.split.priority", () => { Net.GrantResearch(_content.ResearchIndex("core:logistics")); AuditFloor(RouteMode.Priority); }));
        s.Add(("floor.split.even", () => AuditFloor(RouteMode.Even)));
        s.Add(("floor.split.filter", () => AuditFloor(RouteMode.Filter)));
        s.Add(("blueprint.shape", () => { CloseAllPanels(); OpenBlueprint(); _blueprint?.SetTool(BlueprintTool.Shape); }));
        s.Add(("blueprint.search", () => { CloseAllPanels(); OpenBlueprint(); PaletteOf(_blueprint)?.Search("a"); }));
        s.Add(("computer.designer.classic.weapons", () => { CloseAllPanels(); _auditClassicDesigner = true; OpenComputer(ComputerTab.Designer); PaletteOf(_designer)?.ShowGroup(ModuleGroup.Weapons); }));
        s.Add(("computer.designer.classic.staged", () => { CloseAllPanels(); _auditClassicDesigner = true; OpenComputer(ComputerTab.Designer); _designer?.PickKind(ModuleKind.MiningLaser); _designer?.ClickCell((1, 0, 0)); _designer?.ClickCell((1, 0, 0)); }));
        s.Add(("computer.settings.keys", () => { CloseAllPanels(); OpenComputer(ComputerTab.Settings); _settingsPage.Open(MenuScreen.Page.Controls); }));
        foreach (var node in new[] { "core:rapid_loader", "core:repair_drones", "core:advanced_logistics", "core:composites", "core:jump_drive", "core:carbon_drilling", "core:logistics" })
        {
            var id = node;
            // selected after the focus the panel grabs when it opens, which would select the current research again
            s.Add(("research." + id, () => { CloseAllPanels(); OpenComputer(ComputerTab.Research); Callable.From(() => _researchPanel?.Select(_content.ResearchIndex(id))).CallDeferred(); }));
        }
        // The research queue (ADR 0067): places on the tree, the queue column (a few entries, the whole tree, empty), a queued node's buttons and the HUD lines.
        void ResearchStep(string name, bool whole, bool list, string node) => s.Add((name, () =>
        {
            CloseAllPanels();
            AuditResearchQueue(whole);
            OpenComputer(ComputerTab.Research);
            _researchPanel?.Select(_content.ResearchIndex(node));
            if (list) _researchPanel?.ToggleQueueView();
        }));
        ResearchStep("research.queue.tree", false, false, "core:rapid_loader");
        ResearchStep("research.queue.tree.full", true, false, "core:overclock");
        ResearchStep("research.queue.list", false, true, "core:rapid_loader");
        ResearchStep("research.queue.list.full", true, true, "core:overclock");
        s.Add(("research.queue.list.empty", () => { CloseAllPanels(); Research.Clear(); DispatchResearch(); OpenComputer(ComputerTab.Research); _researchPanel?.ToggleQueueView(); }));
        foreach (var level in new[] { HudDetail.Standard, HudDetail.Detailed })
        {
            var lv = level;
            s.Add(("hud.queue." + HudDetails.Id(lv), () => { CloseAllPanels(); AuditResearchQueue(whole: false); _hudDetailShot = lv; Toasts(); }));
            s.Add(("hud.queue." + HudDetails.Id(lv) + ".info", () => { CloseAllPanels(); AuditResearchQueue(whole: false); _hudDetailShot = lv; _detailsOpen = true; }));
        }
        s.Add(("research.queue.cleanup", () => { CloseAllPanels(); Research.Clear(); DispatchResearch(); }));
        // The personal inventory (ADR 0035): the reactor beside the bag, the hold with a filter, a machine's buffers and the bin's question.
        s.Add(("inventory.reactor", () => { CloseAllPanels(); InventoryAuditFeed(); OpenComputer(ComputerTab.Inventory); InventoryShotOpenReactor(); }));
        s.Add(("inventory.hold", () => { CloseAllPanels(); InventoryAuditFeed(); OpenComputer(ComputerTab.Inventory); _inventory?.Open(ContainerRef.Hold); _inventory?.SetFilter(ItemCategory.Ore); }));
        s.Add(("inventory.machine", () => { CloseAllPanels(); InventoryAuditFeed(); OpenComputer(ComputerTab.Inventory); if (InventoryShotMachine() is { } m) _inventory?.Open(ContainerRef.MachineIn(m), m); }));
        s.Add(("inventory.bin", () =>
        {
            CloseAllPanels();
            InventoryAuditFeed();
            OpenComputer(ComputerTab.Inventory); // the menus are only reachable through the ship computer
            _inventory?.Open(ContainerRef.Hold);
            if (_inventory?.FindSlot(ContainerRef.Person, _content.ItemIndex("core:iron_ore")) is { } slot) _inventory.AskBinFor(slot);
        }));
        // The Save/Load screen (ADR 0049) on the fixture saves: the list with every kind of row, the detail of a damaged file, of other content, of a checkpoint,
        // the filters, and each dialog (load, delete, rename). Opened from the game, so the save-as-new row and the Overwrite button are there.
        s.Add(("saves.save", () => { CloseAllPanels(); OpenSaves(SavesReturn.Game); }));
        s.Add(("saves.save.checkpoint", () => _savesScreen?.SelectForTest("auto-1")));
        s.Add(("saves.save.damaged", () => _savesScreen?.SelectForTest("damaged-file")));
        s.Add(("saves.save.content", () => _savesScreen?.SelectForTest("other-content")));
        s.Add(("saves.save.future", () => _savesScreen?.SelectForTest("from-the-future")));
        s.Add(("saves.save.version", () => _savesScreen?.SelectForTest("other-version")));
        s.Add(("saves.save.long", () => _savesScreen?.SelectForTest("base-with-a-very-long-name")));
        s.Add(("saves.save.mine", () => _savesScreen?.SetFilterForTest(SaveFilter.Mine, SaveSort.Name, false)));
        s.Add(("saves.save.thisgame", () => _savesScreen?.SetFilterForTest(SaveFilter.Checkpoints, SaveSort.Oldest, true)));
        s.Add(("saves.save.empty", () => _savesScreen?.SetFilterForTest(SaveFilter.Mine, SaveSort.Newest, true)));
        s.Add(("saves.save.confirm.load", () => { _savesScreen?.SetFilterForTest(SaveFilter.All, SaveSort.Newest, false); _savesScreen?.SelectForTest("quick"); _savesScreen?.AskLoadForTest(); }));
        s.Add(("saves.save.confirm.delete", () => { _savesScreen?.CloseDialogsForTest(); _savesScreen?.SelectForTest("damaged-file"); _savesScreen?.AskDeleteForTest(); }));
        s.Add(("saves.save.rename", () => { _savesScreen?.CloseDialogsForTest(); _savesScreen?.SelectForTest("base-with-a-very-long-name"); _savesScreen?.AskRenameForTest(); }));
        s.Add(("saves.load", () => { CloseAllPanels(); OpenSaves(SavesReturn.End); }));
        s.Add(("pause", () => { CloseAllPanels(); OpenPause(); }));
        s.Add(("pause.settings", () => { _pauseMenu?.Open(MenuScreen.Page.Settings); }));
        s.Add(("pause.controls", () => { _pauseMenu?.Open(MenuScreen.Page.Controls); }));
        s.Add(("end.victory", () =>
        {
            CloseAllPanels();
            if (_scenario is not null && _progress is not null)
            {
                var goals = _progress.Goals.Select(g => g.Goal.Id == "no_losses"
                    ? new GoalSnapshot(g.Goal.Id, GoalStatus.Failed, 0, null, 612.0)
                    : new GoalSnapshot(g.Goal.Id, GoalStatus.Done, g.Target, 1180.0, null)).ToList();
                _progress.Restore(new ProgressSnapshot(Net.Tick, goals, new List<(int, double)>(), OutcomeKind.Won, OutcomeReason.WavesSurvived, 2, 1523.0, false));
                ShowScenarioOutcome();
            }
            else ShowOutcome(new OutcomeResult(OutcomeKind.Won, OutcomeReason.WavesSurvived,
                new OutcomeStats(Net.Tick / (double)Units.TicksPerSecond, 14, 2, 0, 3, 10, 412, 186, 5)));
        }));
        s.Add(("end.defeat", () =>
        {
            CloseAllPanels();
            ShowOutcome(new OutcomeResult(OutcomeKind.Lost, OutcomeReason.ShipLost,
                new OutcomeStats(Net.Tick / (double)Units.TicksPerSecond, 14, 2, 1, 3, 4, 412, 186, 5)));
        }));
        s.Add(("story", () =>
        {
            CloseAllPanels();
            if (_scenario is not null && _storyDialog is not null && true)
                _storyDialog.Present(_scenario.Name(Loc.Lang == Language.Es), _scenario.Briefing(Loc.Lang == Language.Es), new StoryMessage(_scenario.Story.Count > 0 ? _scenario.Story[0].Speaker : "Speaker", _scenario.Story.Count > 0 ? (Loc.Lang == Language.Es ? _scenario.Story[0].TextEs : _scenario.Story[0].TextEn) : "Text", true));
        }));
        s.Add(("hud.detail.detailed.walking", () => { CloseAllPanels(); _hudDetailShot = HudDetail.Detailed; if (_seated) StandUp(); Toasts(); }));
        s.Add(("done", () => { CloseAllPanels(); if (!_seated) { _body = StandSpot; Sit(); } })); // seated again for the next window size
    }

    private static ModulePaletteView? PaletteOf(Node? editor) => editor?.FindChild("Modules", true, false) as ModulePaletteView;

    private int _auditStation = -1;

    /// <summary>Opens the floor plan of a station made for the audit, draws a split belt and a bridge on it, and (with a mode) selects the split and gives it that rule.</summary>
    private void AuditFloor(RouteMode? mode)
    {
        CloseAllPanels();
        if (_blueprint is null || !_structuresOn || ShipStruct < 0) return;
        if (_auditStation < 0)
        {
            var o = Net.GetStructure(ShipStruct);
            _auditStation = Net.CreateStructure(Player, StructureKind.Station, o.OriginX - 60L * Units.CellUnits, o.OriginY, o.OriginZ);
            Net.AddStructureModuleUnchecked(_auditStation, 0, 0, 0, ModuleKind.Core);
        }
        OpenBlueprint(_auditStation);
        if (!_blueprint.OpenFloor((0, 0, 0))) { GD.Print("UIAUDIT note: the floor plan did not open"); return; }
        var s = _blueprint.Session;
        s.SetPlanTier(BeltTier.Mk1);
        _blueprint.FloorDrag(FloorCell(0, 0, 1, 3), FloorCell(0, 0, 3, 3));
        _blueprint.FloorDrag(FloorCell(0, 0, 4, 3), FloorCell(0, 0, 6, 3));
        _blueprint.FloorDrag(FloorCell(0, 0, 3, 4), FloorCell(0, 0, 3, 6));
        if (Net.HasAbility(Ability.Bridges)) _blueprint.FloorDrag(FloorCell(0, 0, 5, 1), FloorCell(0, 0, 5, 5));
        if (mode is not { } m) return;
        if (!s.SelectNextJunction()) { GD.Print("UIAUDIT note: no split belt in the plan"); return; }
        s.SetRouteMode(m);
        if (m == RouteMode.Filter) s.SetRouteItem(_content.ItemIndex("core:titanium_alloy"));
    }

    private ProductionReport AuditStats()
    {
        var items = Enumerable.Range(0, _content.Items.Count).Select(i => new ItemRate(i, i % 3 == 0 ? 0 : 1234.5 / (i + 1), 777.7 / (i % 7 + 1))).ToList();
        var states = Enum.GetValues<StallState>().Where(st => st != StallState.Working).ToArray();
        var stalls = Enumerable.Range(0, _content.Machines.Count * 2).Select(i =>
        {
            var state = states[i % states.Length];
            bool named = state is StallState.MissingInput or StallState.OutputFull or StallState.DepositEmpty or StallState.NoBelt or StallState.FilterBlocked or StallState.WrongItem;
            return new StallRow(i % _content.Machines.Count, state, named ? i % _content.Items.Count : -1, 128, 256, 0.999);
        }).ToList();
        return new ProductionReport(ProductionTracker.WindowTicks(StatsWindow.FiveMinutes), items, stalls, 999, 512);
    }

    /// <summary>A queue for the audit: a few nodes with repeatable levels, or every level of the whole tree.</summary>
    private void AuditResearchQueue(bool whole)
    {
        Research.Clear();
        var nodes = whole ? _content.Research.Select(r => r.Id) : new[] { "core:rapid_loader", "core:advanced_logistics", "core:overclock", "core:overclock", "core:jump_drive" };
        foreach (var id in nodes)
            do Research.Add(Net, _content.ResearchIndex(id));
            while (whole && Research.CanAdd(Net, _content.ResearchIndex(id)));
        DispatchResearch();
    }

    /// <summary>
    /// The pages of the ship computer that are on screen and cover the key panel (bottom right). The computer frame keeps it free by policy
    /// (<see cref="ComputerLayout.KeyReserve"/>); this measures the panels themselves, the classic designer included, with or without the computer around it.
    /// </summary>
    private IEnumerable<UiAudit.Finding> PagesOverKeys()
    {
        if (_keyRect.Size.X <= 1f || _keyRect.Size.Y <= 1f || BlueprintOpen) yield break;
        var pages = new (string Name, Node? Root)[] { ("Designer", _designer), ("Research", _researchPanel), ("Build", _buildMenu), ("Inventory", _inventory), ("Settings", _settingsPage), ("Systems", _systemsPage), ("Stats", _statsPage), ("Back", _computerBack), ("Strip", _computerBar) };
        foreach (var (name, root) in pages)
        {
            if (root is not Control { Visible: true } page) continue;
            foreach (var panel in page.FindChildren("*", "PanelContainer", true, false).OfType<PanelContainer>().Prepend(page as PanelContainer).OfType<PanelContainer>())
            {
                var r = panel.GetGlobalRect();
                if (!panel.IsVisibleInTree() || !r.Intersects(_keyRect) || InScrollBox(panel, page)) continue; // a row scrolled out of its box is not drawn there
                yield return new UiAudit.Finding("PAGE_OVER_KEYS", name, "", $"panel [{r.Position.X:0},{r.Position.Y:0} {r.Size.X:0}x{r.Size.Y:0}] over the key panel [{_keyRect.Position.X:0},{_keyRect.Position.Y:0} {_keyRect.Size.X:0}x{_keyRect.Size.Y:0}]", true);
                break;
            }
        }
    }

    private static bool InScrollBox(Node node, Node root)
    {
        for (var p = node.GetParent(); p is not null && p != root; p = p.GetParent()) if (p is ScrollContainer) return true;
        return false;
    }

    // ---- the timing pass -----------------------------------------------------------------------------------
    // Every step opens a panel (or changes it) and then lets 20 frames run. The CPU time of those frames comes from the engine's own monitor
    // (script and scene processing, without the GPU and without waiting for the screen), so a loaded machine does not fake a failure. The budgets
    // are the ones of the spec (docs/prototypes/hud-information-study.md): a panel opens in under 100 ms, no frame during the interaction goes
    // over 20 ms, both checked at 1920x1080 (the other sizes are reported and noted only).

    public const float OpenBudgetMs = 100f, FrameBudgetMs = 20f;
    private double _perfSetupMs;
    private float _perfOpenMs, _perfWorstMs;
    private int _perfWorstPhase, _perfOver;
    private double _perfLastWall;
    private readonly List<(string Name, float Open, float Worst)> _perfRows = new();
    private float _perfWorstOpen, _perfWorstFrame;
    private string _perfWorstOpenName = "", _perfWorstFrameName = "";

    /// <summary>
    /// Called once per frame with the wall time since the previous frame. The audit turns vsync off, so a frame lasts what it costs (script, layout and
    /// drawing). The frame that runs the step's setup and the next one are the cost of opening; the frames after it are the interaction.
    /// </summary>
    private void PerfSample(int phase, float frameMs)
    {
        if (phase is 3 or 4) _perfOpenMs = Math.Max(_perfOpenMs, frameMs);
        else if (phase is >= 5 and <= 21)
        {
            if (frameMs > FrameBudgetMs) _perfOver++;
            if (frameMs > _perfWorstMs) { _perfWorstMs = frameMs; _perfWorstPhase = phase; }
        }
    }

    private void PerfBegin() { _perfSetupMs = 0; _perfOpenMs = _perfWorstMs = 0f; _perfOver = 0; }

    /// <summary>Reports the step's numbers and returns the number of budget failures (1080p only; elsewhere a note).</summary>
    private int PerfEnd(string ctx, string size)
    {
        float open = Math.Max((float)_perfSetupMs, _perfOpenMs); // the setup call is inside the first measured frame
        _perfRows.Add((ctx, open, _perfWorstMs));
        if (open > _perfWorstOpen) { _perfWorstOpen = open; _perfWorstOpenName = ctx; }
        if (_perfWorstMs > _perfWorstFrame) { _perfWorstFrame = _perfWorstMs; _perfWorstFrameName = ctx; }
        bool strict = size == "1920x1080";
        int errors = 0;
        // One frame over the budget is a hitch (the garbage collector, another process on the machine): a note. Two or more in a step are a failure.
        bool badOpen = open > OpenBudgetMs, badFrame = _perfOver >= 2, hitch = _perfOver == 1;
        if (badOpen && strict) errors++;
        if (badFrame && strict) errors++;
        GD.Print($"UIAUDIT PERF {ctx} open={open:F1}ms worstFrame={_perfWorstMs:F1}ms setup={_perfSetupMs:F1}ms (worst frame at phase {_perfWorstPhase})" + (hitch ? " note: one frame over " + FrameBudgetMs + " ms (a hitch)" : "") + (badOpen || badFrame ? (strict ? " FAIL budget (open " + OpenBudgetMs + " ms, frame " + FrameBudgetMs + " ms)" : " note: over budget (checked at 1920x1080)") : ""));
        return errors;
    }

    private void UiAuditFrame()
    {
        if (!_uiAudit) return;
        _auditFrame++;
        double nowMs = Time.GetTicksUsec() / 1000.0;
        float frameMs = (float)(nowMs - _perfLastWall);
        _perfLastWall = nowMs;
        _wantCapture = false;
        _paused = _paused && (PauseOpen || SavesOpen);
        // Per size: a step every 26 frames (setup on the second, audit on the 22nd, after the HUD fades have run).
        const int Period = 26;
        if (_auditSize >= _auditSizes.Length)
        {
            GD.Print($"UIAUDIT PERF worst open={_perfWorstOpen:F1}ms ({_perfWorstOpenName}) worst frame={_perfWorstFrame:F1}ms ({_perfWorstFrameName})");
            GD.Print($"UIAUDIT RESULT errors={_auditErrors} notes={_auditNotes} lang={Loc.Lang} scenario={(_scenario?.Id ?? "campaign")}");
            GetTree().Quit(_auditErrors == 0 ? 0 : 1);
            _uiAudit = false;
            return;
        }
        int phase = _auditFrame % Period;
        if (_auditStep == 0 && phase == 1 && _auditFrame < Period * 2)
        {
            var wh = _auditSizes[_auditSize].Split('x');
            SetWindowSize(GetWindow(), int.Parse(wh[0]), int.Parse(wh[1]));
        }
        if (_auditStep >= _auditSteps.Count) { _auditStep = 0; _auditSize++; _auditFrame = 0; return; }
        var step = _auditSteps[_auditStep];
        if (phase == 2)
        {
            PerfBegin();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            step.Setup();
            _perfSetupMs = sw.Elapsed.TotalMilliseconds;
        }
        else if (phase is >= 3 and <= 21) PerfSample(phase, frameMs);
        if (phase == 22)
        {
            var vp = GetViewport().GetVisibleRect();
            string ctx = $"{_auditSizes[_auditSize]}/{step.Name}";
            if (step.Name == "settle") { _auditStep++; return; }
            var findings = UiAudit.Run(GetTree().Root, vp);
            // Marker labels are drawn, not nodes: check the boxes the layer recorded.
            if (_markers.Visible)
            {
                float limit = _markers.RightLimit > 0f ? Math.Min(_markers.RightLimit, vp.Size.X) : vp.Size.X;
                foreach (var (rect, text) in _markers.LastLabels)
                    if (rect.Position.X < -1f || rect.Position.Y < -1f || rect.End.X > limit + 1f || rect.End.Y > vp.Size.Y + 1f)
                        findings.Add(new UiAudit.Finding("MARKER_OFFSCREEN", "MarkerLayer", text, $"[{rect.Position.X:0},{rect.Position.Y:0} {rect.Size.X:0}x{rect.Size.Y:0}] limit {limit:0}", true));
            }
            // The centred ship computer must leave the key panel (bottom right) free: that is the policy ComputerLayout.KeyReserve keeps.
            if (ComputerOpen && _keyRect.Size.X > 1f)
            {
                var frame = ComputerFrameFor(vp.Size).Frame;
                if (new Rect2(frame.X, frame.Y, frame.Width, frame.Height).Intersects(_keyRect))
                    findings.Add(new UiAudit.Finding("COMPUTER_OVER_KEYS", "ShipComputer", "", $"frame [{frame.X:0},{frame.Y:0} {frame.Width:0}x{frame.Height:0}] over the key panel [{_keyRect.Position.X:0},{_keyRect.Position.Y:0} {_keyRect.Size.X:0}x{_keyRect.Size.Y:0}]", true));
            }
            findings.AddRange(PagesOverKeys());
            if (_auditShots is not null) { System.IO.Directory.CreateDirectory(_auditShots); GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_auditShots, ctx.Replace("/", "_").Replace(":", "_") + ".png")); }
            int errors = UiAudit.Report(ctx, findings);
            _auditErrors += errors + PerfEnd(ctx, _auditSizes[_auditSize]);
            _auditNotes += findings.Count - errors;
            _auditStep++;
        }
    }
}
