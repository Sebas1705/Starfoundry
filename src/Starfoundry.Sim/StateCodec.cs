using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace Starfoundry.Sim;

/// <summary>
/// A field the state snapshot leaves out, because it is not state: history that a new command log replaces, or scratch space
/// that is filled again before it is read.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
internal sealed class NotSavedAttribute : Attribute
{
}

/// <summary>
/// Writes and reads the whole state of a world ([ADR 0071](docs/adr/0071-saves-are-a-state-snapshot-and-a-command-tail.md)) by walking its
/// object graph: <b>every instance field of every object is written</b> unless it says <see cref="NotSavedAttribute"/>, so a new field is saved
/// without anyone remembering to. What a world is created from (content, galaxy, rules, scenario) is not written: a reference to any object
/// of those is stored as an index into the same objects of a freshly created world. A field of a type the codec does not know throws.
/// </summary>
internal static class StateCodec
{
    private const byte Null = 0, Back = 1, External = 2, Exact = 3, Typed = 4;
    private const int MaxDepth = 64;

    private enum Shape { Scalar, String, Struct, Class, Array, List, Dictionary, Set, Queue }

    private static readonly Assembly Sim = typeof(StateCodec).Assembly;
    private static readonly ConcurrentDictionary<Type, FieldInfo[]> FieldCache = new();

    /// <summary>Types a world is created from. They are never written: see the class summary.</summary>
    private static readonly Type[] Externals = { typeof(ContentDb), typeof(Galaxy), typeof(WorldRules), typeof(ScenarioDef) };

    /// <summary>Changes whenever any type of the simulation changes its fields or an enum its values: a snapshot is only read by the layout that wrote it.</summary>
    public static ulong LayoutHash { get; } = ComputeLayoutHash();

    /// <summary>The instance fields of a type and its bases, in a stable order.</summary>
    internal static FieldInfo[] FieldsOf(Type type) => FieldCache.GetOrAdd(type, static t =>
    {
        var all = new List<FieldInfo>();
        for (var c = t; c is not null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
            all.AddRange(c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(f => !f.IsDefined(typeof(NotSavedAttribute), false))
                .OrderBy(f => f.Name, StringComparer.Ordinal));
        return all.ToArray();
    });

    private static ulong ComputeLayoutHash()
    {
        var text = new StringBuilder("state1\n");
        foreach (var t in Sim.GetTypes().Where(t => !t.FullName!.Contains('<')).OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            if (t.IsEnum)
            {
                foreach (var name in Enum.GetNames(t))
                    text.Append(t.FullName).Append('.').Append(name).Append('=').Append(Convert.ToInt64(Enum.Parse(t, name), System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                continue;
            }
            foreach (var f in FieldsOf(t)) text.Append(t.FullName).Append('.').Append(f.Name).Append(':').Append(f.FieldType.ToString()).Append('\n');
        }
        return BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static Shape ShapeOf(Type t)
    {
        if (t.IsPrimitive || t.IsEnum) return Shape.Scalar;
        if (t == typeof(string)) return Shape.String;
        if (t.IsArray) return t.GetArrayRank() == 1 ? Shape.Array : throw Unsupported(t);
        if (t.IsGenericType)
        {
            var g = t.GetGenericTypeDefinition();
            if (g == typeof(List<>)) return Shape.List;
            if (g == typeof(Dictionary<,>) || g == typeof(SortedDictionary<,>)) return Shape.Dictionary;
            if (g == typeof(HashSet<>) || g == typeof(SortedSet<>)) return Shape.Set;
            if (g == typeof(Queue<>)) return Shape.Queue;
            if (t.IsValueType && (g == typeof(Nullable<>) || g == typeof(KeyValuePair<,>) || g.FullName!.StartsWith("System.ValueTuple", StringComparison.Ordinal)))
                return Shape.Struct;
        }
        if (t.Assembly != Sim || typeof(Delegate).IsAssignableFrom(t)) throw Unsupported(t);
        return t.IsValueType ? Shape.Struct : Shape.Class;
    }

    private static NotSupportedException Unsupported(Type t) => new($"The state snapshot does not know how to save {t}.");

    /// <summary>The fields reachable by their declared types from <paramref name="root"/> that the codec could not save. Empty is the only healthy answer.</summary>
    internal static List<string> UnsupportedFields(Type root)
    {
        var bad = new List<string>();
        var seen = new HashSet<Type>();
        void Visit(Type t, string where)
        {
            if (Externals.Contains(t) || !seen.Add(t)) return;
            // An interface or object field cannot be checked from the declaration: only the sim's own abstract records are open.
            if (t.IsInterface || t == typeof(object)) { bad.Add($"{where}: {t}"); return; }
            if (t.IsAbstract && t.Assembly == Sim)
            {
                foreach (var sub in Sim.GetTypes().Where(s => !s.IsAbstract && t.IsAssignableFrom(s))) Visit(sub, where);
                return;
            }
            Shape shape;
            try { shape = ShapeOf(t); }
            catch (NotSupportedException) { bad.Add($"{where}: {t}"); return; }
            if (shape is Shape.Scalar or Shape.String) return;
            if (shape == Shape.Array) { Visit(t.GetElementType()!, where); return; }
            if (t.IsGenericType && t.Assembly != Sim)
            {
                foreach (var a in t.GetGenericArguments()) Visit(a, where);
                return;
            }
            foreach (var f in FieldsOf(t)) Visit(f.FieldType, $"{t.Name}.{f.Name}");
        }
        Visit(root, root.Name);
        return bad;
    }

    /// <summary>Every reference object reachable from the roots, in an order that only depends on how they were built.</summary>
    private static List<object> ExternalObjects(IEnumerable<object?> roots)
    {
        var found = new List<object>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Visit(object? o)
        {
            if (o is null or string or Delegate or Type or WorldRules) return;
            var t = o.GetType();
            if (t.IsPrimitive || t.IsEnum) return;
            if (!t.IsValueType)
            {
                if (o is Array { Length: 0 } || !seen.Add(o)) return;
                found.Add(o);
            }
            if (o is Array a)
            {
                if (!t.GetElementType()!.IsPrimitive) foreach (var item in a) Visit(item);
            }
            else if (o is IEnumerable items && t.Assembly != Sim)
            {
                foreach (var item in items) Visit(item);
            }
            else if (t.Assembly == Sim || t.IsValueType)
            {
                foreach (var f in FieldsOf(t)) Visit(f.GetValue(o));
            }
        }
        var all = roots.ToList();
        foreach (var r in all) Visit(r);
        // The rules of a loaded world are a copy made from the file header, and a scenario holds the original: only the world's own
        // instance (passed as a root) is referred to.
        found.AddRange(all.OfType<WorldRules>());
        return found;
    }

    // ---- writing -------------------------------------------------------------------------

    /// <summary>The state of <paramref name="root"/>; <paramref name="externals"/> are what it was created from.</summary>
    public static byte[] Write(object root, params object?[] externals)
    {
        var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            var writer = new Writer(w, ExternalObjects(externals));
            w.Write(writer.ExternalCount);
            writer.Fields(root, root.GetType(), 0);
        }
        return ms.ToArray();
    }

    private sealed class Writer
    {
        private readonly BinaryWriter _w;
        private readonly Dictionary<object, int> _external = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, int> _written = new(ReferenceEqualityComparer.Instance);

        public Writer(BinaryWriter w, List<object> externals)
        {
            _w = w;
            for (int i = 0; i < externals.Count; i++) _external[externals[i]] = i;
        }

        public int ExternalCount => _external.Count;

        public void Fields(object o, Type t, int depth)
        {
            foreach (var f in FieldsOf(t)) Value(f.GetValue(o), f.FieldType, depth + 1);
        }

        private void Value(object? value, Type declared, int depth)
        {
            if (depth > MaxDepth) throw new NotSupportedException("The state is nested too deeply to save.");
            if (declared.IsValueType)
            {
                if (Nullable.GetUnderlyingType(declared) is { } inner)
                {
                    _w.Write(value is not null);
                    if (value is not null) Value(value, inner, depth);
                }
                else if (ShapeOf(declared) == Shape.Scalar) Scalar(value!, declared);
                else Fields(value!, declared, depth);
                return;
            }
            if (value is null) { _w.Write(Null); return; }
            var t = value.GetType();
            if (t == typeof(string)) { _w.Write(Exact); _w.Write((string)value); return; }
            if (_external.TryGetValue(value, out int x)) { _w.Write(External); _w.Write7BitEncodedInt(x); return; }
            if (Externals.Contains(t)) throw new NotSupportedException($"The state holds a {t.Name} that the world was not created from.");
            if (_written.TryGetValue(value, out int back)) { _w.Write(Back); _w.Write7BitEncodedInt(back); return; }

            if (t == declared) _w.Write(Exact);
            else { _w.Write(Typed); TypeName(t); }
            _written.Add(value, _written.Count);
            Body(value, t, depth);
        }

        private void Body(object value, Type t, int depth)
        {
            switch (ShapeOf(t))
            {
                case Shape.Class:
                    Fields(value, t, depth);
                    break;
                case Shape.Array:
                    var array = (Array)value;
                    var element = t.GetElementType()!;
                    _w.Write7BitEncodedInt(array.Length);
                    if (element.IsPrimitive)
                    {
                        var bytes = new byte[Buffer.ByteLength(array)];
                        Buffer.BlockCopy(array, 0, bytes, 0, bytes.Length);
                        _w.Write(bytes);
                    }
                    else foreach (var item in array) Value(item, element, depth + 1);
                    break;
                case Shape.Dictionary:
                    RequireDefaultComparer(value, t);
                    var map = (IDictionary)value;
                    var kv = t.GetGenericArguments();
                    _w.Write7BitEncodedInt(map.Count);
                    foreach (DictionaryEntry e in map) { Value(e.Key, kv[0], depth + 1); Value(e.Value, kv[1], depth + 1); }
                    break;
                default: // list, set, queue
                    if (ShapeOf(t) == Shape.Set) RequireDefaultComparer(value, t);
                    var of = t.GetGenericArguments()[0];
                    var items = ((IEnumerable)value).Cast<object?>().ToList();
                    _w.Write7BitEncodedInt(items.Count);
                    foreach (var item in items) Value(item, of, depth + 1);
                    break;
            }
        }

        private static void RequireDefaultComparer(object collection, Type t)
        {
            var comparer = t.GetProperty("Comparer")!.GetValue(collection)!;
            var fresh = t.GetProperty("Comparer")!.GetValue(Activator.CreateInstance(t))!;
            if (comparer.GetType() != fresh.GetType()) throw new NotSupportedException($"A {t.Name} with its own comparer cannot be saved.");
        }

        private void Scalar(object value, Type t)
        {
            if (t.IsEnum) t = Enum.GetUnderlyingType(t);
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Boolean: _w.Write((bool)value); break;
                case TypeCode.Byte: _w.Write(Convert.ToByte(value, System.Globalization.CultureInfo.InvariantCulture)); break;
                case TypeCode.SByte: _w.Write(Convert.ToSByte(value, System.Globalization.CultureInfo.InvariantCulture)); break;
                case TypeCode.Char: _w.Write((ushort)(char)value); break;
                case TypeCode.UInt64: _w.Write(Convert.ToUInt64(value, System.Globalization.CultureInfo.InvariantCulture)); break;
                case TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64:
                    long v = Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
                    _w.Write7BitEncodedInt64((v << 1) ^ (v >> 63)); // zigzag: small negative numbers stay short
                    break;
                default: throw Unsupported(t);
            }
        }

        /// <summary>A runtime type that differs from the declared one: a type of the sim, an array or one of the known collections.</summary>
        private void TypeName(Type t)
        {
            if (t.IsArray) { _w.Write((byte)1); TypeName(t.GetElementType()!); }
            else if (t.IsGenericType && t.Assembly != Sim)
            {
                _w.Write((byte)2);
                _w.Write(t.GetGenericTypeDefinition().FullName!);
                foreach (var a in t.GetGenericArguments()) TypeName(a);
            }
            else
            {
                if (t.Assembly != Sim && !t.IsPrimitive && t != typeof(string)) throw Unsupported(t);
                _w.Write((byte)0);
                _w.Write(t.FullName!);
            }
        }
    }

    // ---- reading -------------------------------------------------------------------------

    /// <summary>
    /// Replaces the saved fields of <paramref name="root"/> with those of the snapshot. Pass the externals of a world created the same way as the
    /// one that was written. Throws <see cref="InvalidDataException"/> for bytes that do not describe such a world.
    /// </summary>
    public static void Read(byte[] bytes, object root, params object?[] externals)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(bytes, writable: false), Encoding.UTF8);
            var reader = new Reader(r, ExternalObjects(externals));
            if (r.ReadInt32() != reader.ExternalCount) throw new InvalidDataException("The save does not match the world it was made in.");
            // The root is only changed once everything has been read.
            var values = reader.FieldValues(root.GetType(), 0);
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("The save has bytes left over.");
            var fields = FieldsOf(root.GetType());
            for (int i = 0; i < fields.Length; i++) fields[i].SetValue(root, values[i]);
        }
        catch (Exception e) when (e is not InvalidDataException)
        {
            throw new InvalidDataException("The state of the save cannot be read: " + e.Message, e);
        }
    }

    private sealed class Reader
    {
        private readonly BinaryReader _r;
        private readonly List<object> _external;
        private readonly List<object> _read = new();

        public Reader(BinaryReader r, List<object> externals)
        {
            _r = r;
            _external = externals;
        }

        public int ExternalCount => _external.Count;

        public object?[] FieldValues(Type t, int depth)
        {
            var fields = FieldsOf(t);
            var values = new object?[fields.Length];
            for (int i = 0; i < fields.Length; i++) values[i] = Value(fields[i].FieldType, depth + 1);
            return values;
        }

        private void Fields(object o, Type t, int depth)
        {
            foreach (var f in FieldsOf(t)) f.SetValue(o, Value(f.FieldType, depth + 1));
        }

        private object? Value(Type declared, int depth)
        {
            if (depth > MaxDepth) throw new InvalidDataException("The save is nested too deeply.");
            if (declared.IsValueType)
            {
                if (Nullable.GetUnderlyingType(declared) is { } inner) return _r.ReadBoolean() ? Value(inner, depth) : null;
                if (ShapeOf(declared) == Shape.Scalar) return Scalar(declared);
                object box = RuntimeHelpers.GetUninitializedObject(declared);
                Fields(box, declared, depth);
                return box;
            }
            byte tag = _r.ReadByte();
            switch (tag)
            {
                case Null: return null;
                case Back: return _read[_r.Read7BitEncodedInt()];
                case External: return _external[_r.Read7BitEncodedInt()];
                case Exact when declared == typeof(string): return _r.ReadString();
                case Exact: return Body(declared, depth);
                case Typed:
                    var t = TypeName(0);
                    if (!declared.IsAssignableFrom(t)) throw new InvalidDataException("The save names a type that does not fit.");
                    return t == typeof(string) ? _r.ReadString() : t.IsValueType ? Value(t, depth) : Body(t, depth);
                default: throw new InvalidDataException("The save is damaged.");
            }
        }

        /// <summary>A count of things that each take at least one byte, so it cannot ask for more memory than the file could fill.</summary>
        private int Count(int bytesEach = 1)
        {
            int n = _r.Read7BitEncodedInt();
            if (n < 0 || (long)n * bytesEach > _r.BaseStream.Length - _r.BaseStream.Position) throw new InvalidDataException("The save has an impossible count.");
            return n;
        }

        private object Body(Type t, int depth)
        {
            var shape = ShapeOf(t);
            if (shape == Shape.Array)
            {
                var element = t.GetElementType()!;
                int length = Count(element.IsPrimitive ? Buffer.ByteLength(Array.CreateInstance(element, 1)) : element.IsValueType && FieldsOf(element).Length == 0 && !element.IsEnum ? 0 : 1);
                var array = Array.CreateInstance(element, length);
                _read.Add(array);
                if (element.IsPrimitive)
                {
                    var bytes = _r.ReadBytes(Buffer.ByteLength(array));
                    Buffer.BlockCopy(bytes, 0, array, 0, bytes.Length);
                }
                else
                {
                    for (int i = 0; i < length; i++) array.SetValue(Value(element, depth + 1), i);
                }
                return array;
            }
            if (shape == Shape.Class)
            {
                if (t.IsAbstract) throw new InvalidDataException("The save names an abstract type.");
                var o = RuntimeHelpers.GetUninitializedObject(t);
                _read.Add(o);
                Fields(o, t, depth);
                return o;
            }

            if (shape is not (Shape.List or Shape.Dictionary or Shape.Set or Shape.Queue)) throw new InvalidDataException("The save is damaged.");
            var collection = Activator.CreateInstance(t)!;
            _read.Add(collection);
            var args = t.GetGenericArguments();
            int count = Count();
            if (shape == Shape.Dictionary)
            {
                var map = (IDictionary)collection;
                for (int i = 0; i < count; i++)
                {
                    var key = Value(args[0], depth + 1)!;
                    map.Add(key, Value(args[1], depth + 1));
                }
                return collection;
            }
            var add = t.GetMethod(shape == Shape.Queue ? "Enqueue" : "Add", args)!;
            var one = new object?[1];
            for (int i = 0; i < count; i++)
            {
                one[0] = Value(args[0], depth + 1);
                add.Invoke(collection, one);
            }
            return collection;
        }

        private object Scalar(Type declared)
        {
            var t = declared.IsEnum ? Enum.GetUnderlyingType(declared) : declared;
            object value;
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Boolean: value = _r.ReadBoolean(); break;
                case TypeCode.Byte: value = _r.ReadByte(); break;
                case TypeCode.SByte: value = _r.ReadSByte(); break;
                case TypeCode.Char: value = (char)_r.ReadUInt16(); break;
                case TypeCode.UInt64: value = _r.ReadUInt64(); break;
                case TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64:
                    long z = _r.Read7BitEncodedInt64();
                    value = Convert.ChangeType((long)((ulong)z >> 1) ^ -(z & 1), t, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                default: throw Unsupported(t);
            }
            return declared.IsEnum ? Enum.ToObject(declared, value) : value;
        }

        private Type TypeName(int depth)
        {
            if (depth > 4) throw new InvalidDataException("The save is damaged.");
            byte kind = _r.ReadByte();
            if (kind == 1) return TypeName(depth + 1).MakeArrayType();
            string name = _r.ReadString();
            if (kind == 2)
            {
                var generic = new[] { typeof(List<>), typeof(Dictionary<,>), typeof(SortedDictionary<,>), typeof(HashSet<>), typeof(SortedSet<>), typeof(Queue<>) }
                    .FirstOrDefault(g => g.FullName == name) ?? throw new InvalidDataException("The save names an unknown collection.");
                var args = new Type[generic.GetGenericArguments().Length];
                for (int i = 0; i < args.Length; i++) args[i] = TypeName(depth + 1);
                return generic.MakeGenericType(args);
            }
            if (name == typeof(string).FullName) return typeof(string);
            if (Sim.GetType(name) is { } own) return own;
            return Type.GetType(name) is { IsPrimitive: true } primitive ? primitive : throw new InvalidDataException("The save names an unknown type.");
        }
    }
}
