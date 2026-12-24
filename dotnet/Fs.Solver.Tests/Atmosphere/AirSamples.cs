// The recorded samples the air tests replay.
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.AirArea;

static class AirSamples
{
    public static IEnumerable<object[]> Scenarios =>
        new[] { "katoomba3-fast", "katoomba3-standard", "katoomba3-fast-noembers", "katoomba3-standard-noembers", "katoomba3-standard-4h", "katoomba6-fast-4h", "warrumbungles6-fast-4h" }
            .Select(s => new object[] { s });

    /// <summary>The raw frames of a probe in a scenario; inconclusive without the full recording or without a frame.</summary>
    public static List<RawFrame> Frames(string scenario, string probe)
    {
        ProbeSet set = ProbeSet.Open(scenario);
        if (!set.Full) Assert.Inconclusive("Raw frames need FIX.");
        List<RawFrame> frames = [.. set.RawFrames(probe)];
        if (frames.Count == 0) Assert.Inconclusive($"{scenario} has no raw frame of {probe}.");
        return frames;
    }

    /// <summary>The atmosphere grid of the scenario, as the TypeScript built it.</summary>
    public static AtmosGrid Grid(string scenario) => Codec.Bind<AtmosGrid>(Frames(scenario, "A12/buildAtmosGrid")[0].Result);

    public static double Number(object? v) => (double)v!;
}
