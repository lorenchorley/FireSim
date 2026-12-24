// src/explain/explainCell.test.ts: "Why here?" (spec §10.4). Arrival values for burnt cells, the cell evaluation for
// unburnt ones, at most five lines, factor shares, the steep note, the validity line and the moisture reasons.
using System.Text.RegularExpressions;
using Fs.Explain.Tests.Testing;

namespace Fs.Explain.Tests;

[TestClass]
public sealed class ExplainCellTests
{
    static double Tan(double d) => Math.Tan(d * Math.PI / 180);

    static SpreadFactors Factors(double wind, double slope, double moisture, double fuel = 1, double terrain = 1, double @base = 15.43 / 3600, double direction = 1, double share = 0) =>
        new() { Base = @base, Wind = wind, Slope = slope, Moisture = moisture, Fuel = fuel, Terrain = terrain, Build = 1, FireWindShare = share, Direction = direction };

    /// <summary>28° slope rising to the north, a burnt head cell at (0, 0) spreading north, gully axis up the slope.</summary>
    static TestWorld Example()
    {
        var w = new TestWorld(new WorldOptions { Elevation = (_, y) => 600 + Tan(28) * y });
        w.SetWind(25 / 3.6, 180);
        int k = w.Cell(0, 0);
        FireField f = w.View.Fire;
        f.BurnState[k] = (byte)BurnState.Burning;
        f.ArrivalTime[k] = 0;
        f.SpreadDir[k] = 0;
        f.Ros[k] = 0.5f;
        f.Intensity[k] = 9000;
        f.FlameHeight[k] = 9;
        f.Driver[k] = (byte)SpreadDriver.WindAndSlope;
        w.View.Aux.Direction[k] = 1;
        w.View.FireIndV[k] = (float)(7 / 3.6);
        w.View.Moisture[k] = 6;
        w.View.MoistureAfdrs[k] = 7;
        w.Features.GullyAxis[k] = 0;
        w.Factors = Factors(5, 7.0, 1.8, share: 0.28);
        w.SetTime(600);
        return w;
    }

    static CellExplanation Explain(TestWorld w, double x = 0, double y = 0) => ExplainCell.Explain(x, y, w.View, new ExplainOptions { StartMs = w.StartMs });

    /// What:  the share of each factor is |ln f| over the sum, largest first.
    /// Why:   "Why here?" names the wrong main reason.
    /// ELI18: Each cause of the speed has a share. The largest share comes first.
    [TestMethod]
    [TestCategory("Explain")]
    public void FactorShares_SpreadFactors_AreSharesOfTheLogarithms()
    {
        // Arrange
        double l = Math.Log(4) + Math.Log(2) + Math.Log(2);

        // Act
        var sh = ExplainCell.FactorShares(Factors(4, 2, 0.5, @base: 0.004));

        // Assert
        CollectionAssert.AreEqual(new[] { "wind", "slope", "moisture", "fuel", "terrain" }, sh.Select(s => s.Key).ToArray());
        Assert.AreEqual(Math.Log(4) / l, sh[0].Share, 1e-12);
        Assert.AreEqual(Math.Log(2) / l, sh[1].Share, 1e-12);
        Assert.AreEqual(Math.Log(2) / l, sh[2].Share, 1e-12);
        Assert.AreEqual(0, sh[3].Share);
    }

    /// What:  factors of 1, zero or NaN give no share and no NaN.
    /// Why:   one bad factor turns every share into NaN.
    /// ELI18: A bad number counts for nothing.
    [TestMethod]
    [TestCategory("Explain")]
    public void FactorShares_NeutralAndInvalidFactors_ContributeNothing()
    {
        // Arrange
        // Act
        var zero = ExplainCell.FactorShares(Factors(1, 1, 1, @base: 0));
        var bad = ExplainCell.FactorShares(Factors(double.NaN, 0, 2, @base: 0));

        // Assert
        Assert.IsTrue(zero.All(s => s.Share == 0));
        Assert.AreEqual("moisture", bad[0].Key);
        Assert.AreEqual(1, bad[0].Share);
    }

    /// What:  the example of spec §10.4 on a burnt 28° gully cell.
    /// Why:   the main explanation of the application changes its words or numbers.
    /// ELI18: The program says why the fire runs uphill here.
    [TestMethod]
    [TestCategory("Explain")]
    public void Explain_BurntGullyCell_ReproducesTheSpecExample()
    {
        // Arrange
        TestWorld w = Example();

        // Act
        CellExplanation e = Explain(w);

        // Assert
        Assert.AreEqual("Running uphill here because: slope 28° upslope (about ×7.0), wind 25 km/h aligned with the gully (7 km/h drawn in by the fire), and dry litter (6 %). " + Text.SteepNote, e.Narrative[0]);
        Assert.AreEqual(5, e.Narrative.Length);
        Assert.AreEqual("Slope: 28° uphill along the spread → about ×7.0 (doubles every 10° uphill).", e.Narrative[1]);
        Assert.AreEqual("Wind: 25 km/h from the south speeds a creeping fire up from about 28 m/h in still air to about 139 m/h; about 7 km/h of it is air drawn in by the fire.", e.Narrative[2]);
        StringAssert.Matches(e.Narrative[3], new Regex(@"^Litter moisture 6 % \(7 % by the AFDRS equations; .+\) → ×1\.8\.$"));
        StringAssert.Matches(e.Narrative[4], new Regex(@"^Model check: outside the tested range here \(slope over 20°\)"));
        StringAssert.Matches(e.Narrative[4], new Regex(@"Wind here: ambient 25 \+ 0 terrain \+ 0 slope flow \+ 7 fire km/h\.$"));
        CollectionAssert.AreEqual(new double[] { 0, 0, 0.5, 9000, 9, 6, 0 }, new[] { e.X, e.Y, e.Ros, e.Intensity, e.FlameHeight, e.DeadFuelMoisture, e.ArrivalTime });
        Assert.AreEqual(SpreadDriver.WindAndSlope, e.Driver);
        Assert.AreEqual(28, e.SlopeDeg, 0.5);
        Assert.AreEqual(25, e.WindSpeed10 * 3.6, 5e-5);
        Assert.AreEqual(180, e.WindDir10, 5e-5);
        Assert.AreEqual(7, e.Factors.Slope);
    }

    /// What:  a very large wind factor is said in words, not as "×52".
    /// Why:   beginners read "×52" as absurd.
    /// ELI18: A strong wind makes a slow fire fast. The program says so in words.
    [TestMethod]
    [TestCategory("Explain")]
    public void Explain_LargeWindFactor_IsSaidInWords()
    {
        // Arrange
        TestWorld w = Example();
        w.SetWind(32 / 3.6, 315);
        Array.Clear(w.View.FireIndV);
        w.Factors = Factors(52, 1.2, 1, @base: 300 / 3600.0);

        // Act
        CellExplanation e = Explain(w);

        // Assert
        Assert.AreEqual("Wind: 32 km/h from the north-west turns a slow fire (about 300 m/h in still air) into a fast-running fire (about 16 km/h) — the main reason it is fast here.",
            e.Narrative.First(l => l.StartsWith("Wind:", StringComparison.Ordinal)));
        Assert.IsFalse(string.Join(" ", e.Narrative).Contains("×52", StringComparison.Ordinal));
    }

    /// What:  a light wind keeps its small multiplier.
    /// Why:   a light wind is described as the reason of a fast fire.
    /// ELI18: A light wind only pushes a little.
    [TestMethod]
    [TestCategory("Explain")]
    public void Explain_LightWindFactor_KeepsItsMultiplier()
    {
        // Arrange
        TestWorld w = Example();
        w.SetWind(32 / 3.6, 315);
        Array.Clear(w.View.FireIndV);
        w.Factors = Factors(1.2, 3, 1, @base: 300 / 3600.0);

        // Act
        string light = Explain(w).Narrative.First(l => l.StartsWith("Wind:", StringComparison.Ordinal));

        // Assert
        StringAssert.Matches(light, new Regex(@"is light: it only nudges the spread \(about ×1\.2, about 300 m/h → 360 m/h on flat ground\)\.$"));
    }

    /// What:  an unburnt cell uses the fire model's evaluation and says "If the fire reaches here".
    /// Why:   an unburnt cell is described as if it had burnt.
    /// ELI18: For ground with no fire yet, the program says what would happen.
    [TestMethod]
    [TestCategory("Explain")]
    public void Explain_UnburntCell_UsesTheCellEvaluation()
    {
        // Arrange
        var w = new TestWorld();
        w.SetWind(20 / 3.6, 270);
        w.Factors = Factors(6, 1, 1.3, fuel: 0.4);
        w.Evaluation = e =>
        {
            e.Ros = 0.05;
            e.Intensity = 1500;
            e.FlameHeight = 3;
            e.Driver = SpreadDriver.Wind;
            e.Validated = true;
        };

        // Act
        CellExplanation r = Explain(w, 300, 300);

        // Assert
        Assert.AreEqual(0.05, r.Ros);
        Assert.AreEqual(1500, r.Intensity);
        Assert.AreEqual(double.PositiveInfinity, r.ArrivalTime);
        StringAssert.Matches(r.Narrative[0], new Regex(@"^If the fire reaches here it would spread about 180 m/h because: wind 20 km/h, light fuel \(about ×0\.4\), and litter at 12 %\.$"));
        StringAssert.Matches(r.Narrative[^1], new Regex(@"^Model check: inside the tested range\."));
        Assert.IsTrue(r.Narrative.Length <= 5);
        Assert.IsTrue(r.Narrative.Any(l => l.StartsWith("Dry forest", StringComparison.Ordinal)));
    }

    /// What:  a head held at the forest speed limit is called a speed limit.
    /// Why:   the limit of the model is presented as an effect of the country.
    /// ELI18: The model has a top speed. The program says that the real fire could be faster.
    [TestMethod]
    [TestCategory("Explain")]
    public void Explain_HeadAtTheSpeedLimit_IsCalledASpeedLimit()
    {
        // Arrange
        TestWorld w = Example();
        w.Factors = Factors(62, 16, 1.8, terrain: 0.2, share: 0.1);

        // Act
        CellExplanation e = Explain(w);

        // Assert
        Assert.IsFalse(string.Join(" ", e.Narrative).Contains("steep-country", StringComparison.Ordinal));
        StringAssert.Matches(e.Narrative[0], new Regex(@"top-speed limit \(about ×0\.2; the real fire could be faster\)"));
        Assert.IsTrue(e.Narrative.Any(l => l.StartsWith("Speed limit:", StringComparison.Ordinal)));
    }

    /// What:  the wording of the back of the fire on a downhill slope.
    /// Why:   the back of the fire is explained with the head's factors.
    /// ELI18: At the back, the fire is slow because it goes against the wind.
    [TestMethod]
    [TestCategory("Explain")]
    public void Explain_BackOfTheFireDownhill_NamesThePosition()
    {
        // Arrange
        var w = new TestWorld(new WorldOptions { Elevation = (_, y) => 600 + Tan(15) * y });
        int k = w.Cell(0, 0);
        FireField f = w.View.Fire;
        f.BurnState[k] = (byte)BurnState.Burning;
        f.ArrivalTime[k] = 0;
        f.SpreadDir[k] = 180;
        f.Ros[k] = 0.003f;
        f.Driver[k] = (byte)SpreadDriver.Backing;
        w.View.Aux.Direction[k] = 0.1f;
        w.View.Aux.Attach[k] = 0.6f;
        w.Factors = Factors(1.2, 0.6, 1, terrain: 1.8, direction: 0.1);

        // Act
        CellExplanation e = Explain(w);

        // Assert
        StringAssert.Matches(e.Narrative[0], new Regex(@"^Backing slowly here because: being the back of the fire, creeping against the wind \(about 10 % of the head-fire speed\)"));
        Assert.IsTrue(e.Narrative.Any(l => l.StartsWith("Position: the back of the fire", StringComparison.Ordinal)));
        Assert.IsTrue(e.Narrative.Any(l => l.Contains("eruptive regime", StringComparison.Ordinal) && l.Contains("(model indicative)", StringComparison.Ordinal)));
        string? slope = e.Narrative.FirstOrDefault(l => l.StartsWith("Slope:", StringComparison.Ordinal));
        if (slope != null) StringAssert.Matches(slope, new Regex("head fire runs downhill .*this edge itself burns 15° downhill"));
    }

    static InsightEngine Engine(TestWorld w, InsightEngineOptions? o = null)
    {
        o ??= new InsightEngineOptions();
        o.StartTime = w.StartMs;
        return new InsightEngine(w.Terrain, w.Derived, w.Fuel, w.Features, o);
    }

    /// What:  a cell that cannot burn is explained as such, through the engine.
    /// Why:   rock or water gets a spread speed.
    /// ELI18: Nothing burns on bare rock.
    [TestMethod]
    [TestCategory("Explain")]
    public void ExplainAt_NonFuelCell_SaysThatNothingCanCarryTheFire()
    {
        // Arrange
        var w = new TestWorld();
        int k = w.Cell(0, 0);
        w.Fuel.Type[k] = (byte)FuelType.NonFuel;
        w.View.Fire.BurnState[k] = (byte)BurnState.NonFlammable;

        // Act
        CellExplanation e = Engine(w).ExplainAt(0, 0, w.View);

        // Assert
        StringAssert.Contains(e.Narrative[0], "nothing here can carry the fire");
        Assert.AreEqual(2, e.Narrative.Length);
    }

    /// What:  a point outside the grid, or not a number, is moved to an edge cell.
    /// Why:   a click outside the map stops the program.
    /// ELI18: A point off the map gives the nearest edge.
    [TestMethod]
    [TestCategory("Explain")]
    public void ExplainAt_PointOutsideTheGrid_ClampsToTheEdge()
    {
        // Arrange
        var w = new TestWorld();
        InsightEngine eng = Engine(w);
        double east = w.Grid.X0 + (w.Grid.Nx - 1) * w.Grid.CellSize, north = w.Grid.Y0 + (w.Grid.Ny - 1) * w.Grid.CellSize;

        // Act
        CellExplanation edge = eng.ExplainAt(1e6, -1e6, w.View);
        CellExplanation bad = eng.ExplainAt(double.NaN, double.PositiveInfinity, w.View);

        // Assert
        CollectionAssert.AreEqual(new[] { east, w.Grid.Y0, w.Grid.X0, north }, new[] { edge.X, edge.Y, bad.X, bad.Y });
    }

    /// What:  the fuel summary and the reason of the litter moisture: aspect, rain, user edit.
    /// Why:   "Why here?" gives a wrong reason for dry or wet litter.
    /// ELI18: The program says why the leaves are dry or wet.
    [TestMethod]
    [TestCategory("Explain")]
    public void MoistureReason_AspectRainAndEdit_NamesTheCause()
    {
        // Arrange
        var w = new TestWorld(new WorldOptions { Elevation = (x, _) => 600 + Tan(20) * x });
        int k = w.Cell(0, 0);
        w.Fuel.TimeSinceFire[k] = 2;
        w.Fuel.LastFireKind[k] = (byte)FireHistoryKind.PrescribedBurn;
        string summary = ExplainCell.LocalFuelSummary(w.Fuel, k);
        double now = w.StartMs + 3600e3;
        w.SetTime(3600);
        string Reason() => ExplainCell.MoistureReason(w.View, k, now);

        // Act
        w.View.MoistureAnomaly[k] = 1.5f;
        string shaded = Reason();
        w.View.MoistureAnomaly[k] = -2;
        string sunlit = Reason();
        w.View.Series.Hours.First(x => x.Time <= now && x.Time > now - 6 * 3.6e6).Precipitation = 3;
        string rain = Reason();
        w.Fuel.MoistureOffset = new float[w.N];
        w.Fuel.MoistureOffset[k] = 4;
        string edit = Reason();

        // Assert
        StringAssert.Matches(summary, new Regex(@"^Dry forest.* · prescribed burn 2 yr ago · litter .* t/ha \(\d+ % of max\)"));
        Assert.AreEqual("shaded west-facing slope", shaded);
        Assert.AreEqual("sunlit west-facing slope", sunlit);
        StringAssert.Matches(rain, new Regex(@"^rain \d h ago$"));
        Assert.AreEqual("user edit (+4 points)", edit);
    }

    static MoistureReasonParts Parts(double anomaly = -2.5, double rain = 1, double hours = 20, double dew = 0, double offset = 0) =>
        new() { Anomaly = anomaly, RainMemory = rain, HoursSinceRainEff = hours, Dew = dew, Offset = offset };

    /// What:  with the breakdown of the moisture module, the largest term is the reason.
    /// Why:   a small term is named as the cause.
    /// ELI18: The biggest cause is named.
    [TestMethod]
    [TestCategory("Explain")]
    public void MoistureReason_WithBreakdown_NamesTheLargestTerm()
    {
        // Arrange
        var w = new TestWorld(new WorldOptions { Elevation = (x, _) => 600 + Tan(20) * x });
        int k = w.Cell(0, 0);
        w.SetTime(3600);
        double now = w.StartMs + 3600e3;
        string Reason(MoistureReasonParts p) => ExplainCell.MoistureReason(w.View, k, now, p);

        // Act
        string[] reasons = [Reason(Parts()), Reason(Parts(rain: 4)), Reason(Parts(offset: -3)), Reason(Parts(anomaly: 0.1, rain: 0, hours: 0))];

        // Assert
        CollectionAssert.AreEqual(new[] { "sunlit west-facing slope", "rain 20 h ago", "user edit (-3 points)", "today's weather" }, reasons);
    }

    /// What:  the engine passes the moisture breakdown to "Why here?".
    /// Why:   the reason from the moisture module is lost.
    /// ELI18: The engine gives the moisture causes to the explanation.
    [TestMethod]
    [TestCategory("Explain")]
    public void ExplainAt_WithBreakdown_PassesItToTheMoistureLine()
    {
        // Arrange
        var w = new TestWorld(new WorldOptions { Elevation = (x, _) => 600 + Tan(20) * x });
        w.SetTime(3600);
        w.Factors = Factors(1.5, 1, 2.5);
        InsightEngine eng = Engine(w, new InsightEngineOptions { MoistureBreakdown = _ => Parts(dew: 6) });

        // Act
        CellExplanation e = eng.ExplainAt(0, 0, w.View);

        // Assert
        Assert.IsTrue(e.Narrative.Any(l => Regex.IsMatch(l, @"^Litter moisture 12 % \(12 % by the AFDRS equations; dew\) → ×2\.5\.$")), string.Join("\n", e.Narrative));
    }
}
