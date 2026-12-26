// The messages an application gave to its solver, played again (dotnet/ts-export/replay/core.ts is the TypeScript side).
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class ReplayTests
{
    /// <summary>
    /// What:  the .NET solver on recorded messages, with the figures at 600, 1800 and 3600 s written to files.
    /// Why:   without it nobody can tell an engine difference from a difference of what the two applications ask of it.
    /// ELI18: The test gives the engine the same orders as the application. It writes down the burnt area and the fire times.
    /// </summary>
    [TestMethod]
    [TestCategory("Simulation")]
    public void Replay_RecordedMessages_WritesTheFigures()
    {
        // Arrange
        if (Environment.GetEnvironmentVariable("FS_REPLAY") is not { Length: > 0 } from) { Assert.Inconclusive("No recorded messages: set FS_REPLAY."); return; }
        string to = Environment.GetEnvironmentVariable("FS_REPLAY_OUT")!;
        // FS_REPLAY_RUNS: "name" or "name,seed=3,embers=off,nudge=windSpeed", one run each, separated by ';'.
        string[] runs = (Environment.GetEnvironmentVariable("FS_REPLAY_RUNS") ?? "net").Split(';', StringSplitOptions.RemoveEmptyEntries);
        int threads = int.Parse(Environment.GetEnvironmentVariable("FS_REPLAY_THREADS") ?? "4", CultureInfo.InvariantCulture);
        byte[][] frames = [.. Directory.GetFiles(from, "*.bin").Order(StringComparer.Ordinal).Select(File.ReadAllBytes)];

        // Act
        foreach (string run in runs)
        {
            string[] parts = run.Split(',');
            string name = parts[0];
            var changes = parts.Skip(1).Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
            var figures = Play(frames, changes, threads);
            string folder = Directory.CreateDirectory(Path.Combine(to, name)).FullName;
            foreach (var f in figures) File.WriteAllBytes(Path.Combine(folder, $"arrival-{f.t}.f32"), MemoryMarshal.AsBytes<float>(f.arrival).ToArray());
            string json = JsonSerializer.Serialize(figures.Select(f => new { f.t, f.time, f.areaHa, f.arrivalHash, f.snapshotHash }));
            File.WriteAllText(Path.Combine(folder, "figures.json"), json);
            Console.WriteLine($"FIGURES {name} {json}");
        }

        // Assert
        Assert.AreEqual(runs.Length, Directory.GetDirectories(to).Count(d => runs.Any(r => r.Split(',')[0] == Path.GetFileName(d))));
    }

    static List<(int t, double time, double areaHa, string arrivalHash, string snapshotHash, float[] arrival)> Play(byte[][] frames, Dictionary<string, string> changes, int threads)
    {
        var messages = frames.Select(f => (ToWorker)Codec.DecodeMessage(f)).ToList();
        var scenario = ((ToWorker.Init)messages[0]).Scenario;
        if (changes.TryGetValue("seed", out string? seed)) scenario.Options.Seed = double.Parse(seed, CultureInfo.InvariantCulture);
        if (changes.GetValueOrDefault("embers") == "off") scenario.Options.Embers = false;
        var ignitions = messages.OfType<ToWorker.Ignite>().Select(m => m.Ignition).ToList();
        if (changes.TryGetValue("nudge", out string? what)) Nudge(scenario, ignitions, what);

        var sim = new Simulation(scenario, new SimulationOptions
        {
            MinSnapshotWallMs = 0,
            Tier = TierRequest.Standard,
            HeadFire = HeadFireRule.AsInTypeScript,
            Threads = threads,
            ExplainFactory = InsightEngine.Create,
        });
        sim.SpinUp();
        bool ran = false;
        foreach (ToWorker m in messages.Skip(1))
        {
            if (m is ToWorker.Run or ToWorker.Pause) ran = true;
            else if (m is ToWorker.Ignite ignite && !ran) sim.Ignite(ignite.Ignition);
            else throw new InvalidOperationException($"cannot replay {m.Type}");
        }
        var figures = new List<(int, double, double, string, string, float[])>();
        foreach (int t in (int[])[600, 1800, 3600])
        {
            sim.Advance(t);
            SimSnapshot s = sim.Snapshot();
            float[] arrival = [.. s.Fire.ArrivalTime];
            figures.Add((t, s.Time, s.Stats.BurntAreaHa, Fnv(arrival), Hash.SnapshotHash(s).ToString("x", CultureInfo.InvariantCulture), arrival));
        }
        return figures;
    }

    static string Fnv(float[] a)
    {
        uint h = 0x811c9dc5;
        foreach (byte b in MemoryMarshal.AsBytes<float>(a)) h = unchecked((h ^ b) * 0x01000193);
        return h.ToString("x", CultureInfo.InvariantCulture);
    }

    // One input, one step of the last digit up.
    static void Nudge(ScenarioData scenario, List<Ignition> ignitions, string what)
    {
        static double Up(double v) => Math.BitIncrement(v);
        var hours = scenario.Weather.Hours;
        switch (what)
        {
            case "windSpeed": foreach (var h in hours) h.WindSpeed10 = Up(h.WindSpeed10); break;
            case "windDir": foreach (var h in hours) h.WindDir10 = Up(h.WindDir10); break;
            case "temperature": foreach (var h in hours) h.Temperature = Up(h.Temperature); break;
            case "humidity": foreach (var h in hours) h.RelativeHumidity = Up(h.RelativeHumidity); break;
            case "gust": foreach (var h in hours) if (h.WindGust10 is { } g) h.WindGust10 = Up(g); break;
            case "fireX": Move(ignitions[0], p => (Up(p.X), p.Y)); break;
            case "fireY": Move(ignitions[0], p => (p.X, Up(p.Y))); break;
            case "fireRadius": ignitions[0].Radius = Up(ignitions[0].Radius ?? 30); break;
            case "ground": var e = scenario.Terrain.Elevation; for (int i = 0; i < e.Length; i++) e[i] = MathF.BitIncrement(e[i]); break;
            case "oneGround":
                var el = scenario.Terrain.Elevation;
                var g2 = scenario.Terrain.Grid;
                var (x, y) = ignitions[0].Points[0];
                int cell = (int)((y - g2.Y0) / g2.CellSize) * g2.Nx + (int)((x - g2.X0) / g2.CellSize);
                el[cell] = MathF.BitIncrement(el[cell]);
                break;
            default: throw new ArgumentException($"no nudge '{what}'");
        }
    }

    static void Move(Ignition i, Func<(double X, double Y), (double X, double Y)> to) => i.Points = [.. i.Points.Select(to)];
}
