using System.Text;

namespace Starfoundry.Sim;

/// <summary>
/// The rules of one world: integer percentages and flags that scale the game. They are chosen when the world is created and stored
/// in the command-log header ([ADR 0023](docs/adr/0023-world-rules-and-difficulty.md)), so replays and saves reproduce them. The
/// defaults equal the game as it was before the rules existed, so a world with default rules hashes and plays exactly as before.
/// Immutable; compare with <see cref="Equals(WorldRules)"/>.
/// </summary>
public sealed class WorldRules : IEquatable<WorldRules>
{
    public const int MinPercent = 25, MaxPercent = 300;
    public const int MinRichness = 25, MaxRichness = 400;
    public const int MinDensityPercent = 50, MaxDensityPercent = 300;
    public const int MinGraceSeconds = 0, MaxGraceSeconds = 3600;
    public const int MinGoalWaves = 1, MaxGoalWaves = 30;
    public const int MaxStartingStacks = 64, MaxStackCount = 9999;

    /// <summary>The grace value that means "use the content's first wave grace".</summary>
    public const int ContentGrace = -1;

    private const byte FormatVersion = 1;

    /// <summary>The format that adds a second flags byte (bit 0 legacy feel, bit 1 legacy resources) and the resource density. Written only when one of them is not at its old value, so older rules keep their bytes.</summary>
    private const byte FormatVersionDensity = 2;

    /// <summary>The format that adds a third flags byte after the second one (bit 0 legacy interior). Written only when one of its flags is set.</summary>
    private const byte FormatVersionInterior = 3;

    /// <summary>The format that adds a fourth flags byte after the third one (bit 0 legacy storage). Written only when one of its flags is set.</summary>
    private const byte FormatVersionFourth = 4;

    /// <summary>The format that adds a fifth flags byte after the fourth one (bit 0 legacy wave strength, bit 1 legacy first wave, bit 2 legacy death, bit 7 hardcore). Written only when one of them is set.</summary>
    private const byte FormatVersionFifth = 5;

    private readonly ItemStack[] _startingItems = Array.Empty<ItemStack>();

    /// <summary>Damage dealt by every enemy shot, in percent of the content value.</summary>
    public int EnemyDamagePercent { get; init; } = 100;

    /// <summary>Hit points of every enemy at spawn, in percent of the content value.</summary>
    public int EnemyHpPercent { get; init; } = 100;

    /// <summary>Enemies per wave, in percent of the content's wave table (rounded half up, at least one of a type that has any).</summary>
    public int WaveSizePercent { get; init; } = 100;

    /// <summary>Time between waves: the alert meter's capacity, in percent (100 is the content's pace; higher is slower).</summary>
    public int WaveIntervalPercent { get; init; } = 100;

    /// <summary>Seconds before the first wave of a system may be warned (structure worlds), or <see cref="ContentGrace"/> for the content's value.</summary>
    public int FirstWaveGraceSeconds { get; init; } = ContentGrace;

    /// <summary>Size of every generated deposit, in percent. The starter ship's items are not affected.</summary>
    public int DepositRichnessPercent { get; init; } = 100;

    /// <summary>Output of burning reactors, in percent. The emergency trickle of an empty reactor is not affected.</summary>
    public int PowerOutputPercent { get; init; } = 100;

    /// <summary>Stacks added to the starter hold at creation, in order, as far as the hold has room.</summary>
    public IReadOnlyList<ItemStack> StartingItems
    {
        get => _startingItems;
        init => _startingItems = value is null ? Array.Empty<ItemStack>() : value.Select(s => new ItemStack(s.Item, s.Count)).ToArray();
    }

    /// <summary>False: no waves ever come (in addition to the world's own threats setting).</summary>
    public bool ThreatsEnabled { get; init; } = true;

    /// <summary>True: placing machines, belts and modules and founding stations costs nothing, and removing them refunds nothing.</summary>
    public bool FreeBuild { get; init; }

    /// <summary>
    /// True: the ship's mining laser draws no power, as before ADR 0027. Logs older than version 9 read with this on, so they replay as
    /// they were recorded; every new world leaves it off. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyLaser { get; init; }

    /// <summary>
    /// True: the galaxy is generated as before ADR 0028 (close deposits, no obstacles, no star types). Logs older than version 10 read with this on, so
    /// they replay as they were recorded; every new world leaves it off. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyGalaxy { get; init; }

    /// <summary>
    /// True: machines and belts may be built anywhere inside a module that allows them, at any layer, as before ADR 0031 (the new rule builds on the floor of a
    /// fabrication bay only). Logs older than version 13 read with this on, so they replay as they were recorded; every new world leaves it off. Not a
    /// difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyBuilding { get; init; }

    /// <summary>
    /// True: a ship needs no hardpoint modules: its mining laser and gun are implicit, as before ADR 0032 (one laser at 100 percent measured from the ship's
    /// reference point, one gun at the content's damage). Logs older than version 14 read with this on, so they replay as they were recorded; every new world
    /// leaves it off, so a ship with no laser module cannot mine. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyHardpoints { get; init; }

    /// <summary>
    /// True: rocks are hit by their nominal radius only, deposits are not solid and ships carry no collision padding, as before ADR 0033 (the content's
    /// collision padding, hit sizes and solid deposits are ignored). Logs older than version 15 read with this on, so they replay as they were recorded;
    /// every new world leaves it off. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyCollisions { get; init; }

    /// <summary>
    /// True: the ship's velocity follows the thrust at once, as before ADR 0033 (no acceleration limit, no inertia, no engine research bonus). Logs older
    /// than version 15 read with this on, so they replay as they were recorded; every new world leaves it off. Not a difficulty setting: it is not in the
    /// presets or the new-game screen.
    /// </summary>
    public bool LegacyFlight { get; init; }

    /// <summary>
    /// True: guns need a target to fire (no aim vector, no projectiles, no recoil) and hand mining stops at the hold limit, as before ADR 0036. Logs older than
    /// version 17 read with this on, so they replay as they were recorded; every new world leaves it off. Not a difficulty setting: it is not in the presets or
    /// the new-game screen.
    /// </summary>
    public bool LegacyFeel { get; init; }

    /// <summary>
    /// True: the galaxy gets no extra deposits and emptied deposits never regrow, as before ADR 0036 (<see cref="ResourceDensityPercent"/> is ignored). Logs older
    /// than version 17 read with this on, so they replay as they were recorded; every new world leaves it off. Not a difficulty setting: it is not in the presets
    /// or the new-game screen.
    /// </summary>
    public bool LegacyResources { get; init; }
    /// <summary>
    /// True: the player has no personal inventory, reactors have no fuel slot and no auto-feed setting, and the commands that use them are refused, as before ADR 0035. Logs older
    /// than version 18 read with this on, so they replay as they were recorded; every new world leaves it off. Bit 2 of the second flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyInventory { get; init; }

    /// <summary>
    /// True: a ship may hold machines, belts, turrets, walls and Fabrication bays, and the workbench crafts as before ADR 0039 (a repeating recipe, 2 s a craft, no queue).
    /// Logs older than version 20 read with this on, so they replay as they were recorded; every new world leaves it off: automation is built in a station and the ship's
    /// workbench is manual and slow. Bit 3 (8) of the second flags byte. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyShipAutomation { get; init; }

    /// <summary>
    /// True: the world has no infinite rock field and keeps the finite cube, as before ADR 0040. Logs older than version 21 read with this on, so they replay as they were
    /// recorded; every new world leaves it off. Bit 4 of the second flags byte. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyField { get; init; }

    /// <summary>
    /// True: the antenna variants and the heavy cannon do not exist (placing them is refused) and the scanner and the navigation display ignore antennas, as before ADR 0042. Logs older
    /// than version 23 read with this on, so they replay as recorded; every new world leaves it off. Bit 6 of the second flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyArms { get; init; }

    /// <summary>
    /// True: ships dock through the core, cockpit and dock-module ports and templates add no dock module, as before ADR 0041. Off (the default): only dock modules are
    /// ports, the starter ship and the shipyard's designs must have one and a station is founded with one. Logs older than version 22 read with this on, so they replay
    /// as recorded; every new world leaves it off. Bit 5 (32) of the second flags byte. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyDock { get; init; }

    /// <summary>
    /// True: stations are edited in the world with the module tool and machines and belts are placed one by one, as before the blueprint editor (ADR 0043). Off (the default):
    /// station modules are changed only through ApplyBlueprint and the module tool is refused with <see cref="Reject.UseBlueprint"/>. Logs older than version 24 read with
    /// this on, so they replay as recorded. Bit 7 (128) of the second flags byte. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyBlueprint { get; init; }

    /// <summary>
    /// True: machines, belts, turrets and walls are placed one by one in the world, as before the floor plan of the blueprint editor (ADR 0044). Off (the default):
    /// they reach a station only through ApplyBlueprint and the placement commands are refused with <see cref="Reject.UseBlueprint"/>. Logs older than version 25 read
    /// with this on, so they replay as recorded. Bit 0 of the third flags byte (rules format 3). Not a difficulty setting.
    /// </summary>
    public bool LegacyInterior { get; init; }

    /// <summary>
    /// True: the rock field is the uniform scatter of ADR 0040 (every sector holds a few small rocks). Off (the default): rocks come in clusters, belts and shells
    /// with voids between them, in size classes with rare giants (ADR 0046). Logs older than version 26 read with this on, so they replay as recorded. Bit 1 (value 2)
    /// of the third flags byte (rules format 3). Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyRockClusters { get; init; }

    /// <summary>
    /// True: a ship or station docks through a dedicated dock module, a full 8 x 4 x 8 module (ADR 0041). Off (the default): the dock is a small piece, a docking collar on a
    /// face of an ordinary module (ADR 0047), and the dock module is retired. Logs older than version 27 read with this on, so they replay as recorded. Bit 2 (value 4) of
    /// the third flags byte (rules format 3). Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyDockPieces { get; init; }

    /// <summary>
    /// True: every machine covers one cell and has no turn (the floor plan of ADR 0044 as it was). Off (the default): a machine type may cover several cells in a footprint and a
    /// machine has a turn (ADR 0050). Logs older than version 28 read with this on, so they replay as recorded. Bit 3 (value 8) of the third flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyFootprints { get; init; }

    /// <summary>
    /// True: a module is always one cell. Off (the default): several cells of one kind may be built as a large module, a span with a joined floor (ADR 0051). Logs older than version 29
    /// read with this on, so they replay as recorded. Bit 4 (value 16) of the third flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyLargeModules { get; init; }

    /// <summary>
    /// True: the world has the spacing it always had (systems a few kilometres apart at most, rock clusters a few hundred metres across and close together, a nav display of hundreds of
    /// metres) and no cruise drive. Off (the default): the world scale of ADR 0053, stage 2 slice, applies when the content has a <c>world.scale</c> block: systems about 100 km apart,
    /// clusters 100 km apart in a void, ore farther out, the cruise drive. Logs older than version 30 read with this on, so they replay as recorded. Bit 5 (value 32) of the third
    /// flags byte. Not a difficulty setting: it is not in the presets or the new-game screen.
    /// </summary>
    public bool LegacyWorldScale { get; init; }

    /// <summary>
    /// True: the rocks and the rock field keep the size they had in the first world scale slice (rocks of 2 to 16 m in sectors of 200 m, clusters a few hundred metres across, a scan of 300 m). Off (the
    /// default): the rock scale of ADR 0054 applies when the content has a <c>world.scale.rocks</c> block: rocks from tens of metres to 1.6 km, sectors of 10 km, clusters 6 to 14 km across loaded out to
    /// 40 km, a scan of 40 km. Logs older than version 31 read with this on, so they replay as recorded. Bit 6 (value 64) of the third flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyRockScale { get; init; }

    /// <summary>
    /// True: the systems stay the flat working areas of ADR 0053 (a few hundred metres across, 100 km apart, no planets, one cruise speed). Off (the default): when the content has a <c>world.scale.bubbles</c> block,
    /// the systems are bubbles of 1.5 Gm, 8 Gm apart, with planets, structures and planets as zones of the cruise governor and a system cruise of 10 Mm/s (ADR 0056). Logs older than version 32 read with this on,
    /// so they replay as recorded. Bit 7 (value 128) of the third flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacySystemBubbles { get; init; }

    /// <summary>
    /// True: storage crates (ADR 0057) cannot be built or used. Off (the default): a station may hold storage crates, machines that keep any item up to a capacity and are loaded and emptied by hand or by a belt that ends at them.
    /// Logs older than version 33 read with this on, so they replay as recorded. Bit 0 (value 1) of the fourth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyStorage { get; init; }

    /// <summary>
    /// True: a stack dropped on the ground stays where it fell (ADR 0038) and a ship that moves leaves it behind. Off (the default): a stack dropped within <see cref="FeelRules.RideReachUnits"/> of the player's ship rides with it:
    /// it keeps its place in the ship's frame, turns and travels with it (ADR 0060). Logs older than version 34 read with this on, so they replay as recorded. Bit 1 (value 2) of the fourth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyRidingStacks { get; init; }

    /// <summary>
    /// True: every module is a plain box and a design or blueprint that names a hull shape is refused (ADR 0061). Off (the default): a module may take a shape (a chamfered or rounded edge, an eave, a ramp) that cuts part of its box away.
    /// Logs older than version 35 read with this on, so they replay as recorded. Bit 2 (value 4) of the fourth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyHullShapes { get; init; }

    /// <summary>
    /// True: the hold is limited by the number of items, as before ADR 0062. Off (the default): when the content has a <c>physics</c> block the hold is limited by the mass of what it carries (an item weighs its lot, a hold holds 25 kg per old item slot). Logs older than version 36 read with this on. Bit 3 (value 8) of the fourth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyMassHold { get; init; }

    /// <summary>
    /// True: a ship accelerates by the old speed-over-ticks rule whatever it weighs, as before ADR 0062. Off (the default): acceleration is engine thrust over the loaded mass. Logs older than version 36 read with this on. Bit 4 (value 16) of the fourth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyMassFlight { get; init; }

    /// <summary>
    /// True: a collision deals damage by closing speed alone, as before ADR 0062. Off (the default): the damage follows the kinetic energy of the loaded ship. Logs older than version 36 read with this on. Bit 5 (value 32) of the fourth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyKineticDamage { get; init; }

    /// <summary>
    /// True: the rock field has no ore clouds (ADR 0063): no zones of thin and rich loose ore and no starter cluster at the anchors. Off (the default): the clouds of the content apply. Logs older than version 37 read with this set.
    /// </summary>
    public bool LegacyOreClouds { get; init; }

    /// <summary>
    /// True: the cargo modules of a ship hold what they did before ADR 0065 (400 lots each). Off (the default): a cargo module holds the roomy size of the content (800 lots), so the starter ship's hold doubles. Stations and the classic belt-factory bag are not touched. Logs older than version 38 read with this set.
    /// </summary>
    public bool LegacyHoldSize { get; init; }

    /// <summary>
    /// True: a wave stops spawning at the enemy cap and the rest of it is simply missing, so heavy types are dropped and late waves get weaker, as before ADR 0066. Off (the default): the heaviest types spawn first and the hit points of what does not fit go into the enemies that do. Logs older than version 39 read with this set. Bit 0 (value 1) of the fifth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyWaveStrength { get; init; }

    /// <summary>
    /// True: the first wave of a system is warned as soon as the alert meter is full and the grace is over, as before ADR 0066. Off (the default): while no turret of the system holds ammunition the warning is held, for at most half the grace. Logs older than version 39 read with this set. Bit 1 (value 2) of the fifth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyFirstWave { get; init; }

    /// <summary>
    /// True: losing the last cockpit loses the ship for good and a destroyed station leaves nothing, as before ADR 0068. Off (the default): the ship is rebuilt and the station leaves salvage, unless the world is <see cref="Hardcore"/>. Logs older than version 40 read with this set. Bit 2 (value 4) of the fifth flags byte. Not a difficulty setting.
    /// </summary>
    public bool LegacyDeath { get; init; }

    /// <summary>True: the ship hull research bonus counts only for the hull of the old worlds, so in structure worlds it does nothing, as before ADR 0069. Off (the default): it also raises the hit points of the ship's modules. Logs older than version 41 read with this set. Bit 3 (value 8) of the fifth flags byte.</summary>
    public bool LegacyResearch { get; init; }

    /// <summary>
    /// True: one ship. Losing the last cockpit ends the run and a destroyed station leaves nothing (ADR 0068). A choice of the player, not a legacy flag: it is kept when legacy flags are cleared and it is part of the checksum. Bit 7 (value 128) of the fifth flags byte.
    /// </summary>
    public bool Hardcore { get; init; }

    /// <summary>
    /// How many deposits the generated galaxy holds, in percent of the generator's base count (ADR 0036): 140 adds about 40 percent more deposits, richer ones
    /// near home and small ore-bearing rocks beside belts and clusters. 100 generates the base galaxy. Ignored with <see cref="LegacyResources"/>.
    /// </summary>
    public int ResourceDensityPercent { get; init; } = DefaultDensityPercent;

    /// <summary>The density of default rules and of the Normal preset: 40 percent more deposits than the base generator makes. A world read from an old log has the flag instead (the density is ignored).</summary>
    public const int DefaultDensityPercent = 140;

    /// <summary>Waves to survive for the win (read by the outcome logic, not by the simulation).</summary>
    public int GoalWaves { get; init; } = 10;

    // ---- presets --------------------------------------------------------------------------------

    public static WorldRules Default { get; } = new();

    public static WorldRules Relaxed { get; } = new()
    {
        EnemyDamagePercent = 70, EnemyHpPercent = 80, WaveSizePercent = 70, WaveIntervalPercent = 130, FirstWaveGraceSeconds = 810,
        DepositRichnessPercent = 150, PowerOutputPercent = 110, GoalWaves = 8, ResourceDensityPercent = 150,
    };

    public static WorldRules Normal { get; } = new();

    public static WorldRules Hard { get; } = new()
    {
        EnemyDamagePercent = 120, EnemyHpPercent = 120, WaveSizePercent = 120, WaveIntervalPercent = 80, FirstWaveGraceSeconds = 510,
        DepositRichnessPercent = 80, PowerOutputPercent = 100, GoalWaves = 13, ResourceDensityPercent = 120,
    };

    public static WorldRules Brutal { get; } = new()
    {
        EnemyDamagePercent = 170, EnemyHpPercent = 170, WaveSizePercent = 170, WaveIntervalPercent = 65, FirstWaveGraceSeconds = 330,
        DepositRichnessPercent = 60, PowerOutputPercent = 90, GoalWaves = 15, ResourceDensityPercent = 100,
    };

    /// <summary>The named presets in order of difficulty, with their stable ids (<c>relaxed</c>, <c>normal</c>, <c>hard</c>, <c>brutal</c>).</summary>
    public static IReadOnlyList<(string Id, WorldRules Rules)> Presets { get; } =
        new[] { ("relaxed", Relaxed), ("normal", Normal), ("hard", Hard), ("brutal", Brutal) };

    /// <summary>The preset with this id (case-insensitive), or null.</summary>
    public static WorldRules? Preset(string id)
    {
        foreach (var (pid, rules) in Presets)
            if (string.Equals(pid, id, StringComparison.OrdinalIgnoreCase)) return rules;
        return null;
    }

    /// <summary>The id of the preset these rules equal, or null for custom rules. <see cref="Hardcore"/> is a choice beside the difficulty and does not change it.</summary>
    public string? PresetId()
    {
        var plain = Hardcore ? WithHardcore(false) : this;
        foreach (var (id, rules) in Presets)
            if (plain.Equals(rules)) return id;
        return null;
    }

    /// <summary>True when these rules equal <see cref="Default"/>: the world then behaves and hashes as before the rules existed.</summary>
    public bool IsDefault => Equals(Default);

    private WorldRules Flags(bool laser, bool galaxy, bool building, bool hardpoints, bool collisions, bool flight, bool? feel = null, bool? resources = null, bool? inventory = null, bool? field = null, bool? arms = null, bool? dock = null, bool? shipAutomation = null, bool? blueprint = null, bool? interior = null, bool? clusters = null, bool? dockPieces = null, bool? footprints = null, bool? largeModules = null, bool? worldScale = null, bool? rockScale = null, bool? bubbles = null, bool? storage = null, bool? ridingStacks = null, bool? massHold = null, bool? massFlight = null, bool? kinetic = null, bool? hullShapes = null, bool? oreClouds = null, bool? holdSize = null, bool? waveStrength = null, bool? firstWave = null, bool? death = null, bool? research = null, bool? hardcore = null) => new()
    {
        LegacyShipAutomation = shipAutomation ?? LegacyShipAutomation,
        LegacyInventory = inventory ?? LegacyInventory, LegacyField = field ?? LegacyField, LegacyArms = arms ?? LegacyArms, LegacyDock = dock ?? LegacyDock, LegacyBlueprint = blueprint ?? LegacyBlueprint, LegacyInterior = interior ?? LegacyInterior, LegacyRockClusters = clusters ?? LegacyRockClusters, LegacyDockPieces = dockPieces ?? LegacyDockPieces, LegacyFootprints = footprints ?? LegacyFootprints, LegacyLargeModules = largeModules ?? LegacyLargeModules, LegacyWorldScale = worldScale ?? LegacyWorldScale, LegacyRockScale = rockScale ?? LegacyRockScale, LegacySystemBubbles = bubbles ?? LegacySystemBubbles, LegacyStorage = storage ?? LegacyStorage, LegacyRidingStacks = ridingStacks ?? LegacyRidingStacks, LegacyHullShapes = hullShapes ?? LegacyHullShapes, LegacyMassHold = massHold ?? LegacyMassHold, LegacyMassFlight = massFlight ?? LegacyMassFlight, LegacyKineticDamage = kinetic ?? LegacyKineticDamage, LegacyOreClouds = oreClouds ?? LegacyOreClouds, LegacyHoldSize = holdSize ?? LegacyHoldSize, LegacyWaveStrength = waveStrength ?? LegacyWaveStrength, LegacyFirstWave = firstWave ?? LegacyFirstWave, LegacyDeath = death ?? LegacyDeath, LegacyResearch = research ?? LegacyResearch, Hardcore = hardcore ?? Hardcore,
        LegacyFeel = feel ?? LegacyFeel, LegacyResources = resources ?? LegacyResources, ResourceDensityPercent = ResourceDensityPercent,
        EnemyDamagePercent = EnemyDamagePercent, EnemyHpPercent = EnemyHpPercent, WaveSizePercent = WaveSizePercent, WaveIntervalPercent = WaveIntervalPercent,
        FirstWaveGraceSeconds = FirstWaveGraceSeconds, DepositRichnessPercent = DepositRichnessPercent, PowerOutputPercent = PowerOutputPercent,
        GoalWaves = GoalWaves, ThreatsEnabled = ThreatsEnabled, FreeBuild = FreeBuild, LegacyLaser = laser, LegacyGalaxy = galaxy, LegacyBuilding = building,
        LegacyHardpoints = hardpoints, LegacyCollisions = collisions, LegacyFlight = flight, StartingItems = _startingItems,
    };

    /// <summary>A copy with <see cref="LegacyLaser"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyLaser(bool legacy) => Flags(legacy, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight);

    /// <summary>A copy with <see cref="LegacyGalaxy"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyGalaxy(bool legacy) => Flags(LegacyLaser, legacy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight);

    /// <summary>A copy with <see cref="LegacyHardpoints"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyHardpoints(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, legacy, LegacyCollisions, LegacyFlight);

    /// <summary>A copy with <see cref="LegacyBuilding"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyBuilding(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, legacy, LegacyHardpoints, LegacyCollisions, LegacyFlight);

    /// <summary>A copy with <see cref="LegacyCollisions"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyCollisions(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, legacy, LegacyFlight);

    /// <summary>A copy with <see cref="LegacyFlight"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyFlight(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, legacy);

    /// <summary>A copy with <see cref="LegacyFeel"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyFeel(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, feel: legacy);

    /// <summary>A copy with <see cref="LegacyResources"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyResources(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, resources: legacy);
    /// <summary>A copy with <see cref="LegacyInventory"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyInventory(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, inventory: legacy);

    /// <summary>A copy with <see cref="LegacyShipAutomation"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyShipAutomation(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, shipAutomation: legacy);

    /// <summary>A copy with <see cref="LegacyArms"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyArms(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, arms: legacy);

    /// <summary>A copy with <see cref="LegacyDock"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyDock(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, dock: legacy);

    /// <summary>A copy with <see cref="LegacyBlueprint"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyBlueprint(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, blueprint: legacy);

    /// <summary>A copy with <see cref="LegacyInterior"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyInterior(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, interior: legacy);

    /// <summary>A copy with <see cref="LegacyRockClusters"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyRockClusters(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, clusters: legacy);

    /// <summary>A copy with <see cref="LegacyDockPieces"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyDockPieces(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, dockPieces: legacy);

    /// <summary>A copy with <see cref="LegacyFootprints"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyFootprints(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, footprints: legacy);

    /// <summary>A copy with <see cref="LegacyLargeModules"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyLargeModules(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, largeModules: legacy);

    /// <summary>A copy with <see cref="LegacyWorldScale"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyWorldScale(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, worldScale: legacy);

    /// <summary>A copy with <see cref="LegacySystemBubbles"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacySystemBubbles(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, bubbles: legacy);

    /// <summary>A copy with <see cref="LegacyStorage"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyStorage(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, storage: legacy);

    /// <summary>A copy with <see cref="LegacyHullShapes"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyHullShapes(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, hullShapes: legacy);

    /// <summary>A copy with <see cref="LegacyRidingStacks"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyRidingStacks(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, ridingStacks: legacy);

    /// <summary>A copy with <see cref="LegacyMassHold"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyMassHold(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, massHold: legacy);

    /// <summary>A copy with <see cref="LegacyMassFlight"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyMassFlight(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, massFlight: legacy);

    /// <summary>A copy with <see cref="LegacyKineticDamage"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyKineticDamage(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, kinetic: legacy);

    /// <summary>A copy with <see cref="LegacyOreClouds"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyOreClouds(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, oreClouds: legacy);

    /// <summary>A copy with <see cref="LegacyHoldSize"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyHoldSize(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, holdSize: legacy);

    /// <summary>A copy with <see cref="LegacyWaveStrength"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyWaveStrength(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, waveStrength: legacy);

    /// <summary>A copy with <see cref="LegacyFirstWave"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyFirstWave(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, firstWave: legacy);

    /// <summary>A copy with <see cref="LegacyDeath"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyDeath(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, death: legacy);

    /// <summary>A copy with <see cref="LegacyResearch"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyResearch(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, research: legacy);

    /// <summary>A copy with <see cref="Hardcore"/> set to <paramref name="hardcore"/>.</summary>
    public WorldRules WithHardcore(bool hardcore) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, hardcore: hardcore);

    /// <summary>A copy with <see cref="LegacyRockScale"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyRockScale(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, rockScale: legacy);

    /// <summary>A copy with <see cref="LegacyField"/> set to <paramref name="legacy"/>.</summary>
    public WorldRules WithLegacyField(bool legacy) => Flags(LegacyLaser, LegacyGalaxy, LegacyBuilding, LegacyHardpoints, LegacyCollisions, LegacyFlight, field: legacy);

    /// <summary>Whether this world hashes as default rules (nothing is mixed into its checksum): default rules and rules that differ only by the legacy flags, as the worlds before ADR 0036 did.</summary>
    public bool HashesAsDefault => LegacyResources ? WithoutLegacyFlags().WithResourceDensity(DefaultDensityPercent).IsDefault : WithoutLegacyFlags().IsDefault;

    /// <summary>The bytes mixed into the checksum of a world that does not <see cref="HashesAsDefault"/>: the form the rules had before the density existed for a legacy world (so its checksums do not change), else <see cref="Serialize"/> without the legacy flags.</summary>
    public byte[] HashBytes() => LegacyResources ? WithoutLegacyFlags().Serialize(withDensity: false) : WithoutLegacyFlags().Serialize();

    /// <summary>A copy with another <see cref="ResourceDensityPercent"/>.</summary>
    public WorldRules WithResourceDensity(int percent) => new()
    {
        EnemyDamagePercent = EnemyDamagePercent, EnemyHpPercent = EnemyHpPercent, WaveSizePercent = WaveSizePercent, WaveIntervalPercent = WaveIntervalPercent,
        FirstWaveGraceSeconds = FirstWaveGraceSeconds, DepositRichnessPercent = DepositRichnessPercent, PowerOutputPercent = PowerOutputPercent,
        GoalWaves = GoalWaves, ThreatsEnabled = ThreatsEnabled, FreeBuild = FreeBuild, LegacyLaser = LegacyLaser, LegacyGalaxy = LegacyGalaxy, LegacyBuilding = LegacyBuilding,
        LegacyHardpoints = LegacyHardpoints, LegacyCollisions = LegacyCollisions, LegacyFlight = LegacyFlight, LegacyFeel = LegacyFeel, LegacyResources = LegacyResources, LegacyInventory = LegacyInventory, LegacyField = LegacyField, LegacyArms = LegacyArms, LegacyDock = LegacyDock, LegacyShipAutomation = LegacyShipAutomation, LegacyBlueprint = LegacyBlueprint, LegacyInterior = LegacyInterior, LegacyRockClusters = LegacyRockClusters, LegacyDockPieces = LegacyDockPieces, LegacyFootprints = LegacyFootprints, LegacyLargeModules = LegacyLargeModules, LegacyWorldScale = LegacyWorldScale, LegacyRockScale = LegacyRockScale, LegacySystemBubbles = LegacySystemBubbles, LegacyStorage = LegacyStorage, LegacyRidingStacks = LegacyRidingStacks, LegacyHullShapes = LegacyHullShapes, LegacyMassHold = LegacyMassHold, LegacyMassFlight = LegacyMassFlight, LegacyKineticDamage = LegacyKineticDamage, LegacyOreClouds = LegacyOreClouds, LegacyHoldSize = LegacyHoldSize, LegacyWaveStrength = LegacyWaveStrength, LegacyFirstWave = LegacyFirstWave, LegacyDeath = LegacyDeath, LegacyResearch = LegacyResearch, Hardcore = Hardcore,
        ResourceDensityPercent = percent, StartingItems = _startingItems,
    };

    /// <summary>A copy with every legacy flag cleared (the density is kept): what the world hashes as, so a log that only differs by them (versions before 9, 10, 13, 14, 15 or 17) hashes as default rules (see <see cref="HashesAsDefault"/>).</summary>
    public WorldRules WithoutLegacyFlags() => Flags(false, false, false, false, false, false, false, false, false, field: false, arms: false, dock: false, shipAutomation: false, blueprint: false, interior: false, clusters: false, dockPieces: false, footprints: false, largeModules: false, worldScale: false, rockScale: false, bubbles: false, storage: false, ridingStacks: false, hullShapes: false, massHold: false, massFlight: false, kinetic: false, oreClouds: false, holdSize: false, waveStrength: false, firstWave: false, death: false, research: false);

    /// <summary>True when any legacy flag is on.</summary>
    public bool AnyLegacy => LegacyLaser || LegacyGalaxy || LegacyBuilding || LegacyHardpoints || LegacyCollisions || LegacyFlight || LegacyFeel || LegacyResources || LegacyInventory || LegacyField || LegacyArms || LegacyDock || LegacyShipAutomation || LegacyBlueprint || LegacyInterior || LegacyRockClusters || LegacyDockPieces || LegacyFootprints || LegacyLargeModules || LegacyWorldScale || LegacyRockScale || LegacySystemBubbles || LegacyStorage || LegacyRidingStacks || LegacyHullShapes || LegacyMassHold || LegacyMassFlight || LegacyKineticDamage || LegacyOreClouds || LegacyHoldSize || LegacyWaveStrength || LegacyFirstWave || LegacyDeath || LegacyResearch;

    // ---- validation -----------------------------------------------------------------------------

    /// <summary>The first problem with these rules, or null when they are valid. Pass the content to also check the starting items.</summary>
    public string? Validate(ContentDb? content = null)
    {
        static bool In(int v, int lo, int hi) => v >= lo && v <= hi;
        if (!In(EnemyDamagePercent, MinPercent, MaxPercent)) return $"enemy damage percent must be {MinPercent}..{MaxPercent}";
        if (!In(EnemyHpPercent, MinPercent, MaxPercent)) return $"enemy hp percent must be {MinPercent}..{MaxPercent}";
        if (!In(WaveSizePercent, MinPercent, MaxPercent)) return $"wave size percent must be {MinPercent}..{MaxPercent}";
        if (!In(WaveIntervalPercent, MinPercent, MaxPercent)) return $"wave interval percent must be {MinPercent}..{MaxPercent}";
        if (FirstWaveGraceSeconds != ContentGrace && !In(FirstWaveGraceSeconds, MinGraceSeconds, MaxGraceSeconds))
            return $"first wave grace must be {ContentGrace} (content default) or {MinGraceSeconds}..{MaxGraceSeconds} seconds";
        if (!In(DepositRichnessPercent, MinRichness, MaxRichness)) return $"deposit richness percent must be {MinRichness}..{MaxRichness}";
        if (!In(PowerOutputPercent, MinPercent, MaxPercent)) return $"power output percent must be {MinPercent}..{MaxPercent}";
        if (!In(GoalWaves, MinGoalWaves, MaxGoalWaves)) return $"goal waves must be {MinGoalWaves}..{MaxGoalWaves}";
        if (!In(ResourceDensityPercent, MinDensityPercent, MaxDensityPercent)) return $"resource density percent must be {MinDensityPercent}..{MaxDensityPercent}";
        if (_startingItems.Length > MaxStartingStacks) return $"at most {MaxStartingStacks} starting stacks";
        foreach (var s in _startingItems)
        {
            if (s.Item < 0 || (content is not null && s.Item >= content.Items.Count)) return $"unknown starting item {s.Item}";
            if (!In(s.Count, 1, MaxStackCount)) return $"starting stack counts must be 1..{MaxStackCount}";
        }
        return null;
    }

    /// <summary>A copy with every value forced into its valid range (invalid stacks are dropped). For settings coming from a UI.</summary>
    public WorldRules Clamped(ContentDb? content = null) => new()
    {
        EnemyDamagePercent = Math.Clamp(EnemyDamagePercent, MinPercent, MaxPercent),
        EnemyHpPercent = Math.Clamp(EnemyHpPercent, MinPercent, MaxPercent),
        WaveSizePercent = Math.Clamp(WaveSizePercent, MinPercent, MaxPercent),
        WaveIntervalPercent = Math.Clamp(WaveIntervalPercent, MinPercent, MaxPercent),
        FirstWaveGraceSeconds = FirstWaveGraceSeconds < 0 ? ContentGrace : Math.Clamp(FirstWaveGraceSeconds, MinGraceSeconds, MaxGraceSeconds),
        DepositRichnessPercent = Math.Clamp(DepositRichnessPercent, MinRichness, MaxRichness),
        PowerOutputPercent = Math.Clamp(PowerOutputPercent, MinPercent, MaxPercent),
        GoalWaves = Math.Clamp(GoalWaves, MinGoalWaves, MaxGoalWaves),
        ThreatsEnabled = ThreatsEnabled,
        FreeBuild = FreeBuild,
        LegacyLaser = LegacyLaser,
        LegacyGalaxy = LegacyGalaxy,
        LegacyBuilding = LegacyBuilding, LegacyHardpoints = LegacyHardpoints, LegacyCollisions = LegacyCollisions, LegacyFlight = LegacyFlight,
        LegacyFeel = LegacyFeel, LegacyResources = LegacyResources, LegacyInventory = LegacyInventory, LegacyField = LegacyField, LegacyArms = LegacyArms, LegacyDock = LegacyDock, LegacyShipAutomation = LegacyShipAutomation, LegacyBlueprint = LegacyBlueprint, LegacyInterior = LegacyInterior, LegacyRockClusters = LegacyRockClusters, LegacyDockPieces = LegacyDockPieces, LegacyFootprints = LegacyFootprints, LegacyLargeModules = LegacyLargeModules, LegacyWorldScale = LegacyWorldScale, LegacyRockScale = LegacyRockScale, LegacySystemBubbles = LegacySystemBubbles, LegacyStorage = LegacyStorage, LegacyRidingStacks = LegacyRidingStacks, LegacyHullShapes = LegacyHullShapes, LegacyMassHold = LegacyMassHold, LegacyMassFlight = LegacyMassFlight, LegacyKineticDamage = LegacyKineticDamage, LegacyOreClouds = LegacyOreClouds, LegacyHoldSize = LegacyHoldSize, LegacyWaveStrength = LegacyWaveStrength, LegacyFirstWave = LegacyFirstWave, LegacyDeath = LegacyDeath, LegacyResearch = LegacyResearch, Hardcore = Hardcore, ResourceDensityPercent = Math.Clamp(ResourceDensityPercent, MinDensityPercent, MaxDensityPercent),
        StartingItems = _startingItems
            .Where(s => s.Item >= 0 && (content is null || s.Item < content.Items.Count) && s.Count >= 1)
            .Select(s => new ItemStack(s.Item, Math.Min(s.Count, MaxStackCount)))
            .Take(MaxStartingStacks).ToArray(),
    };

    // ---- integer scaling (used by the simulation) -------------------------------------------------

    /// <summary>value * percent / 100, rounded half up.</summary>
    public static int Scale(int value, int percent) => (int)(((long)value * percent + 50) / 100);

    /// <summary>Like <see cref="Scale"/> but at least 1 when the value is at least 1.</summary>
    public static int ScaleMin1(int value, int percent) => value < 1 ? Math.Max(0, value) : Math.Max(1, Scale(value, percent));

    // ---- serialisation --------------------------------------------------------------------------

    /// <summary>
    /// The stable binary form: a format byte, the eight integers (damage, hp, wave size, interval, grace, richness, power, goal), a
    /// flags byte (bit 0 threats, bit 1 free build, bit 2 legacy laser, bit 3 legacy galaxy, bit 4 legacy building, bit 5 legacy hardpoints, bit 6 legacy collisions, bit 7 legacy flight), the stack count and the stacks (item, count). Little endian.
    /// </summary>
    public byte[] Serialize() => Serialize(withDensity: true);

    private byte[] Serialize(bool withDensity)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            bool fifth = withDensity && (LegacyWaveStrength || LegacyFirstWave || LegacyDeath || LegacyResearch || Hardcore);
            bool fourth = withDensity && (fifth || LegacyStorage || LegacyRidingStacks || LegacyHullShapes || LegacyMassHold || LegacyMassFlight || LegacyKineticDamage || LegacyOreClouds || LegacyHoldSize);
            bool third = withDensity && (fourth || LegacyInterior || LegacyRockClusters || LegacyDockPieces || LegacyFootprints || LegacyLargeModules || LegacyWorldScale || LegacyRockScale || LegacySystemBubbles);
            bool extended = withDensity && (LegacyFeel || LegacyResources || LegacyInventory || LegacyField || LegacyArms || LegacyDock || LegacyShipAutomation || LegacyBlueprint || LegacyInterior || LegacyRockClusters || LegacyDockPieces || LegacyFootprints || LegacyLargeModules || LegacyWorldScale || LegacyRockScale || LegacySystemBubbles || fourth || ResourceDensityPercent != 100);
            w.Write(fifth ? FormatVersionFifth : fourth ? FormatVersionFourth : third ? FormatVersionInterior : extended ? FormatVersionDensity : FormatVersion);
            w.Write(EnemyDamagePercent); w.Write(EnemyHpPercent); w.Write(WaveSizePercent); w.Write(WaveIntervalPercent);
            w.Write(FirstWaveGraceSeconds); w.Write(DepositRichnessPercent); w.Write(PowerOutputPercent); w.Write(GoalWaves);
            w.Write((byte)((ThreatsEnabled ? 1 : 0) | (FreeBuild ? 2 : 0) | (LegacyLaser ? 4 : 0) | (LegacyGalaxy ? 8 : 0) | (LegacyBuilding ? 16 : 0) | (LegacyHardpoints ? 32 : 0) | (LegacyCollisions ? 64 : 0) | (LegacyFlight ? 128 : 0)));
            if (extended) { w.Write((byte)((LegacyFeel ? 1 : 0) | (LegacyResources ? 2 : 0) | (LegacyInventory ? 4 : 0) | (LegacyField ? 16 : 0) | (LegacyArms ? 64 : 0) | (LegacyDock ? 32 : 0) | (LegacyShipAutomation ? 8 : 0) | (LegacyBlueprint ? 128 : 0)));
                if (third) w.Write((byte)((LegacyInterior ? 1 : 0) | (LegacyRockClusters ? 2 : 0) | (LegacyDockPieces ? 4 : 0) | (LegacyFootprints ? 8 : 0) | (LegacyLargeModules ? 16 : 0) | (LegacyWorldScale ? 32 : 0) | (LegacyRockScale ? 64 : 0) | (LegacySystemBubbles ? 128 : 0)));
                if (fourth) w.Write((byte)((LegacyStorage ? 1 : 0) | (LegacyRidingStacks ? 2 : 0) | (LegacyHullShapes ? 4 : 0) | (LegacyMassHold ? 8 : 0) | (LegacyMassFlight ? 16 : 0) | (LegacyKineticDamage ? 32 : 0) | (LegacyOreClouds ? 64 : 0) | (LegacyHoldSize ? 128 : 0)));
                if (fifth) w.Write((byte)((LegacyWaveStrength ? 1 : 0) | (LegacyFirstWave ? 2 : 0) | (LegacyDeath ? 4 : 0) | (LegacyResearch ? 8 : 0) | (Hardcore ? 128 : 0)));
                w.Write(ResourceDensityPercent); }
            w.Write(_startingItems.Length);
            foreach (var s in _startingItems) { w.Write(s.Item); w.Write(s.Count); }
        }
        return ms.ToArray();
    }

    /// <summary>Reads the form written by <see cref="Serialize"/>.</summary>
    /// <exception cref="InvalidDataException">The data is truncated, has trailing bytes, an unknown version or out-of-range values.</exception>
    public static WorldRules Deserialize(ReadOnlySpan<byte> data)
    {
        try
        {
            using var ms = new MemoryStream(data.ToArray());
            using var r = new BinaryReader(ms, Encoding.UTF8);
            byte version = r.ReadByte();
            if (version != FormatVersion && version != FormatVersionDensity && version != FormatVersionInterior && version != FormatVersionFourth && version != FormatVersionFifth) throw new InvalidDataException($"Unsupported world rules version {version}.");
            int damage = r.ReadInt32(), hp = r.ReadInt32(), size = r.ReadInt32(), interval = r.ReadInt32(), grace = r.ReadInt32(),
                richness = r.ReadInt32(), power = r.ReadInt32(), goal = r.ReadInt32();
            byte flags = r.ReadByte();
            byte flags2 = 0;
            int density = 100;
            byte flags3 = 0, flags4 = 0, flags5 = 0;
            if (version >= FormatVersionDensity)
            {
                flags2 = r.ReadByte();
                if (version >= FormatVersionInterior)
                {
                    flags3 = r.ReadByte();
                    if (version >= FormatVersionFourth)
                    {
                        flags4 = r.ReadByte();
                        if ((flags4 & ~(3 | 4 | 8 | 16 | 32 | 64 | 128)) != 0) throw new InvalidDataException("Unknown world rules flags.");
                    }
                    if (version >= FormatVersionFifth)
                    {
                        flags5 = r.ReadByte();
                        if ((flags5 & ~(1 | 2 | 4 | 8 | 128)) != 0) throw new InvalidDataException("Unknown world rules flags.");
                    }
                }
                density = r.ReadInt32();
                if ((flags2 & ~(7 | 8 | 16 | 32 | 64 | 128)) != 0) throw new InvalidDataException("Unknown world rules flags.");
            }
            int count = r.ReadInt32();
            if (count < 0 || count > MaxStartingStacks) throw new InvalidDataException("Bad starting stack count.");
            var stacks = new ItemStack[count];
            for (int i = 0; i < count; i++) stacks[i] = new ItemStack(r.ReadInt32(), r.ReadInt32());
            if (ms.Position != ms.Length) throw new InvalidDataException("Trailing bytes after the world rules.");
            var rules = new WorldRules
            {
                EnemyDamagePercent = damage, EnemyHpPercent = hp, WaveSizePercent = size, WaveIntervalPercent = interval,
                FirstWaveGraceSeconds = grace, DepositRichnessPercent = richness, PowerOutputPercent = power, GoalWaves = goal,
                ThreatsEnabled = (flags & 1) != 0, FreeBuild = (flags & 2) != 0, LegacyLaser = (flags & 4) != 0, LegacyGalaxy = (flags & 8) != 0, LegacyBuilding = (flags & 16) != 0, LegacyHardpoints = (flags & 32) != 0, LegacyCollisions = (flags & 64) != 0, LegacyFlight = (flags & 128) != 0,
                LegacyFeel = (flags2 & 1) != 0, LegacyResources = (flags2 & 2) != 0, LegacyInventory = (flags2 & 4) != 0, LegacyField = (flags2 & 16) != 0, LegacyArms = (flags2 & 64) != 0, LegacyDock = (flags2 & 32) != 0, LegacyShipAutomation = (flags2 & 8) != 0, LegacyBlueprint = (flags2 & 128) != 0, LegacyInterior = (flags3 & 1) != 0, LegacyRockClusters = (flags3 & 2) != 0, LegacyDockPieces = (flags3 & 4) != 0, LegacyFootprints = (flags3 & 8) != 0, LegacyLargeModules = (flags3 & 16) != 0, LegacyWorldScale = (flags3 & 32) != 0, LegacyRockScale = (flags3 & 64) != 0, LegacySystemBubbles = (flags3 & 128) != 0, LegacyStorage = (flags4 & 1) != 0, LegacyRidingStacks = (flags4 & 2) != 0, LegacyHullShapes = (flags4 & 4) != 0, LegacyMassHold = (flags4 & 8) != 0, LegacyMassFlight = (flags4 & 16) != 0, LegacyKineticDamage = (flags4 & 32) != 0, LegacyOreClouds = (flags4 & 64) != 0, LegacyHoldSize = (flags4 & 128) != 0, LegacyWaveStrength = (flags5 & 1) != 0, LegacyFirstWave = (flags5 & 2) != 0, LegacyDeath = (flags5 & 4) != 0, LegacyResearch = (flags5 & 8) != 0, Hardcore = (flags5 & 128) != 0, ResourceDensityPercent = density, StartingItems = stacks,
            };
            if (rules.Validate() is { } problem) throw new InvalidDataException("Invalid world rules: " + problem + ".");
            return rules;
        }
        catch (EndOfStreamException e)
        {
            throw new InvalidDataException("The world rules are truncated.", e);
        }
    }

    // ---- equality ---------------------------------------------------------------------------------

    public bool Equals(WorldRules? other) =>
        other is not null && EnemyDamagePercent == other.EnemyDamagePercent && EnemyHpPercent == other.EnemyHpPercent
        && WaveSizePercent == other.WaveSizePercent && WaveIntervalPercent == other.WaveIntervalPercent
        && FirstWaveGraceSeconds == other.FirstWaveGraceSeconds && DepositRichnessPercent == other.DepositRichnessPercent
        && PowerOutputPercent == other.PowerOutputPercent && ThreatsEnabled == other.ThreatsEnabled && FreeBuild == other.FreeBuild && LegacyLaser == other.LegacyLaser && LegacyGalaxy == other.LegacyGalaxy && LegacyBuilding == other.LegacyBuilding && LegacyHardpoints == other.LegacyHardpoints && LegacyCollisions == other.LegacyCollisions && LegacyFlight == other.LegacyFlight && LegacyFeel == other.LegacyFeel && LegacyInventory == other.LegacyInventory && LegacyField == other.LegacyField && LegacyArms == other.LegacyArms && LegacyDock == other.LegacyDock && LegacyShipAutomation == other.LegacyShipAutomation && LegacyBlueprint == other.LegacyBlueprint && LegacyInterior == other.LegacyInterior && LegacyRockClusters == other.LegacyRockClusters && LegacyDockPieces == other.LegacyDockPieces && LegacyFootprints == other.LegacyFootprints && LegacyLargeModules == other.LegacyLargeModules && LegacyWorldScale == other.LegacyWorldScale && LegacyRockScale == other.LegacyRockScale && LegacySystemBubbles == other.LegacySystemBubbles && LegacyStorage == other.LegacyStorage && LegacyRidingStacks == other.LegacyRidingStacks && LegacyHullShapes == other.LegacyHullShapes && LegacyMassHold == other.LegacyMassHold && LegacyMassFlight == other.LegacyMassFlight && LegacyKineticDamage == other.LegacyKineticDamage && LegacyOreClouds == other.LegacyOreClouds && LegacyHoldSize == other.LegacyHoldSize && LegacyWaveStrength == other.LegacyWaveStrength && LegacyFirstWave == other.LegacyFirstWave && LegacyDeath == other.LegacyDeath && LegacyResearch == other.LegacyResearch && Hardcore == other.Hardcore && LegacyResources == other.LegacyResources && ResourceDensityPercent == other.ResourceDensityPercent
        && GoalWaves == other.GoalWaves && _startingItems.AsSpan().SequenceEqual(other._startingItems);

    public override bool Equals(object? obj) => Equals(obj as WorldRules);

    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(EnemyDamagePercent); h.Add(EnemyHpPercent); h.Add(WaveSizePercent); h.Add(WaveIntervalPercent); h.Add(FirstWaveGraceSeconds);
        h.Add(DepositRichnessPercent); h.Add(PowerOutputPercent); h.Add(ThreatsEnabled); h.Add(FreeBuild); h.Add(LegacyLaser); h.Add(LegacyGalaxy); h.Add(LegacyBuilding); h.Add(LegacyHardpoints); h.Add(LegacyCollisions); h.Add(LegacyFlight); h.Add(LegacyFeel); h.Add(LegacyResources); h.Add(LegacyInventory); h.Add(LegacyField); h.Add(LegacyShipAutomation); h.Add(LegacyArms); h.Add(LegacyDock); h.Add(LegacyBlueprint); h.Add(LegacyInterior); h.Add(LegacyRockClusters); h.Add(LegacyDockPieces); h.Add(LegacyFootprints); h.Add(LegacyLargeModules); h.Add(LegacyWorldScale); h.Add(LegacyRockScale); h.Add(LegacySystemBubbles); h.Add(LegacyStorage); h.Add(LegacyRidingStacks); h.Add(LegacyHullShapes); h.Add(LegacyMassHold); h.Add(LegacyMassFlight); h.Add(LegacyKineticDamage); h.Add(LegacyOreClouds); h.Add(LegacyHoldSize); h.Add(LegacyWaveStrength); h.Add(LegacyFirstWave); h.Add(LegacyDeath); h.Add(LegacyResearch); h.Add(Hardcore); h.Add(ResourceDensityPercent); h.Add(GoalWaves);
        foreach (var s in _startingItems) { h.Add(s.Item); h.Add(s.Count); }
        return h.ToHashCode();
    }

    public static bool operator ==(WorldRules? a, WorldRules? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(WorldRules? a, WorldRules? b) => !(a == b);

    public override string ToString() =>
        PresetId() is { } id ? $"WorldRules({id})" : $"WorldRules(dmg {EnemyDamagePercent}%, hp {EnemyHpPercent}%, size {WaveSizePercent}%, interval {WaveIntervalPercent}%, grace {FirstWaveGraceSeconds}, richness {DepositRichnessPercent}%, power {PowerOutputPercent}%, goal {GoalWaves}, density {ResourceDensityPercent}%, threats {ThreatsEnabled}, free {FreeBuild}, hardcore {Hardcore}, items {_startingItems.Length})";
}
