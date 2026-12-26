// Replays a recorded or generated call of the TypeScript on the C# port and compares every bit of the answer.
// A record is { f or id, a: arguments before, r: result, z: { index: argument after } }; non-finite numbers are {"$num":...}.
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.A5;

using Kernel = Fs.Solver.Fire.Models.Kernel;

public static class Replay
{
    static readonly Dictionary<string, Type> Classes = new(StringComparer.Ordinal)
    {
        ["Common"] = typeof(Common), ["Factors"] = typeof(Factors), ["FuelRef"] = typeof(FuelRef), ["Grass"] = typeof(Grass), ["Heath"] = typeof(Heath),
        ["Kernel"] = typeof(Kernel), ["Pine"] = typeof(Pine), ["Shape"] = typeof(Shape), ["VestaMk2"] = typeof(VestaMk2),
        ["SpreadMath"] = typeof(SpreadMath), ["Geometry"] = typeof(Geometry), ["Attribution"] = typeof(Attribution),
    };

    /// <summary>Null when the C# gives the recorded bits, else the first differences.</summary>
    public static string? Call(string function, JsonElement record)
    {
        int dot = function.IndexOf('.');
        Type type = Classes[function[..dot]];
        MethodInfo method = type.GetMethod(function[(dot + 1)..], BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException(function);
        ParameterInfo[] parameters = method.GetParameters();
        JsonElement[] a = record.TryGetProperty("a", out JsonElement list) ? [.. list.EnumerateArray()] : [];
        if (a.Length > parameters.Length) return $"{function}: {a.Length} recorded arguments, {parameters.Length} parameters";
        var args = new object?[parameters.Length];
        for (int i = 0; i < parameters.Length; i++)
        {
            args[i] = i < a.Length ? Bind(a[i], parameters[i].ParameterType)
                : parameters[i].HasDefaultValue ? parameters[i].DefaultValue : null;
        }
        object? result = method.Invoke(null, BindingFlags.DoNotWrapExceptions, null, args, null);
        var diffs = new List<string>();
        if (record.TryGetProperty("r", out JsonElement r) && method.ReturnType != typeof(void)) Compare(r, result, "r", diffs);
        if (record.TryGetProperty("z", out JsonElement z))
        {
            foreach (JsonProperty p in z.EnumerateObject())
            {
                int i = int.Parse(p.Name, System.Globalization.CultureInfo.InvariantCulture);
                Compare(p.Value, args[i], $"arg{i}", diffs);
            }
        }
        return diffs.Count == 0 ? null : $"{function}: {string.Join("; ", diffs.Take(4))}";
    }

    public static double Number(JsonElement j)
    {
        if (j.ValueKind == JsonValueKind.Number) return j.GetDouble();
        return j.GetProperty("$num").GetString() switch
        {
            "NaN" => double.NaN,
            "Infinity" => double.PositiveInfinity,
            "-Infinity" => double.NegativeInfinity,
            "-0" => -0.0,
            var other => throw new FormatException($"$num {other}"),
        };
    }

    public static T Bind<T>(JsonElement j) => (T)Bind(j, typeof(T))!;

    public static object? Bind(JsonElement j, Type t)
    {
        if (j.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(double)) return Number(j);
        if (t == typeof(float)) return (float)Number(j);
        if (t == typeof(int)) return j.GetInt32();
        if (t == typeof(byte)) return j.GetByte();
        if (t == typeof(ushort)) return j.GetUInt16();
        if (t == typeof(bool)) return j.GetBoolean();
        if (t == typeof(string)) return j.GetString();
        if (t.IsEnum) return j.ValueKind == JsonValueKind.Number ? Enum.ToObject(t, j.GetInt32()) : EnumOfWire(t, j.GetString()!);
        if (t.IsArray) return BindArray(j, t.GetElementType()!);
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)) return BindArray(j, t.GetGenericArguments()[0]);
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>))
        {
            Type[] kv = t.GetGenericArguments();
            var map = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(kv))!;
            foreach (JsonProperty p in j.EnumerateObject())
                map.Add(Enum.ToObject(kv[0], int.Parse(p.Name, System.Globalization.CultureInfo.InvariantCulture)), Bind(p.Value, kv[1]));
            return map;
        }
        if (t == typeof((double X, double Y))) return (Number(j[0]), Number(j[1]));
        object target = RuntimeHelpers.GetUninitializedObject(t);
        if (t.GetConstructor(Type.EmptyTypes) is { } ctor) target = ctor.Invoke(null);
        BindInto(j, target);
        return target;
    }

    public static void BindInto(JsonElement j, object target)
    {
        Type t = target.GetType();
        foreach (JsonProperty p in j.EnumerateObject())
        {
            if (p.Name == "$class") continue;
            const BindingFlags Any = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
            if (t.GetProperty(p.Name, Any) is { } prop)
            {
                object? current = prop.PropertyType.IsClass && prop.CanRead ? prop.GetValue(target) : null;
                bool nested = current is not null && p.Value.ValueKind == JsonValueKind.Object && !prop.PropertyType.IsGenericType;
                if (nested) BindInto(p.Value, current!);
                else prop.SetValue(target, Bind(p.Value, prop.PropertyType));
            }
            else if (t.GetField(p.Name, Any) is { } field) field.SetValue(target, Bind(p.Value, field.FieldType));
            else if (p.Name is not ("colour")) throw new MissingMemberException(t.Name, p.Name);
        }
    }

    static Array BindArray(JsonElement j, Type element)
    {
        var a = Array.CreateInstance(element, j.GetArrayLength());
        int i = 0;
        foreach (JsonElement x in j.EnumerateArray()) a.SetValue(Bind(x, element), i++);
        return a;
    }

    static object EnumOfWire(Type t, string name)
    {
        foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static))
            if (f.GetCustomAttribute<WireAttribute>()?.Name == name) return f.GetValue(null)!;
        throw new FormatException($"\"{name}\" is not a {t.Name}");
    }

    public static bool SameBits(double a, double b) =>
        BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b) || (double.IsNaN(a) && double.IsNaN(b));

    /// <summary>Compares a recorded value with a C# value; <paramref name="actual"/> may be a static class (its constants).</summary>
    public static void Compare(JsonElement expected, object? actual, string path, List<string> diffs)
    {
        if (diffs.Count > 8) return;
        switch (expected.ValueKind)
        {
            case JsonValueKind.Null:
                if (actual is not null) diffs.Add($"{path}: TS null, C# {actual}");
                return;
            case JsonValueKind.Number:
                CompareNumber(expected.GetDouble(), actual, path, diffs);
                return;
            case JsonValueKind.True:
            case JsonValueKind.False:
                if (actual is not bool b || b != expected.GetBoolean()) diffs.Add($"{path}: TS {expected.GetBoolean()}, C# {actual}");
                return;
            case JsonValueKind.String:
            {
                string? s = actual switch
                {
                    Enum e => e.GetType().GetField(e.ToString())!.GetCustomAttribute<WireAttribute>()?.Name,
                    _ => actual as string,
                };
                if (s != expected.GetString()) diffs.Add($"{path}: TS {expected.GetString()}, C# {s ?? "null"}");
                return;
            }
            case JsonValueKind.Array:
            {
                if (actual is ValueTuple<double, double> pair) actual = new[] { pair.Item1, pair.Item2 };
                if (actual is not IList list || list.Count != expected.GetArrayLength())
                {
                    diffs.Add($"{path}: TS {expected.GetArrayLength()} elements, C# {(actual as IList)?.Count.ToString() ?? "no list"}");
                    return;
                }
                int i = 0;
                foreach (JsonElement x in expected.EnumerateArray()) Compare(x, list[i], $"{path}[{i++}]", diffs);
                return;
            }
            default:
                if (expected.TryGetProperty("$num", out _))
                {
                    CompareNumber(Number(expected), actual, path, diffs);
                    return;
                }
                CompareObject(expected, actual, path, diffs);
                return;
        }
    }

    static void CompareNumber(double expected, object? actual, string path, List<string> diffs)
    {
        double? a = actual switch
        {
            double d => d,
            float f => f,
            int i => i,
            byte u => u,
            ushort u => u,
            Enum e => ((IConvertible)e).ToDouble(System.Globalization.CultureInfo.InvariantCulture),
            _ => null,
        };
        if (a is null || !SameBits(expected, a.Value)) diffs.Add($"{path}: TS {expected:R}, C# {a?.ToString("R") ?? actual?.ToString() ?? "null"}");
    }

    // The switches of the accuracy changes, which the TypeScript does not have (contract, section 8), with the value that leaves its behaviour as it is.
    static readonly Dictionary<string, object> SwitchesAddedLater = new()
    {
        ["BuildParams.ByWidthAndFuel"] = false, ["BuildParams.RoundWhenYoung"] = true, ["SpreadParams.NoFireWindWhereNoSpread"] = false,
        ["SpreadParams.KeepFarDistances"] = false, ["SpreadParams.RatesAlongGround"] = false, ["LevelSetSpreadParams.SecondOrder"] = false,
        ["JunctionParams.OnlyClosing"] = false, ["LevelSetSpreadParams.AreaAsDrawn"] = false,
        ["HeatParams.FollowsFront"] = false,
    };

    // Constants that are read only when BuildParams.ByWidthAndFuel is on.
    static readonly HashSet<string> ConstantsAddedLater =
    [
        "BuildParams.GrassRate", "BuildParams.HeathRate", "BuildParams.PineRate", "BuildParams.ForestDryLight", "BuildParams.ForestDryHeavy",
        "BuildParams.ForestDamp", "BuildParams.ForestWindy", "BuildParams.ForestDampPct", "BuildParams.ForestHeavyTha",
        "BuildParams.ForestLowWindMs", "BuildParams.ForestHighWindMs", "BuildParams.WidthAgeMin", "BuildParams.WidthAgeM", "BuildParams.GrassC0",
        "BuildParams.GrassC1", "BuildParams.U10PerU2", "BuildParams.U2MaxMs", "BuildParams.HeathA", "BuildParams.HeathB",
    ];

    static void CompareObject(JsonElement expected, object? actual, string path, List<string> diffs)
    {
        if (actual is null)
        {
            diffs.Add($"{path}: TS object, C# null");
            return;
        }
        const BindingFlags Any = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase | BindingFlags.FlattenHierarchy;
        Type type = actual as Type ?? actual.GetType();
        object? target = actual is Type ? null : actual;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty p in expected.EnumerateObject())
        {
            seen.Add(p.Name);
            if (actual is IDictionary map && map.Contains(p.Name)) Compare(p.Value, map[p.Name], $"{path}.{p.Name}", diffs);
            else if (type.GetProperty(p.Name, Any) is { } prop) Compare(p.Value, prop.GetValue(target), $"{path}.{p.Name}", diffs);
            else if (type.GetField(p.Name, Any) is { } field) Compare(p.Value, field.GetValue(target), $"{path}.{p.Name}", diffs);
            else if (type.GetNestedType(p.Name, BindingFlags.Public | BindingFlags.IgnoreCase) is { } inner) Compare(p.Value, inner, $"{path}.{p.Name}", diffs);
            else diffs.Add($"{path}.{p.Name}: no such member in {type.Name}");
        }
        if (target is null || target is IDictionary) return;
        // A member that the TypeScript object does not have must be empty, or a switch that is off.
        foreach (PropertyInfo prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (seen.Contains(prop.Name) || prop.GetIndexParameters().Length > 0 || prop.GetValue(target) is not { } v) continue;
            string member = $"{type.Name}.{prop.Name}";
            if (SwitchesAddedLater.TryGetValue(member, out object? off) ? !v.Equals(off) : !ConstantsAddedLater.Contains(member))
                diffs.Add($"{path}.{prop.Name}: TS has none, C# {v}");
        }
    }
}
