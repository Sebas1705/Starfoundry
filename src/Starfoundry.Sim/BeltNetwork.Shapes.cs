namespace Starfoundry.Sim;

public sealed partial class BeltNetwork
{
    /// <summary>ADR 0061: true when modules may take a hull shape in this world; false in worlds read from logs older than version 35.</summary>
    public bool ShapeRules => !Rules.LegacyHullShapes;

    /// <summary>The hull shape code of a module (<see cref="HullShapes"/>): 0 for a plain box and for a module that does not exist.</summary>
    public int ShapeOf(int structure, (int Mx, int My, int Mz) module) =>
        _structures.TryGetValue(structure, out var s) && s.ShapeMap.TryGetValue(module, out int code) ? code : 0;

    /// <summary>The shaped modules of a structure (the plain boxes are not listed), in module order.</summary>
    public IEnumerable<KeyValuePair<(int Mx, int My, int Mz), int>> Shapes(int structure) =>
        _structures.TryGetValue(structure, out var s) ? s.ShapeMap : Enumerable.Empty<KeyValuePair<(int Mx, int My, int Mz), int>>();

    /// <summary>Replaces all the hull shapes of a structure by a set the caller has validated.</summary>
    internal void SetShapes(int structure, IEnumerable<KeyValuePair<(int Mx, int My, int Mz), int>> shapes)
    {
        var s = GetStructure(structure);
        s.ShapeMap.Clear();
        foreach (var (key, code) in shapes) if (code != 0) s.ShapeMap[key] = code;
        StructureVersion++;
    }

    /// <summary>Gives a module a hull shape without any rule check (templates, tests and the gallery).</summary>
    public void SetShapeUnchecked(int structure, int mx, int my, int mz, int code)
    {
        var s = GetStructure(structure);
        if (!s.ModuleMap.ContainsKey((mx, my, mz))) throw new InvalidOperationException("No such module.");
        if (!HullShapes.IsValid(code)) throw new ArgumentOutOfRangeException(nameof(code));
        if (code == 0) s.ShapeMap.Remove((mx, my, mz)); else s.ShapeMap[(mx, my, mz)] = code;
        StructureVersion++;
    }
}
