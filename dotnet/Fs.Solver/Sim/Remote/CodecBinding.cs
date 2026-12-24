// src/sim/remote/codec.ts has no types: this file maps the decoded tree to the data classes, and back for the encoder.
// A field is the property name in camel case, in declaration order (base class first), which is the TypeScript's order.
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Fs.Solver.Sim.Remote;

internal sealed class WireMember
{
    public required string Name;
    public required Type Type;
    public required bool MustBePresent;
    public required bool WriteNull;
    public required bool Plain;
    public required bool Ignored;
    public required Func<object, object?> Get;
    public required Action<object, object?> Set;
}

internal sealed class WireShape
{
    public required WireMember[] Members;
    public required Dictionary<string, WireMember> ByName;
    /// <summary>The discriminator of a union member: its key and value.</summary>
    public string? TagKey;
    public string? TagValue;

    private static readonly ConcurrentDictionary<Type, WireShape> Cache = new();

    public static WireShape Of(Type type) => Cache.GetOrAdd(type, Make);

    /// <summary>The unions: the base type, the discriminator key and the members by value.</summary>
    public static readonly Dictionary<Type, (string Key, (string Value, Type Type)[] Members)> Unions = new()
    {
        [typeof(BrushShape)] = ("kind", [("circle", typeof(BrushShape.Circle)), ("polygon", typeof(BrushShape.Polygon))]),
        [typeof(ScenarioEdit)] = ("kind", [("fuel", typeof(FuelEdit)), ("wind", typeof(WindEdit)), ("windDirection", typeof(WindDirectionEdit))]),
        [typeof(RecordBody)] = ("kind", [
            ("ignite", typeof(RecordBody.Ignite)), ("edit", typeof(RecordBody.Edit)), ("removeEdit", typeof(RecordBody.RemoveEdit)),
            ("option", typeof(RecordBody.Option)), ("quality", typeof(RecordBody.Quality))]),
        [typeof(ToWorker)] = ("type", [
            ("init", typeof(ToWorker.Init)), ("run", typeof(ToWorker.Run)), ("pause", typeof(ToWorker.Pause)), ("ignite", typeof(ToWorker.Ignite)),
            ("edit", typeof(ToWorker.Edit)), ("removeEdit", typeof(ToWorker.RemoveEdit)), ("removeIgnition", typeof(ToWorker.RemoveIgnition)),
            ("explain", typeof(ToWorker.Explain)), ("rewind", typeof(ToWorker.Rewind)), ("setOption", typeof(ToWorker.SetOption)),
            ("setQuality", typeof(ToWorker.SetQuality))]),
        [typeof(FromWorker)] = ("type", [
            ("ready", typeof(FromWorker.Ready)), ("snapshot", typeof(FromWorker.Snapshot)), ("explain", typeof(FromWorker.Explain)),
            ("status", typeof(FromWorker.Status)), ("error", typeof(FromWorker.Error)), ("rewound", typeof(FromWorker.Rewound))]),
        [typeof(WireControl)] = ("type", [("ping", typeof(WireControl.Ping)), ("pong", typeof(WireControl.Pong))]),
    };

    /// <summary>
    /// The fields of an object as the TypeScript object has them: the discriminator, then the members that are set
    /// (or null where the TypeScript writes null). A decoded object keeps the order it was read in.
    /// <c>Ignored</c>: a member that is set and is not carried.
    /// </summary>
    public List<(string Name, object? Value, bool Plain, bool Ignored)> Fields(object v)
    {
        var fields = new List<(string, object?, bool, bool)>(Members.Length + 1);
        void Member(WireMember m, bool writeNull)
        {
            object? value = m.Get(v);
            if (m.Ignored)
            {
                if (value != null) fields.Add((m.Name, value, m.Plain, true));
                return;
            }
            if (value != null || writeNull) fields.Add((m.Name, value, m.Plain, false));
        }

        if (WireOrder.Table.TryGetValue(v, out WireOrder? order))
        {
            foreach (string key in order.Keys)
            {
                if (key == TagKey) fields.Add((key, TagValue, false, false));
                else Member(ByName[key], ByName[key].WriteNull || order.Nulls.Contains(key));
            }
            foreach (WireMember m in Members)
                if (!order.Keys.Contains(m.Name)) Member(m, false);
        }
        else
        {
            if (TagKey != null) fields.Add((TagKey, TagValue, false, false));
            foreach (WireMember m in Members) Member(m, m.WriteNull);
        }
        return fields;
    }

    private static WireShape Make(Type type)
    {
        var chain = new List<Type>();
        for (Type? t = type; t != null && t != typeof(object); t = t.BaseType) chain.Insert(0, t);

        var nullability = new NullabilityInfoContext();
        var members = new List<WireMember>();
        const BindingFlags Own = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        bool isMessage = typeof(WireMessage).IsAssignableFrom(type);
        foreach (Type t in chain)
        {
            foreach (PropertyInfo p in t.GetProperties(Own).OrderBy(p => p.MetadataToken))
            {
                if (p.SetMethod is not { IsPublic: true } || p.GetIndexParameters().Length > 0 || (isMessage && p.Name == "Type")) continue;
                bool nullable = Nullable.GetUnderlyingType(p.PropertyType) != null
                    || (!p.PropertyType.IsValueType && nullability.Create(p).ReadState == NullabilityState.Nullable);
                members.Add(Member(p, p.PropertyType, nullable, p.GetValue, p.SetValue));
            }
            foreach (FieldInfo f in t.GetFields(Own).OrderBy(f => f.MetadataToken))
            {
                if (f.IsInitOnly) continue;
                bool nullable = Nullable.GetUnderlyingType(f.FieldType) != null
                    || (!f.FieldType.IsValueType && nullability.Create(f).ReadState == NullabilityState.Nullable);
                members.Add(Member(f, f.FieldType, nullable, f.GetValue, f.SetValue));
            }
        }

        var shape = new WireShape { Members = [.. members], ByName = members.Where(m => !m.Ignored).ToDictionary(m => m.Name, StringComparer.Ordinal) };
        foreach (var (key, list) in Unions.Values)
            foreach (var (value, member) in list)
                if (member == type) (shape.TagKey, shape.TagValue) = (key, value);
        return shape;
    }

    private static WireMember Member(MemberInfo info, Type type, bool nullable, Func<object, object?> get, Action<object, object?> set)
    {
        string name = info.GetCustomAttribute<WireNameAttribute>()?.Name ?? char.ToLowerInvariant(info.Name[0]) + info.Name[1..];
        return new WireMember
        {
            Name = name,
            Type = type,
            MustBePresent = !nullable && info.IsDefined(typeof(RequiredMemberAttribute)),
            WriteNull = info.IsDefined(typeof(WireNullAttribute)),
            Plain = info.IsDefined(typeof(WirePlainAttribute)),
            Ignored = info.IsDefined(typeof(WireIgnoreAttribute)),
            Get = get,
            Set = set,
        };
    }
}

/// <summary>
/// The field order a decoded object had, when the encoder would not give it by itself: TypeScript builds the same type
/// with several orders (spreads), and a decoded frame must be written back with the same bytes.
/// </summary>
internal sealed class WireOrder
{
    public required string[] Keys;
    /// <summary>The fields that were present with the value null.</summary>
    public required HashSet<string> Nulls;

    public static readonly ConditionalWeakTable<object, WireOrder> Table = [];

    public static void Remember(object result, WireShape shape, OrderedDictionary<string, object?> read)
    {
        var usual = new List<string>(read.Count);
        if (shape.TagKey != null) usual.Add(shape.TagKey);
        foreach (WireMember m in shape.Members)
            if (!m.Ignored && (m.WriteNull || m.Get(result) != null)) usual.Add(m.Name);
        string[] keys = [.. read.Keys.Where(k => k != "$class")];
        if (keys.SequenceEqual(usual)) return;
        Table.AddOrUpdate(result, new WireOrder { Keys = keys, Nulls = [.. keys.Where(k => read[k] == null)] });
    }
}

/// <summary>The wire names of the enums that have them.</summary>
internal static class WireEnum
{
    private static readonly ConcurrentDictionary<Type, (Dictionary<object, string> Names, Dictionary<string, object> Values)> Cache = new();

    private static (Dictionary<object, string> Names, Dictionary<string, object> Values) Of(Type type) => Cache.GetOrAdd(type, static t =>
    {
        var names = new Dictionary<object, string>();
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (f.GetCustomAttribute<WireAttribute>() is not { } wire) continue;
            object value = f.GetValue(null)!;
            names[value] = wire.Name;
            values[wire.Name] = value;
        }
        return (names, values);
    });

    /// <summary>Null for a numeric enum of the TypeScript.</summary>
    public static string? NameOf(Enum value) => Of(value.GetType()).Names.GetValueOrDefault(value);

    public static bool IsNamed(Type type) => Of(type).Names.Count > 0;

    public static object? Parse(Type type, string name) => Of(type).Values.GetValueOrDefault(name);
}

public static partial class Codec
{
    /// <summary>
    /// Types a decoded tree (or a part of one) as <typeparamref name="T"/>: a data class, an array, a tuple, an enum.
    /// A field the class does not have, or a required one that is missing, is a <see cref="CodecError"/>.
    /// The extra field <c>$class</c> of the probe frames is left out.
    /// </summary>
    public static T Bind<T>(object? tree) => (T)Bind(tree, typeof(T), false, "")!;

    public static object? Bind(object? tree, Type type) => Bind(tree, type, false, "");

    private static CodecError Mismatch(object? value, Type type, string path) =>
        new($"{(path.Length > 0 ? path : "The value")} is {value?.GetType().Name ?? "null"} and not a {type.Name}.");

    private static object? Bind(object? value, Type type, bool plain, string path)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
        {
            if (value == null) return null;
            type = inner;
        }
        if (value == null) return type.IsValueType ? throw Mismatch(value, type, path) : null;
        if (type == typeof(object)) return value;
        if (type == typeof(string) || type == typeof(bool)) return value.GetType() == type ? value : throw Mismatch(value, type, path);
        if (type.IsEnum) return BindEnum(value, type, path);
        if (type == typeof(double)) return value is double ? value : throw Mismatch(value, type, path);
        if (type == typeof(float)) return value is double f ? (object)(float)f : throw Mismatch(value, type, path);
        if (type == typeof(int))
            return value is double i && i == Math.Floor(i) && i >= int.MinValue && i <= int.MaxValue ? FsConv.ToInt32(i) : throw Mismatch(value, type, path);
        if (type == typeof(uint))
            return value is double u && u == Math.Floor(u) && u >= 0 && u <= uint.MaxValue ? FsConv.ToUint32(u) : throw Mismatch(value, type, path);
        if (type == typeof(SimOptionValue))
            return value switch { double n => (SimOptionValue)n, bool b => (SimOptionValue)b, _ => throw Mismatch(value, type, path) };
        if (type == typeof(ClampedBytes)) return value is ClampedBytes ? value : throw Mismatch(value, type, path);
        if (type.IsArray && type.GetElementType() is { IsPrimitive: true, IsEnum: false } && !plain)
            return value.GetType() == type ? value : throw Mismatch(value, type, path);
        if (typeof(ITuple).IsAssignableFrom(type) && type.IsValueType) return BindTuple(value, type, path);
        if (type.IsArray) return BindArray(value, type.GetElementType()!, path);
        if (type.IsGenericType)
        {
            Type def = type.GetGenericTypeDefinition();
            Type[] args = type.GetGenericArguments();
            if (def == typeof(List<>) || def == typeof(IReadOnlyList<>) || def == typeof(IList<>) || def == typeof(IEnumerable<>))
            {
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(args))!;
                foreach (object? item in BindArray(value, args[0], path)) list.Add(item);
                return list;
            }
            if (def == typeof(OrderedDictionary<,>) || def == typeof(IReadOnlyDictionary<,>))
                return BindDictionary(value, args[0], args[1], path);
        }
        return BindObject(value, type, path);
    }

    private static object BindEnum(object value, Type type, string path)
    {
        if (WireEnum.IsNamed(type))
            return value is string s && WireEnum.Parse(type, s) is { } named ? named : throw Mismatch(value, type, path);
        return value is double d && d == Math.Floor(d) ? Enum.ToObject(type, FsConv.ToInt32(d)) : throw Mismatch(value, type, path);
    }

    private static Array BindArray(object value, Type element, string path)
    {
        if (value is not List<object?> list) throw Mismatch(value, element.MakeArrayType(), path);
        var array = Array.CreateInstance(element, list.Count);
        for (int i = 0; i < list.Count; i++) array.SetValue(Bind(list[i], element, false, $"{path}.{i}"), i);
        return array;
    }

    private static object BindTuple(object value, Type type, string path)
    {
        Type[] args = type.GetGenericArguments();
        if (value is not List<object?> list || list.Count != args.Length) throw Mismatch(value, type, path);
        var items = new object?[args.Length];
        for (int i = 0; i < args.Length; i++) items[i] = Bind(list[i], args[i], false, $"{path}.{i}");
        return Activator.CreateInstance(type, items)!;
    }

    private static object BindDictionary(object value, Type keyType, Type valueType, string path)
    {
        if (value is not OrderedDictionary<string, object?> o) throw Mismatch(value, typeof(IDictionary), path);
        var result = (IDictionary)Activator.CreateInstance(typeof(OrderedDictionary<,>).MakeGenericType(keyType, valueType))!;
        foreach (var (key, item) in o)
        {
            object typed = keyType.IsEnum ? BindEnum(key, keyType, path) : key;
            result.Add(typed, Bind(item, valueType, false, $"{path}.{key}"));
        }
        return result;
    }

    private static object BindObject(object value, Type type, string path)
    {
        if (value is not OrderedDictionary<string, object?> o) throw Mismatch(value, type, path);

        // The fuel map of the TypeScript is the extended one (buildContext, faBlendW, ...).
        if (type == typeof(FuelMap)) type = typeof(Fuel.FuelMapExt);
        if (type == typeof(WireMessage))
        {
            string name = o.GetValueOrDefault("type") as string ?? "";
            type = name switch
            {
                "ping" or "pong" => typeof(WireControl),
                "ready" or "snapshot" or "status" or "error" or "rewound" => typeof(FromWorker),
                "explain" when o.ContainsKey("explanation") => typeof(FromWorker),
                _ => typeof(ToWorker),
            };
        }
        string? tagKey = null;
        if (WireShape.Unions.TryGetValue(type, out var union))
        {
            tagKey = union.Key;
            object? tag = o.GetValueOrDefault(union.Key);
            Type? member = null;
            foreach (var (v, t) in union.Members)
                if (v.Equals(tag)) member = t;
            type = member ?? throw new CodecError($"{(path.Length > 0 ? path : "The value")} has an unknown {union.Key} \"{tag}\".");
        }

        WireShape shape = WireShape.Of(type);
        tagKey ??= shape.TagKey;
        object result = Activator.CreateInstance(type)!;
        int used = (tagKey != null && o.ContainsKey(tagKey) ? 1 : 0) + (o.ContainsKey("$class") ? 1 : 0);
        foreach (WireMember m in shape.Members)
        {
            if (m.Ignored) continue;
            if (!o.TryGetValue(m.Name, out object? field))
            {
                if (m.MustBePresent) throw new CodecError($"{path}.{m.Name} is missing from a {type.Name}.");
                continue;
            }
            used++;
            m.Set(result, Bind(field, m.Type, m.Plain, $"{path}.{m.Name}"));
        }
        if (used != o.Count)
        {
            string extra = o.Keys.First(k => k != tagKey && k != "$class" && !shape.Members.Any(m => !m.Ignored && m.Name == k));
            throw new CodecError($"{path}.{extra} is not a field of a {type.Name}.");
        }
        WireOrder.Remember(result, shape, o);
        return result;
    }
}
