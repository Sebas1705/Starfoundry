namespace Starfoundry.Sim;

public sealed partial class SimWorld
{
    private static readonly Dir[] LateralFaces = { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ };

    /// <summary>
    /// Works out the hull shapes after a design or blueprint and checks them (ADR 0061). A shape is a property of a module of the design, so the module list says all of them. Each shaped module is
    /// of a kind that may take a shape, outside a large module, not under another module when it cuts its roof, and keeps open every lateral face a neighbour module or a docking collar uses.
    /// A world from before hull shapes refuses any shape.
    /// </summary>
    private Reject PlanShapes(IReadOnlyList<DesignModule> modules, IReadOnlyDictionary<(int Mx, int My, int Mz), ModuleKind> next, PiecePlan pieces, SpanPlan spans, out SortedDictionary<(int Mx, int My, int Mz), int> shapes)
    {
        shapes = new SortedDictionary<(int Mx, int My, int Mz), int>();
        foreach (var m in modules)
        {
            if (m.Shape == 0) continue;
            if (!Network.ShapeRules) return Reject.NotAllowedHere;
            if (!HullShapes.IsValid(m.Shape) || !HullShapes.AllowedOn(m.Kind)) return Reject.BadShape;
            shapes[(m.Mx, m.My, m.Mz)] = m.Shape;
        }
        foreach (var (key, code) in shapes)
        {
            if (spans.Next.Any(sp => key.My == sp.My && key.Mx >= sp.Mx && key.Mx < sp.Mx + sp.Size && key.Mz >= sp.Mz && key.Mz < sp.Mz + sp.Size)) return Reject.BadShape; // a large module keeps its box
            if (HullShapes.CutsRoof(code) && next.ContainsKey((key.Mx, key.My + 1, key.Mz))) return Reject.BadShape; // nothing stands on a cut roof
            foreach (var face in LateralFaces)
            {
                var (dx, _, dz) = Dirs.Vector(face);
                if (next.ContainsKey((key.Mx + dx, key.My, key.Mz + dz)) && !HullShapes.FaceOpen(code, face)) return Reject.BadShape; // a partial face meets no neighbour
            }
            foreach (var p in pieces.Next)
                if (p.Mx == key.Mx && p.My == key.My && p.Mz == key.Mz && !HullShapes.FaceOpen(code, p.Face)) return Reject.BadShape; // a docking collar needs a straight face
        }
        return Reject.None;
    }

    /// <summary>True when the cell (a structure cell coordinate) lies in a part of its module that a hull shape cuts away.</summary>
    private static bool ShapeBlocksCell(IReadOnlyDictionary<(int Mx, int My, int Mz), int> shapes, int x, int y, int z)
    {
        if (shapes.Count == 0) return false;
        var module = StationGrid.ModuleOfCell(x, y, z);
        if (!shapes.TryGetValue(module, out int code)) return false;
        return HullShapes.CellBlocked(code, x - module.Mx * StationGrid.ModuleX, y - module.My * StationGrid.ModuleY, z - module.Mz * StationGrid.ModuleZ);
    }

    /// <summary>A machine or belt that stands where a shape cuts the floor away (the cells of the structure that hold something, checked against the planned shapes).</summary>
    private bool ShapeCutsBuiltCells(int structure, IReadOnlyDictionary<(int Mx, int My, int Mz), int> shapes)
    {
        if (shapes.Count == 0) return false;
        var cells = CellsFor(structure, create: false);
        if (cells is null || cells.Count == 0) return false;
        foreach (var (key, code) in shapes)
        {
            int x0 = key.Mx * StationGrid.ModuleX, y0 = key.My * StationGrid.ModuleY, z0 = key.Mz * StationGrid.ModuleZ;
            for (int x = 0; x < StationGrid.ModuleX; x++)
                for (int y = 0; y < StationGrid.ModuleY; y++)
                    for (int z = 0; z < StationGrid.ModuleZ; z++)
                        if (cells.ContainsKey(Key(x0 + x, y0 + y, z0 + z)) && HullShapes.CellBlocked(code, x, y, z)) return true;
        }
        return false;
    }
}
