using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// Review scene for the procedural models. Run with user args after "--":
/// --shot=path.png (save a screenshot after --frames=N frames and quit), --export-models=dir (write .glb files and quit),
/// --focus=shapes (every hull shape, ADR 0061) |/// --focus=ship-tower (three decks with stairwells) |/// --focus=station-skins (the four wall skins of a station) |machines|machines2|belts|units|all|framing|modules|ship-demo|station-demo|workbench (workbench = the ship workbench in a hull module, --bench=ingot|plate|ammo|off, --wall=right, --module=Hull|Cargo|Workshop|Cockpit; machines2 = the cracker, greenhouse, bench, physics lab, refinery and ports; belts = belt tiers and every item shape), --state=work|idle|off (machine lamps), --variant=N, --at=x,y,z (look-at point), --angle=deg, --pitch=deg, --dist=units, --fov=deg. Without --angle the camera orbits slowly.
/// </summary>
public partial class Gallery : Node3D
{
    private readonly List<Node3D> _animated = new();
    private readonly List<Node3D> _turrets = new();
    private readonly List<(Node3D Node, BenchKind Kind)> _benches = new();
    private MeshInstance3D _marker = null!;
    private Camera3D _cam = null!;
    private double _time;
    private int _frame, _frames = 20;
    private string? _shot;
    private bool _orbit = true;
    private float _angle = 35f, _pitch = 28f, _dist = -1f, _fov = 40f;
    private Vector3 _focusPoint;
    private int _page;
    private string _state = "work"; // --state=work|idle|off: how the machines of the gallery behave

    private static readonly (string Name, Func<Node3D> Make)[] Exports =
    {
        ("extractor", () => Models.Machine("core:extractor")),
        ("drill", () => Models.Machine("core:drill")),
        ("smelter", () => Models.Machine("core:smelter")),
        ("assembler", () => Models.Machine("core:assembler")),
        ("research_lab", () => Models.Machine("core:research_lab")),
        ("depot", () => Models.Machine("core:depot")),
        ("turret", () => Models.Machine("core:turret")),
        ("wall", () => Models.Machine("core:wall")),
        ("repair_bay", () => Models.Machine("core:repair_bay")),
        ("unloader", () => Models.Machine("core:unloader")),
        ("ship", Models.Ship),
        ("enemy_scout", () => Models.Enemy(0)),
        ("enemy_striker", () => Models.Enemy(1)),
        ("enemy_brute", () => Models.Enemy(2)),
        ("deposit", () => Models.Deposit(new Color(0.4f, 0.7f, 1f), 3)),
    };

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        string? Arg(string key) => args.FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
        float F(string key, float def) => float.TryParse(Arg(key), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : def;

        if (Arg("--focus") == "icons") { SetProcess(false); IconGallery.Run(this, args); return; }

        string? export = Arg("--export-models");
        if (export != null)
        {
            SetProcess(false);
            ExportAll(export);
            GetTree().Quit();
            return;
        }

        _shot = Arg("--shot");
        _state = Arg("--state") ?? "work";
        _frames = (int)F("--frames", 20);
        if (Arg("--angle") != null) { _orbit = false; _angle = F("--angle", 35f); }
        _pitch = F("--pitch", 28f);
        _dist = F("--dist", -1f);
        _fov = F("--fov", 40f);
        string focus = Arg("--focus") ?? "all";
        float defDist;
        switch (focus)
        {
            case "machines": _focusPoint = new Vector3(0, 0, 0f); defDist = 9f; break;
            case "machines2": _focusPoint = new Vector3(0, 0, 0f); defDist = 9f; _page = 1; break;
            case "machines3": _focusPoint = new Vector3(0, 0, 0f); defDist = 15f; _page = 2; break; // the multi-cell machines (ADR 0050)
            case "items": _focusPoint = new Vector3(9.5f, 0f, 5.2f); defDist = 20f; break;
            case "belts": _focusPoint = new Vector3(2f, 0, 0f); defDist = 8f; break;
            case "modules": _focusPoint = new Vector3(32f, 1.5f, 8f); defDist = 75f; break;
            case "ship-demo": _focusPoint = new Vector3(4f, 2f, 20f); defDist = 40f; break;
            case "ship-starter": _focusPoint = new Vector3(4f, 2f, 16f); defDist = 40f; break;
            case "ship-nose": _focusPoint = new Vector3(8f, 2f, 16f); defDist = 45f; break;
            case "ship-tower": _focusPoint = new Vector3(8f, 6f, 24f); defDist = 70f; break;
            case "ship-skins": _focusPoint = new Vector3(88f, 2f, 40f); defDist = 160f; break;
            case "ship-row": _focusPoint = new Vector3(4f, 2f, 40f); defDist = 90f; break;
            case "ship-big": _focusPoint = new Vector3(8f, 4f, 24f); defDist = 90f; break;
            case "shapes": _focusPoint = new Vector3(64f, 1.5f, 48f); defDist = 200f; break;
            case "station-skins": _focusPoint = new Vector3(20f, 1.5f, 12f); defDist = 60f; break;
            case "span-demo": _focusPoint = new Vector3(20f, 2f, 12f); defDist = 60f; break;
            case "station-demo": _focusPoint = new Vector3(12f, 3f, 8f); defDist = 40f; break;
            case "ships": _focusPoint = new Vector3(-3.1f, 0.15f, -4.6f); defDist = 6f; break;
            case "workbench": _focusPoint = new Vector3(1.7f, 0.7f, 1.6f); defDist = 6.5f; break;
            case "materials": _focusPoint = new Vector3(15f, 1f, 2f); defDist = 40f; break;
            case "deposits": _focusPoint = new Vector3(14.4f, 0.6f, 19f); defDist = 66f; break;
            case "rocks": _focusPoint = new Vector3(20f, 0.6f, 32f); defDist = 90f; break;
            case "units": _focusPoint = new Vector3(2.6f, 0.3f, -6.3f); defDist = 11f; break;
            case "planets": _focusPoint = new Vector3(14f, 1.5f, 4f); defDist = 36f; break;
            case "framing": _focusPoint = new Vector3(14f, 1f, 8f); defDist = 40f; break;
            default: _focusPoint = new Vector3(1.2f, 0.2f, -3f); defDist = 18f; break;
        }
        if (_dist < 0) _dist = defDist;
        if (Arg("--at") is { } at && at.Split(',') is { Length: 3 } p) _focusPoint = new Vector3(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));

        BuildScene();
        if (focus is "modules" or "ship-demo" or "station-demo" or "ship-starter" or "ship-row" or "ship-big" or "ship-nose" or "ship-tower" or "ship-skins" or "span-demo" or "station-skins" or "shapes") BuildModuleGallery(focus, (int)F("--variant", 0));
        else if (focus == "deposits") BuildDepositGallery();
        else if (focus == "rocks") BuildRockSizeGallery();
        else if (focus == "materials") BuildMaterialGallery();
        else if (focus == "belts") BuildBeltGallery();
        else if (focus == "items") BuildItemGallery();
        else if (focus == "framing") BuildFramingGallery();
        else if (focus == "planets") BuildPlanetGallery();
        else if (focus == "workbench") BuildWorkbenchGallery(Arg("--bench") ?? "plate", Arg("--wall") == "right", Enum.TryParse<ModuleKind>(Arg("--module"), true, out var mk) ? mk : ModuleKind.Hull);
        else BuildModels();
        if (Arg("--audit") is { } audit) { SetProcess(false); RunAudit(audit, F("--step", 1f)); GetTree().Quit(); }
    }

    private readonly List<(ModuleKind Kind, bool Ship, Vector3 At, int Mask, Node3D Node)> _auditModules = new();
    private readonly Dictionary<Node3D, int> _auditShapes = new(); // the hull shape of an audited module (ADR 0061), when it has one

    /// <summary>
    /// --focus=materials: every material of the library on a sphere (back row) and a box (front row), with the tint the game gives it,
    /// in world size so the texel density can be judged: plating at module scale and machine scale, structural and burnt metal, glass,
    /// lights, rock, rust, ore, ice, crystal, belt and item metal.
    /// </summary>
    private void BuildMaterialGallery()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var ore = ItemModels.MaterialOf(ItemModels.Look.Ore);
        (string Name, StandardMaterial3D Mat, float Size, Color Tint)[] list =
        {
            ("hull (module)", Materials.Hull(), 4f, new Color(0.62f, 0.66f, 0.74f)),
            ("hull blue", Materials.Hull(), 4f, new Color(0.24f, 0.48f, 0.94f)),
            ("machine", Materials.Machine(), 1.2f, new Color(0.72f, 0.76f, 0.83f)),
            ("machine orange", Materials.Machine(), 1.2f, new Color(0.97f, 0.42f, 0.07f)),
            ("structural", Materials.Structural(), 2f, new Color(0.46f, 0.50f, 0.58f)),
            ("burnt", Materials.Burnt(), 1.5f, new Color(0.7f, 0.7f, 0.72f)),
            ("glass", Materials.Glass(), 2f, Colors.White),
            ("light", Materials.Light(new Color(1f, 0.92f, 0.65f), 1.6f), 1.2f, Colors.White),
            ("vent", Materials.Light(new Color(1f, 0.45f, 0.12f), 1.8f, true), 1.2f, Colors.White),
            ("rock", Materials.Rock(1f, 3f), 3f, new Color(0.40f, 0.37f, 0.36f)),
            ("rust", Materials.Rust(), 3f, new Color(0.40f, 0.36f, 0.34f)),
            ("ore (iron)", Materials.Ore(0.75f, 0.2f), 1.2f, new Color(0.55f, 0.27f, 0.13f)),
            ("ore (titanium)", Materials.Ore(0.45f, 0.7f), 1.2f, new Color(0.86f, 0.89f, 0.94f)),
            ("ice", Materials.Ice(), 1.4f, new Color(0.70f, 0.88f, 1.00f)),
            ("crystal", Materials.Crystal(0.06f, 0.05f), 1.2f, new Color(0.86f, 0.80f, 1.00f)),
            ("item metal", Materials.ItemMetal(), 1f, new Color(0.68f, 0.80f, 1f)),
            ("item ore", ore, 1f, new Color(0.82f, 0.46f, 0.30f)),
        };
        float x = 0f;
        foreach (var (name, mat, size, tint) in list)
        {
            float cx = x + size / 2f;
            var sph = new Models.Mb();
            sph.C(tint).Sphere(Vector3.Zero, Vector3.One * size / 2f, 12, 24);
            AddChild(new MeshInstance3D { Mesh = sph.ToMesh(mat), Position = new Vector3(cx, size / 2f - 0.46f, -size / 2f - 0.5f) });
            var box = new Models.Mb();
            box.C(tint).Block(Vector3.Zero, new Vector3(size, size * 0.7f, size));
            AddChild(new MeshInstance3D { Mesh = box.ToMesh(mat), Position = new Vector3(cx, size * 0.35f - 0.46f, size / 2f + 0.5f) });
            Label(name, new Vector3(cx, -0.3f, size + 1.6f));
            x += size + 0.7f;
        }
        // a belt run with items on it, and the same plating on a unit-sized machine, for the scale comparison
        for (int i = 0; i < 8; i++)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = BeltModels.Tile(i % 3), InstanceCount = 1 };
            mm.SetInstanceTransform(0, new Transform3D(Basis.Identity, new Vector3(x + i, -0.46f, 0)));
            mm.SetInstanceColor(0, new Color(0.20f, 0.55f, 0.60f));
            AddChild(new MultiMeshInstance3D { Multimesh = mm });
        }
        Label("belt", new Vector3(x + 4f, -0.3f, 1.4f));
        GD.Print($"materials: every texture set built and cached in {clock.ElapsedMilliseconds} ms");
    }

    /// <summary>
    /// --focus=items: every item of the content, one cell each: its three variants standing on the floor (large, to judge the silhouette and the material),
    /// a little pile of twelve behind them and a short belt run in front carrying it at the size the game uses. Prints the triangles of every shape.
    /// </summary>
    private void BuildItemGallery()
    {
        string[] ids =
        {
            "core:iron_ore", "core:titanium_ore", "core:nickel_ore", "core:carbon", "core:quartz", "core:ice", "core:iron_ingot", "core:titanium_ingot",
            "core:nickel_ingot", "core:silicon", "core:iron_plate", "core:titanium_plate", "core:nickel_plate", "core:titanium_alloy", "core:circuit",
            "core:fuel_cell", "core:ammo", "core:hydrogen", "core:biomass", "core:science_engineering", "core:science_biology", "core:science_physics",
            "core:carbon_fiber", "core:composite_plate", "core:coolant", "core:resonant_crystal", "core:focus_lens", "core:unknown_thing",
        };
        const int cols = 7;
        var floor = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.18f, 0.23f), Roughness = 0.9f };
        for (int i = 0; i < ids.Length; i++)
        {
            float x = (i % cols) * 3.1f, z = (i / cols) * 3.4f;
            var (shape, tint) = ItemModels.StyleOf(ids[i]);
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.9f, 0.04f, 3.2f) }, MaterialOverride = floor, Position = new Vector3(x, -0.02f, z) });
            for (int v = 0; v < ItemModels.Variants; v++)
            {
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = ItemModels.Mesh(shape, v), InstanceCount = 1 };
                mm.SetInstanceTransform(0, new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.8f), new Vector3(x - 0.95f + v * 0.95f, 0f, z - 0.95f)));
                mm.SetInstanceColor(0, tint);
                AddChild(new MultiMeshInstance3D { Multimesh = mm });
            }
            var pile = ItemPile.Build(shape, tint, i + 3, 6, ItemModels.GroundScale * 1.4f);
            pile.Position = new Vector3(x - 0.55f, 0f, z + 0.1f);
            AddChild(pile);
            for (int k = 0; k < 4; k++)
            {
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = ItemModels.Mesh(shape, ItemModels.VariantFor(0, i)), InstanceCount = 1 };
                mm.SetInstanceTransform(0, new Transform3D(Basis.Identity.Scaled(Vector3.One * ItemModels.BeltScale), new Vector3(x + 0.1f + k * 0.35f, 0.172f, z + 1.15f)));
                mm.SetInstanceColor(0, tint);
                AddChild(new MultiMeshInstance3D { Multimesh = mm });
            }
            var tile = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = BeltModels.Tile(1), InstanceCount = 2 };
            for (int k = 0; k < 2; k++) { tile.SetInstanceTransform(k, new Transform3D(Basis.Identity, new Vector3(x + 0.3f + k, 0f, z + 1.15f))); tile.SetInstanceColor(k, new Color(0.20f, 0.55f, 0.60f)); }
            AddChild(new MultiMeshInstance3D { Multimesh = tile });
            Label(ids[i]["core:".Length..], new Vector3(x, 0.02f, z + 1.55f));
        }
        int total = 0, worst = 0;
        foreach (var sh in Enum.GetValues<ItemModels.Shape>())
        {
            var t = new int[ItemModels.Variants];
            for (int v = 0; v < t.Length; v++) { t[v] = ItemModels.Triangles(sh, v); total += t[v]; worst = Math.Max(worst, t[v]); }
            GD.Print($"ITEMS shape={sh} tris={string.Join("/", t)}");
        }
        GD.Print($"ITEMS shapes={ItemModels.ShapeCount} variants={ItemModels.Variants} meshes={ItemModels.Layers} totalTris={total} avgTris={total / ItemModels.Layers} worstTris={worst}");
    }

    /// <summary>--focus=belts: three tiers of belt tiles with every item on them, a vertical run and the three end caps.</summary>
    private void BuildBeltGallery()
    {
        Color[] tiers = { new(0.35f, 0.40f, 0.50f), new(0.20f, 0.55f, 0.60f), new(0.85f, 0.50f, 0.20f) };
        string[] ids =
        {
            "core:iron_ore", "core:titanium_ore", "core:nickel_ore", "core:carbon", "core:quartz", "core:ice", "core:iron_ingot", "core:titanium_ingot",
            "core:nickel_ingot", "core:silicon", "core:iron_plate", "core:titanium_plate", "core:nickel_plate", "core:titanium_alloy", "core:circuit",
            "core:fuel_cell", "core:ammo", "core:hydrogen", "core:biomass", "core:science_engineering", "core:science_biology", "core:science_physics",
            "core:carbon_fiber", "core:composite_plate", "core:coolant", "core:resonant_crystal", "core:focus_lens",
        };
        // one-instance MultiMeshes, like the game: the instance colour tints, the library materials supply the texture
        void Put(Mesh mesh, Color c, Vector3 pos, float scale = 1f)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = 1 };
            mm.SetInstanceTransform(0, new Transform3D(Basis.Identity.Scaled(Vector3.One * scale), pos));
            mm.SetInstanceColor(0, c);
            AddChild(new MultiMeshInstance3D { Multimesh = mm });
        }
        for (int t = 0; t < 3; t++)
        {
            for (int i = 0; i < 12; i++)
                Put(BeltModels.Tile(t), tiers[t], new Vector3(i, -0.46f, t * 1.3f));
            for (int i = 0; i < 11; i++)
            {
                var (shape, tint) = ItemModels.StyleOf(ids[(t * 7 + i) % ids.Length]);
                Put(ItemModels.Mesh(shape, ItemModels.VariantFor(t, i)), tint, new Vector3(i + 0.5f, -0.46f + 0.172f, t * 1.3f), ItemModels.BeltScale);
            }
        }
        // the whole catalogue in a row along the back, at a larger scale so the silhouettes can be judged
        for (int i = 0; i < ids.Length; i++)
        {
            var (shape, tint) = ItemModels.StyleOf(ids[i]);
            Put(ItemModels.Mesh(shape, i % ItemModels.Variants), tint, new Vector3(i * 0.62f - 1f, -0.46f, -1.6f), 0.5f);
        }
        Color[] caps = { new(1f, 0.78f, 0.2f), new(0.95f, 0.3f, 0.25f), new(0.35f, 0.95f, 0.55f) };
        for (int i = 0; i < 3; i++)
            Put(BeltModels.Hub(), caps[i], new Vector3(11f, -0.46f, i * 1.3f));
        // a vertical run laid out like Play.BuildGeometry does it: a rail beside the item path, caps lying flat across the two ends
        for (int i = 0; i < 4; i++)
        {
            var c = new Vector3(13.5f, 0.0f + i, 0.5f);
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = BeltModels.Tile(1), InstanceCount = 1 };
            mm.SetInstanceTransform(0, new Transform3D(Basis.FromEuler(new Vector3(0, 0, Mathf.Pi / 2f)), new Vector3(c.X + 0.285f, c.Y, c.Z)));
            mm.SetInstanceColor(0, tiers[1]);
            AddChild(new MultiMeshInstance3D { Multimesh = mm });
        }
        Put(BeltModels.Hub(), caps[0], new Vector3(13.5f, 3.5f, 0.5f)); // top end: splitter
        Put(BeltModels.Hub(), caps[2], new Vector3(13.5f, -0.5f, 0.5f)); // bottom end: source
        Label("belts Mk1 / Mk2 / Mk3, splitter / sink / source caps, a vertical run", new Vector3(5f, -0.3f, 4.4f));
    }

    /// <summary>--focus=deposits: one row per item, columns for density 25, 100, 200 and a 100-density deposit at 30% left.</summary>
    private void BuildDepositGallery()
    {
        string[] items = { "core:iron_ore", "core:carbon", "core:ice", "core:titanium_ore", "core:nickel_ore", "core:quartz" };
        (int Density, float Left)[] cols = { (25, 1f), (100, 1f), (200, 1f), (100, 0.3f), (100, 0f) };
        for (int r = 0; r < items.Length; r++)
        {
            for (int c = 0; c < cols.Length; c++)
            {
                int initial = 800;
                var v = new DepositView(items[r], cols[c].Density, initial, 3 + r * 5 + c);
                v.Refresh((int)(initial * cols[c].Left));
                v.Position = new Vector3(c * 7.2f, 0.6f, r * 7.2f);
                AddChild(v);
                if (r == 0)
                    Label(cols[c].Left == 0f ? "depleted" : cols[c].Left < 1f ? "30% left" : $"density {cols[c].Density}", v.Position + new Vector3(0, -1.6f, -3.6f));
            }
            Label(items[r]["core:".Length..], new Vector3(-4.6f, 0.6f, r * 7.2f));
        }
    }

    /// <summary>
    /// --focus=planets (ADR 0056): the looks of the planets of the bubbles side by side, as the distant impostor draws them: rocky, ocean and gas giant (back row, lit from the side),
    /// and the same planet at five phases of its star (front row: full, gibbous, half, crescent, night side with a thin rim).
    /// </summary>
    private void BuildPlanetGallery()
    {
        (string Name, int Seed, long Radius)[] looks =
        {
            ("rock 1.5 Mm", 3, 1_500_000), ("rock 4 Mm", 11, 4_000_000), ("rock 8 Mm", 27, 8_000_000), ("ocean 6 Mm", 5, 6_000_000),
            ("ocean 9 Mm", 8, 9_000_000), ("gas 20 Mm", 14, 20_000_000), ("gas 40 Mm", 21, 40_000_000),
        };
        for (int i = 0; i < looks.Length; i++)
        {
            var node = PlanetLayer.Sample(looks[i].Seed, looks[i].Radius, new Vector3(-0.6f, 0.35f, 0.7f));
            node.Position = new Vector3(i * 5.2f, 3.5f, 0f);
            node.Scale = Vector3.One * (looks[i].Radius >= 12_000_000 ? 2.2f : 1.5f);
            AddChild(node);
            Label(looks[i].Name, new Vector3(node.Position.X, 0.05f, node.Position.Z + 3.6f));
        }
        float[] phases = { 0f, 40f, 90f, 140f, 175f };
        for (int i = 0; i < phases.Length; i++)
        {
            float a = Mathf.DegToRad(phases[i]);
            var node = PlanetLayer.Sample(5, 6_000_000, new Vector3(Mathf.Sin(a), 0.1f, Mathf.Cos(a)));
            node.Position = new Vector3(i * 5.2f + 4f, 3.5f, 9f);
            node.Scale = Vector3.One * 1.5f;
            AddChild(node);
            Label($"phase {phases[i]:0} deg", new Vector3(node.Position.X, 0.05f, node.Position.Z + 3.6f));
        }
    }

    /// <summary>
    /// --focus=rocks: the size classes of the rock field (small, medium, large, huge; columns) at three richnesses (poor, normal, rich; rows of
    /// iron, then ice), at the scales the field gives them, so the silhouettes, the veins and the crystals can be compared.
    /// </summary>
    private void BuildRockSizeGallery()
    {
        (string Name, int Scale)[] sizes = { ("small", 550), ("medium", 900), ("large", 1400), ("huge", 2400) };
        int[] densities = { 25, 100, 200 };
        string[] items = { "core:iron_ore", "core:ice" };
        float z = 0f;
        for (int it = 0; it < items.Length; it++)
            for (int d = 0; d < densities.Length; d++)
            {
                float x = 0f;
                for (int c = 0; c < sizes.Length; c++)
                {
                    float s = sizes[c].Scale / 1000f;
                    x += 2.6f * s + 2.2f;
                    var v = new DepositView(items[it], densities[d], 800, 5 + c * 3 + d, sizes[c].Scale);
                    v.Position = new Vector3(x, 0.6f, z);
                    AddChild(v);
                    if (it == 0 && d == 0) Label(sizes[c].Name, v.Position + new Vector3(0, -1.6f, -4.6f));
                    x += 2.6f * s + 2.2f;
                }
                Label($"{items[it]["core:".Length..]} density {densities[d]}", new Vector3(-6f, 0.6f, z));
                z += 13f;
            }
    }

    /// <summary>--focus=modules: every module kind as a ship (front row) and as a station (back row); ship-demo and station-demo: small assembled structures.</summary>
    private void BuildModuleGallery(string focus, int variant)
    {
        void Put(ModuleKind kind, bool ship, Vector3 at, string? label = null, int neighbours = 0, int seams = 0, int shape = 0)
        {
            var m = ModuleModels.Build(kind, ship, variant, neighbours, seams, shape);
            if (shape != 0) _auditShapes[m] = shape;
            m.Position = at;
            AddChild(m);
            _auditModules.Add((kind, ship, at, neighbours, m));
            _animated.Add(m);
            if (label != null) Label(label, at + new Vector3(4, -0.2f, 9.5f));
        }
        if (focus == "modules")
        {
            var kinds = Enum.GetValues<ModuleKind>();
            for (int i = 0; i < kinds.Length; i++)
            {
                Put(kinds[i], true, new Vector3(i * 9.5f, 0, 0), kinds[i] + " (ship)");
                Put(kinds[i], false, new Vector3(i * 9.5f, 0, 16f), kinds[i] + " (station)");
            }
        }
        else if (focus is "ship-starter" or "ship-row" or "ship-big" or "ship-nose" or "ship-tower" or "ship-skins")
        {
            // Ships built from the real masks (the same HullProfile.MaskOf the game uses): the starter ship with its pods, a row of every body kind of a
            // ship end to end (cockpit, hull, cargo, workshop, both reactors, defence, drone bay, dock, engine) and a big demo ship with wings of cargo.
            var parts = new System.Collections.Generic.Dictionary<(int, int, int), ModuleKind>();
            if (focus == "ship-starter")
            {
                ModuleKind[] spine = { ModuleKind.Cockpit, ModuleKind.Hull, ModuleKind.Cargo, ModuleKind.Reactor, ModuleKind.Engine };
                for (int i = 0; i < spine.Length; i++) parts[(0, 0, i)] = spine[i];
                parts[(0, 0, -1)] = ModuleKind.MiningLaser;
                parts[(0, 1, 0)] = ModuleKind.Gun;
            }
            else if (focus == "ship-nose")
            {
                // a nose cockpit with nothing in front of it, a gun on top, a second cockpit on the flank, then the usual spine with a tail
                ModuleKind[] spine = { ModuleKind.Cockpit, ModuleKind.Hull, ModuleKind.Cargo, ModuleKind.Workshop, ModuleKind.Reactor, ModuleKind.Engine };
                for (int i = 0; i < spine.Length; i++) parts[(0, 0, i)] = spine[i];
                parts[(0, 1, 0)] = ModuleKind.Gun;
                parts[(1, 0, 0)] = ModuleKind.Cockpit;
                parts[(1, 0, 1)] = ModuleKind.Hull;
            }
            else if (focus == "ship-tower")
            {
                // three decks of body kinds with stairwells (Stairwell.Capable): the audit of the ladders, the coamings and the lower decks under the openings
                ModuleKind[] low = { ModuleKind.Cockpit, ModuleKind.Hull, ModuleKind.Cargo, ModuleKind.Workshop, ModuleKind.Reactor, ModuleKind.Engine };
                for (int i = 0; i < low.Length; i++) parts[(0, 0, i)] = low[i];
                ModuleKind[] mid = { ModuleKind.Hull, ModuleKind.Workshop, ModuleKind.Cargo, ModuleKind.Hull };
                for (int i = 0; i < mid.Length; i++) { parts[(0, 1, i + 1)] = mid[i]; parts[(0, 2, i + 1)] = mid[(i + 1) % mid.Length]; }
                parts[(1, 1, 2)] = ModuleKind.Hull; parts[(1, 2, 2)] = ModuleKind.Cargo;
            }
            else if (focus == "ship-skins")
            {
                // twelve separate rows of corridor kinds (the skin follows from the place, so every pair of skins meets at some joint), a cockpit in front of every other one and an engine behind
                ModuleKind[] kinds = { ModuleKind.Hull, ModuleKind.Cargo, ModuleKind.Workshop, ModuleKind.Reactor, ModuleKind.DroneBay, ModuleKind.Hull, ModuleKind.Workshop, ModuleKind.Cargo };
                for (int col = 0; col < 12; col++)
                {
                    int x = col * 2;
                    for (int i = 0; i < kinds.Length; i++) parts[(x, 0, i + 1)] = kinds[(i + col) % kinds.Length];
                    if (col % 2 == 0) parts[(x, 0, 0)] = ModuleKind.Cockpit;
                    parts[(x, 0, kinds.Length + 1)] = ModuleKind.Engine;
                }
            }
            else if (focus == "ship-row")
            {
                ModuleKind[] a = { ModuleKind.Cockpit, ModuleKind.Hull, ModuleKind.Cargo, ModuleKind.Workshop, ModuleKind.Reactor, ModuleKind.ReactorMk2, ModuleKind.Defence, ModuleKind.DroneBay, ModuleKind.Dock, ModuleKind.Engine };
                // a second row in another order, so every kind meets different neighbours; pods hang on the first (a laser in front, a gun and a shield on top, a sensor behind a hull)
                ModuleKind[] b = { ModuleKind.Cockpit, ModuleKind.ReactorMk2, ModuleKind.Reactor, ModuleKind.DroneBay, ModuleKind.Defence, ModuleKind.Workshop, ModuleKind.Cargo, ModuleKind.Dock, ModuleKind.Hull, ModuleKind.Engine };
                for (int i = 0; i < a.Length; i++) { parts[(0, 0, i)] = a[i]; parts[(3, 0, i)] = b[i]; }
                parts[(0, 0, -1)] = ModuleKind.MiningLaserMk2;
                parts[(0, 1, 1)] = ModuleKind.Gun; parts[(0, 1, 2)] = ModuleKind.Shield; parts[(0, 1, 3)] = ModuleKind.Sensor; parts[(3, 0, -1)] = ModuleKind.Gun;
                parts[(0, 1, 4)] = ModuleKind.SensorShort; parts[(0, 1, 5)] = ModuleKind.CommsAntenna; parts[(0, 1, 8)] = ModuleKind.SensorLong; parts[(3, 1, 4)] = ModuleKind.GunHeavy;
            }
            else
            {
                ModuleKind[] spine = { ModuleKind.Cockpit, ModuleKind.Workshop, ModuleKind.Cargo, ModuleKind.Reactor, ModuleKind.Cargo, ModuleKind.DroneBay, ModuleKind.Engine };
                for (int i = 0; i < spine.Length; i++) { parts[(0, 0, i)] = spine[i]; if (i is >= 1 and <= 5) { parts[(-1, 0, i)] = ModuleKind.Cargo; parts[(1, 0, i)] = i == 3 ? ModuleKind.ReactorMk2 : ModuleKind.Hull; } }
                parts[(0, 0, -1)] = ModuleKind.MiningLaser; parts[(0, 1, 0)] = ModuleKind.Gun; parts[(0, 1, 2)] = ModuleKind.Sensor; parts[(0, 1, 4)] = ModuleKind.Shield; parts[(0, 1, 6)] = ModuleKind.Hull; parts[(-1, 1, 3)] = ModuleKind.SensorShort; parts[(1, 1, 3)] = ModuleKind.CommsAntenna; parts[(1, 1, 5)] = ModuleKind.SensorLong; parts[(-1, 1, 5)] = ModuleKind.GunHeavy; parts[(-1, 0, 6)] = ModuleKind.Engine; parts[(1, 0, 6)] = ModuleKind.Engine;
            }
            ModuleKind? KindAt(int x, int y, int z) => parts.TryGetValue((x, y, z), out var kind) ? kind : null;
            foreach (var ((x, y, z), k) in parts) Put(k, true, new Vector3(x * 8f, y * 4f, z * 8f), null, ModuleModels.NeighbourMask(KindAt, x, y, z));
        }
        else if (focus == "shapes")
        {
            // ADR 0061: the box and every hull shape, on a ship hull (front rows) and on a station hull (back rows), nine to a row
            var codes = new System.Collections.Generic.List<int> { 0 };
            for (int code = 1; code <= HullShapes.MaxCode; code++) if (HullShapes.IsValid(code)) codes.Add(code);
            for (int i = 0; i < codes.Count; i++)
            {
                int family = HullShapes.FamilyOf(codes[i]);
                string name = family == 0 ? "box" : new[] { "", "chamfer", "bevel", "round", "barrel", "pillar", "eave", "ramp" }[family] + " " + HullShapes.TurnOf(codes[i]);
                Put(ModuleKind.Hull, true, new Vector3(i % 9 * 16f, 0f, i / 9 * 16f), name, 0, 0, codes[i]);
                Put(ModuleKind.Hull, false, new Vector3(i % 9 * 16f, 0f, 64f + i / 9 * 16f), name, 0, 0, codes[i]);
            }
        }
        else if (focus == "station-skins")
        {
            // ADR 0059: the four wall skins of a station, one row per skin, over the corridor kinds (Core and Dock stay panelled whatever the place says)
            ModuleKind[] kinds = { ModuleKind.Hull, ModuleKind.Cargo, ModuleKind.Workshop, ModuleKind.Reactor, ModuleKind.Hull, ModuleKind.Defence };
            for (int skin = 0; skin < HullProfile.StationSkinCount; skin++)
                for (int i = 0; i < kinds.Length; i++)
                    Put(kinds[i], false, new Vector3(i * 8f, 0f, skin * 8f), i == 0 ? "skin " + skin : null, HullProfile.StationSkinBits(skin));
            Put(ModuleKind.Core, false, new Vector3(-8f, 0f, 0f), null, HullProfile.StationSkinBits(1));
            Put(ModuleKind.Dock, false, new Vector3(-8f, 0f, 8f), null, HullProfile.StationSkinBits(2));
        }
        else if (focus == "span-demo")
        {
            // ADR 0051: a 2 x 2 workshop and a 3 x 3 cargo hall of a station beside a core, and a 2 x 2 cargo hall of a ship between a cockpit and an engine; the seams between the cells of a span carry no wall
            var parts = new Dictionary<(int, int, int), (ModuleKind Kind, bool Ship)>();
            var spans = new List<(int X, int Z, int Size, int Ox)>();
            void Block(ModuleKind k, bool ship, int ox, int oz, int size) { for (int x = 0; x < size; x++) for (int z = 0; z < size; z++) parts[(ox + x, 0, oz + z)] = (k, ship); spans.Add((ox, oz, size, ship ? 1 : 0)); }
            parts[(-1, 0, 0)] = (ModuleKind.Core, false);
            Block(ModuleKind.Workshop, false, 0, 0, 2);
            parts[(2, 0, 0)] = (ModuleKind.Hull, false);
            Block(ModuleKind.Cargo, false, 3, 0, 3);
            parts[(8, 0, -1)] = (ModuleKind.Cockpit, true);
            Block(ModuleKind.Cargo, true, 8, 0, 2);
            parts[(8, 0, 2)] = (ModuleKind.Engine, true); parts[(9, 0, 2)] = (ModuleKind.Engine, true);
            ModuleKind? KindAt(int x, int y, int z) => parts.TryGetValue((x, y, z), out var v) ? v.Kind : null;
            int Seams(int x, int z) { foreach (var sp in spans) { if (x < sp.X || x >= sp.X + sp.Size || z < sp.Z || z >= sp.Z + sp.Size) continue; bool In(int a, int b) => a >= sp.X && a < sp.X + sp.Size && b >= sp.Z && b < sp.Z + sp.Size; return (In(x - 1, z) ? ModuleModels.Left : 0) | (In(x + 1, z) ? ModuleModels.Right : 0) | (In(x, z - 1) ? ModuleModels.Front : 0) | (In(x, z + 1) ? ModuleModels.Rear : 0); } return 0; }
            foreach (var ((x, y, z), v) in parts)
            {
                int mask = ModuleModels.NeighbourMask(KindAt, x, y, z);
                Put(v.Kind, v.Ship, new Vector3(x * 8f, y * 4f, z * 8f), null, v.Ship ? mask : mask & ~HullProfile.SkinMask, Seams(x, z));
            }
            foreach (var sp in spans) { var f = ModuleModels.SpanFrame(sp.Size, sp.Ox == 1); f.Position = new Vector3(sp.X * 8f, 0f, sp.Z * 8f); AddChild(f); }
        }
        else if (focus == "ship-demo")
        {
            // Front (-Z) first: cockpit, workshop, cargo, reactor, engine at the back.
            ModuleKind[] row = { ModuleKind.Cockpit, ModuleKind.Workshop, ModuleKind.Cargo, ModuleKind.Reactor, ModuleKind.Engine };
            // Neighbours matter: sides that touch another module get doorways, the exposed ends get bulkheads, stacked decks get a stairwell.
            (ModuleKind, int, int, int)[] ship = row.Select((k, i) => (k, 0, 0, i)).Append((ModuleKind.Cargo, 0, 1, 2)).ToArray();
            bool Has(int x, int y, int z) => ship.Any(p => p.Item2 == x && p.Item3 == y && p.Item4 == z);
            foreach (var (k, x, y, z) in ship)
                Put(k, true, new Vector3(x * 8f, y * 4f, z * 8f), null, ModuleModels.NeighbourMask(Has, x, y, z));
        }
        else
        {
            (ModuleKind, int, int, int)[] parts =
            {
                (ModuleKind.Hull, 0, 0, 0), (ModuleKind.Core, 1, 0, 0), (ModuleKind.Workshop, 2, 0, 0),
                (ModuleKind.Defence, 1, 0, 1), (ModuleKind.Hull, 0, 1, 0), (ModuleKind.Hull, 3, 0, 0), (ModuleKind.Defence, 2, 0, 1),
                (ModuleKind.Cargo, 2, 1, 0),
            };
            bool Has(int x, int y, int z) => parts.Any(p => p.Item2 == x && p.Item3 == y && p.Item4 == z);
            foreach (var (k, x, y, z) in parts) Put(k, false, new Vector3(x * 8f, y * 4f, z * 8f), null, ModuleModels.NeighbourMask(Has, x, y, z));
        }
    }

    /// <summary>
    /// --focus=workbench: the ship's workbench in a hull module of a small ship (cockpit in front, cargo behind, so the doorways are open).
    /// --bench=ingot|plate|ammo|off picks the recipe, --state=work|idle sets whether it crafts, --wall=right mirrors it, --at and --angle move the camera.
    /// </summary>
    private void BuildWorkbenchGallery(string recipe, bool right, ModuleKind host)
    {
        (ModuleKind, int)[] row = { (ModuleKind.Cockpit, -1), (host, 0), (ModuleKind.Cargo, 1) };
        bool Has(int x, int y, int z) => y == 0 && x == 0 && z is >= -1 and <= 1;
        foreach (var (kind, z) in row)
        {
            var m = ModuleModels.Build(kind, true, 0, ModuleModels.NeighbourMask(Has, 0, 0, z));
            m.Position = new Vector3(0, 0, z * 8f);
            AddChild(m);
        }
        var bench = Models.Workbench(right);
        if (host == ModuleKind.Cargo) bench.Position = new Vector3(right ? -WorkbenchSpot.CargoInset : WorkbenchSpot.CargoInset, 0f, 0f);
        AddChild(bench);
        _benches.Add((bench, recipe switch { "ingot" => BenchKind.Ingot, "plate" => BenchKind.Plate, "ammo" => BenchKind.Ammo, _ => BenchKind.Off }));
    }

    private void BuildScene()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.02f, 0.03f, 0.06f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.50f, 0.56f, 0.72f),
                AmbientLightEnergy = 0.4f,
                TonemapMode = Godot.Environment.ToneMapper.Aces,
                GlowEnabled = true,
                GlowIntensity = 0.35f,
                GlowBloom = 0.05f,
            },
        });
        var sun = new DirectionalLight3D { LightEnergy = 1.0f, ShadowEnabled = true };
        AddChild(sun);
        sun.RotationDegrees = new Vector3(-52, -38, 0);
        var fill = new DirectionalLight3D { LightEnergy = 0.4f, LightColor = new Color(0.6f, 0.7f, 1f) };
        AddChild(fill);
        fill.RotationDegrees = new Vector3(-28, 145, 0);

        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(80, 80) },
            Position = new Vector3(0, -0.47f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.08f, 0.11f), Roughness = 0.9f, Metallic = 0.2f },
        });

        _cam = new Camera3D { Far = 200f, Fov = _fov };
        AddChild(_cam);
        PlaceCamera();

        _marker = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.08f, Height = 0.16f, RadialSegments = 8, Rings = 4 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.Red, EmissionEnabled = true, Emission = Colors.Red, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
        };
        AddChild(_marker);
    }

    private void BuildModels()
    {
        string[] ids = _page == 2 ? new[] { "core:large_smelter", "core:long_assembler", "core:l_fabricator", "core:reactor_core" } : _page == 0
            ? new[] { "core:extractor", "core:drill", "core:smelter", "core:assembler", "core:research_lab", "core:depot", "core:turret", "core:wall", "core:repair_bay", "core:unloader" }
            : new[] { "core:hydrogen_cracker", "core:greenhouse", "core:engineering_bench", "core:physics_lab", "core:micro_refinery", "core:ore_unloader", "core:titanium_ore_unloader", "core:nickel_ore_unloader", "core:ice_unloader", "core:quartz_unloader", "core:carbon_unloader", "core:crystal_unloader" };
        var tile = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.14f, 0.19f), Roughness = 0.9f };
        for (int i = 0; i < ids.Length; i++)
        {
            float x = _page == 2 ? (i - 1.5f) * 4.4f : (i - 3) * 1.45f;
            for (int row = 0; row < 2; row++)
            {
                float z = _page == 2 ? (row == 0 ? -2.4f : 2.4f) : row == 0 ? -1.0f : 1.0f;
                var m = Models.Machine(ids[i], Models.PreviewCells(ids[i]));
                m.Position = new Vector3(x, 0, z);
                AddChild(m);
                if (row == 1) Models.SetDamage(m, 0.7f);
                _animated.Add(m);
                if (ids[i] == "core:turret") _turrets.Add(m);
                AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.98f, 0.02f, 0.98f) }, MaterialOverride = tile, Position = new Vector3(x, -0.46f, z) });
                Label(ids[i]["core:".Length..] + (row == 1 ? " (damaged)" : ""), new Vector3(x, -0.3f, z + 0.62f));
            }
        }

        // free-flying units and deposits, second block towards the camera
        var units = new (string Name, Func<Node3D> Make, float X, float Y, bool Both)[]
        {
            ("ship", Models.Ship, -1.6f, 0.15f, true),
            ("scout", () => Models.Enemy(0), 0f, 0.15f, true),
            ("striker", () => Models.Enemy(1), 1.5f, 0.15f, true),
            ("brute", () => Models.Enemy(2), 3.4f, 0.15f, true),
            ("deposit", () => Models.Deposit(new Color(0.4f, 0.7f, 1f), 3), 6.2f, 0.7f, true),
            ("deposit B", () => Models.Deposit(new Color(1f, 0.6f, 0.2f), 11), 10f, 0.7f, false),
            ("deposit C", () => Models.Deposit(new Color(0.5f, 1f, 0.5f), 5), 13.8f, 0.7f, false),
        };
        foreach (var u in units)
        {
            for (int row = 0; row < (u.Both ? 2 : 1); row++)
            {
                float z = row == 0 ? -4.6f : -8.0f;
                var m = u.Make();
                m.Position = new Vector3(u.X - 3f, u.Y, z);
                AddChild(m);
                if (row == 1) Models.SetDamage(m, 0.7f);
                _animated.Add(m);
                Label(u.Name + (row == 1 ? " (damaged)" : ""), new Vector3(u.X - 3f, -0.3f, z + (u.Name.StartsWith("deposit") ? 1.7f : 0.7f)));
            }
        }
    }

    private void Label(string text, Vector3 pos) => AddChild(new Label3D
    {
        Text = text,
        Position = pos,
        PixelSize = 0.003f,
        FontSize = 56,
        OutlineSize = 12,
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        Modulate = new Color(0.85f, 0.9f, 1f),
    });

    private void PlaceCamera()
    {
        float yaw = Mathf.DegToRad(_angle + (_orbit ? (float)_time * 8f : 0f)), pitch = Mathf.DegToRad(_pitch);
        var dir = new Vector3(MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch), MathF.Cos(pitch) * MathF.Cos(yaw));
        _cam.Position = _focusPoint + dir * _dist;
        _cam.LookAt(_focusPoint, Vector3.Up);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        _frame++;
        foreach (var m in _animated)
        {
            Models.SetPower(m, _state == "off" ? 0.1f : 1f);
            Models.Animate(m, _time, _state == "work");
        }
        foreach (var (b, kind) in _benches) Models.AnimateBench(b, _time, kind, _state == "work" && kind != BenchKind.Off);
        var target = new Vector3(MathF.Cos((float)_time * 0.8f) * 4.5f, 1.4f + MathF.Sin((float)_time * 0.6f) * 0.8f, MathF.Sin((float)_time * 0.8f) * 3f + 1f);
        _marker.Position = target;
        foreach (var t in _turrets) Models.Aim(t, target);
        PlaceCamera();
        if (_shot != null && _frame == _frames)
        {
            string path = _shot;
            var err = GetViewport().GetTexture().GetImage().SavePng(path);
            GD.Print($"screenshot {path}: {err}");
            GetTree().Quit();
        }
    }

    private static int CountTris(Node n)
    {
        int sum = n is MeshInstance3D { Mesh: not null } mi ? mi.Mesh.GetFaces().Length / 3 : 0;
        foreach (var c in n.GetChildren()) sum += CountTris(c);
        return sum;
    }

    private static void ExportAll(string dir)
    {
        if (dir.StartsWith("res://", StringComparison.Ordinal)) dir = ProjectSettings.GlobalizePath(dir);
        DirAccess.MakeDirRecursiveAbsolute(dir);
        foreach (var (name, make) in Exports)
        {
            var node = make();
            node.Name = name;
            var doc = new GltfDocument();
            var state = new GltfState();
            var err = doc.AppendFromScene(node, state);
            string file = Path.Combine(dir, name + ".glb");
            if (err == Error.Ok) err = doc.WriteToFilesystem(state, file);
            GD.Print($"export {name}: {err} tris={CountTris(node)}" + (File.Exists(file) ? $" ({new FileInfo(file).Length} bytes)" : ""));
            node.Free();
        }
    }
}
