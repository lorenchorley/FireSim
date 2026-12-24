// One value as one binary frame, the layout of src/sim/remote/codec.ts: u32 header length, JSON header in which a typed
// array is {"$ta":kind,"o":offset,"n":count}, padding to 8, then the arrays, each on a multiple of 8.
// Encoding only, and only what the screens send to the map; the solver's codec (lane K) replaces it through IFrameEncoder.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fs.App;

public sealed class FrameEncoder : IFrameEncoder
{
    private static readonly JsonSerializerOptions Base = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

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
                new DoubleConverter(), new SingleConverter(),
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
