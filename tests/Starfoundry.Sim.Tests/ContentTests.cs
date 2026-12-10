using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

internal static class TestContent
{
    /// <summary>Rules of a world made before ADR 0039: a ship may hold machines, belts, turrets, walls and bays, and the workbench repeats a recipe (the older structure tests build on the ship). It also loses the ship for good, as before ADR 0068.</summary>
    public static readonly WorldRules LegacyShip = new WorldRules().WithLegacyShipAutomation(true).WithLegacyBlueprint(true).WithLegacyInterior(true).WithLegacyDockPieces(true).WithLegacyDeath(true);
    /// <summary>Default rules with <see cref="WorldRules.LegacyDock"/> on: the worlds of before ADR 0041, where the core and the cockpit are docking ports and no template carries a dock module.</summary>
    public static WorldRules OldDock => new WorldRules().WithLegacyDock(true).WithLegacyBlueprint(true).WithLegacyInterior(true).WithLegacyDockPieces(true);

    /// <summary>
    /// The content as it was before the floor-building rule (ADR 0031; <c>floor_building</c> false): the starter ship has its workshop and factory and
    /// machines go anywhere in a module that allows them. The older structure tests run against it; <see cref="CoreFloor"/> is the shipped content.
    /// </summary>
    public static readonly string LegacyPath = Path.Combine(AppContext.BaseDirectory, "content", "legacy", "core_pre0031.json");

    public static readonly ContentDb Core =
        ContentDb.FromFile(Path.Combine(AppContext.BaseDirectory, "content", "legacy", "core_pre0031.json"));

    /// <summary>The shipped content: floor building, a fabrication bay to build, the workbench start.</summary>
    public static readonly ContentDb CoreFloor =
        ContentDb.FromFile(Path.Combine(AppContext.BaseDirectory, "content", "core.json"));

    /// <summary>
    /// <see cref="Core"/> plus the shipped <c>cold_station</c> template, which the station-first levels use (ADR 0039; the legacy fixture itself must not change: golden checksums hash the content).
    /// </summary>
    public static readonly ContentDb CoreScen = ContentDb.FromJson(WithShippedTemplates(File.ReadAllText(LegacyPath)));

    private static string WithShippedTemplates(string legacyJson)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(legacyJson)!.AsObject();
        var shipped = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "core.json")))!.AsObject();
        var templates = root["structure_templates"]!.AsObject();
        templates["cold_station"] = shipped["structure_templates"]!["cold_station"]!.DeepClone();
        templates["siege_station"]!["stock"] = shipped["structure_templates"]!["siege_station"]!["stock"]!.DeepClone(); // ADR 0070: its machines and reactor work from the station's storage
        return root.ToJsonString();
    }

    /// <summary>Every scenario file of <c>content/scenarios</c>, loaded against <see cref="CoreScen"/>.</summary>
    public static readonly ScenarioCatalog Scenarios = LegacyScenarios();

    /// <summary>The legacy catalog leaves out the levels whose pre-built stations use machines or large modules the legacy fixture does not have; those load against <see cref="CoreFloor"/> only.</summary>
    private static ScenarioCatalog LegacyScenarios()
    {
        string[] floorOnly = { "08_heavy_foundry.json" };
        var texts = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "content", "scenarios"), "*.json")
            .OrderBy(f => f, StringComparer.Ordinal)
            .Where(f => !floorOnly.Contains(Path.GetFileName(f)))
            .Select(f => (Path.GetFileName(f), File.ReadAllText(f)))
            .ToList();
        return ScenarioCatalog.FromJson(CoreScen, texts);
    }

    /// <summary>The scenario files loaded against the shipped content (<see cref="CoreFloor"/>).</summary>
    public static readonly ScenarioCatalog ScenariosFloor =
        ScenarioCatalog.FromDirectory(CoreFloor, Path.Combine(AppContext.BaseDirectory, "content", "scenarios"));

    /// <summary>
    /// The core content with the wave table as it was before the Normal-mode hardening (no bulwark, waves 3 to 10 about 30 percent
    /// smaller): the legacy balance-bot tests measure the pacing of the old campaign against it.
    /// </summary>
    public static readonly ContentDb CoreClassicWaves = ContentDb.FromJson(ClassicWavesJson(File.ReadAllText(TestContent.LegacyPath)));

    /// <summary>Removes the bulwark and the wave entries added after the first five (the original table).</summary>
    public static string ClassicWavesJson(string json)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        ClassicWaves(root);
        return root.ToJsonString();
    }

    public static void ClassicWaves(System.Text.Json.Nodes.JsonObject root)
    {
        var waves = root["waves"]!.AsArray();
        while (waves.Count > 5) waves.RemoveAt(waves.Count - 1);
        var enemies = root["enemies"]!.AsArray();
        enemies.Remove(enemies.First(e => e!["id"]!.GetValue<string>() == "core:bulwark"));
    }

    /// <summary>Removes the hardpoint modules from every structure template (the starter ship, the scenario ships): the layouts as they were before ADR 0032.</summary>
    public static void WithoutHardpointModules(System.Text.Json.Nodes.JsonObject root)
    {
        if (root["structure_templates"] is not System.Text.Json.Nodes.JsonObject templates) return;
        foreach (var (_, template) in templates)
        {
            var modules = template!["modules"]!.AsArray();
            foreach (var m in modules.Where(m => m!["kind"]!.GetValue<string>() is "mining_laser" or "mining_laser_mk2" or "gun" or "gun_mk2").ToList()) modules.Remove(m);
        }
    }

    /// <summary>The core content without the starter ship: structure worlds that build their own ships by hand start empty.</summary>
    public static readonly ContentDb CoreWithoutStarterShip = ContentDb.FromJson(RemoveStarterShip());

    /// <summary>
    /// <see cref="CoreWithoutStarterShip"/> with <c>emergency_power</c> 0: an unfuelled reactor yields nothing, so tests of a full
    /// blackout (machines, engines, drones, regeneration and turrets stopped) can still be written.
    /// </summary>
    public static readonly ContentDb CoreWithoutEmergencyPower = ContentDb.FromJson(RemoveEmergencyPower());

    private static string RemoveEmergencyPower()
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(RemoveStarterShip())!.AsObject();
        root["structures"]!["reactor"]!["emergency_power"] = 0;
        return root.ToJsonString();
    }

    private static string RemoveStarterShip()
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(TestContent.LegacyPath))!.AsObject();
        root.Remove("structure_templates");
        return root.ToJsonString();
    }
}

public class ContentTests
{
    private static readonly string Base = System.Text.RegularExpressions.Regex.Replace("""
        {"schema":1,"items":[{"id":"t:a"},{"id":"t:b"}],"machines":[{"id":"t:m"}],
         "recipes":[{"id":"t:r","machine":"t:m","inputs":[{"item":"t:a","count":1}],
                     "outputs":[{"item":"t:b","count":1}],"time_s":1}]}
        """, @"\s+", "");

    [Fact]
    public void CoreContentLoadsWithExpectedShape()
    {
        var c = TestContent.Core;
        Assert.Equal(25, c.Items.Count); // the three items of the optional chains the legacy snapshot carries (carbon fibre, composite plate, resonant crystal), 14 plus silicon, circuit, titanium alloy and fuel cell, plus three science items and biomass
        Assert.Equal(21, c.Machines.Count); // 16 plus the quartz and carbon ports, plus the engineering bench, physics lab and greenhouse
        Assert.Equal(28, c.Recipes.Count); // 17 plus the four resource expansion recipes, plus five science and biomass recipes
        Assert.Equal(40, c.Research.Count); // 17 plus the five resource expansion nodes, plus 15 science nodes, plus two mining laser nodes
        Assert.Equal(new GalaxyRules(12, 800, 2, 150), c.Galaxy);
        Assert.Equal(8, c.Archetypes.Count);
        Assert.Single(c.Archetypes, a => a.IsHome);
        Assert.Equal(new ItemStack(c.ItemIndex("core:carbon"), 5), Assert.Single(c.JumpCost));
        Assert.True(c.AbilityGated[(int)Ability.Jump]);
        Assert.Equal(new[] { Ability.Jump }, c.Research[c.ResearchIndex("core:jump_drive")].UnlockAbilities);

        var smelt = c.Recipes[c.RecipeIndex("core:smelt_iron")];
        Assert.Equal(c.MachineIndex("core:smelter"), smelt.Machine);
        Assert.Equal(60, smelt.TimeTicks); // 2 seconds at 30 ticks per second
        Assert.Equal(new ItemStack(c.ItemIndex("core:iron_ore"), 1), Assert.Single(smelt.Inputs));
        Assert.Empty(c.Recipes[c.RecipeIndex("core:mine_iron")].Inputs);
        Assert.Throws<KeyNotFoundException>(() => c.ItemIndex("core:nothing"));
    }

    [Fact]
    public void HashIdentifiesContentButIgnoresFormatting()
    {
        var a = ContentDb.FromJson(Base);
        var b = ContentDb.FromJson(Base.Replace(",", ",\n  ").Replace("{", "{\n"));
        var c = ContentDb.FromJson(Base.Replace("\"time_s\":1", "\"time_s\":2"));
        var d = ContentDb.FromJson(Base.Replace("\"t:b\"", "\"t:c\""));

        Assert.Equal(a.Hash, b.Hash);
        Assert.NotEqual(a.Hash, c.Hash);
        Assert.NotEqual(a.Hash, d.Hash);
    }

    [Theory]
    [InlineData("0.05", 2)]   // 1.5 ticks rounds away from zero
    [InlineData("0.04", 1)]   // 1.2 ticks
    [InlineData("1.5", 45)]
    [InlineData("600", 18000)]
    public void SecondsConvertToWholeTicks(string seconds, int ticks)
    {
        var c = ContentDb.FromJson(Base.Replace("\"time_s\":1", $"\"time_s\":{seconds}"));
        Assert.Equal(ticks, c.Recipes[0].TimeTicks);
    }

    [Theory]
    [InlineData("{\"id\":\"t:b\"}", "{\"id\":\"t:a\"}", "Duplicate item")]
    [InlineData("\"machine\":\"t:m\"", "\"machine\":\"t:x\"", "unknown machine")]
    [InlineData("\"item\":\"t:a\"", "\"item\":\"t:zz\"", "unknown item")]
    [InlineData("\"count\":1}],\"outputs\"", "\"count\":0}],\"outputs\"", "count")]
    [InlineData("\"count\":1}],\"outputs\"", "\"count\":65}],\"outputs\"", "count")]
    [InlineData("\"time_s\":1", "\"time_s\":0", "time_s")]
    [InlineData("\"time_s\":1", "\"time_s\":-1", "time_s")]
    [InlineData("\"time_s\":1", "\"time_s\":0.01", "time_s")]
    [InlineData("\"time_s\":1", "\"time_s\":601", "time_s")]
    [InlineData("\"time_s\":1", "\"time_s\":\"1\"", "time_s")]
    [InlineData("\"outputs\":[{\"item\":\"t:b\",\"count\":1}]", "\"outputs\":[]", "output")]
    [InlineData("\"id\":\"t:r\"", "\"id\":\"T:r\"", "Invalid recipe id")]
    [InlineData("\"id\":\"t:r\"", "\"id\":\"nocolon\"", "Invalid recipe id")]
    [InlineData("\"id\":\"t:r\"", "\"id\":\"a:b:c\"", "Invalid recipe id")]
    [InlineData("\"id\":\"t:r\"", "\"id\":\":x\"", "Invalid recipe id")]
    [InlineData("\"id\":\"t:r\"", "\"id\":\"x:\"", "Invalid recipe id")]
    [InlineData("\"schema\":1,", "\"schema\":1,\"extra\":2,", "Unknown property")]
    [InlineData("\"schema\":1", "\"schema\":2", "schema")]
    [InlineData("\"inputs\":[{\"item\":\"t:a\",\"count\":1}]",
        "\"inputs\":[{\"item\":\"t:a\",\"count\":1},{\"item\":\"t:a\",\"count\":1}]", "twice")]
    public void InvalidContentIsRejectedWithAClearMessage(string find, string replace, string messagePart)
    {
        Assert.Contains(find, Base);
        var e = Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(Base.Replace(find, replace)));
        Assert.Contains(messagePart, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly string Rich = System.Text.RegularExpressions.Regex.Replace("""
        {"schema":1,
         "items":[{"id":"t:a"},{"id":"t:b"}],
         "machines":[{"id":"t:m","cost":[{"item":"t:a","count":3}]},
                     {"id":"t:drill","role":"drill"},
                     {"id":"t:lab","role":"lab"},
                     {"id":"t:ship","role":"ship"}],
         "recipes":[{"id":"t:r","machine":"t:m","inputs":[{"item":"t:a","count":1}],"outputs":[{"item":"t:b","count":1}],"time_s":1},
                    {"id":"t:dr","machine":"t:drill","inputs":[],"outputs":[{"item":"t:a","count":1}],"time_s":1},
                    {"id":"t:sr","machine":"t:ship","inputs":[{"item":"t:a","count":1}],"outputs":[{"item":"t:b","count":1}],"time_s":1}],
         "belts":[{"id":"t:belt1","tier":"mk1","cost_per_cell":[{"item":"t:a","count":1}]},
                  {"id":"t:belt2","tier":"mk2","cost_per_cell":[]}],
         "research":[{"id":"t:n1","cost":[{"item":"t:b","count":5}],"requires":[],"unlocks":["t:belt2","t:dr"]},
                     {"id":"t:n2","cost":[{"item":"t:b","count":9}],"requires":["t:n1"],"unlocks":["t:m"]}]}
        """, @"\s+", "");

    [Fact]
    public void RolesCostsBeltsAndResearchLoadAndGateContent()
    {
        var c = ContentDb.FromJson(Rich);
        Assert.Equal(MachineRole.Drill, c.Machines[c.MachineIndex("t:drill")].Role);
        Assert.Equal(MachineRole.Lab, c.Machines[c.MachineIndex("t:lab")].Role);
        Assert.Equal(MachineRole.Ship, c.Machines[c.MachineIndex("t:ship")].Role);
        Assert.Equal(new ItemStack(c.ItemIndex("t:a"), 3), Assert.Single(c.Machines[c.MachineIndex("t:m")].Cost));
        Assert.Equal(BeltTier.Mk2, c.Belts[1]!.Tier);
        Assert.Null(c.Belts[2]);

        // Whatever a node unlocks is gated; everything else is open from the start.
        Assert.True(c.MachineGated[c.MachineIndex("t:m")]);
        Assert.False(c.MachineGated[c.MachineIndex("t:drill")]);
        Assert.True(c.RecipeGated[c.RecipeIndex("t:dr")]);
        Assert.False(c.RecipeGated[c.RecipeIndex("t:r")]);
        Assert.True(c.BeltGated[(int)BeltTier.Mk2]);
        Assert.False(c.BeltGated[(int)BeltTier.Mk1]);
        Assert.Equal(new[] { c.ResearchIndex("t:n1") }, c.Research[c.ResearchIndex("t:n2")].Requires);
    }

    [Theory]
    [InlineData("\"role\":\"drill\"", "\"role\":\"pilot\"", "role")]
    [InlineData("\"role\":\"drill\"", "\"role\":5", "role")]
    [InlineData("{\"id\":\"t:ship\",\"role\":\"ship\"}", "{\"id\":\"t:ship\",\"role\":\"ship\",\"cost\":[{\"item\":\"t:a\",\"count\":1}]}", "never built")]
    [InlineData("{\"id\":\"t:m\",\"cost\"", "{\"id\":\"t:m\",\"sandbox_only\":1,\"cost\"", "sandbox_only")]
    [InlineData("\"item\":\"t:a\",\"count\":3", "\"item\":\"t:zz\",\"count\":3", "unknown item")]
    [InlineData("\"machine\":\"t:drill\",\"inputs\":[]", "\"machine\":\"t:drill\",\"inputs\":[{\"item\":\"t:b\",\"count\":1}]", "Drill recipe")]
    [InlineData("\"machine\":\"t:drill\"", "\"machine\":\"t:lab\"", "lab")]
    [InlineData("\"tier\":\"mk2\"", "\"tier\":\"mk1\"", "twice")]
    [InlineData("\"tier\":\"mk2\"", "\"tier\":\"mk9\"", "tier")]
    [InlineData("\"requires\":[\"t:n1\"]", "\"requires\":[\"t:nope\"]", "unknown research")]
    [InlineData("\"requires\":[\"t:n1\"]", "\"requires\":[\"t:n2\"]", "itself")]
    [InlineData("\"requires\":[],\"unlocks\":[\"t:belt2\"", "\"requires\":[\"t:n2\"],\"unlocks\":[\"t:belt2\"", "cycle")]
    [InlineData("\"unlocks\":[\"t:m\"]", "\"unlocks\":[]", "unlocks nothing")]
    [InlineData("\"unlocks\":[\"t:m\"]", "\"unlocks\":[\"t:ghost\"]", "unknown id")]
    [InlineData("\"id\":\"t:belt2\"", "\"id\":\"t:m\"", "used twice")]
    [InlineData("\"cost\":[{\"item\":\"t:b\",\"count\":5}]", "\"cost\":[]", "at least one")]
    [InlineData("\"cost\":[{\"item\":\"t:b\",\"count\":5}]", "\"cost\":[{\"item\":\"t:b\",\"count\":10001}]", "count")]
    public void InvalidRichContentIsRejected(string find, string replace, string messagePart)
    {
        Assert.Contains(find, Rich);
        var e = Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(Rich.Replace(find, replace)));
        Assert.Contains(messagePart, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly string GalaxyPart = System.Text.RegularExpressions.Regex.Replace("""
        ,"galaxy":{"system_count":6,"spacing_cells":800,"lanes_per_system":2,"system_radius_cells":150},
         "archetypes":[
           {"id":"t:home","home":true,"weight":0,"distance_cells":[5,10],"deposits":[{"item":"t:a","count":[1,1],"amount":[100,100]}]},
           {"id":"t:belt","weight":2,"distance_cells":[10,40],"deposits":[{"item":"t:a","count":[1,3],"amount":[50,200]}]}],
         "jump_cost":[{"item":"t:b","count":2}]}
        """, @"\s+", "");

    private static readonly string RichGalaxy = Rich[..^1] + GalaxyPart;

    [Fact]
    public void GalaxyArchetypesAndJumpCostLoad()
    {
        var c = ContentDb.FromJson(RichGalaxy);
        Assert.Equal(new GalaxyRules(6, 800, 2, 150), c.Galaxy);
        Assert.Equal(2, c.Archetypes.Count);
        Assert.True(c.Archetypes[0].IsHome);
        Assert.Equal(new DepositSpec(c.ItemIndex("t:a"), 1, 3, 50, 200), c.Archetypes[1].Deposits[0]);
        Assert.Equal(new ItemStack(c.ItemIndex("t:b"), 2), Assert.Single(c.JumpCost));
    }

    [Theory]
    [InlineData("\"system_count\":6", "\"system_count\":1", "system_count")]
    [InlineData("\"system_count\":6", "\"system_count\":65", "system_count")]
    [InlineData("\"system_count\":6", "\"system_count\":\"6\"", "system_count")]
    [InlineData("\"spacing_cells\":800", "\"spacing_cells\":99", "spacing_cells")]
    [InlineData("\"spacing_cells\":800", "\"spacing_cells\":2001", "spacing_cells")]
    [InlineData("\"lanes_per_system\":2", "\"lanes_per_system\":0", "lanes_per_system")]
    [InlineData("\"lanes_per_system\":2", "\"lanes_per_system\":5", "lanes_per_system")]
    [InlineData("\"system_radius_cells\":150", "\"system_radius_cells\":19", "system_radius_cells")]
    [InlineData("\"galaxy\":{", "\"galaxy\":{\"extra\":1,", "Unknown property")]
    [InlineData("\"home\":true,\"weight\":0", "\"home\":false,\"weight\":1", "exactly one home")]
    [InlineData("\"id\":\"t:belt\",\"weight\":2", "\"id\":\"t:belt\",\"home\":true,\"weight\":0", "exactly one home")]
    [InlineData("\"weight\":2", "\"weight\":0", "weight")]
    [InlineData("\"weight\":2", "\"weight\":-1", "weight")]
    [InlineData("\"distance_cells\":[5,10]", "\"distance_cells\":[0,10]", "distance_cells")]
    [InlineData("\"distance_cells\":[5,10]", "\"distance_cells\":[10,5]", "distance_cells")]
    [InlineData("\"distance_cells\":[10,40]", "\"distance_cells\":[10,200]", "radius")]
    [InlineData("\"distance_cells\":[10,40]", "\"distance_cells\":[10]", "distance_cells")]
    [InlineData("\"distance_cells\":[10,40]", "\"distance_cells\":[10,\"x\"]", "distance_cells")]
    [InlineData("\"count\":[1,3]", "\"count\":[1,17]", "count")]
    [InlineData("\"amount\":[50,200]", "\"amount\":[0,200]", "amount")]
    [InlineData("\"item\":\"t:a\",\"count\":[1,3]", "\"item\":\"t:zz\",\"count\":[1,3]", "unknown item")]
    [InlineData("\"deposits\":[{\"item\":\"t:a\",\"count\":[1,3],\"amount\":[50,200]}]", "\"deposits\":[]", "deposit specs")]
    [InlineData("\"id\":\"t:belt\"", "\"id\":\"t:m\"", "used twice")]
    [InlineData("\"jump_cost\":[{\"item\":\"t:b\"", "\"jump_cost\":[{\"item\":\"t:nope\"", "unknown item")]
    public void InvalidGalaxyContentIsRejected(string find, string replace, string messagePart)
    {
        Assert.Contains(find, RichGalaxy);
        var e = Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(RichGalaxy.Replace(find, replace)));
        Assert.Contains(messagePart, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ArchetypesNeedAGalaxyAndAbilitiesMustBeKnown()
    {
        string noGalaxy = RichGalaxy.Replace("\"galaxy\":{\"system_count\":6,\"spacing_cells\":800,\"lanes_per_system\":2,\"system_radius_cells\":150},", "");
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(noGalaxy));

        string unknownAbility = Rich.Replace("\"unlocks\":[\"t:belt2\",\"t:dr\"]", "\"unlocks\":[\"t:belt2\"],\"abilities\":[\"fly\"]");
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(unknownAbility));
        string twice = Rich.Replace("\"unlocks\":[\"t:belt2\",\"t:dr\"]", "\"unlocks\":[\"t:belt2\"],\"abilities\":[\"jump\",\"jump\"]");
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(twice));

        // A node may unlock only an ability.
        string onlyAbility = Rich.Replace("\"unlocks\":[\"t:belt2\",\"t:dr\"]", "\"unlocks\":[],\"abilities\":[\"jump\"]");
        Assert.True(ContentDb.FromJson(onlyAbility).AbilityGated[(int)Ability.Jump]);
    }

    [Fact]
    public void GalaxyDataChangesTheHash()
    {
        ulong h = ContentDb.FromJson(RichGalaxy).Hash;
        Assert.NotEqual(h, ContentDb.FromJson(RichGalaxy.Replace("\"system_count\":6", "\"system_count\":7")).Hash);
        Assert.NotEqual(h, ContentDb.FromJson(RichGalaxy.Replace("\"amount\":[50,200]", "\"amount\":[50,201]")).Hash);
        Assert.NotEqual(h, ContentDb.FromJson(RichGalaxy.Replace("\"count\":2}]}", "\"count\":3}]}")).Hash);
    }

    private const string GunMachine =
        "{\"id\":\"t:gun\",\"role\":\"turret\",\"hp\":50,\"signature\":0,\"turret\":{\"range_cells\":10,\"damage\":5,\"interval_ticks\":10,\"ammo_item\":\"t:b\",\"ammo_cap\":10}}";

    private const string ThreatPart =
        ",\"threat\":{\"alert_max\":1000,\"signature_threshold\":5,\"decay_per_tick\":1,\"alert_after_wave\":100,\"warning_seconds\":10," +
        "\"node_distance_cells\":50,\"max_enemies\":10,\"ship_hull\":50,\"ship_weapon\":{\"range_cells\":20,\"damage\":3,\"interval_ticks\":8}," +
        "\"respawn_seconds\":3}," +
        "\"enemies\":[{\"id\":\"t:bug\",\"hp\":10,\"speed\":10,\"damage\":2,\"range_cells\":2,\"interval_ticks\":10}]," +
        "\"waves\":[{\"enemy\":\"t:bug\",\"base\":1,\"per_wave\":1}]";

    private static readonly string RichThreat =
        Rich.Replace("{\"id\":\"t:ship\",\"role\":\"ship\"}", "{\"id\":\"t:ship\",\"role\":\"ship\"}," + GunMachine)[..^1] + ThreatPart + "}";

    [Fact]
    public void ThreatEnemiesWavesAndTurretsLoad()
    {
        var c = ContentDb.FromJson(RichThreat);
        var gun = c.Machines[c.MachineIndex("t:gun")];
        Assert.Equal(MachineRole.Turret, gun.Role);
        Assert.Equal(new TurretDef(10, 5, 10, c.ItemIndex("t:b"), 10), gun.Turret);
        Assert.Equal((50, 0), (gun.Hp, gun.Signature));
        Assert.Equal(100, c.Machines[c.MachineIndex("t:m")].Hp); // defaults
        Assert.Equal(new ThreatRules(1000, 5, 1, 100, 300, 50, 10, 50, 20, 3, 8, 90), c.Threat);
        Assert.Equal(new EnemyDef(0, "t:bug", 10, 10, 2, 2, 10), Assert.Single(c.Enemies));
        Assert.Equal(new WaveSpec(0, 1, 1), Assert.Single(c.Waves));
    }

    [Fact]
    public void WavesCanStartLaterAndTheStartIsPartOfTheHash()
    {
        string later = RichThreat.Replace("\"base\":1,\"per_wave\":1", "\"base\":1,\"per_wave\":1,\"from_wave\":4");
        var c = ContentDb.FromJson(later);
        Assert.Equal(new WaveSpec(0, 1, 1, 4), Assert.Single(c.Waves));
        Assert.Equal(0, ContentDb.FromJson(RichThreat).Waves[0].FromWave); // the default
        Assert.NotEqual(ContentDb.FromJson(RichThreat).Hash, c.Hash);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1001")]
    public void AnOutOfRangeFirstWaveIsRejected(string from)
    {
        string bad = RichThreat.Replace("\"base\":1,\"per_wave\":1", "\"base\":1,\"per_wave\":1,\"from_wave\":" + from);
        var e = Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(bad));
        Assert.Contains("from_wave", e.Message);
    }

    [Theory]
    [InlineData("\"hp\":50", "\"hp\":0", "hp")]
    [InlineData("\"signature\":0,\"turret\"", "\"signature\":1001,\"turret\"", "signature")]
    [InlineData("\"range_cells\":10,\"damage\":5", "\"range_cells\":0,\"damage\":5", "range_cells")]
    [InlineData("\"ammo_item\":\"t:b\"", "\"ammo_item\":\"t:zz\"", "ammo")]
    [InlineData("\"ammo_cap\":10}", "\"ammo_cap\":10,\"extra\":1}", "Unknown property")]
    [InlineData(",\"turret\":{\"range_cells\":10,\"damage\":5,\"interval_ticks\":10,\"ammo_item\":\"t:b\",\"ammo_cap\":10}", "", "needs turret data")]
    [InlineData("{\"id\":\"t:m\",\"cost\"", "{\"id\":\"t:m\",\"turret\":{\"range_cells\":1,\"damage\":1,\"interval_ticks\":1,\"ammo_item\":\"t:b\",\"ammo_cap\":1},\"cost\"", "not a turret")]
    [InlineData("\"machine\":\"t:m\",\"inputs\":[{\"item\":\"t:a\",\"count\":1}]", "\"machine\":\"t:gun\",\"inputs\":[{\"item\":\"t:a\",\"count\":1}]", "turret")]
    [InlineData("\"alert_max\":1000", "\"alert_max\":99", "alert_max")]
    [InlineData("\"alert_after_wave\":100", "\"alert_after_wave\":1000", "alert_after_wave")]
    [InlineData("\"warning_seconds\":10", "\"warning_seconds\":0", "warning_seconds")]
    [InlineData("\"node_distance_cells\":50", "\"node_distance_cells\":9", "node_distance_cells")]
    [InlineData("\"node_distance_cells\":50", "\"node_distance_cells\":141", "node_distance_cells")]
    [InlineData("\"max_enemies\":10", "\"max_enemies\":0", "max_enemies")]
    [InlineData("\"max_enemies\":10", "\"max_enemies\":201", "max_enemies")]
    [InlineData("\"ship_hull\":50", "\"ship_hull\":0", "ship_hull")]
    [InlineData("\"ship_weapon\":{\"range_cells\":20,\"damage\":3,\"interval_ticks\":8},", "", "ship_weapon")]
    [InlineData("\"respawn_seconds\":3", "\"respawn_seconds\":0", "respawn_seconds")]
    [InlineData("\"speed\":10", "\"speed\":0", "speed")]
    [InlineData("\"speed\":10", "\"speed\":201", "speed")]
    [InlineData("\"hp\":10,\"speed\"", "\"hp\":0,\"speed\"", "hp")]
    [InlineData("\"id\":\"t:bug\"", "\"id\":\"t:m\"", "used twice")]
    [InlineData("\"enemy\":\"t:bug\"", "\"enemy\":\"t:nope\"", "unknown enemy")]
    [InlineData("\"base\":1,\"per_wave\":1", "\"base\":0,\"per_wave\":0", "never")]
    [InlineData("\"enemies\":[{\"id\":\"t:bug\",\"hp\":10,\"speed\":10,\"damage\":2,\"range_cells\":2,\"interval_ticks\":10}]", "\"enemies\":[]", "unknown enemy")]
    [InlineData(",\"threat\":{\"alert_max\":1000", ",\"threatx\":{\"alert_max\":1000", "Unknown property")]
    public void InvalidThreatContentIsRejected(string find, string replace, string messagePart)
    {
        Assert.Contains(find, RichThreat);
        var e = Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(RichThreat.Replace(find, replace)));
        Assert.Contains(messagePart, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ThreatNeedsATurretAndEnemiesNeedAThreat()
    {
        // No turret machine to defend with.
        string noGun = Rich[..^1] + ThreatPart + "}";
        var e = Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(noGun));
        Assert.Contains("turret", e.Message, StringComparison.OrdinalIgnoreCase);

        // Enemies without a threat section.
        int start = ThreatPart.IndexOf(",\"enemies\"", StringComparison.Ordinal);
        string noThreat = Rich.Replace("{\"id\":\"t:ship\",\"role\":\"ship\"}", "{\"id\":\"t:ship\",\"role\":\"ship\"}," + GunMachine)[..^1] + ThreatPart[start..] + "}";
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(noThreat));
    }

    [Fact]
    public void ThreatDataChangesTheHash()
    {
        ulong h = ContentDb.FromJson(RichThreat).Hash;
        Assert.NotEqual(h, ContentDb.FromJson(RichThreat.Replace("\"max_enemies\":10", "\"max_enemies\":11")).Hash);
        Assert.NotEqual(h, ContentDb.FromJson(RichThreat.Replace("\"damage\":5", "\"damage\":6")).Hash);
        Assert.NotEqual(h, ContentDb.FromJson(RichThreat.Replace("\"base\":1", "\"base\":2")).Hash);
        Assert.NotEqual(h, ContentDb.FromJson(RichThreat.Replace("\"hp\":50", "\"hp\":51")).Hash);
    }

    [Fact]
    public void RichContentChangesTheHash()
    {
        ulong baseHash = ContentDb.FromJson(Rich).Hash;
        Assert.NotEqual(baseHash, ContentDb.FromJson(Rich.Replace("\"count\":9", "\"count\":8")).Hash);
        Assert.NotEqual(baseHash, ContentDb.FromJson(Rich.Replace("\"role\":\"ship\"", "\"role\":\"crafter\"")).Hash);
        Assert.NotEqual(baseHash, ContentDb.FromJson(Rich.Replace("\"count\":3", "\"count\":4")).Hash);
    }

    [Fact]
    public void NonJsonAndStructuralErrorsAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson("not json"));
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson("[]"));
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson("{\"schema\":1}"));
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(Base.Replace("\"items\":[{\"id\":\"t:a\"},{\"id\":\"t:b\"}]", "\"items\":[]")));

        // Too many inputs in one recipe.
        string five = string.Join(",", Enumerable.Range(0, 5).Select(i => $"{{\"item\":\"t:i{i}\",\"count\":1}}"));
        string items = string.Join(",", Enumerable.Range(0, 5).Select(i => $"{{\"id\":\"t:i{i}\"}}"));
        string json = $"{{\"schema\":1,\"items\":[{items}],\"machines\":[{{\"id\":\"t:m\"}}],\"recipes\":[" +
                      $"{{\"id\":\"t:r\",\"machine\":\"t:m\",\"inputs\":[{five}],\"outputs\":[{{\"item\":\"t:i0\",\"count\":1}}],\"time_s\":1}}]}}";
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(json));

        // More items than the buffers allow.
        string many = string.Join(",", Enumerable.Range(0, ContentDb.MaxItems + 1).Select(i => $"{{\"id\":\"t:i{i}\"}}"));
        Assert.Throws<InvalidDataException>(() =>
            ContentDb.FromJson($"{{\"schema\":1,\"items\":[{many}],\"machines\":[],\"recipes\":[]}}"));
    }
}
