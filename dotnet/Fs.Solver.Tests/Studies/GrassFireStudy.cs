// The 120 line fires and the 24 point fires of CSIRO's Annaburroo experiment as whole runs, as studies/simulation-validity/annaburroo/run-flat.ts
// and fire-start/run-fires.mjs run them. It writes the speeds of every fire and the measures; the marks are those of annaburroo/stats.mjs.
using System.Globalization;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using Fs.Solver.Sim;

namespace Fs.Solver.Tests.Studies;

[TestClass]
[DoNotParallelize]
public sealed class GrassFireStudy
{
    internal static readonly Dictionary<string, Action<SpreadParams>?> Rules = new()
    {
        ["today"] = null,
        ["rule"] = p => p.Build.ByWidthAndFuel = true,
        ["none"] = p => p.Build.MinBuild = 1,
        ["fault-wind"] = p => p.NoFireWindWhereNoSpread = true,
        ["fault-checkpoint"] = p => p.KeepFarDistances = true,
        ["ground"] = p => p.RatesAlongGround = true,
        ["closing"] = p => p.Junction.OnlyClosing = true,
        ["front"] = Front,
        ["rule-front"] = p => { p.Build.ByWidthAndFuel = true; Front(p); },
        ["all"] = p => { p.Build.ByWidthAndFuel = p.LevelSet.AreaAsDrawn = p.NoFireWindWhereNoSpread = p.KeepFarDistances = true; Front(p); },
        ["heat"] = p => p.Heat.FollowsFront = true,
        ["everything"] = p => { p.Build.ByWidthAndFuel = p.LevelSet.AreaAsDrawn = p.NoFireWindWhereNoSpread = p.KeepFarDistances = p.Heat.FollowsFront = true; Front(p); },
        ["none-front"] = p => { p.Build.MinBuild = 1; Front(p); },
    };

    /// <summary>The two corrections of the front: no junction inside one fire, and slopes of second order without the shortcut for burnt cells.</summary>
    internal static void Front(SpreadParams p) => p.Junction.OnlyClosing = p.LevelSet.SecondOrder = true;

    internal static List<Dictionary<string, string>> Table(string file)
    {
        string[][] rows = [.. File.ReadAllLines(file).Where(l => l.Length > 0 && !l.StartsWith('#')).Select(l => l.Split(','))];
        return [.. rows.Skip(1).Select(r => rows[0].Zip(r).ToDictionary(p => p.First, p => p.Second))];
    }

    static double Num(Dictionary<string, string> f, string key) => double.Parse(f[key], CultureInfo.InvariantCulture);

    /// <summary>Metres that the front moved on the middle row from the lit edge until the end of the observation.</summary>
    static double Advance(Dictionary<string, string> f, double cell, Action<SpreadParams>? rule)
    {
        const double x0 = -900;
        double load = f["state"] == "natural" ? Math.Max(Num(f, "load_kgm2") * 10, 6.01) : Math.Min(Math.Max(Num(f, "load_kgm2") * 10, 3.01), 5.9);
        const double surface = 1 / 5.1;
        double half = Num(f, "line_m") / 2, end = Num(f, "t_end_s");
        Simulation sim = new Synth
        {
            Cell = cell, WindKmh = Num(f, "wind10_ms") * 3.6, TemperatureC = Num(f, "temp_c"), Rh = Num(f, "rh_pct"), Elevation = (_, _) => 50, SourceElevation = 50, Duration = 3600,
            Fuel = FuelType.Grassland, MoisturePct = Num(f, "moisture_pct"), Spread = rule, Options = o => o.FireCellSize = cell,
            ChangeFuel = m =>
            {
                Array.Fill(m.Curing, (float)Num(f, "curing_pct"));
                Array.Fill(m.SurfaceLoad, (float)(load * surface));
                Array.Fill(m.NearSurfaceLoad, (float)(load * (1 - surface)));
            },
            Ignitions = [Synth.Line((x0, -half), (x0, half))],
        }.Start();
        string state = FuelMapExt.FuelParamsAt(sim.Fuel, 0).GrassState.ToString()!;
        Assert.AreEqual(f["state"], state, true, f["fire"]);
        GridSpec g = sim.Terrain.Grid;
        double edge = 0.75 * cell;
        int row = (int)Math.Round(-g.Y0 / cell) * g.Nx;
        for (double t = 60; t <= end + 1e-6; t += 60) sim.Advance(t);
        if (sim.Time < end - 1e-6) sim.Advance(end);
        float[] arr = sim.StateView().Fire.ArrivalTime;
        double Last()
        {
            double t = 0;
            for (int i = 0; i < g.Nx; i++) if (g.X0 + i * cell - x0 > edge && float.IsFinite(arr[row + i])) t = Math.Max(t, arr[row + i]);
            return t;
        }
        while (Last() <= end && sim.Time < end + 1800)
        {
            sim.Advance(sim.Time + 30);
            arr = sim.StateView().Fire.ArrivalTime;
        }
        double dA = edge, tA = 0;
        for (int i = 0; i < g.Nx; i++)
        {
            double d = g.X0 + i * cell - x0;
            if (d <= edge) continue;
            double a = arr[row + i];
            if (!double.IsFinite(a)) break;
            if (a > end) return dA - edge + (end - tA) / (a - tA) * (d - dA);
            dA = d;
            tA = a;
        }
        throw new InvalidOperationException($"{f["fire"]}: the front did not reach a cell after {end} s");
    }

    internal static string Measures(string name, IReadOnlyList<(double P, double O)> v)
    {
        double mape = 100 * v.Average(x => Math.Abs(x.P - x.O) / x.O);
        double bias = 100 * v.Sum(x => x.P - x.O) / v.Sum(x => x.O);
        double within = 100.0 * v.Count(x => Math.Abs(x.P - x.O) <= 0.35 * x.O) / v.Count;
        bool pass = mape <= 30 && Math.Abs(bias) <= 20 && within >= 68;
        return $"{name},{v.Count},{StudyOut.N(mape, "0.0")},{StudyOut.N(bias, "0.0")},{StudyOut.N(within, "0.0")},{StudyOut.N(v.Average(x => Math.Abs(x.P - x.O)), "0.00")},{(pass ? "yes" : "no")}";
    }

    /// <summary>
    /// What:  the speed of every CSIRO grass fire with one rule, and the largest difference from the speeds the study of the TypeScript wrote.
    /// Why:   nobody would know how near the C# engine is to real fires, or to the study that chose the rule.
    /// ELI18: We burn the same grass fires in the app. We compare the speeds with the real speeds.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow("line", 30, "today")]
    [DataRow("line", 30, "rule")]
    [DataRow("line", 30, "fault-wind")]
    [DataRow("line", 30, "fault-checkpoint")]
    [DataRow("line", 30, "ground")]
    [DataRow("line", 10, "today")]
    [DataRow("line", 10, "rule")]
    [DataRow("line", 10, "none")]
    [DataRow("point", 10, "today")]
    [DataRow("point", 10, "rule")]
    [DataRow("point", 10, "none")]
    [DataRow("point", 30, "today")]
    [DataRow("point", 30, "rule")]
    [DataRow("line", 30, "closing")]
    [DataRow("line", 30, "front")]
    [DataRow("line", 30, "rule-front")]
    [DataRow("line", 10, "closing")]
    [DataRow("line", 10, "front")]
    [DataRow("line", 10, "rule-front")]
    [DataRow("point", 10, "closing")]
    [DataRow("point", 10, "front")]
    [DataRow("point", 10, "rule-front")]
    [DataRow("point", 10, "none-front")]
    [DataRow("point", 30, "front")]
    [DataRow("point", 30, "rule-front")]
    [DataRow("line", 30, "everything")]
    [DataRow("line", 10, "everything")]
    [DataRow("point", 10, "everything")]
    public void Advance_CsiroGrassFires_WritesTheSpeeds(string kind, int cell, string rule)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only($"{kind} {cell} {rule}");
        var fires = Table(kind == "line" ? StudyOut.StudyFile("simulation-validity", "annaburroo", "fires.csv") : StudyOut.StudyFile("simulation-validity", "fire-start", "point-fires.csv"));
        string? study = null;
        try { study = StudyOut.StudyFile("simulation-validity", "fire-start", "runs", $"{kind}-{cell}-{rule}.csv"); }
        catch (FileNotFoundException) { }
        List<string> lines = ["fire,advance_m,run_ms,measured_ms"];
        var pairs = new List<(double, double)>();

        // Act
        var advance = new double[fires.Count];
        Parallel.For(0, fires.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 4) }, i => advance[i] = Advance(fires[i], cell, Rules[rule]));
        foreach (var (f, a) in fires.Zip(advance))
        {
            double end = Num(f, "t_end_s"), measured = Num(f, "d_end_m") / end;
            lines.Add($"{f["fire"]},{StudyOut.N(a, "0.0")},{StudyOut.N(a / end, "0.0000")},{StudyOut.N(measured, "0.0000")}");
            pairs.Add((a / end, measured));
        }

        // Assert
        Assert.HasCount(fires.Count, pairs);
        StudyOut.Write($"{kind}-{cell}-{rule}.csv", lines);
        string against = "no file of the study";
        if (study != null)
        {
            var was = Table(study).ToDictionary(r => r["fire"], r => Num(r, "run_ms"));
            var now = Table(Path.Combine(StudyOut.Folder(), $"{kind}-{cell}-{rule}.csv"));
            against = StudyOut.N(now.Max(r => Math.Abs(Num(r, "run_ms") - was[r["fire"]])), "0.0000");
        }
        StudyOut.Write($"measures-{kind}-{cell}-{rule}.csv", ["name,fires,mape,bias,within35,mae,pass,largest_difference_from_the_study_ms", Measures($"{kind}-{cell}-{rule}", pairs) + "," + against]);
    }
}
