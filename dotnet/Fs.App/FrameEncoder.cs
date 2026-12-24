// One value as one binary frame, the layout of src/sim/remote/codec.ts: u32 header length, JSON header in which a typed
// array is {"$ta":kind,"o":offset,"n":count}, padding to 8, then the arrays, each on a multiple of 8.
// Encoding only, and only what the screens send to the map; the solver's codec (lane K) replaces it through IFrameEncoder.
// The names follow Fs.Solver/Wire.cs: [Wire] strings for the string unions, [WireNull] for "T | null".
using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Fs.Solver;

namespace Fs.App;

public sealed class FrameEncoder : IFrameEncoder
{
    private static readonly JsonSerializerOptions Base = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { Shape } },
    };

    /// <summary>A null field is left out unless it is [WireNull]; edits and brush shapes carry their "kind".</summary>
    private static void Shape(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object) return;
        foreach (var property in info.Properties)
        {
            if (property.AttributeProvider?.IsDefined(typeof(WireNullAttribute), true) != true) property.ShouldSerialize = static (_, value) => value is not null;
        }

        if (info.Type == typeof(ScenarioEdit)) Kinds(info, (typeof(FuelEdit), "fuel"), (typeof(WindEdit), "wind"), (typeof(WindDirectionEdit), "windDirection"));
        if (info.Type == typeof(BrushShape)) Kinds(info, (typeof(BrushShape.Circle), "circle"), (typeof(BrushShape.Polygon), "polygon"));
    }

    private static void Kinds(JsonTypeInfo info, params (Type Type, string Kind)[] derived)
    {
        info.PolymorphismOptions = new JsonPolymorphismOptions { TypeDiscriminatorPropertyName = "kind" };
        foreach (var (type, kind) in derived) info.PolymorphismOptions.DerivedTypes.Add(new JsonDerivedType(type, kind));
    }

    public byte[] Encode(object value)
    {
        if (!BitConverter.IsLittleEndian) throw new NotSupportedException("This codec needs a little endian machine.");
        var body = new Body();
        // A double[] of the TypeScript shapes (a point, a slope range) is a plain array there, not a Float64Array.
        var options = new JsonSerializerOptions(Base)
        {
            Converters =
            {
                new ArrayConverter<float>("f32", body), new PlainDoubles(), new ArrayConverter<byte>("u8", body),
                new ArrayConverter<sbyte>("i8", body), new ArrayConverter<short>("i16", body), new ArrayConverter<ushort>("u16", body),
                new ArrayConverter<int>("i32", body), new ArrayConverter<uint>("u32", body),
                new DoubleConverter(), new SingleConverter(), new WireStrings(), new PairConverter(),
            },
        };
        var header = JsonSerializer.SerializeToUtf8Bytes(value, value.GetType(), options);
        var bodyStart = Align8(4 + header.Length);
        var frame = new byte[bodyStart + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)header.Length);
        header.CopyTo(frame, 4);
        foreach (var (offset, bytes) in body.Arrays) bytes.CopyTo(frame, bodyStart + offset);
        return frame;
    }

    private static int Align8(int n) => (n + 7) & ~7;

    private sealed class Body
    {
        public List<(int Offset, byte[] Bytes)> Arrays { get; } = [];
        public int Length { get; private set; }

        public int Add(byte[] bytes)
        {
            var offset = Align8(Length);
            Arrays.Add((offset, bytes));
            Length = offset + bytes.Length;
            return offset;
        }
    }

    private sealed class ArrayConverter<T>(string kind, Body body) : JsonConverter<T[]>
        where T : unmanaged
    {
        public override T[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, T[] value, JsonSerializerOptions options)
        {
            var offset = body.Add(MemoryMarshal.AsBytes(value.AsSpan()).ToArray());
            writer.WriteStartObject();
            writer.WriteString("$ta", kind);
            writer.WriteNumber("o", offset);
            writer.WriteNumber("n", value.Length);
            writer.WriteEndObject();
        }
    }

    private sealed class PlainDoubles : JsonConverter<double[]>
    {
        public override double[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, double[] value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var v in value) WriteNumber(writer, v);
            writer.WriteEndArray();
        }
    }

    private static void WriteNumber(Utf8JsonWriter writer, double v)
    {
        var word = double.IsNaN(v) ? "NaN" : double.IsPositiveInfinity(v) ? "Infinity" : double.IsNegativeInfinity(v) ? "-Infinity" : v == 0 && double.IsNegative(v) ? "-0" : null;
        if (word is null)
        {
            writer.WriteNumberValue(v);
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("$num", word);
        writer.WriteEndObject();
    }

    /// <summary>An enum whose members carry [Wire] is its TypeScript string; any other enum stays a number.</summary>
    private sealed class WireStrings : JsonConverterFactory
    {
        public override bool CanConvert(Type type) => type.IsEnum && type.GetFields(BindingFlags.Public | BindingFlags.Static).Any(f => f.IsDefined(typeof(WireAttribute)));

        public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(typeof(WireString<>).MakeGenericType(type))!;
    }

    private sealed class WireString<T> : JsonConverter<T>
        where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(Wire<T>.Name(value));
        // A count per status is an object keyed by the same strings (DatasetSummary).
        public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WritePropertyName(Wire<T>.Name(value));
    }

    /// <summary>A [number, number] of the TypeScript is a pair of doubles in C#.</summary>
    private sealed class PairConverter : JsonConverter<(double, double)>
    {
        public override (double, double) Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, (double, double) value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            WriteNumber(writer, value.Item1);
            WriteNumber(writer, value.Item2);
            writer.WriteEndArray();
        }
    }

    private sealed class DoubleConverter : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options) => WriteNumber(writer, value);
    }

    private sealed class SingleConverter : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options) => WriteNumber(writer, value);
    }
}
