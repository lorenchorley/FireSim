// src/scenario/build.ts: builds the scenario data of a place, its weather and its layers.
using System.Diagnostics;

namespace Fs.Scenario;

public static partial class Build
{
    /// <summary>Date.now() of the build (epoch ms). A test or a comparison run can fix it.</summary>
    public static Func<double> Clock { get; set; } = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>performance.now() (ms since an arbitrary origin), for durations only.</summary>
    public static Func<double> Stopclock { get; set; } = () => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    internal static double Now() => Clock();

    internal static double PerfNow() => Stopclock();
}
