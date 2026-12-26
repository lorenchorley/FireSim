// The words of the speed test: what the row says in each state, the status line and why the button is off. From
// src/ui/speedTestModel.ts. One sentence differs: it says that the .NET kernels are what is measured.
using System.Globalization;

namespace Fs.App;

public enum SpeedTestState { Idle, Running, Blocked }

/// <summary>What the screen knows about the test.</summary>
public sealed record SpeedTestFacts(SpeedTestState State, SpeedTestResult? Last, string? Reason = null);

public static class SpeedTestModel
{
    public const string SPEED_TEST_LABEL = "Run the speed test";
    public const string SPEED_TEST_IDLE = "Not run yet. Takes about 2 seconds.";
    public const string SPEED_TEST_RUNNING = "Testing, about 2 seconds.";

    /// <summary>Why the button is off.</summary>
    public static class SPEED_TEST_BLOCKED
    {
        public const string Playing = "Pause first so the test is fair.";
        public const string Computing = "The simulation is still computing. Try again in a moment so the test is fair.";
        public const string Hidden = "The app is in the background, so the test would not be fair.";
    }

    public static string SPEED_TEST_FAILED => $"This {ThisDevice.Noun} cannot run the test here.";
    public const string SPEED_TEST_STOPPED = "The test was stopped. Run it again when you are ready.";
    private const string CAVEAT = "One short test of the .NET kernels on one thread: heat and other apps change it, so run it twice. It does not predict a run; the simulation's own measured speed is the better number once a run exists.";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static bool Ok(double v) => double.IsFinite(v) && v > 0;

    /// <summary>Three figures: 25.1, 3.8, 120.</summary>
    private static string Figures(double v)
    {
        if (v >= 100) return v.ToString("F0", Inv);
        if (v >= 10) return v.ToString("F1", Inv);
        var s = v.ToString("F2", Inv);
        return s.Length >= 3 && s[^1] == '0' && s[^3] == '.' ? s[..^1] : s;
    }

    /// <summary>1: slower than the build machine, -1: faster, 0: about the same (within 5 %).</summary>
    private static int Way(double ratio) => ratio > 1.05 ? 1 : ratio < 1 / 1.05 ? -1 : 0;

    public static string RatioWords(double ratio, bool machine = true)
    {
        if (!Ok(ratio)) return "not compared with the build machine";
        var than = machine ? " than the build machine" : "";
        var w = Way(ratio);
        if (w > 0) return $"about {Figures(ratio)} times slower{than}";
        if (w < 0) return $"about {Figures(1 / ratio)} times faster{than}";
        return machine ? "about as fast as the build machine" : "about as fast";
    }

    /// <summary>"14:05" in the phone's own time (tzOffsetMin east of UTC).</summary>
    private static string Clock(double ms, double tzOffsetMin) =>
        double.IsFinite(ms) ? DateTimeOffset.FromUnixTimeMilliseconds((long)(ms + tzOffsetMin * 60_000)).UtcDateTime.ToString("HH':'mm", Inv) : "a moment ago";

    public static string SpeedTestResultWords(SpeedTestResult r, double tzOffsetMin = 0)
    {
        if (!Ok(r.StencilMcellsPerS) || !Ok(r.CopyGBps)) return $"The test gave no usable numbers. {CAVEAT}";
        var sameWay = Ok(r.RatioStencil) && Ok(r.RatioCopy) && Way(r.RatioStencil) == Way(r.RatioCopy) && Way(r.RatioCopy) != 0;
        return $"Air kernel {Figures(r.StencilMcellsPerS)} million cell updates a second ({RatioWords(r.RatioStencil)}). Memory copy {Figures(r.CopyGBps)} GB a second ({RatioWords(r.RatioCopy, !sameWay)}). Test version {r.Version}, {Clock(r.At, tzOffsetMin)}. {CAVEAT}";
    }

    public static string SpeedTestRowValue(SpeedTestFacts f, double tzOffsetMin = 0)
    {
        if (f.State == SpeedTestState.Running) return SPEED_TEST_RUNNING;
        return f.Last is { } last ? SpeedTestResultWords(last, tzOffsetMin) : SPEED_TEST_IDLE;
    }

    /// <summary>The polite status line under the button.</summary>
    public static string SpeedTestStatus(SpeedTestFacts f)
    {
        if (f.State == SpeedTestState.Running) return SPEED_TEST_RUNNING;
        if (f.State == SpeedTestState.Blocked) return f.Reason ?? SPEED_TEST_BLOCKED.Playing;
        if (f.Last is not { } last) return "";
        return $"Done{(Ok(last.RatioStencil) ? $": {RatioWords(last.RatioStencil)} on the air kernel" : "")}.";
    }
}
