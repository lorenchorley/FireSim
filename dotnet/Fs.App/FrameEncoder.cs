// What the screens send to the map, as one frame of the solver's codec (Fs.Solver/Sim/Remote/Codec.cs). That codec carries
// the data classes of Fs.Solver, lists, ordered dictionaries and arrays. A type of the screens (new { scenario = ... }, a
// record) is given to it as an ordered dictionary: camel case names, and a null field is left out unless it is [WireNull].
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fs.Solver;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.App;

public sealed class FrameEncoder : IFrameEncoder
{
    private static readonly ConcurrentDictionary<Type, (string Name, PropertyInfo Property, bool KeepNull)[]> Shapes = new();

    public byte[] Encode(object value)
    {
        var frame = Codec.EncodeValue(Tree(value));
        PictureMemory.Shared.PictureMade();
        return frame;
    }

    private static object? Tree(object? value)
    {
        switch (value)
        {
            case null or string or bool or double or float or int or uint or long or Enum or ClampedBytes:
                return value;
            // A double[] of a screen's type is a plain list, as in the TypeScript shapes; the other arrays of numbers are typed.
            case Array array when array.GetType().GetElementType() is { IsPrimitive: true, IsEnum: false } element && element != typeof(double):
                return value;
            case ITuple tuple:
                return Enumerable.Range(0, tuple.Length).Select(i => Tree(tuple[i])).ToList();
            case IDictionary dictionary:
                var entries = new OrderedDictionary<string, object?>();
                foreach (DictionaryEntry e in dictionary) entries.Add(e.Key is Enum key ? WordOf(key) : (string)e.Key, Tree(e.Value));
                return entries;
            case IEnumerable list:
                return list.Cast<object?>().Select(Tree).ToList();
        }

        var type = value.GetType();
        if (type.Assembly == typeof(Codec).Assembly) return value;
        var fields = new OrderedDictionary<string, object?>();
        foreach (var (name, property, keepNull) in Shapes.GetOrAdd(type, ShapeOf))
        {
            var field = property.GetValue(value);
            if (field is not null || keepNull) fields.Add(name, Tree(field));
        }

        return fields;
    }

    private static (string, PropertyInfo, bool)[] ShapeOf(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .Select(p => (JsonNamingPolicy.CamelCase.ConvertName(p.Name), p, p.IsDefined(typeof(WireNullAttribute))))];

    private static string WordOf(Enum value) =>
        value.GetType().GetField(value.ToString())?.GetCustomAttribute<WireAttribute>()?.Name ?? value.ToString("d");
}
