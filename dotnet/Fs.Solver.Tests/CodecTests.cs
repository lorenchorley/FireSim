// The codec of the link (src/sim/remote/codec.ts): byte-identical round trips of frames made by the TypeScript, and the
// refusals that codec.test.ts checks. The random-number text goes with it (JsText).
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class CodecTests
{
    public TestContext TestContext { get; set; } = null!;

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    /// <summary>A frame built by hand: the header text as given and a body.</summary>
    private static byte[] Frame(string header, byte[]? body = null, uint? declaredLength = null)
    {
        byte[] h = Encoding.UTF8.GetBytes(header);
        int start = (4 + h.Length + 7) / 8 * 8;
        var @out = new byte[start + (body?.Length ?? 0)];
        BinaryPrimitives.WriteUInt32LittleEndian(@out, declaredLength ?? (uint)h.Length);
        h.CopyTo(@out, 4);
        body?.CopyTo(@out, start);
        return @out;
    }

    /// <summary>Null when equal, else the first differing byte with the header text around it.</summary>
    private static string? FrameDiff(byte[] expected, byte[] actual)
    {
        int n = Math.Min(expected.Length, actual.Length);
        for (int i = 0; i < n; i++)
        {
            if (expected[i] == actual[i]) continue;
            int from = Math.Max(4, i - 80);
            return $"first difference at byte {i} of {expected.Length}: TypeScript …{Text(expected[from..Math.Min(expected.Length, i + 40)])}… C# …{Text(actual[from..Math.Min(actual.Length, i + 40)])}…";
        }
        return expected.Length == actual.Length ? null : $"length {actual.Length}, TypeScript {expected.Length}";
    }

    private static List<byte[]> Messages() =>
        [.. Text(Samples.Bytes(Path.Combine(Samples.Frames, "messages.txt.gz"))).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Convert.FromBase64String)];

    /// <summary>
    /// What:  each committed TypeScript frame of a protocol message is decoded to its classes and encoded again.
    /// Why:   a renamed, reordered or dropped field would break the link with the TypeScript without any error.
    /// ELI18: C# reads a message that TypeScript wrote and writes it again. The two files have the same bytes.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeMessage_CommittedFrames_ReencodeToTheSameBytes()
    {
        // Arrange
        var frames = Messages();
        frames.Add(Samples.Bytes(Path.Combine(Samples.Frames, "init.bin.gz")));
        frames.Add(Samples.Bytes(Path.Combine(Samples.Frames, "snap.bin.gz")));

        // Act
        var differences = frames.Select((f, i) => FrameDiff(f, Codec.EncodeMessage(Codec.DecodeMessage(f))) is { } d ? $"frame {i}: {d}" : null).Where(d => d != null).ToList();

        // Assert
        Assert.AreEqual(25, frames.Count);
        Assert.IsEmpty(differences, string.Join('\n', differences));
    }

    /// <summary>
    /// What:  every recorded init.bin and snap-*.bin (FIX and its snaps/) is decoded to its classes and encoded again.
    /// Why:   only real scenarios carry every field, among them the data-set records and the engine card.
    /// ELI18: C# reads the large files that TypeScript recorded and writes them again. The bytes do not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeMessage_RecordedInitAndSnapshots_ReencodeToTheSameBytes()
    {
        // Arrange
        var files = Samples.Recorded("init.bin").Concat(Samples.Recorded("snap-*.bin")).ToList();
        if (files.Count == 0) Assert.Inconclusive("No recordings: set FIX.");

        // Act
        var differences = new List<string>();
        foreach (string file in files)
        {
            byte[] bytes = File.ReadAllBytes(file);
            if (FrameDiff(bytes, Codec.EncodeMessage(Codec.DecodeMessage(bytes))) is { } d) differences.Add($"{file}: {d}");
        }

        // Assert
        TestContext.WriteLine($"{files.Count(f => f.EndsWith("init.bin"))} init.bin and {files.Count(f => !f.EndsWith("init.bin"))} snapshots compared");
        Assert.IsEmpty(differences, string.Join('\n', differences.Take(5)));
    }

    /// <summary>
    /// What:  every recorded raw probe frame is decoded to a tree and encoded again.
    /// Why:   the probe frames are how each area is proven; a value the codec reads wrongly would blame the wrong port.
    /// ELI18: C# reads each recorded call and writes it again. The bytes do not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_RecordedProbeFrames_ReencodeToTheSameBytes()
    {
        // Arrange
        var files = Samples.Recorded("*.bin").Where(f => f.Replace('\\', '/').Contains("/probes/raw/")).ToList();
        if (files.Count == 0) Assert.Inconclusive("No recordings: set FIX.");

        // Act
        var differences = new List<string>();
        foreach (string file in files)
        {
            byte[] bytes = File.ReadAllBytes(file);
            if (FrameDiff(bytes, Codec.EncodeValue(Codec.DecodeValue(bytes))) is { } d) differences.Add($"{file}: {d}");
        }

        // Assert
        TestContext.WriteLine($"{files.Count} raw frames compared");
        Assert.IsEmpty(differences, string.Join('\n', differences.Take(5)));
    }

    /// <summary>
    /// What:  a TypeScript frame with every array kind, the numbers JSON cannot carry and unusual strings round trips.
    /// Why:   no real frame has all the kinds, -0, a lone surrogate or integer-like keys.
    /// ELI18: C# reads a file with all the difficult values and writes the same bytes.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_FrameOfEveryKind_ReencodesToTheSameBytes()
    {
        // Arrange
        byte[] frame = Samples.Bytes(Path.Combine(Samples.Frames, "kinds.bin.gz"));

        // Act
        byte[] again = Codec.EncodeValue(Codec.DecodeValue(frame));

        // Assert
        Assert.IsNull(FrameDiff(frame, again));
    }

    private static OrderedDictionary<string, object?> Kinds() =>
        (OrderedDictionary<string, object?>)Codec.DecodeValue(Samples.Bytes(Path.Combine(Samples.Frames, "kinds.bin.gz")))!;

    /// <summary>
    /// What:  each typed array is decoded to the CLR array of its element type.
    /// Why:   a round trip alone would not see an array read as the wrong element type.
    /// ELI18: C# reads each list of numbers with the correct type.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    [DataRow("i8", typeof(sbyte[]))]
    [DataRow("u8", typeof(byte[]))]
    [DataRow("u8c", typeof(ClampedBytes))]
    [DataRow("u32", typeof(uint[]))]
    public void DecodeValue_TypedArray_HasItsElementType(string field, Type expected)
    {
        // Arrange
        var frame = Kinds();

        // Act
        object? value = frame[field];

        // Assert
        Assert.AreEqual(expected, value!.GetType());
    }

    /// <summary>
    /// What:  the bits of a NaN in a typed array are kept.
    /// Why:   the frame would not encode back to the same bytes.
    /// ELI18: C# keeps each bit of a "not a number" in a list.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_NaNInATypedArray_KeepsItsBits()
    {
        // Arrange
        var frame = Kinds();

        // Act
        var nan = (float[])frame["nan"]!;

        // Assert
        Assert.AreEqual(0xffc12345u, BitConverter.SingleToUInt32Bits(nan[1]));
    }

    /// <summary>
    /// What:  NaN, -0 and the smallest number written in the header are decoded to those doubles.
    /// Why:   JSON cannot carry them; a plain reader would give null or 0.
    /// ELI18: C# reads the special numbers correctly.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    [DataRow(0, 0xfff8000000000000UL)]
    [DataRow(3, 0x8000000000000000UL)]
    [DataRow(6, 1UL)]
    public void DecodeValue_SpecialNumber_GivesTheDouble(int index, ulong bits)
    {
        // Arrange
        var frame = Kinds();

        // Act
        double value = (double)((List<object?>)frame["numbers"]!)[index]!;

        // Assert
        Exact.Same(BitConverter.UInt64BitsToDouble(bits), value, "numbers");
    }

    /// <summary>
    /// What:  a lone surrogate in a string is kept.
    /// Why:   a replaced letter would change the bytes of the header.
    /// ELI18: C# keeps a half letter as it is.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_LoneSurrogate_IsKept()
    {
        // Arrange
        var frame = Kinds();

        // Act
        var text = (string)frame["text"]!;

        // Assert
        StringAssert.Contains(text, "lone \ud800 surrogate \udc00");
    }

    /// <summary>
    /// What:  <c>JsText.Number</c> writes each recorded double as JavaScript's <c>String(n)</c> does.
    /// Why:   one digit of another layout changes the header bytes and the snapshot hash.
    /// ELI18: C# writes a number with the same letters as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void Number_RecordedDoubles_MatchesJavaScript()
    {
        // Arrange
        string[] lines = Text(Samples.Bytes(Path.Combine(Samples.Frames, "numbers.txt.gz"))).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        // Act
        var wrong = lines.Select(l => l.Split(' '))
            .Where(p => JsText.Number(BitConverter.UInt64BitsToDouble(ulong.Parse(p[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture))) != p[1])
            .Select(p => $"{p[0]} {p[1]}").ToList();

        // Assert
        Assert.IsGreaterThan(3000, lines.Length);
        Assert.IsEmpty(wrong, string.Join('\n', wrong.Take(10)));
    }

    /// <summary>
    /// What:  a frame has the header length, the JSON header and each array on a multiple of 8.
    /// Why:   the TypeScript decoder refuses another layout.
    /// ELI18: C# puts each part of the file at the correct position.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void EncodeValue_ThreeArrays_AlignsEachOnEightBytes()
    {
        // Arrange
        var value = new OrderedDictionary<string, object?> { ["type"] = "x", ["a"] = new byte[] { 1, 2, 3 }, ["b"] = new double[] { 1.5 }, ["c"] = new short[] { 4, 5 } };

        // Act
        byte[] frame = Codec.EncodeValue(value);

        // Assert
        int h = (int)BinaryPrimitives.ReadUInt32LittleEndian(frame);
        int bodyStart = (4 + h + 7) / 8 * 8;
        Assert.AreEqual(
            """{"type":"x","a":{"$ta":"u8","o":0,"n":3},"b":{"$ta":"f64","o":8,"n":1},"c":{"$ta":"i16","o":16,"n":2}}""",
            Text(frame[4..(4 + h)]));
        Assert.AreEqual(bodyStart + 20, frame.Length);
        Assert.AreEqual(1.5, BitConverter.ToDouble(frame, bodyStart + 8));
    }

    /// <summary>
    /// What:  the encoder refuses a value that the protocol cannot carry, and says where it is.
    /// Why:   a silently dropped value would give the other side a different scenario.
    /// ELI18: C# stops with an error for a value that the file cannot hold.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    [DataRow("a set", "HashSet")]
    [DataRow("a date", "DateTime")]
    [DataRow("a function", "a function at s.")]
    [DataRow("a plain dictionary", "Dictionary")]
    [DataRow("$ta", "the reserved key \"$ta\"")]
    [DataRow("__proto__", "the reserved key \"__proto__\"")]
    [DataRow("a cycle", "nested too deeply")]
    public void EncodeValue_ValueOutsideTheProtocol_Throws(string what, string message)
    {
        // Arrange
        var value = new OrderedDictionary<string, object?>();
        switch (what)
        {
            case "a set": value["s"] = new HashSet<int> { 1 }; break;
            case "a date": value["s"] = DateTime.UnixEpoch; break;
            case "a function": value["s"] = new Func<int>(() => 1); break;
            case "a plain dictionary": value["s"] = new Dictionary<string, int>(); break;
            case "a cycle": value["s"] = value; break;
            default: value[what] = 1.0; break;
        }

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.EncodeValue(value));

        // Assert
        StringAssert.Contains(error.Message, message);
    }

    /// <summary>
    /// What:  a typed array that is outside the body, misaligned, of an unknown kind or shared is refused.
    /// Why:   a damaged frame would give arrays with wrong content, or more memory than the frame holds.
    /// ELI18: C# refuses a file whose list of arrays is wrong.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    [DataRow("""{"a":{"$ta":"f32","o":0,"n":9}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":8,"n":7}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":4,"n":1}}""")]
    [DataRow("""{"a":{"$ta":"f16","o":0,"n":1}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":0,"n":-1}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":-8,"n":1}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":0.5,"n":1}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":0,"n":1e300}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":"0","n":1}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":0,"n":1,"extra":1}}""")]
    [DataRow("""{"a":{"$ta":"f32","o":0}}""")]
    [DataRow("""{"a":{"$ta":5,"o":0,"n":1}}""")]
    [DataRow("""{"a":{"$num":"nan"}}""")]
    [DataRow("""{"a":{"$num":"NaN","extra":1}}""")]
    [DataRow("""{"a":{"$num":5}}""")]
    [DataRow("""{"a":{"$ta":"u8","o":0,"n":8},"b":{"$ta":"u8","o":0,"n":8}}""")]
    [DataRow("""{"a":{"$ta":"f64","o":0,"n":2},"b":{"$ta":"f64","o":8,"n":1}}""")]
    [DataRow("""{"__proto__":{"polluted":1}}""")]
    [DataRow("""{"type":""")]
    [DataRow("""[1,2,""")]
    public void DecodeValue_DamagedHeader_Throws(string header)
    {
        // Arrange
        byte[] frame = Frame(header, new byte[32]);

        // Act
        Action decode = () => Codec.DecodeValue(frame);

        // Assert
        Assert.ThrowsExactly<CodecError>(decode);
    }

    /// <summary>A header of <paramref name="n"/> empty typed arrays.</summary>
    private static string Empties(int n) =>
        """{"type":"x","list":[""" + string.Join(',', Enumerable.Repeat("""{"$ta":"u8","o":0,"n":0}""", n)) + "]}";

    /// <summary>A message header of exactly that many bytes.</summary>
    private static string Padded(int bytes) => "{\"type\":\"x\",\"pad\":\"" + new string('a', bytes - 21) + "\"}";

    private static int ListLength(object? tree) => ((List<object?>)((OrderedDictionary<string, object?>)tree!)["list"]!).Count;

    /// <summary>
    /// What:  a frame of 4096 typed arrays is decoded.
    /// Why:   a lower limit would refuse a large snapshot.
    /// ELI18: C# reads a file that has the largest permitted number of lists.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_As4096TypedArrays_DecodesThemAll()
    {
        // Arrange
        byte[] frame = Frame(Empties(4096));

        // Act
        object? tree = Codec.DecodeValue(frame);

        // Assert
        Assert.AreEqual(4096, ListLength(tree));
    }

    /// <summary>
    /// What:  a frame of more than 4096 typed arrays is refused.
    /// Why:   a million empty arrays would cost the host about 1 GB.
    /// ELI18: C# refuses a file that has too many lists.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_MoreThan4096TypedArrays_Throws()
    {
        // Arrange
        byte[] frame = Frame(Empties(4097));

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(frame));

        // Assert
        StringAssert.Contains(error.Message, "more than 4096 typed arrays");
    }

    /// <summary>
    /// What:  a frame with as many typed arrays as the caller's limit is decoded.
    /// Why:   a host that sets its own limit would refuse a permitted message.
    /// ELI18: The host gives a maximum. C# accepts a file that has that number of lists.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_AsManyArraysAsTheGivenLimit_DecodesThemAll()
    {
        // Arrange
        byte[] frame = Frame(Empties(3));

        // Act
        object? tree = Codec.DecodeValue(frame, new DecodeLimits { MaxArrays = 3 });

        // Assert
        Assert.AreEqual(3, ListLength(tree));
    }

    /// <summary>
    /// What:  a frame with more typed arrays than the caller's limit is refused.
    /// Why:   the limit that a host sets for a phone would have no effect.
    /// ELI18: The host gives a maximum. C# refuses a file that has more lists.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_MoreArraysThanTheGivenLimit_Throws()
    {
        // Arrange
        byte[] frame = Frame(Empties(4));

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(frame, new DecodeLimits { MaxArrays = 3 }));

        // Assert
        StringAssert.Contains(error.Message, "more than 3 typed arrays");
    }

    /// <summary>
    /// What:  a header of exactly 8 MiB is decoded.
    /// Why:   a lower limit would refuse a large scenario.
    /// ELI18: C# accepts a text part of the largest permitted size.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_HeaderOf8MiB_IsDecoded()
    {
        // Arrange
        byte[] frame = Frame(Padded(8 * 1024 * 1024));

        // Act
        var tree = (OrderedDictionary<string, object?>)Codec.DecodeValue(frame)!;

        // Assert
        Assert.AreEqual("x", tree["type"]);
    }

    /// <summary>
    /// What:  a header of more than 8 MiB is refused for its size, before it is read.
    /// Why:   a hostile frame would exhaust the memory of the host while it is parsed.
    /// ELI18: C# refuses a text part that is too large. It does not read it first.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    [DataRow(true)]
    [DataRow(false)]
    public void DecodeValue_HeaderOver8MiB_Throws(bool json)
    {
        // Arrange
        byte[] frame = Frame(json ? Padded(8 * 1024 * 1024 + 1) : new string('x', 9 * 1024 * 1024));

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(frame));

        // Assert
        StringAssert.Contains(error.Message, "header is larger than 8388608 bytes");
    }

    /// <summary>
    /// What:  a header larger than the caller's limit is refused.
    /// Why:   the limit that a host sets for a phone would have no effect.
    /// ELI18: The host gives a maximum size. C# refuses a larger text part.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_HeaderOverTheGivenLimit_Throws()
    {
        // Arrange
        byte[] frame = Frame(Padded(1000));

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(frame, new DecodeLimits { MaxHeaderBytes = 999 }));

        // Assert
        StringAssert.Contains(error.Message, "larger than 999 bytes");
    }

    /// <summary>
    /// What:  a header nested far deeper than any message is refused with a CodecError.
    /// Why:   a stack overflow would end the host's process.
    /// ELI18: C# refuses a file with too many levels. It does not crash.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    [DataRow("[", "", "]")]
    [DataRow("{\"a\":", "1", "}")]
    public void DecodeValue_HeaderNestedTooDeep_Throws(string open, string middle, string close)
    {
        // Arrange
        const int depth = 50_000;
        byte[] frame = Frame(string.Concat(Enumerable.Repeat(open, depth)) + middle + string.Concat(Enumerable.Repeat(close, depth)));

        // Act
        Action decode = () => Codec.DecodeValue(frame);

        // Assert
        Assert.ThrowsExactly<CodecError>(decode);
    }

    /// <summary>
    /// What:  a header length larger than the frame is refused.
    /// Why:   the decoder would read outside the frame.
    /// ELI18: C# refuses a file that says it is longer than it is.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_HeaderLengthBeyondTheFrame_Throws()
    {
        // Arrange
        byte[] frame = Frame("{}", declaredLength: 4_000_000_000);

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(frame));

        // Assert
        StringAssert.Contains(error.Message, "shorter than its header");
    }

    /// <summary>
    /// What:  a header that is not UTF-8 is refused.
    /// Why:   a damaged text would become a message with replaced letters, without any error.
    /// ELI18: C# refuses a file whose text part has a wrong byte.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_HeaderNotUtf8_Throws()
    {
        // Arrange
        byte[] frame = Frame("""{"type":"x"}""");
        frame[13] = 0xff; // the letter x: with a replacement letter the header would still be valid JSON

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(frame));

        // Assert
        StringAssert.Contains(error.Message, "not valid JSON");
    }

    /// <summary>
    /// What:  a frame whose value has no message type is not a message.
    /// Why:   a host would act on a value that is no command, or fail with another error.
    /// ELI18: C# refuses a correct file that is not a message.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    [DataRow("""{"no":"type"}""")]
    [DataRow("""{"type":5}""")]
    [DataRow("[1,2]")]
    [DataRow("5")]
    public void DecodeMessage_ValueWithoutAType_Throws(string header)
    {
        // Arrange
        byte[] frame = Frame(header);

        // Act
        var error = Assert.ThrowsExactly<CodecError>(() => Codec.DecodeMessage(frame));

        // Assert
        StringAssert.Contains(error.Message, "not a message");
    }

    /// <summary>
    /// What:  every truncation and thousands of bit flips of a frame give a value or a CodecError.
    /// Why:   another exception would end the host's session, and a hang would freeze it.
    /// ELI18: C# reads damaged files. It never crashes.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeMessage_DamagedFrame_OnlyThrowsCodecError()
    {
        // Arrange
        byte[] good = Messages()[0];
        var random = new Random(12345);
        int errors = 0, values = 0;
        void Attempt(byte[] bytes)
        {
            try
            {
                Codec.DecodeMessage(bytes);
                values++;
            }
            catch (CodecError)
            {
                errors++;
            }
        }

        // Act
        for (int n = 0; n <= good.Length; n++) Attempt(good[..n]);
        for (int i = 0; i < 4000; i++)
        {
            byte[] f = [.. good];
            int flips = 1 + random.Next(6);
            for (int k = 0; k < flips; k++) f[random.Next(f.Length)] = (byte)random.Next(256);
            Attempt(f);
        }

        // Assert
        Assert.IsGreaterThan(100, errors);
        Assert.IsGreaterThan(0, values);
    }

    /// <summary>
    /// What:  a message built in C# keeps its values through a round trip.
    /// Why:   the host writes messages that no TypeScript frame covers.
    /// ELI18: C# writes a message, reads it and gets the same values.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void EncodeMessage_MessageBuiltInCSharp_DecodesToTheSameValues()
    {
        // Arrange
        var message = new ToWorker.SetOption { Key = SimOptionKey.Embers, Value = false };

        // Act
        var back = (ToWorker.SetOption)Codec.DecodeMessage(Codec.EncodeMessage(message));

        // Assert
        Assert.AreEqual(SimOptionKey.Embers, back.Key);
        Assert.AreEqual((SimOptionValue)false, back.Value);
    }
}
