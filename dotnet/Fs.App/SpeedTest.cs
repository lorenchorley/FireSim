// The speed test: about two seconds of the two frozen .NET kernels (Fs.Kernel.SpeedTest) off the screen's thread, shown
// against a reference measured by the same code on the build machine. From src/ui/speedTest.ts and the timer of
// src/ui/speedTestKernels.ts. It reads nothing of a run and only the debug statistics screen reads its result.
using System.Diagnostics;
using Fs.Kernel.SpeedTest;

namespace Fs.App;

/// <summary>The air stencil in million cell updates a second, the memory copy in GB a second, each as reference / measured (over 1 is slower).</summary>
public sealed record SpeedTestResult(int Version, double StencilMcellsPerS, double CopyGBps, double RatioStencil, double RatioCopy, double At);

public sealed record SpeedRaw(double StencilMcellsPerS, double CopyGBps);

/// <summary>Times one kernel: warm-up sweeps for warmMs, then timed sweeps for timeMs, each phase ended at a sweep boundary.</summary>
public sealed class KernelTimer(ISpeedKernel kernel, double warmMs = SpeedTest.WARM_MS, double timeMs = SpeedTest.TIME_MS)
{
    private enum Phase { Warm, Timed, Done }

    private Phase _phase = Phase.Warm;
    private int _part;
    private double _base; // ms of the current phase run before this call
    private int _count; // whole timed sweeps
    private double _timedMs;

    /// <summary>Runs until the kernel is timed (true) or until sliceMs has passed in this call, checked between parts (false).</summary>
    public bool Step(Func<double> now, double sliceMs = double.PositiveInfinity)
    {
        var sliceStart = now();
        var t0 = sliceStart;
        var before = _base;
        while (_phase != Phase.Done)
        {
            kernel.Part(_part);
            var t = now();
            var phaseMs = before + (t - t0);
            if (++_part == kernel.Parts)
            {
                _part = 0;
                kernel.End();
                if (_phase == Phase.Timed) _count++;
                if (phaseMs >= (_phase == Phase.Warm ? warmMs : timeMs))
                {
                    if (_phase == Phase.Timed)
                    {
                        _timedMs = phaseMs;
                        _phase = Phase.Done;
                        return true;
                    }

                    _phase = Phase.Timed;
                    t0 = t;
                    before = 0;
                }
            }

            if (t - sliceStart >= sliceMs)
            {
                _base = before + (t - t0);
                return false;
            }
        }

        return true;
    }

    /// <summary>The kernel's work a second (cell updates, or bytes), or 0 until it is timed.</summary>
    public double Rate() => _phase == Phase.Done && _timedMs > 0 ? _count * (double)kernel.Work / (_timedMs / 1000) : 0;
}

public static class SpeedTest
{
    /// <summary>The kernels are frozen: any edit to one bumps this, and the reference below is measured again.</summary>
    public const int SPEED_TEST_VERSION = 1;
    /// <summary>About how long a test takes (ms).</summary>
    public const double SPEED_TEST_BUDGET_MS = 2000;
    public const double WARM_MS = 200;
    public const double TIME_MS = 800;

    /// <summary>
    /// The same .NET code on the build machine: the median of 12 runs of <see cref="MeasureAll"/> (the best was 146 Mcells/s and
    /// 8.52 GB/s, the worst 139 and 4.77), in the shared .NET 11 container (6 CPUs, Core Ultra 7 255H, load average 4 to 7 from
    /// other work). Measure again with SPEEDTEST_REF=1 and the test MeasureAll_OnTheBuildMachine_PrintsTheReference.
    /// </summary>
    public static readonly SpeedRaw SPEED_TEST_REFERENCE = new(144, 7.87);
    /// <summary>When <see cref="SPEED_TEST_REFERENCE"/> was measured.</summary>
    public const string SPEED_TEST_REFERENCE_DATE = "2026-12-24";

    /// <summary>The cancellation token is looked at between slices of this many ms.</summary>
    private const double SliceMs = 8;

    /// <summary>Milliseconds of a monotonic clock.</summary>
    public static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>K1 then K2 to the end in one go (the job of the reference measurement).</summary>
    public static SpeedRaw MeasureAll(Func<double> now)
    {
        var k1 = new KernelTimer(new StencilKernel());
        k1.Step(now);
        var k2 = new KernelTimer(new CopyKernel());
        k2.Step(now);
        return new SpeedRaw(k1.Rate() / 1e6, k2.Rate() / 1e9);
    }

    public static SpeedTestResult ScoreSpeedTest(SpeedRaw raw, double at, SpeedRaw? reference = null)
    {
        var r = reference ?? SPEED_TEST_REFERENCE;
        static double Ratio(double reference, double measured) => measured > 0 && double.IsFinite(measured) ? reference / measured : double.NaN;
        return new SpeedTestResult(SPEED_TEST_VERSION, raw.StencilMcellsPerS, raw.CopyGBps, Ratio(r.StencilMcellsPerS, raw.StencilMcellsPerS), Ratio(r.CopyGBps, raw.CopyGBps), at);
    }

    /// <summary>Runs the test on a thread of the pool; the token stops it (OperationCanceledException, no result).</summary>
    public static async Task<SpeedTestResult> RunSpeedTest(CancellationToken cancel = default)
    {
        var raw = await Task.Run(() =>
        {
            double Timed(ISpeedKernel kernel)
            {
                var timer = new KernelTimer(kernel);
                do cancel.ThrowIfCancellationRequested();
                while (!timer.Step(Now, SliceMs));
                return timer.Rate();
            }

            var stencil = Timed(new StencilKernel());
            var copy = Timed(new CopyKernel());
            return new SpeedRaw(stencil / 1e6, copy / 1e9);
        }, cancel);
        return ScoreSpeedTest(raw, TimeProvider.System.GetUtcNow().ToUnixTimeMilliseconds());
    }
}
