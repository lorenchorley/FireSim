// The numeric helpers of src/core (grid, geo, units, physics) and src/sim/records.ts, with the expected values of
// their TypeScript tests (core/grid.test.ts, fuel/moisture/corePhysics.test.ts, fuel/moisture/night.test.ts).
using Fs.Solver.Core;
using Fs.Solver.Sim;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class CoreHelperTests
{
    private const double H = 3.6e6;

    private static GridSpec Grid1Km() => Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, 1000, 10);

    private static double Utc(int y, int month, int day, int hour) =>
        new DateTimeOffset(y, month, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static StableNightState Fresh(double dTheta, NightTemplate? template = null)
    {
        StableNightState s = Physics.InitialStableNight(template);
        s.DTheta = dTheta;
        return s;
    }

    private static StableNightInput Night(double time, double u10 = 1, double cloud = 0) =>
        new() { Time = time, SunElevation = -10, HoursSinceSunrise = 15, U10 = u10, CloudPct = cloud, Rain24 = 0 };

    /// <summary>
    /// What:  a square grid is centred on its origin and finds its middle cell.
    /// Why:   every raster of a scenario would be shifted.
    /// ELI18: The grid is around the centre point.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void MakeGridSpec_OneKilometre_IsCentredOnTheOrigin()
    {
        // Arrange, Act
        GridSpec g = Grid1Km();

        // Assert
        Assert.AreEqual(100, g.Nx);
        Assert.AreEqual(-g.X0, g.X0 + (g.Nx - 1) * g.CellSize, 1e-9);
        Assert.IsGreaterThan(0, Grid.CellAt(g, 0, 0));
        Assert.AreEqual(-1, Grid.CellAt(g, 1e6, 0));
    }

    /// <summary>
    /// What:  gradient, bilinear sample and box blur of a plane and of a constant.
    /// Why:   slopes, wind interpolation and smoothing use them.
    /// ELI18: The slope of a flat tilted surface is constant. A blur of a constant does not change it.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void Gradient_Plane_GivesItsSlopes()
    {
        // Arrange
        GridSpec g = Grid1Km();
        var f = new float[g.Nx * g.Ny];
        var three = new float[g.Nx * g.Ny];
        Array.Fill(three, 3f);
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++) f[j * g.Nx + i] = (float)(0.5 * i * g.CellSize - 0.25 * j * g.CellSize);

        // Act
        var (dx, dy) = Grid.Gradient(g, f);
        double sample = Grid.SampleBilinear(g, f, g.X0 + 15, g.Y0);
        float blurred = Grid.BoxBlur(g, three, 4)[1234];

        // Assert
        Assert.AreEqual(0.5, dx[5050], 5e-6);
        Assert.AreEqual(-0.25, dy[5050], 5e-6);
        Assert.AreEqual(0.5, dx[0], 5e-6);
        Assert.AreEqual(7.5, sample, 5e-5);
        Assert.AreEqual(3, blurred, 5e-6);
    }

    /// <summary>
    /// What:  the local projection and the tile maths go there and back.
    /// Why:   data would land at the wrong place.
    /// ELI18: C# changes a position to metres and back.
    /// </summary>
    [TestMethod]
    [TestCategory("Geo")]
    public void ToLocal_NearTheOrigin_RoundTripsAndMatchesHaversine()
    {
        // Arrange
        var p = new LocalProjection(new LatLon { Lat = -33.71, Lon = 150.31 });
        var q = new LatLon { Lat = -33.73, Lon = 150.34 };

        // Act
        var (x, y) = p.ToLocal(q);
        LatLon back = p.ToLatLon(x, y);
        var (tx, ty) = Geo.LonLatToTileFrac(-33.71, 150.31, 13);
        LatLon tile = Geo.TileFracToLonLat(tx, ty, 13);

        // Assert
        Assert.AreEqual(q.Lat, back.Lat, 5e-10);
        Assert.AreEqual(1, Math.Sqrt(x * x + y * y) / Geo.Haversine(p.Origin, q), 5e-4);
        Assert.AreEqual(-33.71, tile.Lat, 5e-9);
        Assert.AreEqual(150.31, tile.Lon, 5e-9);
    }

    /// <summary>
    /// What:  a north-westerly blows to the south-east, and the direction comes back.
    /// Why:   a sign error turns the whole wind field.
    /// ELI18: Wind from the north-west goes to the south-east.
    /// </summary>
    [TestMethod]
    [TestCategory("Units")]
    public void WindToUV_NorthWesterly_BlowsToTheSouthEast()
    {
        // Arrange, Act
        var (u, v) = Units.WindToUV(10, 315);
        var (speed, dir) = Units.UvToWind(u, v);

        // Assert
        Assert.IsGreaterThan(0, u);
        Assert.IsLessThan(0, v);
        Assert.AreEqual(10, speed, 5e-3);
        Assert.AreEqual(315, dir, 5e-3);
        Assert.AreEqual(20, Units.AngleDiffDeg(10, 350), 5e-3);
        Assert.AreEqual("SSW", Units.CompassName(200));
        Assert.AreEqual("south-west", Units.CompassWord(215));
        Assert.AreEqual("", Units.CompassWord(double.NaN));
    }

    /// <summary>
    /// What:  saturation pressure, ISA pressure, potential temperature, density and VPD have their reference values.
    /// Why:   moisture and air would start from wrong constants.
    /// ELI18: The basic formulas of the air give the known numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void Esat_ReferenceValues_MatchTheSpec()
    {
        // Assert
        Assert.AreEqual(6.112, Physics.Esat(0), 5e-7);
        Assert.AreEqual(23.3695, Physics.Esat(20), 5e-4);
        Assert.AreEqual(56.3116, Physics.Esat(35), 5e-4);
        Assert.AreEqual(2.8677, Physics.Esat(-10), 5e-4);
        Assert.AreEqual(60, Physics.RhFromTd(25, Physics.DewPointC(25, 60)), 5e-10);
        Assert.AreEqual(100, Physics.RhFromTd(20, 25));
        Assert.IsTrue(double.IsFinite(Physics.DewPointC(20, 0)));
        Assert.AreEqual(1013.25, Physics.PressureIsa(0), 5e-7);
        Assert.AreEqual(898.75, Physics.PressureIsa(1000), 5e-2);
        Assert.AreEqual(794.95, Physics.PressureIsa(2000), 5e-2);
        Assert.AreEqual(1, Physics.Exner(1000));
        Assert.AreEqual(302.108, Physics.Theta(20, 900), 5e-3);
        Assert.AreEqual(1.20433, Physics.AirDensity(20, 1013.25), 5e-5);
        Assert.AreEqual(3.3965, Physics.VpdKpa(30, 20), 5e-4);
        Assert.AreEqual(0, Physics.VpdKpa(30, 120));
        Assert.AreEqual(0.5, Physics.Logistic(0));
    }

    /// <summary>
    /// What:  the local date is the UTC date 12 hours later, the fire season starts in July, and solar time follows the longitude.
    /// Why:   fire history would be dated one day or one season wrong.
    /// ELI18: C# gives the correct day and fire season for a time.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void LocalDate_NswStamps_GivesDateAndSeason()
    {
        // Assert
        Assert.AreEqual("2019-10-26", Physics.LocalDate(Utc(2019, 10, 25, 13)));
        Assert.AreEqual("2013-01-12", Physics.LocalDate(Utc(2013, 1, 12, 0)));
        Assert.AreEqual("2000-02-29", Physics.LocalDate(Utc(2000, 2, 29, 0)));
        Assert.AreEqual("1969-12-31", Physics.LocalDate(Utc(1969, 12, 31, 0)));
        Assert.AreEqual(2019, Physics.Season(Utc(2019, 12, 19, 3)));
        Assert.AreEqual(2019, Physics.Season(Utc(2020, 1, 2, 3)));
        Assert.AreEqual(2020, Physics.Season(Utc(2020, 8, 2, 3)));
        Assert.AreEqual(14.02, Physics.LmstHour(Utc(2026, 10, 15, 4), 150.3), 5e-10);
        Assert.AreEqual(6.02, Physics.LmstHour(Utc(2026, 10, 15, 20), 150.3), 5e-10);
    }

    /// <summary>
    /// What:  the wind and cloud gate of the cold pool is 1 when calm and clear and 0 when windy or overcast.
    /// Why:   night moisture and night winds would be wrong.
    /// ELI18: Cold air collects only on calm, clear nights.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    [DataRow(2, 0, 1.0)]
    [DataRow(4, 0, 0.5)]
    [DataRow(5, 0, 0.0)]
    [DataRow(1, 50, 0.5)]
    [DataRow(1, 70, 0.0)]
    [DataRow(double.NaN, double.NaN, 1.0)]
    public void StableNightGate_WindAndCloud_IsSmoothBetweenItsEdges(double u10, double cloud, double gate)
    {
        // Assert
        Assert.AreEqual(gate, Physics.StableNightGate(u10, cloud), 1e-9);
    }

    /// <summary>
    /// What:  the cold pool grows on a calm night, decays in wind, and one long step equals many short ones.
    /// Why:   an hourly spin-up and a 10 s atmosphere step would disagree.
    /// ELI18: The cold air grows at night. The step size does not change the result.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_AtNight_GrowsAndDecaysExactlyForAnyStep()
    {
        // Arrange
        StableNightState calm = Fresh(0), windy = Fresh(4), one = Fresh(0), many = Fresh(0);

        // Act
        Physics.StableNight(calm, Night(3 * H), 3 * 3600);
        double after3 = calm.DTheta;
        Physics.StableNight(calm, Night(6 * H), 3 * 3600);
        Physics.StableNight(windy, Night(H, 8), 3600);
        Physics.StableNight(one, Night(6 * H, 3.8, 40), 6 * 3600);
        for (int i = 1; i <= 2160; i++) Physics.StableNight(many, Night(i * 10000, 3.8, 40), 10);

        // Assert
        Assert.AreEqual(3.16, after3, 5e-3);
        Assert.AreEqual(4.32, calm.DTheta, 5e-3);
        Assert.AreEqual(1, calm.Sn);
        Assert.AreEqual(1.47, windy.DTheta, 5e-3);
        Assert.AreEqual(one.DTheta, many.DTheta, 5e-10);
    }

    /// <summary>
    /// What:  after sunrise the pool breaks in 3.5 h, later after rain, and breakEta moves the break.
    /// Why:   the morning wind would return at the wrong time.
    /// ELI18: The sun removes the cold air in some hours.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_AfterSunrise_BreaksAtItsBreakTime()
    {
        // Arrange
        double tSr = 1000 * H;
        static StableNightInput Day(double tSr, double hours, double rain = 0) =>
            new() { Time = tSr + hours * 3.6e6, SunElevation = 5 + hours * 10, HoursSinceSunrise = hours, U10 = 1, CloudPct = 0, Rain24 = rain };
        StableNightState s = Fresh(4.5), wet = Fresh(4.5), eta = Fresh(4);

        // Act
        Physics.StableNight(s, Day(tSr, 0), 0);
        double atSunrise = s.DThetaAtSunrise;
        double? tBreak = s.TBreak;
        Physics.StableNight(s, Day(tSr, 1), 3600);
        double after1 = s.DTheta;
        Physics.StableNight(s, Day(tSr, 3.5), 2.5 * 3600);
        Physics.StableNight(wet, Day(tSr, 0, 3), 0);
        Physics.StableNight(eta, new StableNightInput { Time = 10 * H, SunElevation = 3, HoursSinceSunrise = 0.1, U10 = 1, CloudPct = 0, Rain24 = 0, BreakEta = 7200 }, 360);

        // Assert
        Assert.AreEqual(4.5, atSunrise, 1e-9);
        Assert.AreEqual(tSr + 3.5 * H, tBreak);
        Assert.AreEqual(3.21, after1, 5e-3);
        Assert.AreEqual(0, s.DTheta);
        Assert.AreEqual(tSr + 5 * H, wet.TBreak);
        Assert.AreEqual(10 * H + 7200e3, eta.TBreak);
    }

    /// <summary>
    /// What:  records sort by time then sequence, and edits replace and remove by id.
    /// Why:   a rewind would replay the user's actions in another order.
    /// ELI18: C# keeps the user actions in the correct order.
    /// </summary>
    [TestMethod]
    [TestCategory("Records")]
    public void ActiveEdits_ReplaceAndRemove_KeepsApplicationOrder()
    {
        // Arrange
        static FuelEdit Fuel(string id) => new() { Id = id, Shape = new BrushShape.Circle { X = 0, Y = 0, Radius = 1 } };
        var records = new Dictionary<int, SimRecord>();
        void Add(int seq, double time, RecordBody body) => records[seq] = new SimRecord { Seq = seq, Time = time, Body = body };
        Add(0, 5, new RecordBody.Edit { ScenarioEdit = Fuel("a") });
        Add(1, 5, new RecordBody.Edit { ScenarioEdit = new WindDirectionEdit { Id = "d", Dir = 90, Time = 0 } });
        Add(2, 1, new RecordBody.Edit { ScenarioEdit = Fuel("b") });
        Add(3, 2, new RecordBody.Edit { ScenarioEdit = Fuel("a") });
        Add(4, 3, new RecordBody.RemoveEdit { Id = "b" });
        int[] applied = [0, 1, 2, 3, 4];

        // Act
        var order = records.Values.ToList();
        order.Sort(Records.RecordOrder);
        var (fuel, wind, direction) = Records.ActiveEdits(records, applied);
        int[] sequence = Records.FuelSequence(records, applied);

        // Assert
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 0, 1 }, order.Select(r => r.Seq).ToArray());
        CollectionAssert.AreEqual(new[] { "a" }, fuel.Select(e => e.Id).ToArray());
        Assert.IsEmpty(wind);
        Assert.HasCount(1, direction);
        CollectionAssert.AreEqual(new[] { 0, 2, 3, 4 }, sequence);
        Assert.IsTrue(Records.SameSequence(sequence, [0, 2, 3, 4]));
    }
}
