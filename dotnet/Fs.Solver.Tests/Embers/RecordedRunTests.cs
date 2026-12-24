// The first 120 s of the recorded runs: the ember model is built as src/sim/simulation.ts builds it and takes the recorded
// fire, fuel, wind, turbulence and landing answers. Its state, its calls and its draws are compared bit for bit.
// The environment holds live buffers of the simulation (ridge wind, separation), so their content at each step is taken
// from the fire-side tape and from the fire aux data, as the TypeScript model reads it.
using System.Runtime.InteropServices;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver.Tests.Embers;

using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class RecordedRunTests
{
    private const uint Seed = 13;
    private const int Steps = 12;

    private static uint DrawsSince(uint s0, uint s1)
    {
        // The state grows by a constant per draw, so the count is the difference times the inverse of the constant.
        uint inverse = 1;
        for (int q = 0; q < 5; q++) inverse = unchecked(inverse * (2 - 0x6d2b79f5u * inverse));
        return unchecked((s1 - s0) * inverse);
    }

    /// <summary>The hash of steps.json: FNV-1a 32 chained over the live part of every particle array.</summary>
    private static string ParticleHash(OrderedDictionary<string, object?> state)
    {
        uint h = 0x811c9dc5;
        foreach (object? a in ((OrderedDictionary<string, object?>)state["particles"]!).Values)
        {
            var array = (Array)a!;
            var bytes = new byte[Buffer.ByteLength(array)];
            Buffer.BlockCopy(array, 0, bytes, 0, bytes.Length);
            foreach (byte b in bytes) h = unchecked((h ^ b) * 16777619u);
        }
        return h.ToString("x8");
    }

    private static double Number(object? tree, params string[] keys) => (double)RecordedFrames.At(tree, keys)!;

    private static string? Replay(string scenario, int maxEmbers, QualityTier tier)
    {
        string folder = RecordedFrames.Folder(scenario);
        string Raw(string name) => Path.Combine(folder, "raw", name + ".bin");
        var init = RecordedFrames.Frame(Path.Combine(folder, "..", "init.bin"));
        var terrain = Codec.Bind<Terrain>(RecordedFrames.At(init, "scenario", "terrain"));
        var steps = (List<object?>)RecordedFrames.At(RecordedFrames.Json(Path.Combine(folder, "steps.json")), "steps")!;
        var air = RecordedFrames.Json(Path.Combine(folder, "air-tape.json"));
        var landings = (List<object?>)RecordedFrames.At(air, "landing", "w0")!;
        var ignitions = (List<object?>)RecordedFrames.At(air, "ignite", "w0")!;
        var airSteps = ((List<object?>)RecordedFrames.At(air, "steps")!).ToDictionary(e => Number(e, "k"));
        using var blobs = File.OpenRead(Path.Combine(folder, "blobs.bin"));
        void FillFromTape(object? entry, float[] into)
        {
            blobs.Seek((long)Number(entry, "blob", "o"), SeekOrigin.Begin);
            blobs.ReadExactly(MemoryMarshal.AsBytes(into.AsSpan()));
        }
        double[] windLog = RecordedFrames.Doubles(Path.Combine(folder, "ember-wind-w0.f64"));
        double[] turbLog = RecordedFrames.Doubles(Path.Combine(folder, "ember-turb-w0.f64"));
        int windAt = 0, turbAt = 0, landingAt = 0, igniteAt = 0;
        string? fault = null;

        bool Same(double x, double y) => BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y);

        void Sample(double[] log, ref int at, string name, double x, double y, double z, float[] @out)
        {
            int o = 6 * at;
            if (o + 6 > log.Length)
            {
                fault ??= $"{name} call {at} is past the end of the recording";
                return;
            }
            if (!Same(log[o], x) || !Same(log[o + 1], y) || !Same(log[o + 2], z))
                fault ??= $"{name} call {at}: recorded ({log[o]:R}, {log[o + 1]:R}, {log[o + 2]:R}), asked ({x:R}, {y:R}, {z:R})";
            for (int c = 0; c < 3; c++) @out[c] = (float)log[o + 3 + c];
            at++;
        }

        WindFn wind = (x, y, z, @out) => Sample(windLog, ref windAt, "wind", x, y, z, @out);
        TurbFn turb = (x, y, z, @out) => Sample(turbLog, ref turbAt, "turb", x, y, z, @out);
        LandingFn landing = (x, y) =>
        {
            var record = RecordedFrames.At(landings[landingAt], "r");
            if (!Same(Number(landings[landingAt], "x"), x) || !Same(Number(landings[landingAt], "y"), y))
                fault ??= $"landing call {landingAt}: asked ({x:R}, {y:R})";
            landingAt++;
            return Codec.Bind<LandingInfo>(record);
        };
        IgniteFn ignite = (x, y, travel, prov) =>
        {
            var got = new OrderedDictionary<string, object?>
            {
                ["x"] = x, ["y"] = y, ["travel"] = travel, ["prov"] = Codec.DecodeValue(Codec.EncodeValue(prov)),
            };
            fault ??= RecordedFrames.Diff(ignitions[igniteAt], got, $"ignite[{igniteAt}]");
            igniteAt++;
        };

        var rng = new Rng(Seed);
        EmberModel? model = null;
        int environments = 0;
        EmberEnvironment? live = null;
        EmberEnvironment Environment(string name) =>
            live = Codec.Bind<EmberEnvironment>(RecordedFrames.At(RecordedFrames.Frame(Raw("A10_EmberModel.setEnvironment-" + name)), "before", "args", "0"));

        for (int k = 0; k < Steps; k++)
        {
            var frame = RecordedFrames.Frame(Raw("A10_EmberModel.emit-w0-" + k));
            var args = (List<object?>)RecordedFrames.At(frame, "before", "args")!;
            var fire = Codec.Bind<FireField>(args[0]);
            var fuel = Codec.Bind<FuelMap>(args[1]);
            var burning = (int[])args[2]!;
            double dt = (double)args[3]!;
            double t = (double)args[4]!;
            var aux = Codec.Bind<FireAux>(args[5]);
            if (model == null)
            {
                model = new EmberModel(terrain, fuel, new EmberModelOptions { MaxEmbers = maxEmbers, Tier = tier, Loft = EmberLoft.Briggs }, rng);
                model.SetEnvironment(Environment("init-0"));
            }
            FillFromTape(RecordedFrames.At(airSteps[Number(steps[k], "k")], "uRidge"), live!.URidge!);
            aux.Sep.CopyTo(live.Sep!, 0);
            if (RecordedFrames.Diff(RecordedFrames.At(frame, "before", "state"), RecordedFrames.State(model), "before") is { } before)
                return $"step {k}, before emit: {before}";
            model.Emit(fire, fuel, burning, dt, t, aux);
            if (RecordedFrames.Diff(RecordedFrames.At(frame, "after", "state"), RecordedFrames.State(model), "after") is { } after)
                return $"step {k}, after emit: {after}";
            model.Step(dt, wind, turb, landing, ignite);
            if (fault != null) return $"step {k}: {fault}";

            object? step = steps[k];
            uint draws = DrawsSince(Seed, rng.State);
            if (draws != Number(step, "draws", "embers")) return $"step {k}: {draws} draws, recorded {Number(step, "draws", "embers")}";
            if (model.Count != Number(step, "embers", "count")) return $"step {k}: {model.Count} particles, recorded {Number(step, "embers", "count")}";
            if (model.NAct != Number(step, "embers", "nAct")) return $"step {k}: {model.NAct} emitters, recorded {Number(step, "embers", "nAct")}";
            string hash = ParticleHash(RecordedFrames.State(model));
            if (hash != (string)RecordedFrames.At(step, "embers", "h")!) return $"step {k}: particle hash {hash}, recorded {RecordedFrames.At(step, "embers", "h")}";
            foreach (var (name, used) in new[] { ("wind", windAt), ("turb", turbAt), ("landing", landingAt), ("ignite", igniteAt) })
                if (used != Number(step, "emberLog", name, "1")) return $"step {k}: {used} {name} calls, recorded {Number(step, "emberLog", name, "1")}";

            // At each whole minute, after the step, the simulation gives the environment again and reads the statistics,
            // which counts the particles of each class into the state.
            if (Math.Floor((t + dt) / 60) > Math.Floor(t / 60))
            {
                model.SetEnvironment(Environment("w0-" + environments++));
                model.Stats();
            }
        }
        return null;
    }

    /// <summary>
    /// What:  twelve recorded steps of the ember model, with the state after every emission and step.
    /// Why:   a changed order of operations or draws makes embers land elsewhere, and no other test says so.
    /// ELI18: C# runs the first two minutes of a recorded fire. Each ember and each random number must be the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow("katoomba3-fast", 2000, QualityTier.Fast)]
    [DataRow("katoomba3-standard", 4000, QualityTier.Standard)]
    public void EmitAndStep_FirstTwoMinutesOfARecordedRun_GivesTheRecordedStateAndDraws(string scenario, int maxEmbers, QualityTier tier)
    {
        // Arrange
        RecordedFrames.Folder(scenario);

        // Act
        string? difference = Replay(scenario, maxEmbers, tier);

        // Assert
        Assert.IsNull(difference);
    }
}
