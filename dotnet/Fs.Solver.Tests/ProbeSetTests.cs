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
}
