// Conditions 1, 2 and 5 of CONTRACT.md, section 8, for the start of fires: figures behind the tests, and which cells burn earlier than without a slow start.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Tests.FireSpread;

namespace Fs.Solver.Tests.Studies;

using Scenario = Fs.Solver.Tests.FireSpread.Scenario;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
[DoNotParallelize]
public sealed class StartStudy
{
    private static readonly (string Name, FuelType Fuel, double Wind, double Hours)[] Fuels =
        [("grass-30", FuelType.Grassland, 30, 0.5), ("forest-15", FuelType.DryForestShrubby, 15, 4), ("forest-40", FuelType.DryForestShrubby, 40, 1.5), ("heath-25", FuelType.Heath, 25, 0.75)];

    private static float[] Burn(FuelType fuel, double wind, double hours, double width, Action<SpreadParams> p, double cell, double dtA, out GridSpec g)
    {
        Terrain terrain = SpreadKit.SyntheticTerrain(4500, cell, (_, _) => 50);
        g = terrain.Grid;
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(g, fuel), new Air(WindKmh: wind, MoisturePct: 6), p);
        s.Line(-1500, -width / 2, -1500, width / 2);
        SpreadKit.Run(s, hours * 3600, dtA: dtA);
        return s.Model.Field.ArrivalTime;
    }

    private static readonly string[] Sectors = ["head", "flank", "back"];

    /// <summary>Cells of the sector burnt in both runs, those earlier in <paramref name="a"/> by over 0.01 s, the largest share and the largest seconds.</summary>
    private static string Early(float[] a, float[] none, GridSpec g, double width, string sector)
    {
        int cells = 0, early = 0;
        double worst = 0, worstS = 0, at = 0;
        for (int k = 0; k < a.Length; k++)
        {
            if (!float.IsFinite(a[k]) || a[k] <= 0 || !(none[k] > 0) || !float.IsFinite(none[k])) continue;
            double x = g.X0 + k % g.Nx * g.CellSize + 1500, y = Math.Max(0, Math.Abs(g.Y0 + k / g.Nx * g.CellSize) - width / 2), angle = Math.Atan2(y, x) / SpreadKit.Deg;
            if ((angle <= 15 ? "head" : angle < 90 ? "flank" : "back") != sector) continue;
            cells++;
            double d = (double)none[k] - a[k];
            if (d <= 0.01) continue;
            early++;
            worstS = Math.Max(worstS, d);
            if (d / none[k] > worst) (worst, at) = (d / none[k], none[k]);
        }
        return $"{cells},{early},{StudyOut.N(worst)},{StudyOut.N(worstS, "0.0")},{StudyOut.N(at, "0")}";
    }

    /// <summary>
    /// What:  the cells that burn earlier with a slow start than without one, by direction from the ignition, with and without the round shape of a young
    ///        fire, and with other time steps, cell sizes and renewals of the distances.
    /// Why:   condition 2 asks for the cause of the cells on the flanks that burn up to 6 % too early.
    /// ELI18: A fire that starts slowly must not arrive sooner. We look for the places where it does, and change one thing at a time.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow("grass-30")]
    [DataRow("forest-15")]
    [DataRow("forest-40")]
    [DataRow("heath-25")]
    public void ArrivalTime_SlowStartAgainstNone_WritesTheEarlyCells(string name)
    {
        // Arrange
        StudyOut.Folder();
        var (_, fuel, wind, hours) = Fuels.Single(f => f.Name == name);
        (string Name, bool Round, double Cell, double DtA, int Reinit)[] variants =
            [("as is", true, 30, 12, 10), ("not round", false, 30, 12, 10), ("not round, step 3 s", false, 30, 3, 10), ("not round, 15 m cells", false, 15, 12, 10), ("not round, distances renewed 5 times as often", false, 30, 12, 2)];
        List<string> lines = ["case,width_m,rule,variant,sector,cells,early,largest_share,largest_s,at_arrival_s"];

        // Act
        foreach (double width in new[] { 0.0, 200 })
            foreach (string rule in new[] { "new", "old" })
                foreach (var v in variants)
                {
                    void Set(SpreadParams p, bool slow)
                    {
                        p.Build.ByWidthAndFuel = slow && rule == "new";
                        p.Build.RoundWhenYoung = v.Round;
                        if (!slow) p.Build.MinBuild = 1;
                        p.LevelSet.ReinitEvery = v.Reinit;
                    }
                    float[] slow = Burn(fuel, wind, hours, width, p => Set(p, true), v.Cell, v.DtA, out GridSpec g);
                    float[] none = Burn(fuel, wind, hours, width, p => Set(p, false), v.Cell, v.DtA, out _);
                    foreach (string sector in Sectors) lines.Add($"{name},{width},{rule},\"{v.Name}\",{sector},{Early(slow, none, g, width, sector)}");
                }

        // Assert
        StudyOut.Write($"early-{name}.csv", lines);
        Assert.HasCount(1 + 2 * 2 * variants.Length * 3, lines);
    }

    /// <summary>
    /// What:  the same count between two runs that both have no slow start and differ only by a time step 10 % shorter: what the grid alone does.
    /// Why:   a cell that arrives a little earlier with a slow start says nothing about the rule when a change of the time step does the same.
    /// ELI18: We change something that must not matter. We see how much the arrival times move all the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void ArrivalTime_OtherTimeStepOnly_WritesTheEarlyCells()
    {
        // Arrange
        StudyOut.Folder();
        List<string> lines = ["case,width_m,cell_m,sector,cells,early,largest_share,largest_s,at_arrival_s"];
        static void None(SpreadParams p) => p.Build.MinBuild = 1;

        // Act
        foreach (var (name, fuel, wind, hours) in Fuels)
            foreach (double width in new[] { 0.0, 200 })
                foreach (double cell in new[] { 30.0, 15 })
                {
                    float[] a = Burn(fuel, wind, hours, width, None, cell, 10.8, out GridSpec g), b = Burn(fuel, wind, hours, width, None, cell, 12, out _);
                    foreach (string sector in Sectors) lines.Add($"{name},{width},{cell},{sector},{Early(a, b, g, width, sector)}");
                }

        // Assert
        StudyOut.Write("early-control.csv", lines);
        Assert.HasCount(1 + Fuels.Length * 2 * 2 * 3, lines);
    }

    /// <summary>
    /// What:  the early cells in whole runs, as the study of the TypeScript made them, without the round shape of a young fire: the new rule against no slow
    ///        start, and, as a control, no slow start with another time step against no slow start.
    /// Why:   the 6 % that the study could not explain was seen in whole runs, with the wind of the air model.
    /// ELI18: We make the runs of the study again. We compare the early arrivals with those that a small change of the time step gives.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void ArrivalTime_WholeRuns_WritesTheEarlyCells()
    {
        // Arrange
        StudyOut.Folder();
        List<string> lines = ["case,width_m,against_no_slow_start,sector,cells,early,largest_share,largest_s,at_arrival_s"];

        // Act
        foreach (var (name, fuel, wind, hours) in Fuels)
            foreach (double width in new[] { 0.0, 50, 200 })
            {
                float[] Run(Action<SpreadParams> p, double maxStep)
                {
                    var sim = new Synth
                    {
                        Extent = 4500, WindKmh = wind, Elevation = (_, _) => 50, SourceElevation = 50, Duration = hours * 3600, Fuel = fuel, MoisturePct = 6, Spread = p,
                        Options = o => o.MaxStepS = maxStep, Ignitions = [Synth.Line((-1500, -width / 2), (-1500, width / 2))],
                    }.Start();
                    sim.Advance(hours * 3600);
                    return sim.StateView().Fire.ArrivalTime;
                }
                static void None(SpreadParams p) => p.Build.MinBuild = 1;
                GridSpec g = SpreadKit.SyntheticTerrain(4500, 30, (_, _) => 50).Grid;
                double usual = SimOptions.Default().MaxStepS ?? 0;
                float[] none = Run(None, usual);
                (string, float[])[] others =
                [
                    ("new rule", Run(p => p.Build.ByWidthAndFuel = true, usual)),
                    ("new rule, not round", Run(p => { p.Build.ByWidthAndFuel = true; p.Build.RoundWhenYoung = false; }, usual)),
                    ("control: steps of at most 9 s", Run(None, 9)),
                    ("control: steps of at most 5 s", Run(None, 5)),
                ];
                foreach (var (what, run) in others)
                    foreach (string sector in Sectors) lines.Add($"{name},{width},{what},{sector},{Early(run, none, g, width, sector)}");
            }

        // Assert
        StudyOut.Write("early-whole-runs.csv", lines);
        Assert.HasCount(1 + Fuels.Length * 3 * 4 * 3, lines);
    }

    /// <summary>
    /// What:  head distance and burnt cells with the wind along the diagonal, divided by those along the axis, every 15 minutes, for the old rule, the new rule and
    ///        no slow start.
    /// Why:   the test of this ratio failed with the new rule, and a longer window made it fail with the old rule too: the cause must be found.
    /// ELI18: The grid makes a fire a little different along its diagonal. We measure how that grows with time, for each rule.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Step_AxisAndDiagonal_WritesTheRatios()
    {
        // Arrange
        StudyOut.Folder();
        List<string> lines = ["rule,minutes,head_axis_m,head_ratio,cells_axis,cells_ratio"];

        // Act
        foreach (string rule in new[] { "today", "rule", "none" })
        {
            (double Az, Scenario S)[] runs = [.. new[] { 270.0, 225 }.Select(from =>
            {
                Terrain terrain = SpreadKit.SyntheticTerrain(6000, 30, (_, _) => 500);
                double az = from - 180;
                Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 25, WindFromDeg: from), GrassFireStudy.Rules[rule]);
                s.Point(-1500 * Math.Sin(az * SpreadKit.Deg), -1500 * Math.Cos(az * SpreadKit.Deg));
                SpreadKit.Run(s, 3 * 3600);
                return (az, s);
            })];
            for (int m = 15; m <= 180; m += 15)
            {
                (double Head, int Cells)[] v = [.. runs.Select(r => (Arrivals.Reach(r.S.G, r.S.Model.Field.ArrivalTime, m * 60, -1500 * Math.Sin(r.Az * SpreadKit.Deg), -1500 * Math.Cos(r.Az * SpreadKit.Deg), r.Az),
                    r.S.Model.Field.ArrivalTime.Count(t => t <= m * 60)))];
                lines.Add($"{rule},{m},{StudyOut.N(v[0].Head, "0")},{StudyOut.N(v[1].Head / v[0].Head, "0.000")},{v[0].Cells},{StudyOut.N((double)v[1].Cells / v[0].Cells, "0.000")}");
            }
        }

        // Assert
        StudyOut.Write("diagonal.csv", lines);
        Assert.HasCount(1 + 3 * 12, lines);
    }

    /// <summary>
    /// What:  the two ratios of the test itself (2.4 km, ignition 700 m from the middle, 90 minutes), with cells of 30, 20 and 15 m.
    /// Why:   when the ratio falls with the size of the cells, the grid is the cause and not the rule.
    /// ELI18: We make the squares of the map smaller. If the difference gets smaller too, the squares cause it.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Step_AxisAndDiagonalSmallerCells_WritesTheRatios()
    {
        // Arrange
        StudyOut.Folder();
        List<string> lines = ["rule,cell_m,head_axis_m,head_ratio,cells_axis,cells_ratio"];

        // Act
        foreach (string rule in new[] { "today", "rule", "none" })
            foreach (double cell in new[] { 30.0, 20, 15 })
            {
                (double Head, int Cells)[] v = [.. new[] { 270.0, 225 }.Select(from =>
                {
                    Terrain terrain = SpreadKit.SyntheticTerrain(2400, cell, (_, _) => 500);
                    double az = from - 180, x = -700 * Math.Sin(az * SpreadKit.Deg), y = -700 * Math.Cos(az * SpreadKit.Deg);
                    Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 25, WindFromDeg: from), GrassFireStudy.Rules[rule]);
                    s.Point(x, y);
                    SpreadKit.Run(s, 5400);
                    float[] t = s.Model.Field.ArrivalTime;
                    return (Arrivals.Reach(s.G, t, 5400, x, y, az), t.Count(a => a <= 5400));
                })];
                lines.Add($"{rule},{cell},{StudyOut.N(v[0].Head, "0")},{StudyOut.N(v[1].Head / v[0].Head, "0.000")},{v[0].Cells},{StudyOut.N((double)v[1].Cells / v[0].Cells, "0.000")}");
            }

        // Assert
        StudyOut.Write("diagonal-cells.csv", lines);
        Assert.HasCount(1 + 3 * 3, lines);
    }

    /// <summary>
    /// What:  the distance run in still and light wind by a point fire after 10, 20, 30 and 60 minutes, in damp, light and heavy forest, by each rule.
    /// Why:   condition 5: where the new rule is slower than today, the app would show less danger, and the size of that must be known.
    /// ELI18: In damp forest without wind the new rule makes a new fire slower. We measure how much slower.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Share_ForestInCalmAir_WritesBothRules()
    {
        // Arrange
        List<string> lines = ["forest,moisture_pct,fine_load_tha,wind_kmh,minutes,share_today,share_rule,distance_rule_of_today"];

        // Act
        foreach (var (name, m, load) in new[] { ("damp", 10.0, 15.0), ("dry and light", 6.0, 10.0), ("dry and heavy", 6.0, 15.0) })
            foreach (double u in new[] { 5.0, 15, 25, 40 })
            {
                double k = SpreadMath.GrowthRate(FuelCache.FamVesta2, u, 3, m, load), today = 0, rule = 0;
                for (int s = 1; s <= 3600; s++)
                {
                    double t = SpreadMath.BuildFraction(s, false), r = SpreadMath.ShareOf(k * s / 60);
                    today += t;
                    rule += r;
                    if (s is 600 or 1200 or 1800 or 3600) lines.Add($"{name},{m},{load},{u},{s / 60},{StudyOut.N(t, "0.00")},{StudyOut.N(r, "0.00")},{StudyOut.N(rule / today, "0.00")}");
                }
            }

        // Assert
        StudyOut.Write("calm-forest.csv", lines);
        Assert.HasCount(1 + 3 * 4 * 4, lines);
    }
}
