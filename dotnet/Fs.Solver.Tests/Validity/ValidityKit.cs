// What the validity checks share (src/sim/validation/propertyKit.ts): the pass marks, read from the file of the TypeScript, one-hour runs on
// seeded ground, and a file of measured results (FS_VALIDITY_OUT names it; nothing is written without it).
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel;
using Fs.Solver.Sim;
using Fs.Solver.Tests.Studies;
using ModelKernel = Fs.Solver.Fire.Models.Kernel;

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

/// <summary>A run that is looked at while it advances, with all its insight cards (runSim of harness.ts).</summary>
internal sealed class Watched
{
    public required Simulation Sim { get; init; }
    public List<Insight> Cards { get; } = [];

    /// <param name="look">Called after every <paramref name="every"/> seconds, with the time.</param>
    public static Watched Run(Synth s, double until, double every, Action<Simulation, double>? look = null)
    {
        var cards = new List<Insight>();
        Simulation sim = (s with { OnSnapshot = x => { lock (cards) cards.AddRange(x.Insights); s.OnSnapshot?.Invoke(x); } }).Start();
        var run = new Watched { Sim = sim };
        run.Cards.AddRange(sim.ForecastInsights);
        for (double t = every; t <= until + 1e-6; t += every)
        {
            sim.Advance(t);
            look?.Invoke(sim, t);
        }
        if (sim.Time < until) sim.Advance(until);
        run.Cards.AddRange(cards);
        return run;
    }

    public GridSpec Grid => Sim.Terrain.Grid;
    public float[] Arrival => Sim.StateView().Fire.ArrivalTime;
    public bool Has(InsightKind kind) => Cards.Exists(c => c.Kind == kind);
    public string Kinds => string.Join(", ", Cards.Select(c => c.Kind).Distinct());

    /// <summary>Speed (m/h) of the front away from (x0, y0), from its arrival times between d0 and d1 m.</summary>
    public double Speed(double x0, double y0, double az, double d0, double d1) => 3600 * Arrivals.Speed(Grid, Arrival, x0, y0, az, d0, d1);

    /// <summary>The flat head speeds (m/h) of the fuel formula at a cell, without wind and with a wind of <paramref name="kmh"/>.</summary>
    public (double R0, double Rw) Formula(double x, double y, double kmh, double moisture)
    {
        int k = Core.Grid.CellAt(Grid, x, y);
        SimStateView v = Sim.StateView();
        HeadKernelOut o = ModelKernel.CreateHeadKernelOut();
        ModelKernel.HeadRosKernel(FuelMapExt.FuelParamsAt(Sim.Fuel, k), kmh, moisture, v.Availability[k], o, v.DroughtFactor);
        return (o.R0, o.Rw);
    }

    /// <summary>Mean wind (km/h) that the fire gets, without its own effect, on the line y = y0.</summary>
    public double WindKmh(double fromX, double toX, double y0)
    {
        SimStateView v = Sim.StateView();
        var speeds = new List<double>();
        for (double x = fromX; x <= toX + 1e-9; x += Grid.CellSize)
        {
            int k = Core.Grid.CellAt(Grid, x, y0);
            speeds.Add(3.6 * Math.Sqrt((double)v.WindBgU[k] * v.WindBgU[k] + (double)v.WindBgV[k] * v.WindBgV[k]));
        }
        return speeds.Average();
    }

    public static double Median(IEnumerable<double> values)
    {
        double[] v = [.. values.Order()];
        int m = v.Length / 2;
        return v.Length == 0 ? double.NaN : v.Length % 2 == 1 ? v[m] : 0.5 * (v[m - 1] + v[m]);
    }
}

internal sealed record Burn(float[] Arrival, int[] Burnt, double HeadRos, double AreaHa, GridSpec Grid);
