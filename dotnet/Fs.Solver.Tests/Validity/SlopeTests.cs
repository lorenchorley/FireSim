// The scenarios on made-up slopes of src/sim/validation/slope.test.ts (V1 to V5 and V11), in whole runs, with its marks.
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Tests.FireSpread;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class SlopeTests
{
    static double Tan(double degrees) => Math.Tan(degrees * SpreadKit.Deg);

    /// <summary>The rule for slopes: twice the speed for each ten degrees up, and never less than half of it down.</summary>
    static double Rule(double degrees)
    {
        double s = Math.Pow(2, Math.Abs(degrees) / 10);
        return degrees >= 0 ? Math.Min(16, s) : s / (2 * s - 1);
    }

    static Action<SimOptions> Coupled(double coupling) => o => o.Coupling = coupling;

    /// <summary>
    /// What:  V1. A calm fire on slopes of 10 and 20 degrees, against flat ground: twice the speed for each ten degrees up, and at least half of it down.
    /// Why:   the first thing that the app teaches about slopes would be wrong.
    /// ELI18: A fire goes fast up a hill and slowly down a hill. We measure how fast.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(0)]
    [DataRow(1)]
    public void Advance_CalmFireOnASlope_FollowsTheSlopeRule(double coupling)
    {
        // Arrange
        Watched Fire(double slope) => Watched.Run(new Synth
        {
            Extent = 1600, Cell = 10, Elevation = (x, _) => 500 + Tan(slope) * x, WindKmh = 0, Duration = 6 * Hour, Ignitions = [Synth.Point(-300, 0, 12)], Options = Coupled(coupling),
        }.Plain(), 6 * Hour, 1800);
        Watched level = Fire(0);
        double flat = level.Speed(-300, 0, 90, 30, 100), west = level.Speed(-300, 0, 270, 30, 100);
        Assert.IsLessThan(0.03, Math.Abs(west / flat - 1), "the calm fire on flat ground must be round");

        // Act
        var ratios = new List<(double Slope, double Up, double Down)>();
        foreach (var (slope, from, to) in new[] { (20.0, 100.0, 300.0), (10, 50, 200) })
        {
            Watched r = Fire(slope);
            ratios.Add((slope, r.Speed(-300, 0, 90, from, to) / flat, r.Speed(-300, 0, 270, 20, 60) / flat));
        }
        Record($"V1 coupling {coupling}", new { flatMh = flat, ratios = ratios.Select(r => new[] { r.Slope, r.Up, Rule(r.Slope), r.Down, Rule(-r.Slope) }) });

        // Assert
        foreach (var r in ratios)
        {
            Assert.IsLessThan(0.05, Math.Abs(r.Up / Rule(r.Slope) - 1), $"{r}");
            Assert.IsLessThan(0.05, Math.Abs(r.Down / Rule(-r.Slope) - 1), $"{r}");
            Assert.IsGreaterThanOrEqualTo(0.5, r.Down);
        }
    }

    /// <summary>
    /// What:  V2. The head of a line fire with 30 km/h of wind: the speed of the fuel formula on flat ground, twice that on 10 degrees uphill.
    /// Why:   wind and slope together would no longer multiply, and an uphill run would look too slow.
    /// ELI18: Wind pushes the fire up a slope. The slope of 10 degrees must make it two times faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(0)]
    [DataRow(1)]
    public void Advance_WindUpTheSlope_MultipliesTheTwo(double coupling)
    {
        // Arrange
        Watched Fire(double slope) => Watched.Run(new Synth
        {
            Elevation = (x, _) => 500 + Tan(slope) * x, WindKmh = 30, Duration = Hour, Ignitions = [Synth.Line((-400, -500), (-400, 500))], Options = Coupled(coupling),
        }.Plain(), Hour, 900);
        (double Speed, double Formula, double Wind) Measure(Watched r)
        {
            double u = r.WindKmh(-200, 200, 0);
            return (r.Speed(-400, 0, 90, 200, 600), r.Formula(0, 0, u, 8).Rw, u);
        }

        // Act
        var flat = Measure(Fire(0));
        var slope = Measure(Fire(10));
        Record($"V2 coupling {coupling}", new { flatMh = flat.Speed, flatFormula = flat.Formula, flatWind = flat.Wind, slopeMh = slope.Speed, twiceFormula = 2 * slope.Formula, slopeWind = slope.Wind });

        // Assert
        Assert.IsLessThan(0.01, Math.Abs(flat.Wind / 30 - 1), $"{flat}");
        Assert.IsLessThan(0.05, Math.Abs(flat.Speed / flat.Formula - 1), $"{flat}");
        Assert.IsLessThan(0.05, Math.Abs(slope.Speed / (2 * slope.Formula) - 1), $"{slope}");
        Assert.IsLessThan(0.1, Math.Abs(slope.Wind / 30 - 1), $"{slope}");
    }

    /// <summary>
    /// What:  V3. A fire with the wind across a slope of 20 degrees goes between the two, in the direction of their sum, at 1.2 times the wind speed run at most.
    /// Why:   the slope would multiply a wind that does not blow up it.
    /// ELI18: The wind blows along the hill. The fire goes a little uphill, but the hill does not make it much faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(0)]
    [DataRow(1)]
    public void Advance_WindAcrossTheSlope_HeadsBetweenTheTwo(double coupling)
    {
        // Arrange
        Watched r = Watched.Run(new Synth
        {
            Elevation = (x, _) => 500 + Tan(20) * x, WindKmh = 25, WindFromDeg = 180, Duration = Hour, Ignitions = [Synth.Point(-300, -600, 30)], Options = Coupled(coupling),
        }.Plain(), Hour, 900);
        float[] arrival = r.Arrival;
        var (r0, rw) = r.Formula(-300, -300, r.WindKmh(-300, -300, -300), 8);
        double sum = Math.Atan2((Rule(20) - 1) * r0, rw - r0) / SpreadKit.Deg;

        // Act
        double head = Enumerable.Range(0, 361).Select(i => -60 + 0.5 * i).MaxBy(a => Arrivals.Reach(r.Grid, arrival, Hour, -300, -600, a));
        double speed = r.Speed(-300, -600, head, 300, 900);
        Record($"V3 coupling {coupling}", new { head, vectorSum = sum, r0, rw, speedMh = speed, ratio = speed / rw });

        // Assert
        Assert.IsLessThanOrEqualTo(5, Math.Abs(Units.AngleDiffDeg(head, sum)), $"head {head}, sum {sum}");
        Assert.IsLessThanOrEqualTo(1.2 * rw, speed);
    }

    static readonly Lazy<(Watched Slope, Watched Flat, Dictionary<double, double> Heads)> Night = new(() =>
    {
        var origin = new LatLon { Lat = -33.715, Lon = 150.285 };
        double start = Time.LmstToUtc("2025-12-20", 13, origin.Lon);
        WeatherSeries weather = Presets.WeatherPresets["hot-nw-sw-change"].Build(start, 14, new PresetSite { Location = origin, SourceElevation = 500 });
        // No wind, so that the slowing at night is that of the fuel.
        foreach (WeatherHour h in weather.Hours) (h.WindSpeed10, h.WindGust10) = (0, 0);
        var heads = new Dictionary<double, double>();
        Synth flat = new() { Cell = 10, StartUtc = DateTime.UnixEpoch.AddMilliseconds(start), Duration = 14 * Hour, Weather = weather, Ignitions = [Synth.Point(-600, 0, 20)] };
        return (Watched.Run(flat with { Elevation = (x, _) => 500 + Tan(20) * x }, 13 * Hour, 1800, (sim, t) => heads[t] = sim.Stats().HeadRos), Watched.Run(flat, 13 * Hour, 1800), heads);
    });

    /// <summary>
    /// What:  V5, first part. On a slope of 20 degrees without wind, the head at 02:00 has at most 35 % of its speed of 14:30.
    /// Why:   the fire would run through the night as by day.
    /// ELI18: At night the litter gets wet. The fire must become slow.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_NightOnASlope_SlowsTheHead()
    {
        // Arrange
        var heads = Night.Value.Heads;

        // Act
        double afternoon = 3600 * heads[1.5 * Hour], night = 3600 * heads[13 * Hour];
        Record("V5 head", new { at1430 = afternoon, at0200 = night, ratio = night / afternoon });

        // Assert
        Assert.IsLessThanOrEqualTo(0.35 * afternoon, night);
    }

    /// <summary>
    /// What:  V5, second part. Between 19:30 and 22:00 the fire backs down the slope with at least half the speed of the fire on flat ground.
    /// Why:   the app would teach that a fire above you is safe at night.
    /// ELI18: A fire also comes down a hill at night. It is slow, but it does not stop.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_NightOnASlope_KeepsBackingDown()
    {
        // Arrange
        static double Speed(Watched r, Func<double, bool> direction)
        {
            FireField f = r.Sim.StateView().Fire;
            return 3600 * Watched.Median(Enumerable.Range(0, f.Ros.Length)
                .Where(k => f.ArrivalTime[k] >= 6.5 * Hour && f.ArrivalTime[k] <= 9 * Hour && direction(f.SpreadDir[k]) && f.Driver[k] != (byte)SpreadDriver.Spotting).Select(k => (double)f.Ros[k]));
        }

        // Act
        double down = Speed(Night.Value.Slope, d => Math.Abs(Units.AngleDiffDeg(d, 270)) <= 45), flat = Speed(Night.Value.Flat, _ => true);
        Record("V5 backing", new { downMh = down, flatMh = flat });

        // Assert
        Assert.IsGreaterThanOrEqualTo(0.5 * flat, down);
    }

    /// <summary>
    /// What:  V5, third part. The run through the night gives the card on the slowing at night.
    /// Why:   the fire slows and the screen does not say why.
    /// ELI18: The fire becomes slow at night. The program must explain it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_NightOnASlope_GivesTheNightCard()
    {
        // Arrange
        Watched r = Night.Value.Slope;
        // Act
        bool shown = r.Has(InsightKind.NightSlowdown);
        // Assert
        Assert.IsTrue(shown, r.Kinds);
    }

    static readonly Dictionary<bool, Watched> Ridges = [];

    /// <summary>V4: a ridge of 300 m with sides of 25 degrees, 20 km/h of wind across it, and a line fire at its foot.</summary>
    static Watched Ridge(bool mountain)
    {
        lock (Ridges)
        {
            if (Ridges.TryGetValue(mountain, out Watched? known)) return known;
            return Ridges[mountain] = Watched.Run(new Synth
            {
                Extent = 4000, Elevation = (x, _) => 500 + Math.Max(0, 300 - Tan(25) * Math.Abs(x)), Duration = 3 * Hour, Ignitions = [Synth.Line((-750, -600), (-750, 600))],
                Options = o => o.MountainPhenomena = mountain,
            }, 3 * Hour, 1800);
        }
    }

    /// <summary>The share of the burnt cells between x0 and x1 that burnt for one of these reasons.</summary>
    static double Share(Watched r, double x0, double x1, params SpreadDriver[] reasons)
    {
        FireField f = r.Sim.StateView().Fire;
        var burnt = new List<SpreadDriver>();
        for (double x = x0; x <= x1; x += 30)
            for (double y = -300; y <= 300; y += 30)
            {
                int k = Grid.CellAt(r.Grid, x, y);
                if (float.IsFinite(f.ArrivalTime[k])) burnt.Add((SpreadDriver)f.Driver[k]);
            }
        return burnt.Count(reasons.Contains) / (double)Math.Max(1, burnt.Count);
    }

    /// <summary>
    /// What:  V4. The front has at most 40 % of its speed one or two cells after the top of a ridge.
    /// Why:   the app would show a fire that runs down the far side as fast as it came up.
    /// ELI18: A fire runs up a hill. After the top it must become slow.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_RidgeCrest_SlowsTheRun()
    {
        // Arrange
        Watched r = Ridge(true);
        float[] ros = r.Sim.StateView().Fire.Ros;
        double At(double x) => 3.6 * Watched.Median(new double[] { -150, -60, 0, 60, 150 }.Select(y => (double)ros[Grid.CellAt(r.Grid, x, y)]));

        // Act
        double before = At(-30), after = Math.Min(At(30), At(60));
        Record("V4 crest", new { beforeKmh = before, afterKmh = after });

        // Assert
        Assert.IsLessThanOrEqualTo(0.4 * before, after);
    }

    /// <summary>
    /// What:  V4. The slope is the reason on 80 % of the side towards the wind, and on 10 % of the far side at most.
    /// Why:   "Why here?" would say "uphill" for a fire that goes down.
    /// ELI18: The program says why each place burnt. It must say "slope" only where the fire went up.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_RidgeCrest_NamesTheSlopeOnlyBeforeIt()
    {
        // Arrange
        Watched r = Ridge(true);

        // Act
        double windward = Share(r, -450, -60, SpreadDriver.Slope, SpreadDriver.WindAndSlope), lee = Share(r, 60, 400, SpreadDriver.Slope, SpreadDriver.WindAndSlope);
        Record("V4 reasons", new { windward, lee });

        // Assert
        Assert.IsGreaterThanOrEqualTo(0.8, windward);
        Assert.IsLessThanOrEqualTo(0.1, lee);
    }

    /// <summary>
    /// What:  V4. Without the mountain phenomena, 80 % of the far side burns against the slope or with the wind.
    /// Why:   the change of the reason at the top would depend on an option.
    /// ELI18: After the top the fire goes down. The reason must be "backing" or "wind".
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_RidgeWithoutMountainPhenomena_BacksDownTheFarSide()
    {
        // Arrange
        Watched r = Ridge(false);
        // Act
        double share = Share(r, 60, 400, SpreadDriver.Backing, SpreadDriver.Wind);
        Record("V4 without mountain phenomena", new { share });
        // Assert
        Assert.IsGreaterThanOrEqualTo(0.8, share);
    }

    /// <summary>
    /// What:  V4. The card on the top of a ridge comes, with and without the mountain phenomena.
    /// Why:   the fire slows at the top and the screen does not say why.
    /// ELI18: The fire is slower after the top of the hill. The program must explain it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(true)]
    [DataRow(false)]
    public void Advance_RidgeCrest_GivesItsCard(bool mountain)
    {
        // Arrange
        Watched r = Ridge(mountain);
        // Act
        bool shown = r.Has(InsightKind.RidgeCrest);
        // Assert
        Assert.IsTrue(shown, r.Kinds);
    }

    /// <summary>
    /// What:  V11. In a steep gully (30 degrees, sides of 25 degrees) the fire runs 1.8 times as fast as on the open slope beside it, with the cards on
    ///        eruptive fires and gullies, and "Why here?" says that the figure is indicative.
    /// Why:   the most deadly place on a hill would look like any other.
    /// ELI18: A narrow gully works like a chimney. The fire in it must be much faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(0)]
    [DataRow(1)]
    public void Advance_SteepGully_RunsFasterThanTheOpenSlope(double coupling)
    {
        // Arrange
        double wall = 60 / Tan(25);
        Ignition At(double x, string id) => new() { Id = id, Kind = IgnitionKind.Point, Points = [(x, -600)], Time = 0, Radius = 20, Origin = IgnitionOrigin.Observed };
        Watched r = Watched.Run(new Synth
        {
            Extent = 1600, Cell = 10, WindKmh = 0, Duration = 3 * Hour, MoisturePct = 8, Ignitions = [At(-300, "g"), At(400, "o")], Options = Coupled(coupling),
            Elevation = (x, y) => 500 + Tan(30) * y + (Math.Abs(x + 300) < wall ? Tan(25) * Math.Abs(x + 300) - 60 : 0),
        }, 2.5 * Hour, 1800);
        float[] arrival = r.Arrival;
        double Pace(double x) => 3600 * 200 / (Arrivals.At(r.Grid, arrival, x, -300) - Arrivals.At(r.Grid, arrival, x, -500));

        // Act
        double gully = Pace(-300), open = Pace(400);
        var reason = (SpreadDriver)r.Sim.StateView().Fire.Driver[Grid.CellAt(r.Grid, -300, -350)];
        string why = string.Join(' ', r.Sim.Explain(-300, -350).Narrative);
        Record($"V11 coupling {coupling}", new { gullyMh = gully, openMh = open, ratio = gully / open, reason = reason.ToString() });

        // Assert
        Assert.IsGreaterThanOrEqualTo(1.8, gully / open, $"{gully} and {open} m/h");
        Assert.IsTrue(r.Has(InsightKind.EruptiveSlope) && r.Has(InsightKind.GullyChimney), r.Kinds);
        Assert.AreEqual(SpreadDriver.Eruptive, reason);
        StringAssert.Contains(why, "indicative");
    }
}
