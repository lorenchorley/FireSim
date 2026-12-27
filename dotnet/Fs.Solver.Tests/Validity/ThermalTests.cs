// The winds of the slopes and the moisture of the litter on the bundled sites, src/sim/validation/thermal.test.ts (V6 to V8), with its marks.
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.SimRuns;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;
using Land = Fs.Solver.Core.Terrain;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class ThermalTests
{
    /// <summary>The cell that can burn nearest to the middle, with a slope and an aspect in the range, as an ignition of 60 m.</summary>
    static Ignition OnSlope(ScenarioData s, double aspect, double tolerance)
    {
        Land t = s.Terrain;
        GridSpec g = t.Grid;
        double X(int k) => g.X0 + k % g.Nx * g.CellSize;
        double Y(int k) => g.Y0 + k / g.Nx * g.CellSize;
        int best = Enumerable.Range(0, t.Elevation.Length)
            .Where(k => k % g.Nx >= 20 && k % g.Nx < g.Nx - 20 && k / g.Nx >= 20 && k / g.Nx < g.Ny - 20 && t.SlopeDeg[k] is >= 15 and <= 30 && s.Fuel.Type[k] > 1)
            .Where(k => Math.Abs((t.AspectDeg[k] - aspect + 540) % 360 - 180) <= tolerance).MinBy(k => X(k) * X(k) + Y(k) * Y(k));
        return Synth.Point(X(best), Y(best), 60);
    }

    static Watched Run(ScenarioData s, QualityTier tier, double until, double every = 1800, Action<Simulation, double>? look = null, bool heating = true) =>
        Watched.Run(new Synth { Given = s, Tier = tier, Heating = heating }, until, every, look);

    static ScenarioData Dry(ScenarioData s, params Ignition[] ignitions) => DemoScenarios.WithIgnitions(s, ignitions, o => o.Embers = false);

    static readonly Dictionary<QualityTier, Watched> Nights = [];

    /// <summary>V6: a calm night at Katoomba with a fire, to 03:00. The Standard tier starts at 01:00.</summary>
    static Watched Night(QualityTier tier)
    {
        lock (Nights)
        {
            if (Nights.TryGetValue(tier, out Watched? known)) return known;
            bool fast = tier == QualityTier.Fast;
            double hours = fast ? 8 : 2;
            ScenarioData s = DemoScenarios.Demo(preset: "calm-night-katabatic", startCivil: fast ? (2025, 3, 15, 19) : (2025, 3, 16, 1), duration: hours * Hour);
            return Nights[tier] = Run(Dry(s, OnSlope(s, 270, 40)), tier, hours * Hour);
        }
    }

    /// <summary>
    /// What:  V6. At 03:00 the air flows down at 0.5 to 3 m/s on 60 % of the slopes over 10 degrees, and the valley floor has less than 2 m/s.
    /// Why:   the fire at night would get the wrong wind on every slope.
    /// ELI18: Cold air is heavy. At night it flows down the hills.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void Advance_CalmNight_DrainsTheSlopes(QualityTier tier)
    {
        // Arrange
        Watched r = Night(tier);
        SimStateView v = r.Sim.StateView();
        Land t = r.Sim.Terrain;
        double Speed(int k) => Size(v.WindU[k], v.WindV[k]);
        bool Down(int k)
        {
            var (ax, ay) = Units.AzimuthToUnit(t.AspectDeg[k]);
            return Speed(k) is >= 0.5 and <= 3 && (v.WindU[k] * ax + v.WindV[k] * ay) / Speed(k) >= 0.5;
        }

        // Act
        int[] cells = [.. Enumerable.Range(0, t.Elevation.Length)], slopes = [.. cells.Where(k => t.SlopeDeg[k] > 10 && float.IsFinite(t.AspectDeg[k]) && !(v.Aux.FrontDist[k] < 2000))];
        double share = slopes.Count(Down) / (double)slopes.Length, valley = cells.Where(k => v.Derived.HeightAboveValley[k] < 20 && t.SlopeDeg[k] < 5).Average(Speed);
        Record($"V6 {tier}", new { share, valleyMs = valley });

        // Assert
        Assert.IsGreaterThanOrEqualTo(0.6, share);
        Assert.IsLessThan(2, valley);
    }

    static double Size(double x, double y) => Math.Sqrt(x * x + y * y);

    /// <summary>
    /// What:  V6. The night gives the card on the air that flows down, and in the Fast tier also the one on the slow fire or on the warm belt.
    /// Why:   the wind turns at night and the screen does not say why.
    /// ELI18: The air flows down the hills at night. The program must explain it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void Advance_CalmNight_GivesTheCardsOfTheNight(QualityTier tier)
    {
        // Arrange
        Watched r = Night(tier);
        // Act
        bool drainage = r.Has(InsightKind.KatabaticWind), slowOrWarm = r.Has(InsightKind.NightSlowdown) || r.Has(InsightKind.ThermalBelt);
        // Assert
        Assert.IsTrue(drainage && (slowOrWarm || tier != QualityTier.Fast), r.Kinds);
    }

    /// <summary>The slopes over 10 degrees in the sun, and those in the shade, at a time.</summary>
    static (int[] Sun, int[] Shade) Light(ScenarioData s, double seconds)
    {
        Land t = s.Terrain;
        double at = s.StartTime + seconds * 1000;
        SolarPosition sun = Solar.SolarPosition(at, t.Grid.Origin.Lat, t.Grid.Origin.Lon);
        InsolationResult light = Solar.Insolation(t, at);
        double z = (90 - sun.Elevation) * Units.Deg;
        double Face(int k) => Math.Cos(t.SlopeDeg[k] * Units.Deg) * Math.Cos(z) + Math.Sin(t.SlopeDeg[k] * Units.Deg) * Math.Sin(z) * Math.Cos((sun.Azimuth - t.AspectDeg[k]) * Units.Deg);
        int[] slopes = [.. Enumerable.Range(0, t.Elevation.Length).Where(k => t.SlopeDeg[k] > 10 && float.IsFinite(t.AspectDeg[k]))];
        return ([.. slopes.Where(k => Face(k) > 0.5 && light.Shaded[k] == 0)], [.. slopes.Where(k => !(Face(k) > 0.5 && light.Shaded[k] == 0) && (light.Shaded[k] != 0 || Face(k) < 0.1))]);
    }

    /// <summary>The part of a wind (u, v) that goes up the slope.</summary>
    static double Up(Land t, int k, double u, double v)
    {
        var (ax, ay) = Units.AzimuthToUnit(t.AspectDeg[k]);
        return -(u * ax + v * ay);
    }

    sealed record Hourly(double Sun, double Shade, double WetterSouthEast);

    /// <summary>V7: a mild spring day in the Grose valley, 11:00 to 15:00, with a fire on a sunny slope. By hour of the clock.</summary>
    static readonly Lazy<(Watched Run, Dictionary<int, Hourly> At)> Day = new(() =>
    {
        ScenarioData whole = DemoScenarios.Demo(site: "grose", preset: "mild-spring-hr", startCivil: (2025, 10, 15, 11), duration: 4 * Hour);
        ScenarioData s = Dry(whole, OnSlope(whole, 330, 30));
        Land t = s.Terrain;
        var at = new Dictionary<int, Hourly>();
        Watched r = Run(s, QualityTier.Fast, 4 * Hour, 1800, (sim, time) =>
        {
            if (time % Hour != 0) return;
            SimStateView v = sim.StateView();
            var (sun, shade) = Light(s, time);
            double Wind(int[] cells) => Watched.Median(cells.Select(k => Up(t, k, (double)v.WindU[k] - v.WindBgU[k], (double)v.WindV[k] - v.WindBgV[k]) + v.SlopeFlowS[k]));
            double Litter(double from, double to) =>
                Watched.Median(Enumerable.Range(0, t.Elevation.Length).Where(k => t.SlopeDeg[k] is >= 25 and <= 35 && t.AspectDeg[k] >= from && t.AspectDeg[k] <= to).Select(k => (double)v.Moisture[k]));
            at[11 + (int)(time / Hour)] = new Hourly(Wind(sun), Wind(shade), Litter(112.5, 157.5) - Litter(292.5, 337.5));
        });
        Record("V7 fast", at);
        return (r, at);
    });

    /// <summary>
    /// What:  V7. Each hour of the afternoon the air goes up the sunny slopes at 0.8 to 3 m/s, faster than in the shade, and less than 0.5 m/s there.
    /// Why:   the fire by day would miss the wind that takes it uphill.
    /// ELI18: The sun warms a slope. Warm air goes up along it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_SunnyDay_SendsAirUpTheSunnySlopes()
    {
        // Arrange
        var hours = Day.Value.At;
        // Act
        string wrong = string.Join(' ', hours.Where(h => !(h.Value.Sun is >= 0.8 and <= 3 && h.Value.Shade < h.Value.Sun && h.Value.Shade < 0.5)));
        // Assert
        Assert.HasCount(4, hours);
        Assert.AreEqual("", wrong);
    }

    /// <summary>
    /// What:  V7. The day gives the card on the air that goes up the slopes.
    /// Why:   the wind of the day has no explanation on the screen.
    /// ELI18: The air goes up the sunny hills. The program must explain it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_SunnyDay_GivesTheUpslopeWindCard()
    {
        // Arrange
        Watched r = Day.Value.Run;
        // Act
        bool shown = r.Has(InsightKind.AnabaticWind);
        // Assert
        Assert.IsTrue(shown, r.Kinds);
    }

    /// <summary>
    /// What:  V7. At 14:00 and 15:00 the litter on slopes of about 30 degrees that face south-east is 1.2 to 3.5 points wetter than on those that face north-west.
    /// Why:   the shady side of a hill would burn like the sunny side.
    /// ELI18: The sun dries the leaves on one side of the hill. The other side stays wetter.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(14)]
    [DataRow(15)]
    public void Advance_SunnyAfternoon_LeavesTheShadySideWetter(int hour)
    {
        // Arrange
        var hours = Day.Value.At;
        // Act
        double wetter = hours[hour].WetterSouthEast;
        // Assert
        Assert.IsTrue(wetter is >= 1.2 and <= 3.5, $"{wetter} points");
    }

    /// <summary>
    /// What:  V7 with the 3-D air. The wind that the heating makes, from a run with it and one without, goes up the sunny slopes at 0.8 to 3 m/s, and
    ///        faster than in the shade, at 13:00, 14:00 and 15:00.
    /// Why:   the full air model would miss the wind of the slopes, or count it twice.
    /// ELI18: We run the same day with the sun and without it. The difference must be a wind that goes up the hills.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_SunnyDayInThe3DAir_SendsAirUpTheSunnySlopes()
    {
        // Arrange
        ScenarioData s = Dry(DemoScenarios.Demo(site: "grose", preset: "mild-spring-hr", startCivil: (2025, 10, 15, 11), duration: 4 * Hour));
        Land t = s.Terrain;
        Dictionary<double, (float[] U, float[] V, float[] S)> Winds(bool heating)
        {
            var at = new Dictionary<double, (float[], float[], float[])>();
            Run(s, QualityTier.Standard, 4 * Hour, 1800, (sim, time) =>
            {
                SimStateView v = sim.StateView();
                if (time % Hour == 0) at[time] = ([.. v.WindU], [.. v.WindV], [.. v.SlopeFlowS]);
            }, heating);
            return at;
        }

        // Act
        var on = Winds(true);
        var off = Winds(false);
        var hours = new List<(int Hour, double Sun, double Shade)>();
        foreach (int h in new[] { 2, 3, 4 })
        {
            var (a, b) = (on[h * Hour], off[h * Hour]);
            // The small slope wind is already partly in the wind of the fire: that part is taken off before it is added.
            double Wind(int k) => Up(t, k, (double)a.U[k] - b.U[k], (double)a.V[k] - b.V[k]) - (a.S[k] >= 0 ? Math.Max(0, a.S[k] - 1.5) : a.S[k]) + a.S[k];
            var (sun, shade) = Light(s, h * Hour);
            hours.Add((11 + h, Watched.Median(sun.Select(Wind)), Watched.Median(shade.Select(Wind))));
        }
        Record("V7 standard", hours.Select(h => new[] { h.Hour, h.Sun, h.Shade }));

        // Assert
        Assert.AreEqual("", string.Join(' ', hours.Where(h => !(h.Sun is >= 0.8 and <= 3 && h.Shade < h.Sun))));
    }

    /// <summary>
    /// What:  V8. At Katoomba on a spring afternoon the gullies that face south are at least 2 points wetter than the slopes that face north.
    /// Why:   a wet gully, where a fire often stops, would burn like the rest.
    /// ELI18: A gully in the shade stays wet. A slope in the sun is dry.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_SpringAfternoon_LeavesTheSouthGulliesWetter()
    {
        // Arrange
        ScenarioData s = DemoScenarios.Demo(preset: "mild-spring-hr", startCivil: (2025, 10, 15, 15), duration: Hour);
        float[] litter = Run(Dry(s), QualityTier.Fast, 600, 600).Sim.StateView().Moisture;
        Land t = s.Terrain;

        // Act
        double gullies = Mean(litter, k => t.Landform[k] == (byte)Landform.Gully && t.AspectDeg[k] is >= 135 and <= 225);
        double north = Mean(litter, k => t.SlopeDeg[k] > 10 && t.AspectDeg[k] is >= 292.5f or <= 22.5f);
        Record("V8 day", new { gullies, north });

        // Assert
        Assert.IsGreaterThanOrEqualTo(2, gullies - north);
    }

    static double Mean(float[] field, Func<int, bool> where) => Enumerable.Range(0, field.Length).Where(where).Average(k => (double)field[k]);

    /// <summary>
    /// What:  V8. At 05:00 after a calm night the belt halfway up the slopes is at least 3 points drier and 1 degree warmer than the valley floor.
    /// Why:   the part of the hill where a fire stays awake at night would look like the wet valley.
    /// ELI18: Cold, wet air lies in the valley at night. Higher on the hill it is warmer and drier.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_CalmNight_KeepsTheBeltAboveTheValleyDryAndWarm()
    {
        // Arrange
        ScenarioData s = DemoScenarios.Demo(preset: "calm-night-katabatic", startCivil: (2025, 3, 15, 20), duration: 9 * Hour);
        SimStateView v = Run(Dry(s), QualityTier.Fast, 9 * Hour, Hour).Sim.StateView();
        float[] height = v.Derived.HeightAboveValley;
        bool Belt(int k) => Math.Abs(height[k] - v.Night.HInv) <= 75;
        bool Floor(int k) => height[k] < 20 && s.Terrain.SlopeDeg[k] < 5;

        // Act
        double drier = Mean(v.Moisture, Floor) - Mean(v.Moisture, Belt), warmer = Mean(v.AirT, Belt) - Mean(v.AirT, Floor);
        Record("V8 night", new { drier, warmer });

        // Assert
        Assert.IsGreaterThanOrEqualTo(3, drier);
        Assert.IsGreaterThan(1, warmer);
    }
}
