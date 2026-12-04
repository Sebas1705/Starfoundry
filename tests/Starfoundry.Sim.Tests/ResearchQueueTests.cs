using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The research queue (ADR 0067): its order, what it asks the simulation for, how it survives a save and that a queued game replays.</summary>
public class ResearchQueueTests
{
    private static readonly ContentDb C = TestContent.Core;
    private static int R(string id) => C.ResearchIndex("core:" + id);

    private static BeltNetwork Net()
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Campaign, 20261121UL, threats: false, stationRules: false, structures: true);
        w.Network.EnsurePlayer(0);
        return w.Network;
    }

    private static string Text(ResearchQueue q) => string.Join(" ", q.Entries.Select(e => C.Research[e.Node].Id[5..] + "@" + e.Level));

    [Fact]
    public void QueuingALockedNodeQueuesWhatItNeedsFirst()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        var added = q.Add(net, R("rapid_loader"));
        Assert.Equal("logistics@1 turret_calibration@1 rapid_loader@1", Text(q));
        Assert.Equal(q.Entries, added);
        // what is queued already is not queued twice
        added = q.Add(net, R("advanced_logistics"));
        Assert.Equal(new[] { R("carbon_drilling"), R("advanced_logistics") }, added.Select(e => e.Node));
        Assert.Empty(q.Add(net, R("logistics")));
        Assert.False(q.CanAdd(net, R("logistics")));
    }

    [Fact]
    public void EveryNodeOfTheShippedTreeCanBeQueuedInAValidOrder()
    {
        var content = TestContent.CoreFloor;
        var w = new SimWorld(content, GameMode.Sandbox);
        var q = new ResearchQueue(content);
        foreach (var r in content.Research.Reverse()) q.Add(w.Network, r.Index);
        var have = new HashSet<int>();
        foreach (var e in q.Entries)
        {
            Assert.All(content.Research[e.Node].Requires, need => Assert.Contains(need, have));
            have.Add(e.Node);
        }
        Assert.Equal(content.Research.Count, have.Count);
        var back = new ResearchQueue(content);
        back.Restore(q.Serialize(), w.Network);
        Assert.Equal(q.Entries, back.Entries);
        Assert.True(q.Serialize().Length < ResearchQueue.MaxText / 2);
    }

    [Fact]
    public void RepeatableNodesQueueOneLevelAtATimeUpToTheLast()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        q.Add(net, R("overclock"));
        q.Add(net, R("overclock"));
        Assert.Equal("logistics@1 turret_calibration@1 overclock@1 overclock@2", Text(q));
        for (int i = 0; i < 20; i++) q.Add(net, R("overclock"));
        Assert.Equal(8, q.Queued(R("overclock")));
        Assert.False(q.CanAdd(net, R("overclock")));

        net.GrantResearch(R("overclock"), 3);
        var finished = q.Sync(net);
        Assert.Equal(new[] { 1, 2, 3 }, finished.Where(e => e.Node == R("overclock")).Select(e => e.Level));
        Assert.Equal(new[] { 4, 5, 6, 7, 8 }, q.Entries.Where(e => e.Node == R("overclock")).Select(e => e.Level));
    }

    [Fact]
    public void ResearchNowMovesTheNodeAndItsRequirementsToTheFront()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        q.Add(net, R("carbon_drilling"));
        q.Add(net, R("reinforced_plating"));
        q.Now(net, R("rapid_loader"));
        Assert.Equal("logistics@1 turret_calibration@1 rapid_loader@1 carbon_drilling@1 reinforced_plating@1", Text(q));
        q.Now(net, R("carbon_drilling"));
        Assert.Equal(R("carbon_drilling"), q.Entries[0].Node);
        Assert.Equal(5, q.Count);
        net.GrantResearch(R("jump_drive"));
        var before = q.Serialize();
        q.Now(net, R("jump_drive")); // finished: nothing to do
        Assert.DoesNotContain("jump_drive", q.Serialize());
        Assert.NotEmpty(before);
    }

    [Fact]
    public void RemovingTakesWhatDependsOnTheEntryAlong()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        q.Add(net, R("rapid_loader"));
        q.Add(net, R("carbon_drilling"));
        var removed = q.RemoveNode(net, R("turret_calibration"));
        Assert.Equal(new[] { R("turret_calibration"), R("rapid_loader") }, removed.Select(e => e.Node));
        Assert.Equal("logistics@1 carbon_drilling@1", Text(q));
        Assert.Empty(q.Remove(net, 7));
        Assert.Empty(q.Remove(net, -1));
        Assert.Empty(q.RemoveNode(net, R("rapid_loader")));

        // a repeatable node loses its highest level, wherever in its levels the removal was asked
        q.Clear();
        q.Add(net, R("overclock"));
        q.Add(net, R("overclock"));
        removed = q.Remove(net, q.IndexOf(R("overclock")));
        Assert.Equal(new QueuedResearch(R("overclock"), 2), Assert.Single(removed));
        Assert.Equal("logistics@1 turret_calibration@1 overclock@1", Text(q));
    }

    [Fact]
    public void MovingNeverPutsANodeBeforeWhatItRequires()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        q.Add(net, R("turret_calibration"));
        q.Add(net, R("carbon_drilling"));
        Assert.False(q.CanMove(net, 0, -1));
        Assert.False(q.CanMove(net, 0, 1)); // turret calibration needs logistics
        Assert.False(q.CanMove(net, 1, -1));
        Assert.False(q.CanMove(net, 2, 1));
        Assert.False(q.CanMove(net, 1, 2));
        Assert.True(q.Move(net, 2, -1));
        Assert.Equal("logistics@1 carbon_drilling@1 turret_calibration@1", Text(q));
        Assert.True(q.Move(net, 0, 1));
        Assert.Equal("carbon_drilling@1 logistics@1 turret_calibration@1", Text(q));
        Assert.False(q.Move(net, 1, 1));

        q.Clear();
        net.GrantResearch(R("turret_calibration"));
        net.GrantResearch(R("logistics"));
        q.Add(net, R("overclock"));
        q.Add(net, R("overclock"));
        Assert.False(q.CanMove(net, 0, 1)); // two levels of one node have one order
    }

    [Fact]
    public void ACommandIsAskedForOnceAndFollowsTheHead()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        Assert.Null(q.NextCommand(net)); // nothing queued, nothing researched
        q.Add(net, R("logistics"));
        Assert.Equal(R("logistics"), q.NextCommand(net));
        Assert.Null(q.NextCommand(net)); // waiting for the tick
        Assert.Equal(R("logistics"), q.Current(net));
        // a second change before the tick supersedes the first
        q.Now(net, R("carbon_drilling"));
        Assert.Equal(R("carbon_drilling"), q.NextCommand(net));
        q.Clear();
        Assert.Equal(-1, q.NextCommand(net));
        q.Stepped();
        Assert.Null(q.NextCommand(net)); // the world here never applied them: it researches nothing
    }

    [Fact]
    public void AResearchTheQueueDoesNotKnowIsTakenIn()
    {
        var net = Net();
        net.SetResearch(R("carbon_drilling"));
        var q = new ResearchQueue(C);
        q.Add(net, R("logistics"));
        Assert.Equal("carbon_drilling@1 logistics@1", Text(q));
        Assert.Null(q.NextCommand(net));
    }

    [Fact]
    public void RestoreTellsAnOldSaveFromAnEmptiedQueue()
    {
        var net = Net();
        net.SetResearch(R("logistics"));
        var q = new ResearchQueue(C);
        q.Restore(null, net); // a save from before the queue: the research goes on
        Assert.Equal("logistics@1", Text(q));
        Assert.Null(q.NextCommand(net));
        q.Restore("", net); // saved right after the queue was emptied, before the stop was applied
        Assert.Equal(0, q.Count);
        Assert.Equal(-1, q.NextCommand(net));
    }

    [Fact]
    public void RestoreIgnoresWhatNoLongerFits()
    {
        var net = Net();
        net.GrantResearch(R("logistics"));
        var q = new ResearchQueue(C);
        q.Restore("core:logistics@1,core:gone@1,,@3,core:overclock@99,core:overclock@x,core:carbon_drilling@-1,core:rapid_loader@1,nonsense", net);
        Assert.Equal("turret_calibration@1 rapid_loader@1", Text(q)); // the missing requirement came back
        q.Restore(new string('x', ResearchQueue.MaxText * 2), net);
        Assert.Equal(0, q.Count);
    }

    [Fact]
    public void TheSaveHeaderKeepsTheQueue()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        q.Add(net, R("rapid_loader"));
        var meta = new SaveMeta { Name = "a", ResearchQueue = q.Serialize() };
        Assert.Equal(q.Serialize(), SaveMetaText.Parse(SaveMetaText.Serialize(meta)).ResearchQueue);
        Assert.Equal("", SaveMetaText.Parse(SaveMetaText.Serialize(meta with { ResearchQueue = "" })).ResearchQueue);
        Assert.Null(SaveMetaText.Parse(SaveMetaText.Serialize(meta with { ResearchQueue = null })).ResearchQueue);

        var all = new ResearchQueue(TestContent.CoreFloor);
        var floor = new SimWorld(TestContent.CoreFloor, GameMode.Sandbox).Network;
        foreach (var r in TestContent.CoreFloor.Research)
            while (all.CanAdd(floor, r.Index)) all.Add(floor, r.Index);
        var full = SaveMetaText.Parse(SaveMetaText.Serialize(new SaveMeta { ResearchQueue = all.Serialize() }));
        Assert.Equal(all.Serialize(), full.ResearchQueue); // the longest queue of the shipped tree is not cut
    }

    // A sandbox lab fed with plates by a source belt, built by commands only, so the whole game is in the log.
    private static SimWorld Fresh()
    {
        var w = new SimWorld(C, GameMode.Sandbox);
        w.Network.EnsurePlayer(0);
        return w;
    }

    private static SimWorld FedLab()
    {
        var w = Fresh();
        w.Submit(0, new PlaceMachine(3, 0, 0, C.MachineIndex("core:research_lab"), -1));
        w.Submit(0, new PlaceSegment(0, 0, 0, Dir.PosX, 3, BeltTier.Mk1));
        w.Submit(0, new SetSource(0, new ushort[] { (ushort)C.ItemIndex("core:iron_plate") }));
        w.Submit(0, new ConnectToMachine(0, 0));
        w.Step();
        Assert.All(w.LastResults, r => Assert.True(r.Ok, r.ToString()));
        return w;
    }

    /// <summary>One tick as the game runs it: step, drop what finished, ask for what comes next.</summary>
    private static IReadOnlyList<QueuedResearch> Tick(SimWorld w, ResearchQueue q)
    {
        w.Step();
        q.Stepped();
        var finished = q.Sync(w.Network);
        if (q.NextCommand(w.Network) is { } node) w.Submit(0, new SetResearch(node));
        return finished;
    }

    private static void Dispatch(SimWorld w, ResearchQueue q)
    {
        if (q.NextCommand(w.Network) is { } node) w.Submit(0, new SetResearch(node));
    }

    [Fact]
    public void TheQueueRunsThroughWithoutAnIdleTickAndTheGameReplays()
    {
        var w = FedLab();
        var q = new ResearchQueue(C);
        q.Add(w.Network, R("rapid_loader"));
        q.Add(w.Network, R("overclock"));
        q.Add(w.Network, R("overclock"));
        Dispatch(w, q);
        var done = new List<QueuedResearch>();
        bool completed = false;
        for (int t = 0; t < Units.TicksPerSecond * 600 && q.Count > 0; t++)
        {
            var finished = Tick(w, q);
            if (completed) Assert.Equal(q.Count > 0 ? q.Entries[0].Node : -1, w.Network.CurrentResearch); // the very next tick
            completed = finished.Count > 0;
            done.AddRange(finished);
        }
        Assert.Equal(new[] { "logistics", "turret_calibration", "rapid_loader", "overclock", "overclock" }, done.Select(e => C.Research[e.Node].Id[5..]));
        Assert.Equal(2, w.Network.ResearchLevel(R("overclock")));
        w.Step();
        Assert.Equal(-1, w.Network.CurrentResearch);
        Assert.Equal(5, w.Log.Count(l => l.Command is SetResearch)); // one per queued research, nothing else
        Assert.Equal(w.Checksum(), SimWorld.Replay(w.Log, w.Tick, Fresh()).Checksum());
    }

    [Fact]
    public void SavingOnTheTickANodeCompletesGoesOnTheSameWay()
    {
        var w = FedLab();
        var q = new ResearchQueue(C);
        q.Add(w.Network, R("turret_calibration"));
        Dispatch(w, q);
        while (Tick(w, q).Count == 0) Assert.True(w.Tick < Units.TicksPerSecond * 600);
        // the save holds the log up to this tick: the command for the next node waits in the queue and is not in it
        string saved = q.Serialize();
        var loaded = SimWorld.Replay(w.Log.ToList(), w.Tick, Fresh());
        Assert.Equal(-1, loaded.Network.CurrentResearch);
        var restored = new ResearchQueue(C);
        restored.Restore(saved, loaded.Network);
        Dispatch(loaded, restored);
        for (int t = 0; t < Units.TicksPerSecond * 30; t++) { Tick(w, q); Tick(loaded, restored); }
        Assert.Equal(w.Checksum(), loaded.Checksum());
        Assert.Equal(q.Serialize(), restored.Serialize());
    }

    [Fact]
    public void ANodeThatFinishedBeforeTheQueueSawItLeavesOnLoad()
    {
        var net = Net();
        net.GrantResearch(R("logistics"));
        var q = new ResearchQueue(C);
        q.Restore("core:logistics@1,core:carbon_drilling@1", net);
        Assert.Equal("carbon_drilling@1", Text(q));
        Assert.Equal(R("carbon_drilling"), q.NextCommand(net));
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public void TextsNameTheCurrentAndTheNext(string lang)
    {
        var old = Loc.Lang;
        try
        {
            Loc.Lang = lang == "es" ? Language.Es : Language.En;
            var net = Net();
            var q = new ResearchQueue(C);
            Assert.Empty(ResearchQueueView.HudLines(C, net, q));
            Assert.Equal(Loc.T("research.currentNone"), ResearchQueueView.Heading(C, net, q));
            q.Add(net, R("logistics"));
            Assert.Equal(Loc.T("hud.queue.nothing"), ResearchQueueView.NextLine(C, q));
            q.Add(net, R("overclock"));
            var lines = ResearchQueueView.HudLines(C, net, q);
            Assert.Equal(2, lines.Count);
            Assert.Contains(Loc.Name("research", "core:logistics"), lines[0]);
            Assert.Contains(Loc.Name("research", "core:turret_calibration"), lines[1]);
            Assert.EndsWith("(+1)", lines[1]);
            Assert.Contains("1/8", ResearchQueueView.Name(C, q.Entries[2]));
            var rows = ResearchQueueView.Rows(C, net, q);
            Assert.Equal(new[] { 1, 2, 3 }, rows.Select(r => r.Place));
            string toast = ResearchQueueView.FinishedToast(C, q, new[] { q.Entries[0] });
            string more = ResearchQueueView.List(C, Enumerable.Repeat(q.Entries[0], 6).ToList());
            foreach (var text in lines.Concat(new[] { toast, more, ResearchQueueView.Heading(C, net, q) }))
                Assert.DoesNotContain("⟦", text);
            foreach (var key in new[] { "research.start", "research.queue.button", "research.queue.back", "research.queue.add", "research.queue.remove", "research.queue.addTip",
                "research.queue.removeTip", "research.queue.place", "research.queue.title", "research.queue.empty", "research.queue.order", "research.queue.up", "research.queue.down",
                "research.queue.delete", "research.queue.blocked", "research.queue.clear", "research.queue.added", "research.queue.removed", "research.queue.cleared",
                "research.queue.finishedLast", "act.researchQueue.name", "act.researchQueue.hint", "key.researchQueue", "key.researchMove", "key.researchRemove", "key.cap.del" })
                Assert.True(Loc.Has(key), key);
        }
        finally { Loc.Lang = old; }
    }

    [Fact]
    public void TheResearchViewCountsAPendingChoice()
    {
        var net = Net();
        var q = new ResearchQueue(C);
        q.Add(net, R("logistics"));
        q.NextCommand(net);
        var e = ResearchView.Build(C, net, 0, q.Current(net)).Single(x => x.Index == R("logistics"));
        Assert.Equal(ResearchState.Researching, e.State);
    }
}
