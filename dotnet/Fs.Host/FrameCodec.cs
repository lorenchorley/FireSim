// What the host needs of the wire codec (src/sim/remote/codec.ts): check a frame as the decoder does (same limits, same
// error sentences), read its header, and encode the two small messages the host writes itself (pong, error).
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Fs.Host;

/// <summary>A frame that passed the checks. <see cref="Root"/> is the header tree, placeholders included.</summary>
internal sealed class Frame(JsonDocument header, ReadOnlyMemory<byte> body, string type) : IDisposable
{
    public JsonElement Root => header.RootElement;
    public ReadOnlyMemory<byte> Body => body;
    public string Type => type;
    public void Dispose()
    {
        header.Dispose();
        body = default;
    }
}

internal static class FrameCodec
{
    public const int MaxHeaderBytes = 8 * 1024 * 1024;
    public const int MaxArrays = 4096;
    private const int MaxDepth = 128;

    private static readonly Dictionary<string, int> Kinds = new(StringComparer.Ordinal)
    {
        ["f32"] = 4, ["f64"] = 8, ["i8"] = 1, ["u8"] = 1, ["u8c"] = 1, ["i16"] = 2, ["u16"] = 2, ["i32"] = 4, ["u32"] = 4, ["i64"] = 8, ["u64"] = 8,
    };

    private sealed class Refused(string message) : Exception(message);

    private sealed class Check(long bodyBytes)
    {
        private readonly long _length = bodyBytes;
        private long _budget = bodyBytes;
        private int _arrays;
        private readonly List<(long Start, long End)> _ranges = [];

        public void Walk(JsonElement v, int depth)
        {
            if (v.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array)) return;
            if (depth >= MaxDepth) throw new Refused("The frame is nested too deeply.");
            if (v.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in v.EnumerateArray()) Walk(item, depth + 1);
                return;
            }
            var o = Fields(v);
            if (o.ContainsKey("$ta")) TypedArray(o);
            else if (o.ContainsKey("$num")) Number(o);
            else if (o.ContainsKey("__proto__")) throw new Refused("The frame has a \"__proto__\" field.");
            else
                foreach (var field in o.Values) Walk(field, depth + 1);
        }

        public void CheckRanges()
        {
            _ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
            for (var i = 1; i < _ranges.Count; i++)
                if (_ranges[i].Start < _ranges[i - 1].End) throw new Refused("Two typed arrays of the frame share bytes.");
        }

        private static void Number(OrderedDictionary<string, JsonElement> o)
        {
            var s = o["$num"];
            if (o.Count != 1 || s.ValueKind != JsonValueKind.String || s.GetString() is not ("NaN" or "Infinity" or "-Infinity" or "-0"))
                throw new Refused("The frame has a malformed number.");
        }

        private void TypedArray(OrderedDictionary<string, JsonElement> o)
        {
            if (++_arrays > MaxArrays) throw new Refused($"The frame has more than {MaxArrays} typed arrays.");
            long offset = 0, n = 0;
            var size = 0;
            var ok = o.Count == 3 && o["$ta"].ValueKind == JsonValueKind.String && Kinds.TryGetValue(o["$ta"].GetString()!, out size)
                && o.TryGetValue("o", out var at) && SafeCount(at, out offset) && o.TryGetValue("n", out var count) && SafeCount(count, out n);
            if (!ok) throw new Refused("The frame has a malformed typed array.");
            var bytes = n * (double)size;
            if (offset % 8 != 0 || offset + bytes > _length || bytes > _budget) throw new Refused("A typed array of the frame lies outside its body.");
            _budget -= (long)bytes;
            if (bytes > 0) _ranges.Add((offset, offset + (long)bytes));
        }

        private static bool SafeCount(JsonElement e, out long value)
        {
            value = 0;
            if (e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out var d) || d < 0 || d > 9007199254740991 || Math.Floor(d) != d) return false;
            value = (long)d;
            return true;
        }
    }

    /// <summary>The fields of an object as JSON.parse keeps them: a repeated key has its last value.</summary>
    internal static OrderedDictionary<string, JsonElement> Fields(JsonElement o)
    {
        var fields = new OrderedDictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var p in o.EnumerateObject()) fields[p.Name] = p.Value;
        return fields;
    }

    /// <summary>Null and a sentence when the frame is not a well-formed message (decodeMessage of the TypeScript).</summary>
    public static Frame? Read(ReadOnlyMemory<byte> bytes, out string error)
    {
        error = "";
        if (bytes.Length < 4) return Fail("The frame is too short.", out error);
        var headerLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Span);
        if (4L + headerLength > bytes.Length) return Fail("The frame is shorter than its header says.", out error);
        if (headerLength > MaxHeaderBytes) return Fail($"The frame header is larger than {MaxHeaderBytes} bytes.", out error);
        JsonDocument? doc = null;
        try
        {
            var header = bytes.Slice(4, (int)headerLength);
            if (header.Span.StartsWith("\uFEFF"u8)) header = header[3..];
            if (!System.Text.Unicode.Utf8.IsValid(header.Span)) return Fail("The frame header is not valid JSON.", out error);
            doc = JsonDocument.Parse(header, new JsonDocumentOptions { MaxDepth = int.MaxValue });
        }
        catch (JsonException)
        {
            return Fail("The frame header is not valid JSON.", out error);
        }
        var bodyStart = (int)Math.Min(Align8(4L + headerLength), bytes.Length);
        var body = bytes[bodyStart..];
        try
        {
            var check = new Check(body.Length);
            check.Walk(doc.RootElement, 0);
            check.CheckRanges();
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Fields(root) is var fields && (fields.ContainsKey("$ta") || fields.ContainsKey("$num"))
                || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
            {
                doc.Dispose();
                return Fail("The frame is not a message.", out error);
            }
            return new Frame(doc, body, type.GetString()!);
        }
        catch (Refused e)
        {
            doc.Dispose();
            return Fail(e.Message, out error);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            doc.Dispose();
            return Fail("The frame could not be decoded.", out error);
        }
    }

    private static Frame? Fail(string message, out string error)
    {
        error = message;
        return null;
    }

    private static long Align8(long n) => (n + 7) / 8 * 8;

    public static byte[] Error(string message) => Encode(w =>
    {
        w.WriteString("type", "error");
        w.WriteString("message", message);
    }, []);

    /// <summary>The answer to a ping: the same <c>t</c>, whatever it was.</summary>
    public static byte[] Pong(Frame ping)
    {
        var body = new MemoryStream();
        return Encode(w =>
        {
            w.WriteString("type", "pong");
            if (!ping.Root.TryGetProperty("t", out var t)) return;
            w.WritePropertyName("t");
            Copy(w, t, ping.Body.Span, body);
        }, body);
    }

    private static void Copy(Utf8JsonWriter w, JsonElement v, ReadOnlySpan<byte> from, MemoryStream body)
    {
        switch (v.ValueKind)
        {
            case JsonValueKind.Number:
                var d = v.GetDouble();
                if (double.IsFinite(d) && !(d == 0 && double.IsNegative(d))) w.WriteRawValue(v.GetRawText());
                else
                {
                    w.WriteStartObject();
                    w.WriteString("$num", double.IsNaN(d) ? "NaN" : d == 0 ? "-0" : d > 0 ? "Infinity" : "-Infinity");
                    w.WriteEndObject();
                }
                return;
            case JsonValueKind.Array:
                w.WriteStartArray();
                foreach (var item in v.EnumerateArray()) Copy(w, item, from, body);
                w.WriteEndArray();
                return;
            case JsonValueKind.Object:
                var o = Fields(v);
                w.WriteStartObject();
                if (o.TryGetValue("$ta", out var kind))
                {
                    var offset = o["o"].GetInt64OrDouble();
                    var n = o["n"].GetInt64OrDouble();
                    while (body.Length % 8 != 0) body.WriteByte(0);
                    w.WriteString("$ta", kind.GetString());
                    w.WriteNumber("o", body.Length);
                    w.WriteNumber("n", n);
                    body.Write(from.Slice((int)offset, (int)(n * Kinds[kind.GetString()!])));
                }
                else
                    foreach (var field in o)
                    {
                        w.WritePropertyName(field.Key);
                        Copy(w, field.Value, from, body);
                    }
                w.WriteEndObject();
                return;
            default:
                v.WriteTo(w);
                return;
        }
    }

    internal static long GetInt64OrDouble(this JsonElement e) => e.TryGetInt64(out var i) ? i : (long)e.GetDouble();

    private static byte[] Encode(Action<Utf8JsonWriter> fields, MemoryStream body) => Encode(fields, () => body);

    private static byte[] Encode(Action<Utf8JsonWriter> fields, byte[] body) => Encode(fields, () => new MemoryStream(body));

    private static byte[] Encode(Action<Utf8JsonWriter> fields, Func<MemoryStream> body)
    {
        var header = new MemoryStream();
        using (var w = new Utf8JsonWriter(header, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            fields(w);
            w.WriteEndObject();
        }
        var tail = body().ToArray();
        var bodyStart = (int)Align8(4 + header.Length);
        var result = new byte[bodyStart + tail.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(result, (uint)header.Length);
        header.ToArray().CopyTo(result, 4);
        tail.CopyTo(result, bodyStart);
        return result;
    }
}
