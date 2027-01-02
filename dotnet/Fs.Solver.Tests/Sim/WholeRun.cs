// One recorded scenario run again in C#, as dotnet/ts-export/export.ts runs it, and the comparison with its hashes.
using System.Globalization;
using System.Text.Json;
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Derived;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.SimRuns;

/// <summary>A run that stops at the first snapshot whose hash is not the recorded one.</summary>
internal static class WholeRun
{
    sealed class Differs(string message) : Exception(message);

    /// <summary>Null when every snapshot of the recording was met bit for bit, else what differed first.</summary>
    /// <param name="derived">Computes the derived fields too. Their layers must be there and hold something at the end; the recording does not have them, so they are taken out before the hash.</param>
    public static string? FirstDifference(string folder, int threads, DerivedOptions? derived = null)
    {
        var init = (ToWorker.Init)Codec.DecodeMessage(File.ReadAllBytes(Path.Combine(folder, "init.bin")));
        using JsonDocument meta = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "meta.json")));
        double runTo = meta.RootElement.GetProperty("runToS").GetDouble();
        var expected = JsonSerializer.Deserialize<Dictionary<string, uint>>(File.ReadAllText(Path.Combine(folder, "hashes.json")))!;
        var met = new HashSet<string>(StringComparer.Ordinal);
        float[] arrival = [];
        string[] extra = [.. new[] { derived?.Ash == true ? DerivedFields.AshLayer : "", derived?.LeafDrying == true ? DerivedFields.LeafLayer : "" }.Where(x => x != "")];
        var most = new Dictionary<string, float>();

        void OnSnapshot(SimSnapshot s)
        {
            if (s.Time > runTo + 1e-6) return;
            string key = s.Time.ToString("R", CultureInfo.InvariantCulture);
            if (!expected.TryGetValue(key, out uint want)) throw new Differs($"a snapshot at t = {key} that the recording does not have");
            foreach (string layer in extra)
            {
                if (!s.Layers!.TryGetValue(layer, out float[]? values)) throw new Differs($"no layer {layer} at t = {key}");
                most[layer] = values.Max();
                s.Layers.Remove(layer);
            }
            uint got = Hash.SnapshotHash(s);
            arrival = s.Fire.ArrivalTime;
            if (got != want)
            {
                string parts = string.Join(' ', Hash.SnapshotPartHashes(s).Select(p => $"{p.Key}={p.Value:x8}"));
                throw new Differs($"first different snapshot at t = {key} (after {met.Count} equal ones); parts: {parts}");
            }
            met.Add(key);
        }

        try
        {
            var sim = new Simulation(init.Scenario, new SimulationOptions
            {
                MinSnapshotWallMs = 0,
                HeadFire = HeadFireRule.AsInTypeScript,
                Threads = threads,
                Derived = derived,
                ExplainFactory = InsightEngine.Create,
                Hooks = new SimulationHooks { Snapshot = OnSnapshot },
            });
            OnSnapshot(sim.Snapshot());
            sim.SpinUp();
            sim.Advance(runTo);
            sim.EmitRunEnd();
        }
        catch (Differs d)
        {
            return d.Message;
        }
        foreach (string layer in extra)
            if (!(most[layer] > 0)) return $"the layer {layer} stayed empty: the run proves nothing about it";
        if (met.Count != expected.Count) return $"{met.Count} snapshots of {expected.Count} were made";

        byte[] bytes = File.ReadAllBytes(Path.Combine(folder, "arrival.f32"));
        for (int i = 0; i < arrival.Length; i++)
        {
            float want = BitConverter.ToSingle(bytes, i * 4);
            float got = float.IsFinite(arrival[i]) ? arrival[i] : -1f;
            if (BitConverter.SingleToInt32Bits(want) != BitConverter.SingleToInt32Bits(got)) return $"arrival time of cell {i}: {want} recorded, {got} now";
        }
        return null;
    }

    /// <summary>
    /// The folder of a run recorded apart from the shared set (FS_SIM_REC), or an inconclusive test without it. Made with
    /// <c>node dotnet/ts-export/run.mjs export NAME --to S --dir p-NAME-S --out $FS_SIM_REC</c>.
    /// </summary>
    public static string ExtraFolder(string name)
    {
        if (Environment.GetEnvironmentVariable("FS_SIM_REC") is not { Length: > 0 } root) Assert.Inconclusive("No extra recording: set FS_SIM_REC.");
        string folder = Path.Combine(Environment.GetEnvironmentVariable("FS_SIM_REC")!, "p-" + name);
        if (!Directory.Exists(folder)) Assert.Inconclusive($"No recording of {name}.");
        return folder;
    }

    /// <summary>The folder of a recorded scenario, or an inconclusive test without the recordings.</summary>
    public static string Folder(string scenario)
    {
        if (Samples.Fix is not { } fix) Assert.Inconclusive("No recordings: set FIX.");
        string folder = Path.Combine(Samples.Fix!, "p-" + scenario);
        if (!Directory.Exists(folder)) Assert.Inconclusive($"No recording of {scenario}.");
        return folder;
    }
}
