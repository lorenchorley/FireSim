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
    /// What:  every recorded init.bin and snap-*.bin (FIX and FS_SNAPS) is decoded to its classes and encoded again.
    /// Why:   only real scenarios carry every field, among them the data-set records and the engine card.
    /// ELI18: C# reads the large files that TypeScript recorded and writes them again. The bytes do not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeMessage_RecordedInitAndSnapshots_ReencodeToTheSameBytes()
    {
        // Arrange
        var files = Samples.Recorded("init.bin").Concat(Samples.Recorded("snap-*.bin")).ToList();
        if (files.Count == 0) Assert.Inconclusive("No recordings: set FIX (and FS_SNAPS).");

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

    /// <summary>
    /// What:  the decoded tree has the types and the bit patterns that TypeScript put in.
    /// Why:   a round trip alone would not see an array read as the wrong element type.
    /// ELI18: C# reads the values. Each value has the correct type and the correct bits.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_FrameOfEveryKind_GivesTypedArraysAndNumbers()
    {
        // Arrange
        byte[] frame = Samples.Bytes(Path.Combine(Samples.Frames, "kinds.bin.gz"));

        // Act
        var v = (OrderedDictionary<string, object?>)Codec.DecodeValue(frame)!;

        // Assert
        Assert.AreEqual(typeof(sbyte[]), v["i8"]!.GetType());
        Assert.AreEqual(typeof(byte[]), v["u8"]!.GetType());
        Assert.IsInstanceOfType<ClampedBytes>(v["u8c"]);
        Assert.AreEqual(typeof(uint[]), v["u32"]!.GetType());
        Assert.AreEqual(0xffc12345u, BitConverter.SingleToUInt32Bits(((float[])v["nan"]!)[1]));
        var numbers = (List<object?>)v["numbers"]!;
        Assert.IsTrue(double.IsNaN((double)numbers[0]!));
        Assert.IsTrue(double.IsNegative((double)numbers[3]!));
        Assert.AreEqual(double.Epsilon, (double)numbers[6]!);
        StringAssert.Contains((string)v["text"]!, "lone \ud800 surrogate \udc00");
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
    [DataRow("a set", "a HashSet`1 at s.")]
    [DataRow("a date", "a DateTime at s.")]
    [DataRow("a function", "a function at s.")]
    [DataRow("a plain dictionary", "a Dictionary at s.")]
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
        StringAssert.Contains(error.Message.Replace("Dictionary`2", "Dictionary"), message.TrimEnd('.').Replace("HashSet`1", "HashSet"));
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

        // Act, Assert
        Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(frame));
    }

    /// <summary>
    /// What:  the limits on the header size, the number of arrays and the nesting depth are enforced.
    /// Why:   a hostile frame would exhaust memory or the stack of the host.
    /// ELI18: C# refuses a file that is too large or too deep.
    /// </summary>
    [TestMethod]
    [TestCategory("Codec")]
    public void DecodeValue_BeyondALimit_Throws()
    {
        // Arrange
        string Empties(int n) => "[" + string.Join(',', Enumerable.Repeat("""{"$ta":"u8","o":0,"n":0}""", n)) + "]";
        byte[] tooManyArrays = Frame(Empties(4097));
        byte[] tooLong = Frame("\"" + new string('a', 8 * 1024 * 1024) + "\"");
        byte[] tooDeep = Frame(new string('[', 50000) + new string(']', 50000));
        byte[] shortFrame = Frame("{}", declaredLength: 4_000_000_000);

        // Act, Assert
        Assert.HasCount(4096, (List<object?>)Codec.DecodeValue(Frame(Empties(4096)))!);
        StringAssert.Contains(Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(tooManyArrays)).Message, "more than 4096 typed arrays");
        StringAssert.Contains(Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(tooLong)).Message, "larger than 8388608 bytes");
        Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(tooDeep));
        StringAssert.Contains(Assert.ThrowsExactly<CodecError>(() => Codec.DecodeValue(shortFrame)).Message, "shorter than its header");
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
