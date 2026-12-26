// What the validity checks share (src/sim/validation/propertyKit.ts): the pass marks, read from the file of the TypeScript, one-hour runs on
// seeded ground, and a file of measured results (FS_VALIDITY_OUT names it; nothing is written without it).
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Tests.Studies;

namespace Fs.Solver.Tests.Validity;

internal static class ValidityKit
{
    public const double Extent = 2400, Cell = 30, Hour = 3600;

    static readonly Lazy<JsonElement> Marks = new(() => JsonDocument.Parse(File.ReadAllText(RepoFile("src", "sim", "validation", "passMarks.json"))).RootElement.GetProperty("marks"));

    public static JsonElement Mark(string check, string name) => Marks.Value.GetProperty(check).GetProperty(name);

    public static string RepoFile(params string[] path)
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string f = Path.Combine([d.FullName, .. path]);
            if (File.Exists(f)) return f;
        }
        throw new FileNotFoundException(string.Join('/', path));
    }

    static readonly Lock Gate = new();

    /// <summary>One line of measured results, to compare with those of the TypeScript (results/validity-run.json).</summary>
    public static void Record(string id, object data)
    {
        if (Environment.GetEnvironmentVariable("FS_VALIDITY_OUT") is not { Length: > 0 } file) return;
        string line = $"{id} {JsonSerializer.Serialize(data, new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals })}\n";
        lock (Gate) File.AppendAllText(file, line);
    }

    /// <summary>A one-hour run (or until <paramref name="until"/>) with the number of burnt cells every 600 s.</summary>
    public static Burn RunOf(Synth s, double until = Hour)
    {
        Simulation sim = (s with { Duration = until }).Start();
        var burnt = new List<int>();
        for (double t = 600; t <= until; t += 600)
        {
            sim.Advance(t);
            burnt.Add(sim.StateView().Fire.ArrivalTime.Count(a => a <= sim.Time));
        }
        SimStats end = sim.Stats();
        return new Burn([.. sim.StateView().Fire.ArrivalTime], [.. burnt], end.HeadRos, end.BurntAreaHa, sim.Terrain.Grid);
    }

    /// <summary>The ground, wind and ignition of a drawn case.</summary>
    public static Synth On(DrawnCase c) =>
        new() { Extent = Extent, Cell = Cell, Elevation = c.Elevation, WindKmh = c.WindKmh, WindFromDeg = c.WindFromDeg, Ignitions = [Synth.Point(c.X, c.Y, 30)] };

    /// <summary>Constant litter moisture and no heating of the ground by the sun.</summary>
    public static Synth Plain(this Synth s, double moisturePct = 8) => s with { MoisturePct = moisturePct, Heating = false };

    public static double Downwind(DrawnCase c) => (c.WindFromDeg + 180) % 360;

    /// <summary>The farthest burnt cell downwind of the ignition after one hour (m).</summary>
    public static double Farthest(Burn b, DrawnCase c) => Arrivals.Reach(b.Grid, b.Arrival, Hour, c.X, c.Y, Downwind(c));
}

internal sealed record Burn(float[] Arrival, int[] Burnt, double HeadRos, double AreaHa, GridSpec Grid);
