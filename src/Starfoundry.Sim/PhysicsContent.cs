using System.Text.Json;

namespace Starfoundry.Sim;

/// <summary>
/// The real-physics block of the content (ADR 0062, physical units spec step 2): the mass of every item and module kind and the thrust of an engine.
/// Integers only: item masses are in grams, module masses in grams, thrust in newtons for 100 percent of engine power. Content without the block has
/// no physics (every rule that reads it falls back to the old behaviour) and hashes as before.
/// </summary>
public sealed class PhysicsContent
{
    /// <summary>The lot that turns an item count into a nominal mass: a hold of N items has N times this many grams of capacity (25 kg).</summary>
    public long ReferenceLotGrams { get; }

    /// <summary>The loaded mass at which the old flight and collision numbers were tuned (the 7-module reference ship of the starter, 172.5 t).</summary>
    public long ReferenceShipGrams { get; }

    /// <summary>Thrust of one engine module at 100 percent engine power, in newtons: reference mass times the old 5 m/s2 acceleration.</summary>
    public long ThrustNewtonsPer100Percent { get; }

    private readonly long[] _itemGrams;
    private readonly long[] _kindGrams;

    private PhysicsContent(long lot, long reference, long thrust, long[] items, long[] kinds)
    {
        ReferenceLotGrams = lot; ReferenceShipGrams = reference; ThrustNewtonsPer100Percent = thrust; _itemGrams = items; _kindGrams = kinds;
    }

    /// <summary>Mass of one item in grams (the reference lot for an item the block does not list).</summary>
    public long ItemGrams(int item) => (uint)item < (uint)_itemGrams.Length && _itemGrams[item] > 0 ? _itemGrams[item] : ReferenceLotGrams;

    /// <summary>Mass of an empty module of this kind in grams (0 for a kind the block does not list).</summary>
    public long ModuleGrams(ModuleKind kind) => (uint)(int)kind < (uint)_kindGrams.Length ? _kindGrams[(int)kind] : 0;

    internal static readonly string[] Keys = { "_comment", "reference_lot_kg", "reference_ship_mass_kg", "thrust_kn_per_100_percent", "item_mass_kg", "module_mass_kg" };

    internal static PhysicsContent Load(JsonElement e, Dictionary<string, int> itemIds)
    {
        ContentDb.RequireObjectInternal(e, "physics", Keys);
        long lot = Grams(e, "reference_lot_kg", 1m, 1000m);
        long reference = Grams(e, "reference_ship_mass_kg", 1000m, 100_000_000m);
        long thrust = ToMilli(Number(e, "thrust_kn_per_100_percent", 1m, 1_000_000m));
        var items = new long[itemIds.Count];
        if (e.TryGetProperty("item_mass_kg", out var im))
        {
            if (im.ValueKind != JsonValueKind.Object) throw new InvalidDataException("'item_mass_kg' in physics must be an object.");
            foreach (var p in im.EnumerateObject())
            {
                if (!itemIds.TryGetValue(p.Name, out int index)) throw new InvalidDataException($"'item_mass_kg' in physics lists unknown item '{p.Name}'.");
                items[index] = GramsOf(p.Value, $"item_mass_kg.{p.Name}", 0.1m, 100_000m);
            }
        }
        var kinds = new long[Enum.GetValues<ModuleKind>().Length];
        if (e.TryGetProperty("module_mass_kg", out var mm))
        {
            if (mm.ValueKind != JsonValueKind.Object) throw new InvalidDataException("'module_mass_kg' in physics must be an object.");
            foreach (var p in mm.EnumerateObject())
            {
                int k = Array.FindIndex(Enum.GetValues<ModuleKind>(), v => ModuleKindIds.Id(v) == p.Name);
                if (k < 0) throw new InvalidDataException($"'module_mass_kg' in physics lists unknown module kind '{p.Name}'.");
                kinds[k] = GramsOf(p.Value, $"module_mass_kg.{p.Name}", 1m, 100_000_000m);
            }
        }
        return new PhysicsContent(lot, reference, thrust, items, kinds);
    }

    private static decimal Number(JsonElement e, string name, decimal min, decimal max)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetDecimal(out decimal d) || d < min || d > max)
            throw new InvalidDataException($"'{name}' in physics must be a number from {min} to {max}.");
        return d;
    }

    private static long Grams(JsonElement e, string name, decimal minKg, decimal maxKg) => ToMilli(Number(e, name, minKg, maxKg));

    /// <summary>A decimal times 1000, rounded half up: kilograms to grams, kilonewtons to newtons.</summary>
    private static long ToMilli(decimal d) => (long)(d * 1000m + 0.5m);

    private static long GramsOf(JsonElement v, string what, decimal minKg, decimal maxKg)
    {
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDecimal(out decimal d) || d < minKg || d > maxKg)
            throw new InvalidDataException($"'{what}' in physics must be a number from {minKg} to {maxKg} (kilograms).");
        return ToMilli(d);
    }

    internal void MixInto(Action<long> mix)
    {
        mix(-7101); mix(ReferenceLotGrams); mix(ReferenceShipGrams); mix(ThrustNewtonsPer100Percent);
        mix(_itemGrams.Length); foreach (long g in _itemGrams) mix(g);
        mix(_kindGrams.Length); foreach (long g in _kindGrams) mix(g);
    }
}
