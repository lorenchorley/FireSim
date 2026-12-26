// The heat into the air of a slow fire: heath in a weak wind, the case heath-calm of the reference simulation (dotnet/Fs.Reference/COMPARISON.md),
// in the application's own engine.
using Fs.Explain;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Sim;

namespace Fs.Solver.Tests.Studies;

[TestClass]
[DoNotParallelize]
public sealed class CalmHeathStudy
{
    // The reference stays between these values in minutes 2 to 7 (MW, the part of the heat that warms the air).
    private const double RefLeast = 1033, RefMost = 1257;

    // Marks, written before the first run: the band of the reference made wider by a quarter on each side.
    private const double Least = 0.75 * RefLeast, Most = 1.25 * RefMost;

    /// <summary>Heat into the air (MW) at the end of each of the minutes 1 to 7, and the burnt area then (ha, whole cells).</summary>
    private static (double[] Megawatt, double[] Hectares) Burn(TierRequest tier, double cell, Action<SpreadParams> rule)
    {
        (double X, double Y)[] circle = [.. Enumerable.Range(0, 72).Select(k => (60 * Math.Cos(k * Math.PI / 36), 60 * Math.Sin(k * Math.PI / 36)))];
        ScenarioData s = new Synth
        {
            Extent = 6000, Cell = cell, Elevation = (_, _) => 100, SourceElevation = 100, Fuel = FuelType.Heath, TemperatureC = 29.85, WindKmh = 2 * 3.6, Duration = 3600,
            Options = o => { o.MountainPhenomena = false; o.FireCellSize = cell; o.Tier = tier; },
            Ignitions = [new Ignition { Id = "a", Kind = IgnitionKind.Area, Points = circle, Time = 0, Origin = IgnitionOrigin.Observed }],
        }.Scenario();
        var sim = new Simulation(s, new SimulationOptions
        {
            Tier = tier, ExplainFactory = InsightEngine.Create, Hooks = new SimulationHooks { Snapshot = _ => { } }, Spread = p => { p.LevelSet.AreaAsDrawn = true; rule(p); },
            TestHooks = new SimulationTestHooks { SurfaceHeating = false, Moisture = (field, _, _) => Array.Fill(field, 8f) },
        });
        sim.SpinUp();
        var mw = new double[7];
        var ha = new double[7];
        for (int m = 1; m <= 7; m++)
        {
            for (int ten = 10; ten <= 60; ten += 10) sim.Advance(60 * (m - 1) + ten);
            SimStateView now = sim.StateView();
            mw[m - 1] = now.AtmosDiag.FirePowerMW * AtmosParams.ChiC;
            ha[m - 1] = now.Fire.ArrivalTime.Count(t => t <= 60 * m) * cell * cell / 1e4;
        }
        return (mw, ha);
    }

    private static void NoSlowStart(SpreadParams p) => p.Build.MinBuild = 1;

    /// <summary>
    /// What:  the heat into the air at the end of each of the minutes 2 to 7 of a slow heath fire on cells of 30 m, with the option on, against the band
    ///        of the reference simulation made wider by a quarter.
    /// Why:   the heat would come in pulses again: whole rows of large cells light together, and smoke and plume show the pulses.
    /// ELI18: A slow fire gives its heat evenly. The size of the squares on the map must not make it jump.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Advance_SlowHeathFireOnLargeCells_GivesTheHeatEvenly(string tier)
    {
        // Arrange
        TierRequest t = tier == "fast" ? TierRequest.Fast : TierRequest.Standard;

        // Act
        double[] mw = [.. Burn(t, 30, p => { NoSlowStart(p); GrassFireStudy.Front(p); p.Heat.FollowsFront = true; }).Megawatt.Skip(1)];

        // Assert
        Assert.IsTrue(mw.All(q => q >= Least && q <= Most), string.Join(' ', mw.Select(q => StudyOut.N(q, "0"))) + $" MW, wanted {Least:0} to {Most:0}");
    }

    /// <summary>
    /// What:  the heat into the air at each minute for cells of 10, 20 and 30 m, three levels of detail and several rules, with the option on and off.
    /// Why:   one test shows one case only. The table shows how far the heat still depends on the cells.
    /// ELI18: We measure the heat of the same fire on small and large squares.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Advance_SlowHeathFire_WritesTheHeatOfEachMinute()
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only("calm heath");
        var rules = new Dictionary<string, Action<SpreadParams>> { ["none"] = NoSlowStart, ["none-front"] = p => { NoSlowStart(p); GrassFireStudy.Front(p); }, ["all"] = p => GrassFireStudy.Rules["all"]!(p) };
        List<string> lines = ["tier,cell_m,rule,heat," + string.Join(',', Enumerable.Range(1, 7).Select(m => $"mw_{m}")) + "," + string.Join(',', Enumerable.Range(1, 7).Select(m => $"ha_{m}"))];

        // Act
        foreach (var (tier, cell) in new[] { (TierRequest.Standard, 30.0), (TierRequest.Standard, 20), (TierRequest.Standard, 10), (TierRequest.Fast, 30), (TierRequest.High, 30) })
            foreach (var (name, rule) in rules)
                foreach (bool follows in new[] { false, true })
                {
                    var (mw, ha) = Burn(tier, cell, p => { rule(p); p.Heat.FollowsFront = follows; });
                    lines.Add(string.Join(',', tier, StudyOut.N(cell), name, follows ? "front" : "centre", string.Join(',', mw.Select(q => StudyOut.N(q, "0"))), string.Join(',', ha.Select(a => StudyOut.N(a, "0.00")))));
                }

        // Assert
        StudyOut.Write("calm-heath.csv", lines);
        Assert.HasCount(31, lines);
    }

    // Marks of the comparison with cells of 10 m, given before its first run: mean distance over the minutes 3 to 12, in percent. Both must be met with today's front and with the corrected one.
    private const double SmokeMark = 5, WindMark = 10;

    private sealed record Minute(double Megawatt, double Smoke, double Height, double Side);

    /// <summary>Minute by minute, as the study of the reference reads it: heat into the air, smoke summed over the volume, its mean height, and the wind of the fire to the side at 400 m.</summary>
    private static Minute[] Follow(double cell, Action<SpreadParams> rule)
    {
        (double X, double Y)[] circle = [.. Enumerable.Range(0, 72).Select(k => (60 * Math.Cos(k * Math.PI / 36), 60 * Math.Sin(k * Math.PI / 36)))];
        ScenarioData s = new Synth
        {
            Extent = 6000, Cell = cell, Elevation = (_, _) => 100, SourceElevation = 100, Fuel = FuelType.Heath, TemperatureC = 29.85, WindKmh = 1.948 * 3.6, Duration = 3600,
            Options = o => { o.MountainPhenomena = false; o.FireCellSize = cell; o.Tier = TierRequest.Standard; },
            Ignitions = [new Ignition { Id = "a", Kind = IgnitionKind.Area, Points = circle, Time = 0, Origin = IgnitionOrigin.Observed }],
        }.Scenario();
        var shots = new List<(double Time, AtmosphereView Air)>();
        var sim = new Simulation(s, new SimulationOptions
        {
            Tier = TierRequest.Standard, ExplainFactory = InsightEngine.Create, Spread = p => { NoSlowStart(p); p.LevelSet.AreaAsDrawn = true; rule(p); },
            Hooks = new SimulationHooks { Snapshot = q => { if (q.Atmosphere is { } air) shots.Add((q.Time, air)); } },
            TestHooks = new SimulationTestHooks { SurfaceHeating = false, Moisture = (field, _, _) => Array.Fill(field, 8f) },
        });
        sim.SpinUp();
        GridSpec g = s.Terrain.Grid;
        var rows = new Minute[12];
        for (int m = 1; m <= 12; m++)
        {
            for (int ten = 10; ten <= 60; ten += 10) sim.Advance(60 * (m - 1) + ten);
            SimStateView now = sim.StateView();
            AtmosphereView a = shots.MinBy(q => Math.Abs(q.Time - 60 * m)).Air;
            int plane = a.Grid.Nx * a.Grid.Ny;
            double total = 0, sum = 0, floor = 0;
            for (int k = 0; k < a.Nz; k++)
            {
                double top = 2 * a.Levels[k] - floor, layer = 0;
                for (int c = 0; c < plane; c++) layer += a.Smoke[k * plane + c];
                layer *= top - floor;
                total += layer;
                sum += layer * a.Levels[k];
                floor = top;
            }
            double side = 0.5 * (Arrivals.At(g, now.FireIndV, 0, -400) - Arrivals.At(g, now.FireIndV, 0, 400));
            rows[m - 1] = new Minute(now.AtmosDiag.FirePowerMW * AtmosParams.ChiC, total * a.Grid.CellSize * a.Grid.CellSize, sum / total, side);
        }
        return rows;
    }

    /// <summary>
    /// What:  heat, smoke and the wind of the fire to the side at 400 m on cells of 30 m, with the heat from the centre and from the front, against cells of 10 m
    ///        with the heat from the front; with today's front and the corrected one.
    /// Why:   heat that is even but late gives too little smoke and wind, and a table of the heat alone does not show it.
    /// ELI18: Even heat is not enough. The smoke and the wind must be right too.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Advance_SlowHeathFire_WritesSmokeAndWindAgainstSmallCells()
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only("calm smoke");
        List<string> lines = ["front,cell_m,heat,minute,mw,smoke,mean_height_m,side_ms"], sums = ["front,cell_m,heat,heat_pct,smoke_pct,smoke_with_sign_pct,height_pct,side_pct,side_with_sign_pct,smoke_mark_5,wind_mark_10"];

        // Act
        foreach (var (name, front) in new (string, Action<SpreadParams>)[] { ("today", _ => { }), ("corrected", GrassFireStudy.Front) })
        {
            Minute[] truth = Follow(10, p => { front(p); p.Heat.FollowsFront = true; });
            foreach (double cell in new double[] { 30, 20, 10 })
                foreach (bool follows in new[] { false, true })
                {
                    Minute[] run = cell == 10 && follows ? truth : Follow(cell, p => { front(p); p.Heat.FollowsFront = follows; });
                    string head = string.Join(',', name, StudyOut.N(cell), follows ? "front" : "centre");
                    lines.AddRange(run.Select((r, m) => string.Join(',', head, m + 1, StudyOut.N(r.Megawatt, "0"), r.Smoke.ToString("E3", System.Globalization.CultureInfo.InvariantCulture), StudyOut.N(r.Height, "0"), StudyOut.N(r.Side, "0.0000"))));
                    double Off(Func<Minute, double> f, bool sign = false) => 100 * Enumerable.Range(2, 10).Average(m => { double d = f(run[m]) / f(truth[m]) - 1; return sign ? d : Math.Abs(d); });
                    double smoke = Off(r => r.Smoke), side = Off(r => r.Side);
                    sums.Add(string.Join(',', head, StudyOut.N(Off(r => r.Megawatt), "0.0"), StudyOut.N(smoke, "0.0"), StudyOut.N(Off(r => r.Smoke, true), "0.0"), StudyOut.N(Off(r => r.Height), "0.0"), StudyOut.N(side, "0.0"),
                        StudyOut.N(Off(r => r.Side, true), "0.0"), smoke <= SmokeMark ? "met" : "missed", side <= WindMark ? "met" : "missed"));
                }
        }

        // Assert
        StudyOut.Write("calm-smoke.csv", lines);
        StudyOut.Write("calm-smoke-marks.csv", sums);
        Assert.HasCount(13, sums);
    }
}
