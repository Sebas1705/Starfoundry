using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The hold you can see (ADR 0065): the items of the player's hold lie as piles on the floors of the ship's cargo modules, one pile per item kind and cargo cell,
/// bigger for more items, each with a small chip that names the item and counts it. The plan is <see cref="HoldLayout"/> (engine-free, tested); this node only draws it.
/// All pieces of one cargo cell that share a mesh are one MultiMesh instance (a few draw calls a cell), the pieces of the whole hold are capped by
/// <see cref="HoldLayout.MaxPieces"/> and the chips by <see cref="MaxChips"/>, and the display rebuilds only when the hold or the ship's modules change.
/// </summary>
public partial class HoldDisplay : Node3D
{
    /// <summary>The most chips (3D labels) drawn for the whole hold: the biggest piles get one first.</summary>
    public const int MaxChips = 48;

    /// <summary>The scale of a piece on a cargo floor (a pile of the ground scale 0.42 reads small in a 8 x 8 module).</summary>
    public const float PieceScale = 0.8f;

    /// <summary>The height of the cargo floor above the module origin, in module units.</summary>
    public const float FloorY = 0.06f;

    /// <summary>A pile that can be aimed at: its item, the items on it, the cargo cell node it stands in and where (cell-local).</summary>
    private readonly record struct Pick(int Item, int Count, Node3D Cell, Vector3 Local);

    /// <summary>Radius in metres of the sphere a pile is aimed at by (a little more than a pile of pieces is wide; piles are 0.9 m apart).</summary>
    public const float PickRadius = 0.55f;

    private readonly List<Pick> _picks = new();
    private readonly List<Node3D> _cells = new();
    private long _stamp = long.MinValue;
    private int _hostId = -1;
    private Node3D? _host;
    private int _structVer = -1;
    private List<(int Mx, int My, int Mz)>? _cargo;

    /// <summary>The pieces and chips drawn by the last rebuild (for the headless checks).</summary>
    public int PiecesDrawn { get; private set; }
    public int ChipsDrawn { get; private set; }
    /// <summary>The shelf tiles standing in all cargo cells (0 for an empty hold).</summary>
    public int ShelvesDrawn { get; private set; }
    public int CellsDrawn => _cells.Count;

    /// <summary>The piles and shelf tiles of each cargo cell as last drawn, in cell order (for the headless checks).</summary>
    public IReadOnlyList<(int Piles, int Tiles)> PerCell => _perCell;
    private readonly List<(int Piles, int Tiles)> _perCell = new();

    /// <summary>The world positions of the piles with the item and count on each, per cargo cell (for the headless checks).</summary>
    public IEnumerable<(int Cell, int Item, int Count, Vector3 Centre)> DrawnPiles() =>
        _picks.Where(p => IsInstanceValid(p.Cell) && p.Cell.IsInsideTree()).Select(p => (_cells.IndexOf(p.Cell), p.Item, p.Count, p.Cell.ToGlobal(p.Local)));

    /// <summary>
    /// Brings the display up to date with the hold of <paramref name="player"/>: call it every frame, it only works when the stamp changed. The display hangs
    /// from the root of the ship's structure (so it moves and turns with the ship).
    /// </summary>
    public void Sync(BeltNetwork net, int player, int ship, StationView view, ContentDb content, Func<int, string> nameOf)
    {
        var host = ship >= 0 && net.HasPlayer(player) ? view.StructureRoot(ship) : null;
        if (host is null) { Clear(); _host = null; return; }
        if (_host != host) { FreeCells(); _host = host; _stamp = long.MinValue; _cargo = null; }
        if (net.StructureVersion != _structVer || _cargo is null)
        {
            _structVer = net.StructureVersion;
            _cargo = net.Structures().FirstOrDefault(s => s.Id == ship) is { } st
                ? st.Modules.Where(m => m.Value == ModuleKind.Cargo).Select(m => m.Key).OrderBy(k => k.My).ThenBy(k => k.Mx).ThenBy(k => k.Mz).ToList()
                : new List<(int Mx, int My, int Mz)>();
        }
        var cargo = _cargo;
        long stamp = Stamp(net, player, ship, cargo, content.Items.Count);
        if (stamp == _stamp && _hostId == ship) return;
        _stamp = stamp;
        _hostId = ship;
        Rebuild(net, player, cargo, content, nameOf);
    }

    /// <summary>
    /// The pile the ray from <paramref name="origin"/> along <paramref name="dir"/> (world space) is most nearly on within <paramref name="maxDistance"/>, or null:
    /// the item, the items on that pile and how far along the ray it is. Used by the hover card.
    /// </summary>
    public (int Item, int Count, float T)? PileAlong(Vector3 origin, Vector3 dir, float maxDistance)
    {
        (int, int, float)? best = null;
        float bestMiss = float.MaxValue;
        foreach (var p in _picks)
        {
            if (!IsInstanceValid(p.Cell) || !p.Cell.IsInsideTree()) continue;
            var centre = p.Cell.ToGlobal(p.Local);
            float radius = (p.Cell.ToGlobal(p.Local + new Vector3(PickRadius, 0f, 0f)) - centre).Length();
            var oc = centre - origin;
            float t = oc.Dot(dir);
            if (t < 0f || t > maxDistance) continue;
            float miss = oc.LengthSquared() - t * t; // squared distance of the pile's centre from the ray
            if (miss > radius * radius || miss >= bestMiss) continue;
            bestMiss = miss; // the pile the crosshair is most nearly on, not merely the nearest one the ray grazes
            best = (p.Item, p.Count, t);
        }
        return best;
    }

    /// <summary>The world position of the pile of <paramref name="item"/> in the first cell that has one (for the headless captures), or null.</summary>
    public Vector3? PileCentre(int item)
    {
        foreach (var p in _picks)
            if (p.Item == item && IsInstanceValid(p.Cell) && p.Cell.IsInsideTree()) return p.Cell.ToGlobal(p.Local);
        return null;
    }

    private static long Stamp(BeltNetwork net, int player, int ship, List<(int Mx, int My, int Mz)> cargo, int items)
    {
        long h = 1469598103934665603L ^ ship;
        foreach (var c in cargo) h = unchecked((h ^ (c.Mx * 73856093L ^ c.My * 19349663L ^ c.Mz * 83492791L)) * 1099511628211L);
        for (int i = 0; i < items; i++) h = unchecked((h ^ net.HoldCount(player, i) ^ ((long)i << 40)) * 1099511628211L);
        return h;
    }

    private void Clear()
    {
        FreeCells();
        _stamp = long.MinValue; _hostId = -1;
    }

    private void FreeCells()
    {
        foreach (var n in _cells) if (IsInstanceValid(n)) n.QueueFree();
        _cells.Clear();
        _picks.Clear();
        _perCell.Clear();
        PiecesDrawn = 0; ChipsDrawn = 0; ShelvesDrawn = 0;
    }

    private void Rebuild(BeltNetwork net, int player, List<(int Mx, int My, int Mz)> cargo, ContentDb content, Func<int, string> nameOf)
    {
        FreeCells();
        if (cargo.Count == 0) return;
        var stock = new List<(int Item, int Count)>();
        for (int i = 0; i < content.Items.Count; i++)
            if (net.HoldCount(player, i) is var n && n > 0) stock.Add((i, n));
        var plan = HoldLayout.Plan(stock, cargo.Count);
        var chipOrder = plan.Piles.OrderByDescending(p => p.Count).Take(MaxChips).Select(p => (p.Cell, p.Slot)).ToHashSet();
        var roots = new List<Node3D>();
        for (int c = 0; c < cargo.Count; c++)
        {
            var key = cargo[c];
            var node = new Node3D { Name = $"HoldCell{c}", Position = new Vector3(key.Mx * StationGrid.ModuleX, key.My * StationGrid.ModuleY + FloorY, key.Mz * StationGrid.ModuleZ) };
            _host!.AddChild(node);
            _cells.Add(node);
            roots.Add(node);
            _perCell.Add((plan.Piles.Count(p => p.Cell == c), HoldLayout.TilesUsed(plan, c)));
        }
        foreach (var cell in plan.Piles.GroupBy(p => p.Cell))
        {
            var node = roots[cell.Key];
            ShelvesDrawn += HoldLayout.TilesUsed(plan, cell.Key);
            node.AddChild(Shelves(HoldLayout.TilesUsed(plan, cell.Key))); // only the tiles that carry something: an empty hold shows no shelf at all
            // pieces of one cell grouped by mesh: one MultiMesh per (shape, variant)
            var groups = new Dictionary<(ItemModels.Shape, int), List<(Transform3D T, Color Tint)>>();
            foreach (var pile in cell)
            {
                string id = content.Items[pile.Item].Id;
                var (shape, tint) = ItemModels.StyleOf(id);
                var (x, z) = HoldLayout.SlotPosition(pile.Slot);
                var at = new Vector3(x, TileTop, z);
                int seed = pile.Item * 131 + pile.Cell * 17 + pile.Slot;
                foreach (var (pos, yaw, variant) in ItemPile.Layout(shape, seed, pile.Pieces, PieceScale))
                {
                    var key = (shape, variant);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
                    list.Add((new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * PieceScale), at + pos), tint));
                }
                PiecesDrawn += pile.Pieces;
                _picks.Add(new Pick(pile.Item, pile.Count, node, at + new Vector3(0f, 0.3f, 0f)));
                if (chipOrder.Contains((pile.Cell, pile.Slot)))
                {
                    node.AddChild(Chip(nameOf(pile.Item), pile.Count, at + new Vector3(0f, 1.15f - TileTop + ChipLift(pile.Slot), 0f)));
                    ChipsDrawn++;
                }
            }
            foreach (var (k, list) in groups)
            {
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = ItemModels.Mesh(k.Item1, k.Item2), InstanceCount = list.Count };
                for (int i = 0; i < list.Count; i++) { mm.SetInstanceTransform(i, list[i].T); mm.SetInstanceColor(i, list[i].Tint); }
                node.AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
        }
    }

    /// <summary>The height of the top of a shelf tile above the cargo floor: the pieces rest on it.</summary>
    public const float TileTop = 0.16f;

    /// <summary>How much higher the chip of a slot floats than its neighbours', so the four chips of a tile, which are one metre apart on the floor, never share a line of text whatever the angle.</summary>
    private static float ChipLift(int slot) => 0.24f * (slot % HoldLayout.TileSlots);

    private static StandardMaterial3D? _shelfMat;

    /// <summary>
    /// The shelves of the first <paramref name="tiles"/> tiles of a cargo cell, as one MultiMesh of coloured boxes (one draw call): a floor plate (the tile) with an
    /// amber front edge, two posts, a back panel and a top rail against the wall it stands by. Nothing is drawn for 0 tiles.
    /// </summary>
    private static Node3D Shelves(int tiles)
    {
        var root = new Node3D { Name = "Shelves" };
        if (tiles <= 0) return root;
        var boxes = new List<(Vector3 Centre, Vector3 Size, Color Colour)>();
        var plate = new Color(0.30f, 0.33f, 0.38f); var edge = new Color(0.86f, 0.60f, 0.20f);
        var steel = new Color(0.58f, 0.61f, 0.66f); var panel = new Color(0.17f, 0.19f, 0.23f);
        for (int t = 0; t < tiles; t++)
        {
            var (cx, cz) = HoldLayout.TileCentre(t);
            int b = HoldLayout.TileBack(t);
            float hw = HoldLayout.TileW / 2f, hd = HoldLayout.TileD / 2f;
            boxes.Add((new(cx, TileTop / 2f, cz), new(HoldLayout.TileW, TileTop, HoldLayout.TileD), plate));
            boxes.Add((new(cx, TileTop + 0.01f, cz - b * (hd - 0.04f)), new(HoldLayout.TileW, 0.03f, 0.08f), edge));
            boxes.Add((new(cx, 0.7f, cz + b * (hd - 0.03f)), new(HoldLayout.TileW - 0.1f, 1.0f, 0.05f), panel));
            foreach (float s in new[] { -1f, 1f })
                boxes.Add((new(cx + s * (hw - 0.04f), 0.75f, cz + b * (hd - 0.04f)), new(0.08f, 1.5f, 0.08f), steel));
            boxes.Add((new(cx, 1.46f, cz + b * (hd - 0.04f)), new(HoldLayout.TileW, 0.07f, 0.1f), steel));
        }
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = boxes.Count };
        for (int i = 0; i < boxes.Count; i++)
        {
            mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(boxes[i].Size), boxes[i].Centre));
            mm.SetInstanceColor(i, boxes[i].Colour);
        }
        _shelfMat ??= new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.65f, Metallic = 0.35f };
        root.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = _shelfMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return root;
    }

    private static Label3D Chip(string name, int count, Vector3 at) => new()
    {
        Text = $"{name} {HoldLayout.Chip(count)}",
        Position = at,
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        PixelSize = 0.0036f,
        FontSize = 44,
        OutlineSize = 12,
        Modulate = new Color(1f, 0.95f, 0.8f),
        OutlineModulate = new Color(0.05f, 0.06f, 0.08f, 0.95f),
        NoDepthTest = false,
        VisibilityRangeEnd = 16f,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };
}
