// src/sim/remote/codec.ts: the binary frames of the link, byte for byte.
//   u32 header length H, H bytes of JSON in which a typed array is {"$ta":kind,"o":offset,"n":count} and a number JSON
//   cannot carry is {"$num":"NaN"|"Infinity"|"-Infinity"|"-0"}, zeros up to a multiple of 8, then the array bytes.
// DecodeValue gives a tree: null, bool, double, string, List<object?>, OrderedDictionary<string, object?>, float[], double[],
// sbyte[], byte[], ClampedBytes, short[], ushort[], int[], uint[], long[], ulong[]. CodecBinding.cs types it.
using System.Buffers.Binary;
using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace Fs.Solver.Sim.Remote;

public abstract class WireControl : WireMessage
{
    public sealed class Ping : WireControl
    {
        public override string Type => "ping";
        public required double T { get; set; }
    }

    public sealed class Pong : WireControl
    {
        public override string Type => "pong";
        public required double T { get; set; }
    }
}

public sealed class CodecError : Exception
{
    public CodecError(string message) : base(message) { }
}

public sealed class DecodeLimits
{
    public int? MaxHeaderBytes { get; set; }
    public int? MaxArrays { get; set; }
}

/// <summary>A <c>Uint8ClampedArray</c> (kind u8c), which C# cannot tell from a byte[].</summary>
public sealed class ClampedBytes(byte[] data)
{
    public byte[] Data { get; } = data;
}

public static partial class Codec
{
    public const int MaxArrays = 4096;
    public static int MaxHeaderBytes => 8 * 1024 * 1024;

    /// <summary>Nesting deeper than any message of the protocol (a cycle or a hostile header hits this, not the stack).</summary>
    private const int MaxDepth = 128;

    private static long Align8(long n) => (n + 7) / 8 * 8;

    private static void RequireLittleEndian()
    {
        if (!BitConverter.IsLittleEndian) throw new CodecError("This codec needs a little endian machine.");
    }

    /// <summary>One frame from a tree (see the file header) or from the data classes of the solver.</summary>
    public static byte[] EncodeValue(object? value)
    {
        RequireLittleEndian();
        var enc = new Encoder();
        enc.Walk(value, false);
        byte[] header = Encoding.UTF8.GetBytes(enc.Json.ToString());
        long bodyStart = Align8(4L + header.Length);
        if (bodyStart + enc.BodyBytes > Array.MaxLength) throw new CodecError("The message is too large to encode.");
        var @out = new byte[bodyStart + enc.BodyBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(@out, (uint)header.Length);
        header.CopyTo(@out, 4);
        foreach (var (data, offset) in enc.Arrays) Buffer.BlockCopy(data, 0, @out, (int)(bodyStart + offset), Buffer.ByteLength(data));
        return @out;
    }

    public static byte[] EncodeMessage(WireMessage msg) => EncodeValue(msg);

    /// <summary>The tree of one frame, or a <see cref="CodecError"/>.</summary>
    public static object? DecodeValue(byte[] bytes, DecodeLimits? limits = null)
    {
        RequireLittleEndian();
        if (bytes.Length < 4) throw new CodecError("The frame is too short.");
        uint headerLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (4L + headerLength > bytes.Length) throw new CodecError("The frame is shorter than its header says.");
        int maxHeader = limits?.MaxHeaderBytes ?? MaxHeaderBytes;
        if (headerLength > maxHeader) throw new CodecError($"The frame header is larger than {maxHeader} bytes.");
        var header = new ReadOnlySpan<byte>(bytes, 4, (int)headerLength);
        if (header.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) header = header[3..]; // TextDecoder drops a byte order mark
        if (!Utf8.IsValid(header)) throw new CodecError("The frame header is not valid JSON.");
        int bodyStart = (int)Math.Min(Align8(4L + headerLength), bytes.Length);
        var decoder = new Decoder(bytes, bodyStart, limits?.MaxArrays ?? MaxArrays);
        object? tree;
        try
        {
            var reader = new Utf8JsonReader(header, new JsonReaderOptions { MaxDepth = 1000 });
            if (!reader.Read()) throw new CodecError("The frame header is not valid JSON.");
            tree = decoder.Value(ref reader, 0);
            if (reader.Read()) throw new CodecError("The frame header is not valid JSON.");
        }
        catch (JsonException)
        {
            throw new CodecError("The frame header is not valid JSON.");
        }
        decoder.CheckRanges();
        return tree;
    }

    /// <summary>The typed message of one frame.</summary>
    public static WireMessage DecodeMessage(byte[] bytes, DecodeLimits? limits = null)
    {
        object? v = DecodeValue(bytes, limits);
        if (v is not OrderedDictionary<string, object?> o || !o.TryGetValue("type", out object? type) || type is not string)
            throw new CodecError("The frame is not a message.");
        return Bind<WireMessage>(o);
    }

    private sealed class Encoder
    {
        public readonly StringBuilder Json = new();
        public readonly List<(Array Data, long Offset)> Arrays = [];
        public long BodyBytes;
        private readonly List<object> _path = [];

        private CodecError Fail(string what) =>
            new($"Cannot encode {what} at {(_path.Count > 0 ? string.Join('.', _path) : "the top level")}.");

        public void Walk(object? v, bool plain)
        {
            switch (v)
            {
                case null: Json.Append("null"); return;
                case bool b: Json.Append(b ? "true" : "false"); return;
                case string s: JsText.Quote(Json, s); return;
                case Enum e: Enumeration(e); return;
                case double d: Number(d); return;
                case float f: Number(f); return;
                case int i: Number(i); return;
                case uint u: Number(u); return;
                case long l: Number(l); return;
                case SimOptionValue o:
                    if (o.Flag is bool flag) Json.Append(flag ? "true" : "false");
                    else Number(o.Number);
                    return;
                case Delegate: throw Fail("a function");
            }
            if (_path.Count >= MaxDepth) throw Fail("a value nested too deeply (a cycle?)");
            switch (v)
            {
                case ClampedBytes c: Typed("u8c", c.Data, 1); return;
                case Array a when !plain && a.GetType().GetElementType() is { IsPrimitive: true, IsEnum: false } element:
                    var (tag, size) = KindOf(element) ?? throw Fail($"an array of {element.Name}");
                    Typed(tag, a, size);
                    return;
                case IDictionary d when d.GetType() is { IsGenericType: true } t && t.GetGenericTypeDefinition() == typeof(OrderedDictionary<,>):
                    Dictionary(d);
                    return;
                case IList list: List(list); return;
                case ITuple tuple:
                    var items = new object?[tuple.Length];
                    for (int i = 0; i < tuple.Length; i++) items[i] = tuple[i];
                    List(items);
                    return;
            }
            Type type = v.GetType();
            if (type.Assembly != typeof(Codec).Assembly || type.IsValueType)
                throw Fail($"{(("AEIOU".Contains(type.Name[0])) ? "an" : "a")} {type.Name.Split('`')[0]} (only the protocol's data classes, ordered dictionaries, lists and typed arrays are carried)");
            Object(v);
        }

        private void Number(double d)
        {
            if (double.IsNaN(d)) Json.Append("{\"$num\":\"NaN\"}");
            else if (double.IsPositiveInfinity(d)) Json.Append("{\"$num\":\"Infinity\"}");
            else if (double.IsNegativeInfinity(d)) Json.Append("{\"$num\":\"-Infinity\"}");
            else if (d == 0 && double.IsNegative(d)) Json.Append("{\"$num\":\"-0\"}");
            else Json.Append(JsText.Number(d));
        }

        private void Enumeration(Enum e)
        {
            string? name = WireEnum.NameOf(e);
            if (name != null) JsText.Quote(Json, name);
            else Json.Append(e.ToString("d"));
        }

        private void Typed(string tag, Array data, int size)
        {
            long offset = Align8(BodyBytes);
            Arrays.Add((data, offset));
            BodyBytes = offset + (long)data.Length * size;
            Json.Append("{\"$ta\":\"").Append(tag).Append("\",\"o\":").Append(offset).Append(",\"n\":").Append(data.Length).Append('}');
        }

        private void List(IList list)
        {
            Json.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) Json.Append(',');
                _path.Add(i);
                Walk(list[i], false);
                _path.RemoveAt(_path.Count - 1);
            }
            Json.Append(']');
        }

        private void Dictionary(IDictionary d)
        {
            var entries = new List<(string Key, object? Value)>(d.Count);
            var indices = new List<(uint Index, string Key, object? Value)>();
            foreach (DictionaryEntry entry in d)
            {
                string key = entry.Key switch
                {
                    string s => s,
                    Enum e when WireEnum.NameOf(e) is { } name => name,
                    _ => throw Fail($"a key of type {entry.Key.GetType().Name}"),
                };
                if (JsText.IsArrayIndex(key, out uint index)) indices.Add((index, key, entry.Value));
                else entries.Add((key, entry.Value));
            }
            if (indices.Count > 0)
            {
                indices.Sort((a, b) => a.Index.CompareTo(b.Index));
                entries.InsertRange(0, indices.ConvertAll(x => (x.Key, x.Value)));
            }
            Json.Append('{');
            bool first = true;
            foreach (var (key, value) in entries) Field(key, value, false, ref first);
            Json.Append('}');
        }

        private void Object(object v)
        {
            WireShape shape = WireShape.Of(v.GetType());
            Json.Append('{');
            bool first = true;
            if (WireOrder.Table.TryGetValue(v, out WireOrder? order))
            {
                // A decoded object: its fields go back in the order they were read, then those set since.
                foreach (string key in order.Keys)
                {
                    if (key == shape.TagKey)
                    {
                        Field(key, shape.TagValue, false, ref first);
                        continue;
                    }
                    WireMember m = shape.ByName[key];
                    object? value = m.Get(v);
                    if (value == null && !m.WriteNull && !order.Nulls.Contains(key)) continue;
                    Field(key, value, m.Plain, ref first);
                }
                foreach (WireMember m in shape.Members)
                    if (!order.Keys.Contains(m.Name)) Member(v, m, false, ref first);
            }
            else
            {
                if (shape.TagKey != null) Field(shape.TagKey, shape.TagValue, false, ref first);
                foreach (WireMember m in shape.Members) Member(v, m, m.WriteNull, ref first);
            }
            Json.Append('}');
        }

        private void Member(object owner, WireMember m, bool writeNull, ref bool first)
        {
            object? value = m.Get(owner);
            if (m.Ignored)
            {
                if (value != null) throw Fail($"the field \"{m.Name}\" (it is not carried)");
                return;
            }
            if (value != null || writeNull) Field(m.Name, value, m.Plain, ref first);
        }

        private void Field(string key, object? value, bool plain, ref bool first)
        {
            _path.Add(key);
            if (key is "$ta" or "$num" or "__proto__") throw Fail($"the reserved key \"{key}\"");
            if (!first) Json.Append(',');
            first = false;
            JsText.Quote(Json, key);
            Json.Append(':');
            Walk(value, plain);
            _path.RemoveAt(_path.Count - 1);
        }
    }

    private static (string Tag, int Size)? KindOf(Type element) => Type.GetTypeCode(element) switch
    {
        TypeCode.Single => ("f32", 4),
        TypeCode.Double => ("f64", 8),
        TypeCode.SByte => ("i8", 1),
        TypeCode.Byte => ("u8", 1),
        TypeCode.Int16 => ("i16", 2),
        TypeCode.UInt16 => ("u16", 2),
        TypeCode.Int32 => ("i32", 4),
        TypeCode.UInt32 => ("u32", 4),
        TypeCode.Int64 => ("i64", 8),
        TypeCode.UInt64 => ("u64", 8),
        _ => null,
    };

    private sealed class Decoder(byte[] frame, int bodyStart, int maxArrays)
    {
        private readonly int _bodyLength = frame.Length - bodyStart;
        /// <summary>Bytes of the body not yet claimed: a header cannot make the decoder allocate more than the frame holds.</summary>
        private long _budget = frame.Length - bodyStart;
        private int _arrays;
        private readonly List<(long Start, long End)> _ranges = [];

        public object? Value(ref Utf8JsonReader reader, int depth)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null: return null;
                case JsonTokenType.True: return true;
                case JsonTokenType.False: return false;
                case JsonTokenType.String: return Text(ref reader);
                case JsonTokenType.Number: return double.Parse(reader.ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            }
            if (depth >= MaxDepth) throw new CodecError("The frame is nested too deeply.");
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                var list = new List<object?>();
                while (Next(ref reader) != JsonTokenType.EndArray) list.Add(Value(ref reader, depth + 1));
                return list;
            }
            var o = new OrderedDictionary<string, object?>();
            while (Next(ref reader) != JsonTokenType.EndObject)
            {
                string key = Text(ref reader);
                Next(ref reader);
                o[key] = Value(ref reader, depth + 1);
            }
            if (o.ContainsKey("$ta")) return TypedArray(o);
            if (o.ContainsKey("$num")) return NonFinite(o);
            if (o.ContainsKey("__proto__")) throw new CodecError("The frame has a \"__proto__\" field.");
            return o;
        }

        private static JsonTokenType Next(ref Utf8JsonReader reader) =>
            reader.Read() ? reader.TokenType : throw new CodecError("The frame header is not valid JSON.");

        /// <summary>A JSON string as JSON.parse reads it (a lone surrogate escape is kept; the reader's own GetString refuses it).</summary>
        private static string Text(ref Utf8JsonReader reader)
        {
            ReadOnlySpan<byte> s = reader.ValueSpan;
            if (!reader.ValueIsEscaped) return Encoding.UTF8.GetString(s);
            var sb = new StringBuilder(s.Length);
            while (true)
            {
                int slash = s.IndexOf((byte)'\\');
                if (slash < 0) return sb.Append(Encoding.UTF8.GetString(s)).ToString();
                sb.Append(Encoding.UTF8.GetString(s[..slash]));
                byte c = s[slash + 1];
                if (c == 'u')
                {
                    sb.Append((char)ushort.Parse(s.Slice(slash + 2, 4), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture));
                    s = s[(slash + 6)..];
                    continue;
                }
                sb.Append(c switch { (byte)'b' => '\b', (byte)'t' => '\t', (byte)'n' => '\n', (byte)'f' => '\f', (byte)'r' => '\r', _ => (char)c });
                s = s[(slash + 2)..];
            }
        }

        private static double NonFinite(OrderedDictionary<string, object?> o) =>
            (o.Count == 1 ? o["$num"] as string : null) switch
            {
                "NaN" => double.NaN,
                "Infinity" => double.PositiveInfinity,
                "-Infinity" => double.NegativeInfinity,
                "-0" => -0.0,
                _ => throw new CodecError("The frame has a malformed number."),
            };

        private object TypedArray(OrderedDictionary<string, object?> o)
        {
            if (++_arrays > maxArrays) throw new CodecError($"The frame has more than {maxArrays} typed arrays.");
            int size = o["$ta"] is string tag
                ? tag switch { "f32" or "i32" or "u32" => 4, "f64" or "i64" or "u64" => 8, "i8" or "u8" or "u8c" => 1, "i16" or "u16" => 2, _ => 0 }
                : 0;
            if (o.Count != 3 || size == 0 || !Count(o, "o", out double offset) || !Count(o, "n", out double n))
                throw new CodecError("The frame has a malformed typed array.");
            double bytes = n * size;
            if (offset % 8 != 0 || offset + bytes > _bodyLength || bytes > _budget)
                throw new CodecError("A typed array of the frame lies outside its body.");
            int at = FsConv.ToInt32(offset), length = FsConv.ToInt32(n), count = FsConv.ToInt32(bytes);
            _budget -= count;
            if (count > 0) _ranges.Add((at, (long)at + count));
            Array data = (string)o["$ta"]! switch
            {
                "f32" => new float[length],
                "f64" => new double[length],
                "i8" => new sbyte[length],
                "u8" or "u8c" => new byte[length],
                "i16" => new short[length],
                "u16" => new ushort[length],
                "i32" => new int[length],
                "u32" => new uint[length],
                "i64" => new long[length],
                _ => new ulong[length],
            };
            Buffer.BlockCopy(frame, bodyStart + at, data, 0, count);
            return (string)o["$ta"]! == "u8c" ? new ClampedBytes((byte[])data) : data;
        }

        /// <summary>A safe integer, zero or more.</summary>
        private static bool Count(OrderedDictionary<string, object?> o, string key, out double value)
        {
            value = 0;
            if (!o.TryGetValue(key, out object? v) || v is not double d || !(d >= 0) || d > 9007199254740991 || d != Math.Floor(d)) return false;
            value = d;
            return true;
        }

        /// <summary>Two arrays that share a byte are not a frame an encoder made.</summary>
        public void CheckRanges()
        {
            _ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
            for (int i = 1; i < _ranges.Count; i++)
                if (_ranges[i].Start < _ranges[i - 1].End) throw new CodecError("Two typed arrays of the frame share bytes.");
        }
    }
}
