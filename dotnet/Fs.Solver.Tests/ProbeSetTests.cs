// The reader of the recorded samples (Probes/): checked against the recordings themselves, as reader.mjs --selftest does.
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class ProbeSetTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly string[] Areas = [.. Enumerable.Range(1, 17).Select(i => "A" + i)];

    /// <summary>
    /// What:  the arguments in every raw frame have the descriptors of their call record.
    /// Why:   a wrong hash, array kind or number in the comparer would pass or fail every area's proof wrongly.
    /// ELI18: The test reads each recorded call two times. The short form and the full form agree.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void Diff_RawFrameAgainstItsRecord_FindsNoDifference(string scenario)
    {
        // Arrange
        var set = ProbeSet.Open(scenario);
        if (!set.Full) Assert.Inconclusive("No full recording: set FIX.");

        // Act
        var differences = new List<string>();
        int frames = 0, values = 0;
        foreach (string probe in Areas.SelectMany(set.Probes))
        {
            foreach (CallRecord record in set.Calls(probe).Where(r => r.RawPath != null))
            {
                RawFrame frame = set.Raw(record);
                frames++;
                for (int k = 0; k < frame.Args.Count; k++)
                {
                    if (frame.Args[k] == null) continue;
                    values++;
                    if (Exact.Diff(record.Args[k], frame.Args[k]) is { } d) differences.Add($"{record} arg {k}: {d}");
                }
            }
        }

        // Assert
        TestContext.WriteLine($"{frames} raw frames, {values} arguments");
        Assert.IsGreaterThan(200, frames);
        Assert.IsEmpty(differences, $"{differences.Count} differences\n{string.Join('\n', differences.Take(8))}");
    }

    /// <summary>
    /// What:  without the full recording the records come from the committed goldens.
    /// Why:   on a machine without FIX the areas' scalar tests would silently compare nothing.
    /// ELI18: The test reads the small saved records when the large records are not there.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    public void Calls_FromTheGoldens_GiveTheFirstRecords()
    {
        // Arrange
        var set = ProbeSet.OpenGoldens("katoomba3-fast");

        // Act
        var records = set.Calls("A1/weatherAt", "w0");

        // Assert
        Assert.HasCount(2, records);
        Assert.IsNotEmpty(records[0].Args);
        Assert.IsNotNull(records[0].Result);
    }

    /// <summary>
    /// What:  a changed element is reported with its path and both values.
    /// Why:   a proof that only says "different" costs hours of search in an area.
    /// ELI18: The test changes one number. The message gives the position of the number.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    public void Diff_OneElementDiffers_ReportsItsPath()
    {
        // Arrange
        var expected = new OrderedDictionary<string, object?> { ["a"] = new List<object?> { 1.0, new float[] { 1, 2, 3 } } };
        var actual = new OrderedDictionary<string, object?> { ["a"] = new List<object?> { 1.0, new float[] { 1, 2, 4 } } };

        // Act
        string? difference = Exact.Diff(expected, actual);

        // Assert
        Assert.AreEqual("a[1][2]: expected 3, actual 4", difference);
    }

    /// <summary>
    /// What:  zero and minus zero are different values.
    /// Why:   the port must give the same bits; an equality with == would accept a wrong sign.
    /// ELI18: The test gives 0 and -0. The comparison says that they are not the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    public void Diff_MinusZeroForZero_IsADifference()
    {
        // Arrange
        double expected = 0.0, actual = -0.0;

        // Act
        string? difference = Exact.Diff(expected, actual);

        // Assert
        Assert.IsNotNull(difference);
    }

    private const ulong PositiveNaN = 0x7ff8000000000000, OtherNaN = 0xfff8000000000001;

    /// <summary>One typed array of kind f32 or f64 that holds a NaN of the given sign and then <paramref name="last"/>.</summary>
    private static Array NaNAnd(string kind, bool negative, double last)
    {
        if (kind == "f32") return new[] { BitConverter.UInt32BitsToSingle(negative ? 0xffc00000u : 0x7fc00000u), (float)last };
        return new[] { BitConverter.UInt64BitsToDouble(negative ? 0xfff8000000000000UL : PositiveNaN), last };
    }

    /// <summary>The record of an array as the recorder writes it: kind, length and hash of the bytes.</summary>
    private static OrderedDictionary<string, object?> Descriptor(string tag, string kind, Array recorded) =>
        new() { [tag] = kind, ["n"] = (double)recorded.Length, ["h"] = Exact.Hash(recorded) };

    /// <summary>
    /// What:  two NaN numbers with different bits are equal.
    /// Why:   .NET makes a NaN with the sign bit set; a proof would report a difference that JavaScript cannot see.
    /// ELI18: Two "not a number" values are the same, also when their bits are not the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    public void Diff_NaNNumbersWithOtherBits_FindsNoDifference()
    {
        // Arrange
        double expected = BitConverter.UInt64BitsToDouble(PositiveNaN), actual = BitConverter.UInt64BitsToDouble(OtherNaN);

        // Act
        string? difference = Exact.Diff(expected, actual);

        // Assert
        Assert.IsNull(difference);
    }

    /// <summary>
    /// What:  NaN elements of typed arrays with different bits are equal.
    /// Why:   every grid with a "no data" cell would differ from its TypeScript recording.
    /// ELI18: In two lists of numbers, "not a number" is the same as "not a number".
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    [DataRow("f32")]
    [DataRow("f64")]
    public void Diff_NaNElementsWithOtherBits_FindsNoDifference(string kind)
    {
        // Arrange
        Array expected = NaNAnd(kind, false, 1), actual = NaNAnd(kind, true, 1);

        // Act
        string? difference = Exact.Diff(expected, actual);

        // Assert
        Assert.IsNull(difference);
    }

    /// <summary>
    /// What:  an array with NaNs matches a recorded hash whose NaNs had the other sign.
    /// Why:   call records hold hashes only; the sign of a NaN would fail a correct port.
    /// ELI18: The saved short form of a list agrees, also when the sign of "not a number" is different.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    [DataRow("$ta", "f32", false)]
    [DataRow("$ta", "f32", true)]
    [DataRow("$ta", "f64", false)]
    [DataRow("$ta", "f64", true)]
    [DataRow("$arr", "f64", false)]
    [DataRow("$arr", "f64", true)]
    public void Diff_NaNOfOtherSignAgainstAHash_FindsNoDifference(string tag, string kind, bool recordedNegative)
    {
        // Arrange
        var expected = Descriptor(tag, kind, NaNAnd(kind, recordedNegative, 1));
        Array typed = NaNAnd(kind, !recordedNegative, 1);
        object actual = tag == "$arr" ? ((double[])typed).Select(v => (object?)v).ToList() : typed;

        // Act
        string? difference = Exact.Diff(expected, actual);

        // Assert
        Assert.IsNull(difference);
    }

    /// <summary>
    /// What:  -0 in a typed array is not 0.
    /// Why:   the rule that joins all NaNs must not join the two zeros: their signs change later results.
    /// ELI18: In two lists of numbers, zero and minus zero are not the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    [DataRow("f32")]
    [DataRow("f64")]
    public void Diff_MinusZeroElementForZero_IsADifference(string kind)
    {
        // Arrange
        Array expected = NaNAnd(kind, false, 0.0), actual = NaNAnd(kind, false, -0.0);

        // Act
        string? difference = Exact.Diff(expected, actual);

        // Assert
        Assert.AreEqual("(value)[1]: expected 0, actual -0", difference);
    }

    /// <summary>
    /// What:  -0 does not match the recorded hash of 0, also in an array with a NaN.
    /// Why:   the second try with other NaN bits must not hide a wrong sign of zero.
    /// ELI18: The saved short form of a list with zero does not agree with minus zero.
    /// </summary>
    [TestMethod]
    [TestCategory("Probes")]
    [DataRow("f32")]
    [DataRow("f64")]
    public void Diff_MinusZeroAgainstAHashOfZero_IsADifference(string kind)
    {
        // Arrange
        var expected = Descriptor("$ta", kind, NaNAnd(kind, false, 0.0));
        Array actual = NaNAnd(kind, true, -0.0);

        // Act
        string? difference = Exact.Diff(expected, actual);

        // Assert
        Assert.IsNotNull(difference);
    }
}
