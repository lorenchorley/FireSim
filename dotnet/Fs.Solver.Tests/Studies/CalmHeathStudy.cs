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
}
