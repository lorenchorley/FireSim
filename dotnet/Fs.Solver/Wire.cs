// The TypeScript strings of the string unions, for the codec: each member of such an enum carries [Wire("...")]. No TypeScript file.
using System.Reflection;

namespace Fs.Solver;

[AttributeUsage(AttributeTargets.Field)]
public sealed class WireAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>Exact two-way mapping between an enum and its TypeScript strings.</summary>
public static class Wire<T> where T : struct, Enum
{
    static readonly Dictionary<T, string> Names = new();
    static readonly Dictionary<string, T> Values = new(StringComparer.Ordinal);

    static Wire()
    {
        foreach (FieldInfo f in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var a = f.GetCustomAttribute<WireAttribute>() ?? throw new InvalidOperationException($"{typeof(T).Name}.{f.Name} has no [Wire] string");
            var v = (T)f.GetValue(null)!;
            Names.Add(v, a.Name);
            Values.Add(a.Name, v);
        }
    }

    public static string Name(T value) => Names[value];
    public static bool TryParse(string name, out T value) => Values.TryGetValue(name, out value);
    public static T Parse(string name) => Values.TryGetValue(name, out var v) ? v : throw new FormatException($"\"{name}\" is not a {typeof(T).Name}");
}

/// <summary>A TypeScript <c>T | null</c> field (not <c>?:</c>): the codec writes null as <c>null</c> instead of leaving the field out.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class WireNullAttribute : Attribute;

/// <summary>The field's name in the message, when it is not the property name in camel case.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class WireNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>A <c>number[]</c> of the TypeScript: a JSON list, not a typed array.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class WirePlainAttribute : Attribute;

/// <summary>A member the codec does not carry: it refuses to encode an object where it is set.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class WireIgnoreAttribute : Attribute;
