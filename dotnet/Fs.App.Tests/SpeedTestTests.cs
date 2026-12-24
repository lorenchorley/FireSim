// From src/ui/speedTest.test.ts and speedTest.deps.test.ts. The frozen kernels' own tests are in Fs.Kernel's project.
using System.Text.RegularExpressions;
using Fs.Kernel.SpeedTest;

namespace Fs.App.Tests;

[TestClass]
public sealed partial class SpeedTestTests
{
    /// <summary>A kernel that takes 1 ms of a fake clock per part and counts what it did.</summary>
    private sealed class Fake(int parts, long work, double[] clock) : ISpeedKernel
    {
        public int Done, Swept;
        public long Work => work;
        public int Parts => parts;
        public void Part(int p)
        {
            clock[0] += 1;
            Done++;
        }

        public void End() => Swept++;
        public ReadOnlySpan<float> Values => [];
        public uint Checksum() => 0;
    }

    /// <summary>
    /// What:  the timer warms, then times whole sweeps, and reports the work a second.
    /// Why:   the speed test would report a wrong speed.
    /// ELI18: The clock counts only complete rounds of work.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(20, 40, 15, 10, 0.04)]
    [DataRow(18, 18, 10, 5, 0.02)]
    public void Step_TwoPhases_CountsWholeSweepsOnly(double warm, double time, int swept, int timed, double seconds)
    {
        // Arrange
        var clock = new double[1];
        var kernel = new Fake(4, 100, clock);
        var timer = new KernelTimer(kernel, warm, time);

        // Act
        var done = timer.Step(() => clock[0]);

        // Assert
        Assert.AreEqual((true, swept, timed * 100 / seconds), (done, kernel.Swept, timer.Rate()));
    }

    /// <summary>
    /// What:  a timer run in slices gives the same answer and does not count the gaps.
    /// Why:   a test that was interrupted would look slower than it is.
    /// ELI18: The clock stops while the program waits.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public void Step_InSlices_IgnoresTheGapsBetweenThem()
    {
        // Arrange
        var clock = new double[1];
        var kernel = new Fake(4, 100, clock);
        var timer = new KernelTimer(kernel, 20, 40);
        var slices = 0;

        // Act
        while (!timer.Step(() => clock[0], 3) && slices < 100)
        {
            slices++;
            clock[0] += 1000;
        }

        // Assert
        Assert.AreEqual((true, 10 * 100 / 0.04, 60), (slices > 10, timer.Rate(), kernel.Done));
    }

    /// <summary>
    /// What:  a timed kernel is not run again.
    /// Why:   a second call would change the result or run for ever.
    /// ELI18: A finished measurement stays finished.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public void Step_AfterDone_DoesNothing()
    {
        // Arrange
        var clock = new double[1];
        var kernel = new Fake(2, 10, clock);
        var timer = new KernelTimer(kernel, 4, 4);
        timer.Step(() => clock[0]);
        var done = kernel.Done;

        // Act
        var again = timer.Step(() => clock[0], 1);

        // Assert
        Assert.AreEqual((true, done), (again, kernel.Done));
    }

    /// <summary>
    /// What:  the ratio is the reference over the measured number.
    /// Why:   the screen would say faster when the device is slower.
    /// ELI18: A number above 1 means this device is slower.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(25, 2, 4, 5)]
    [DataRow(200, 20, 0.5, 0.5)]
    public void ScoreSpeedTest_Raw_DividesTheReferenceByIt(double stencil, double copy, double ratioStencil, double ratioCopy)
    {
        // Arrange
        var reference = new SpeedRaw(100, 10);

        // Act
        var result = SpeedTest.ScoreSpeedTest(new SpeedRaw(stencil, copy), 1_700_000_000_000, reference);

        // Assert
        Assert.AreEqual(new SpeedTestResult(SpeedTest.SPEED_TEST_VERSION, stencil, copy, ratioStencil, ratioCopy, 1_700_000_000_000), result);
    }

    /// <summary>
    /// What:  a number that is not there gives no ratio.
    /// Why:   the screen would print "Infinity times slower".
    /// ELI18: Without a measurement there is no comparison.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(0.0)]
    [DataRow(double.NaN)]
    public void ScoreSpeedTest_NoNumber_GivesNaN(double measured)
    {
        // Arrange
        var raw = new SpeedRaw(measured, measured);

        // Act
        var result = SpeedTest.ScoreSpeedTest(raw, 0, new SpeedRaw(1, 1));

        // Assert
        Assert.IsTrue(double.IsNaN(result.RatioStencil) && double.IsNaN(result.RatioCopy));
    }

    /// <summary>
    /// What:  a real run takes about two seconds and gives positive numbers.
    /// Why:   the button would answer with nothing, or hang.
    /// ELI18: The program really measures the computer.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public async Task RunSpeedTest_RealKernels_TakesAboutTwoSecondsAndGivesNumbers()
    {
        // Arrange
        var start = SpeedTest.Now();

        // Act
        var result = await SpeedTest.RunSpeedTest();

        // Assert
        var took = SpeedTest.Now() - start;
        Assert.IsTrue(took > 1800 && took < 20_000 && result.StencilMcellsPerS > 0 && result.CopyGBps > 0, $"{took} ms, {result}");
    }

    /// <summary>
    /// What:  the token stops a test before it starts or half way, with no result.
    /// Why:   a closed screen would keep the processor busy.
    /// ELI18: The stop button of the measurement works.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(0)]
    [DataRow(150)]
    public async Task RunSpeedTest_Cancelled_ThrowsAndGivesNoResult(int afterMs)
    {
        // Arrange
        using var cancel = new CancellationTokenSource();
        if (afterMs == 0) cancel.Cancel();
        else cancel.CancelAfter(afterMs);
        var start = SpeedTest.Now();

        // Act
        Exception? stopped = null;
        try
        {
            await SpeedTest.RunSpeedTest(cancel.Token);
        }
        catch (OperationCanceledException e)
        {
            stopped = e;
        }

        // Assert
        Assert.IsTrue(stopped is not null && SpeedTest.Now() - start < 1500);
    }

    /// <summary>
    /// What:  measures the reference of SpeedTest.SPEED_TEST_REFERENCE: the median of 12 runs. Runs only with SPEEDTEST_REF=1.
    /// Why:   without it a new kernel version could not be compared with the build machine.
    /// ELI18: This measures the computer that builds the app. You run it by hand.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public void MeasureAll_OnTheBuildMachine_PrintsTheReference()
    {
        if (Environment.GetEnvironmentVariable("SPEEDTEST_REF") != "1") Assert.Inconclusive("Set SPEEDTEST_REF=1 to measure the reference.");

        // Arrange
        var runs = new List<SpeedRaw>();

        // Act
        for (var i = 0; i < 12; i++) runs.Add(SpeedTest.MeasureAll(SpeedTest.Now));
        var stencil = runs.Select(r => r.StencilMcellsPerS).Order().ToArray();
        var copy = runs.Select(r => r.CopyGBps).Order().ToArray();
        Console.WriteLine(FormattableString.Invariant($"SPEEDTEST stencil median {(stencil[5] + stencil[6]) / 2} best {stencil[11]} worst {stencil[0]}; copy median {(copy[5] + copy[6]) / 2} best {copy[11]} worst {copy[0]}"));

        // Assert
        Assert.IsTrue(stencil[0] > 0 && copy[0] > 0);
    }

    /// <summary>
    /// What:  the words of a result and of the status line, for slower, faster and equal.
    /// Why:   the screen would say the opposite of what was measured.
    /// ELI18: The words say if this device is slower or faster.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(3.2, true, "about 3.2 times slower than the build machine")]
    [DataRow(2.1, false, "about 2.1 times slower")]
    [DataRow(0.5, true, "about 2.0 times faster than the build machine")]
    [DataRow(1.02, true, "about as fast as the build machine")]
    [DataRow(0.97, false, "about as fast")]
    [DataRow(double.NaN, true, "not compared with the build machine")]
    public void RatioWords_Ratio_SaysTheDirection(double ratio, bool machine, string words)
    {
        // Arrange
        // the row gives the ratio and whether the build machine is named

        // Act
        var got = SpeedTestModel.RatioWords(ratio, machine);

        // Assert
        Assert.AreEqual(words, got);
    }

    [GeneratedRegex(@"//.*|@\*[\s\S]*?\*@|/\*[\s\S]*?\*/")]
    private static partial Regex Comments();

    [GeneratedRegex(@"\bSpeedTest(Model|Result|Facts|State|Kernels?)?\b\s*[.(]|\bSpeedTestResult\b|\bKernelTimer\b|Fs\.Kernel\.SpeedTest")]
    private static partial Regex Names();

    private static string App([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(here))!, "Fs.App");

    /// <summary>
    /// What:  only the statistics screen, its content and the test itself name the speed test.
    /// Why:   a speed measured on one device could change a tier choice or a result.
    /// ELI18: No other part of the program uses the speed measurement.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public void Sources_OutsideTheStatisticsScreen_NeverNameTheSpeedTest()
    {
        // Arrange
        string[] allowed = ["SpeedTest.cs", "SpeedTestModel.cs", "DebugStats.cs", "DebugStatsScreen.razor"];
        var files = Directory.EnumerateFiles(App(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .ToList();

        // Act
        var strays = files.Where(f => !allowed.Contains(Path.GetFileName(f)) && Names().IsMatch(Comments().Replace(File.ReadAllText(f), "")))
            .Select(Path.GetFileName).ToList();

        // Assert
        Assert.IsTrue(files.Count > 20 && strays.Count == 0, $"{files.Count} files; {string.Join(", ", strays)}");
    }
}
