// The numeric helpers of src/core (grid, geo, units, physics) and src/sim/records.ts, with the expected values of
// their TypeScript tests (core/grid.test.ts, fuel/moisture/corePhysics.test.ts, fuel/moisture/night.test.ts).
using Fs.Solver.Core;
using Fs.Solver.Sim;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class CoreHelperTests
{
    private const double H = 3.6e6;
    private const double Sunrise = 1000 * H;

    private static GridSpec Grid1Km() => Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, 1000, 10);

    /// <summary>A surface that rises 0.5 to the east and falls 0.25 to the north, per metre.</summary>
    private static float[] Plane(GridSpec g)
    {
        var f = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++) f[j * g.Nx + i] = (float)(0.5 * i * g.CellSize - 0.25 * j * g.CellSize);
        return f;
    }

    private static LocalProjection Projection() => new(new LatLon { Lat = -33.71, Lon = 150.31 });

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

    private static StableNightInput Day(double hours, double rain = 0) =>
        new() { Time = Sunrise + hours * H, SunElevation = 5 + hours * 10, HoursSinceSunrise = hours, U10 = 1, CloudPct = 0, Rain24 = rain };

    /// <summary>A pool of 4.5 K that has just seen the sunrise.</summary>
    private static StableNightState AtSunrise(double rain = 0)
    {
        StableNightState s = Fresh(4.5);
        Physics.StableNight(s, Day(0, rain), 0);
        return s;
    }

    private static FuelEdit Fuel(string id) => new() { Id = id, Shape = new BrushShape.Circle { X = 0, Y = 0, Radius = 1 } };

    /// <summary>Records of fuel edits "a" (twice) and "b" (removed again) and one wind direction edit, all applied.</summary>
    private static (Dictionary<int, SimRecord> Records, int[] Applied) Edits()
    {
        var records = new Dictionary<int, SimRecord>();
        void Add(int seq, double time, RecordBody body) => records[seq] = new SimRecord { Seq = seq, Time = time, Body = body };
        Add(0, 5, new RecordBody.Edit { ScenarioEdit = Fuel("a") });
        Add(1, 5, new RecordBody.Edit { ScenarioEdit = new WindDirectionEdit { Id = "d", Dir = 90, Time = 0 } });
        Add(2, 1, new RecordBody.Edit { ScenarioEdit = Fuel("b") });
        Add(3, 2, new RecordBody.Edit { ScenarioEdit = Fuel("a") });
        Add(4, 3, new RecordBody.RemoveEdit { Id = "b" });
        return (records, [0, 1, 2, 3, 4]);
    }

    /// <summary>
    /// What:  a grid of 1 km with 10 m cells has 100 cells aside.
    /// Why:   every raster of a scenario would have another size.
    /// ELI18: One kilometre in steps of 10 metres gives 100 squares.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void MakeGridSpec_OneKilometre_Has100CellsAside()
    {
        // Arrange
        var origin = new LatLon { Lat = -33.7, Lon = 150.3 };

        // Act
        GridSpec g = Grid.MakeGridSpec(origin, 1000, 10);

        // Assert
        Assert.AreEqual(100, g.Nx);
    }

    /// <summary>
    /// What:  a square grid is centred on its origin.
    /// Why:   every raster of a scenario would be shifted.
    /// ELI18: The grid is around the centre point.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void MakeGridSpec_OneKilometre_IsCentredOnTheOrigin()
    {
        // Arrange
        var origin = new LatLon { Lat = -33.7, Lon = 150.3 };

        // Act
        GridSpec g = Grid.MakeGridSpec(origin, 1000, 10);

        // Assert
        Assert.AreEqual(-g.X0, g.X0 + (g.Nx - 1) * g.CellSize, 1e-9);
    }

    /// <summary>
    /// What:  the point at the origin is in a cell.
    /// Why:   an ignition at the centre would be lost.
    /// ELI18: The centre point is in a square of the grid.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void CellAt_PointInside_GivesACell()
    {
        // Arrange
        GridSpec g = Grid1Km();

        // Act
        int cell = Grid.CellAt(g, 0, 0);

        // Assert
        Assert.IsGreaterThan(0, cell);
    }

    /// <summary>
    /// What:  a point far outside the grid gives -1.
    /// Why:   an outside point would write into a wrong cell.
    /// ELI18: A point far away is in no square.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void CellAt_PointOutside_GivesMinusOne()
    {
        // Arrange
        GridSpec g = Grid1Km();

        // Act
        int cell = Grid.CellAt(g, 1e6, 0);

        // Assert
        Assert.AreEqual(-1, cell);
    }

    /// <summary>
    /// What:  the gradient of a plane is its two slopes, at the edge too.
    /// Why:   the slope of the ground drives the fire.
    /// ELI18: The slope of a flat tilted surface is the same everywhere.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void Gradient_Plane_GivesItsSlopes()
    {
        // Arrange
        GridSpec g = Grid1Km();
        float[] f = Plane(g);

        // Act
        var (dx, dy) = Grid.Gradient(g, f);

        // Assert
        Assert.AreEqual(0.5, dx[5050], 5e-6);
        Assert.AreEqual(-0.25, dy[5050], 5e-6);
        Assert.AreEqual(0.5, dx[0], 5e-6);
    }

    /// <summary>
    /// What:  a bilinear sample between two points of a plane is the value of the plane.
    /// Why:   wind and terrain would be read in steps.
    /// ELI18: C# reads the height between two points correctly.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void SampleBilinear_Plane_GivesThePlaneValue()
    {
        // Arrange
        GridSpec g = Grid1Km();
        float[] f = Plane(g);

        // Act
        double sample = Grid.SampleBilinear(g, f, g.X0 + 15, g.Y0);

        // Assert
        Assert.AreEqual(7.5, sample, 5e-5);
    }

    /// <summary>
    /// What:  a box blur of a constant leaves the constant.
    /// Why:   smoothing would change the amount of what it smooths.
    /// ELI18: A blur of equal numbers does not change them.
    /// </summary>
    [TestMethod]
    [TestCategory("Grid")]
    public void BoxBlur_Constant_LeavesItUnchanged()
    {
        // Arrange
        GridSpec g = Grid1Km();
        var three = new float[g.Nx * g.Ny];
        Array.Fill(three, 3f);

        // Act
        float blurred = Grid.BoxBlur(g, three, 4)[1234];

        // Assert
        Assert.AreEqual(3, blurred, 5e-6);
    }

    /// <summary>
    /// What:  the local projection goes to metres and back to the same position.
    /// Why:   data would land at the wrong place.
    /// ELI18: C# changes a position to metres and back.
    /// </summary>
    [TestMethod]
    [TestCategory("Geo")]
    public void ToLatLon_AfterToLocal_GivesThePointBack()
    {
        // Arrange
        LocalProjection p = Projection();
        var q = new LatLon { Lat = -33.73, Lon = 150.34 };

        // Act
        var (x, y) = p.ToLocal(q);
        LatLon back = p.ToLatLon(x, y);

        // Assert
        Assert.AreEqual(q.Lat, back.Lat, 5e-10);
    }

    /// <summary>
    /// What:  near the origin, the local distance is the distance on the sphere.
    /// Why:   a wrong scale would change every speed of spread on the map.
    /// ELI18: The distance in metres is correct near the centre.
    /// </summary>
    [TestMethod]
    [TestCategory("Geo")]
    public void ToLocal_NearTheOrigin_MatchesTheHaversineDistance()
    {
        // Arrange
        LocalProjection p = Projection();
        var q = new LatLon { Lat = -33.73, Lon = 150.34 };

        // Act
        var (x, y) = p.ToLocal(q);

        // Assert
        Assert.AreEqual(1, Math.Sqrt(x * x + y * y) / Geo.Haversine(p.Origin, q), 5e-4);
    }

    /// <summary>
    /// What:  the tile position of a point goes back to the point.
    /// Why:   map tiles would be read at the wrong place.
    /// ELI18: C# changes a position to a map tile and back.
    /// </summary>
    [TestMethod]
    [TestCategory("Geo")]
    public void TileFracToLonLat_OfAPointsTile_GivesThePointBack()
    {
        // Arrange
        var (tx, ty) = Geo.LonLatToTileFrac(-33.71, 150.31, 13);

        // Act
        LatLon tile = Geo.TileFracToLonLat(tx, ty, 13);

        // Assert
        Assert.AreEqual(-33.71, tile.Lat, 5e-9);
        Assert.AreEqual(150.31, tile.Lon, 5e-9);
    }

    /// <summary>
    /// What:  a north-westerly blows to the south-east.
    /// Why:   a sign error turns the whole wind field.
    /// ELI18: Wind from the north-west goes to the south-east.
    /// </summary>
    [TestMethod]
    [TestCategory("Units")]
    public void WindToUV_NorthWesterly_BlowsToTheSouthEast()
    {
        // Arrange
        const double speed = 10, from = 315;

        // Act
        var (u, v) = Units.WindToUV(speed, from);

        // Assert
        Assert.IsGreaterThan(0, u);
        Assert.IsLessThan(0, v);
    }

    /// <summary>
    /// What:  the components of a wind give its speed and direction back.
    /// Why:   the wind that the user reads would differ from the wind that the fire feels.
    /// ELI18: C# splits a wind into two parts and gets the same wind back.
    /// </summary>
    [TestMethod]
    [TestCategory("Units")]
    public void UvToWind_AfterWindToUV_GivesTheWindBack()
    {
        // Arrange
        var (u, v) = Units.WindToUV(10, 315);

        // Act
        var (speed, dir) = Units.UvToWind(u, v);

        // Assert
        Assert.AreEqual(10, speed, 5e-3);
        Assert.AreEqual(315, dir, 5e-3);
    }

    /// <summary>
    /// What:  the difference of two directions on both sides of north is the small angle.
    /// Why:   a wind change across north would look like a near full turn.
    /// ELI18: From 350 degrees to 10 degrees is 20 degrees.
    /// </summary>
    [TestMethod]
    [TestCategory("Units")]
    public void AngleDiffDeg_AcrossNorth_GivesTheSmallAngle()
    {
        // Arrange
        const double to = 10, from = 350;

        // Act
        double difference = Units.AngleDiffDeg(to, from);

        // Assert
        Assert.AreEqual(20, difference, 5e-3);
    }

    /// <summary>
    /// What:  200 degrees is named SSW.
    /// Why:   the wind would be shown with a wrong name.
    /// ELI18: C# gives the short compass name of a direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Units")]
    public void CompassName_200Degrees_IsSSW()
    {
        // Arrange
        const double dir = 200;

        // Act
        string name = Units.CompassName(dir);

        // Assert
        Assert.AreEqual("SSW", name);
    }

    /// <summary>
    /// What:  215 degrees is in words south-west.
    /// Why:   explanations would name a wrong wind.
    /// ELI18: C# gives the compass word of a direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Units")]
    public void CompassWord_215Degrees_IsSouthWest()
    {
        // Arrange
        const double dir = 215;

        // Act
        string word = Units.CompassWord(dir);

        // Assert
        Assert.AreEqual("south-west", word);
    }

    /// <summary>
    /// What:  an unknown direction has an empty word.
    /// Why:   a calm wind would be shown as a direction.
    /// ELI18: No direction gives no word.
    /// </summary>
    [TestMethod]
    [TestCategory("Units")]
    public void CompassWord_NaN_IsEmpty()
    {
        // Arrange
        const double dir = double.NaN;

        // Act
        string word = Units.CompassWord(dir);

        // Assert
        Assert.AreEqual("", word);
    }

    /// <summary>
    /// What:  saturation vapour pressure has its reference values from -10 to 35 degrees.
    /// Why:   moisture would start from wrong constants.
    /// ELI18: The formula of water vapour in air gives the known numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    [DataRow(0, 6.112, 5e-7)]
    [DataRow(20, 23.3695, 5e-4)]
    [DataRow(35, 56.3116, 5e-4)]
    [DataRow(-10, 2.8677, 5e-4)]
    public void Esat_Temperature_MatchesTheReferenceValue(double t, double expected, double tolerance)
    {
        // Arrange
        double temperature = t;

        // Act
        double pressure = Physics.Esat(temperature);

        // Assert
        Assert.AreEqual(expected, pressure, tolerance);
    }

    /// <summary>
    /// What:  the humidity of a dew point is the humidity that gave the dew point.
    /// Why:   humidity would drift between input and use.
    /// ELI18: C# goes from humidity to dew point and back.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void RhFromTd_AfterDewPointC_GivesTheHumidityBack()
    {
        // Arrange
        double dewPoint = Physics.DewPointC(25, 60);

        // Act
        double humidity = Physics.RhFromTd(25, dewPoint);

        // Assert
        Assert.AreEqual(60, humidity, 5e-10);
    }

    /// <summary>
    /// What:  a dew point above the air temperature gives 100 percent.
    /// Why:   humidity above 100 would reach the fuel moisture.
    /// ELI18: Humidity is never more than 100.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void RhFromTd_DewPointAboveTheAir_IsCappedAt100()
    {
        // Arrange
        const double air = 20, dewPoint = 25;

        // Act
        double humidity = Physics.RhFromTd(air, dewPoint);

        // Assert
        Assert.AreEqual(100, humidity);
    }

    /// <summary>
    /// What:  the dew point of completely dry air is a finite number.
    /// Why:   an infinity would spread through the air model.
    /// ELI18: Dry air still gives a normal number.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void DewPointC_ZeroHumidity_IsFinite()
    {
        // Arrange
        const double humidity = 0;

        // Act
        double dewPoint = Physics.DewPointC(20, humidity);

        // Assert
        Assert.IsTrue(double.IsFinite(dewPoint));
    }

    /// <summary>
    /// What:  the standard atmosphere has its reference pressure at 0, 1000 and 2000 m.
    /// Why:   mountain fires would have the wrong air.
    /// ELI18: The air pressure goes down with height in the known way.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    [DataRow(0, 1013.25, 5e-7)]
    [DataRow(1000, 898.75, 5e-2)]
    [DataRow(2000, 794.95, 5e-2)]
    public void PressureIsa_Altitude_MatchesTheReferenceValue(double altitude, double expected, double tolerance)
    {
        // Arrange
        double metres = altitude;

        // Act
        double pressure = Physics.PressureIsa(metres);

        // Assert
        Assert.AreEqual(expected, pressure, tolerance);
    }

    /// <summary>
    /// What:  the Exner function at the reference pressure is 1.
    /// Why:   every potential temperature would be scaled wrongly.
    /// ELI18: At the base pressure the factor is one.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void Exner_At1000Hectopascals_IsOne()
    {
        // Arrange
        const double pressure = 1000;

        // Act
        double exner = Physics.Exner(pressure);

        // Assert
        Assert.AreEqual(1, exner);
    }

    /// <summary>
    /// What:  the potential temperature of 20 degrees at 900 hPa has its reference value.
    /// Why:   buoyancy of the air would be wrong.
    /// ELI18: C# compares air at different heights in the correct way.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void Theta_At900Hectopascals_MatchesTheReferenceValue()
    {
        // Arrange
        const double t = 20, pressure = 900;

        // Act
        double theta = Physics.Theta(t, pressure);

        // Assert
        Assert.AreEqual(302.108, theta, 5e-3);
    }

    /// <summary>
    /// What:  the air density at 20 degrees and sea level has its reference value.
    /// Why:   the plume and the wind forces would be wrong.
    /// ELI18: C# gives the correct weight of air.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void AirDensity_At20DegreesAndSeaLevel_MatchesTheReferenceValue()
    {
        // Arrange
        const double t = 20, pressure = 1013.25;

        // Act
        double density = Physics.AirDensity(t, pressure);

        // Assert
        Assert.AreEqual(1.20433, density, 5e-5);
    }

    /// <summary>
    /// What:  the vapour pressure deficit of warm, dry air has its reference value.
    /// Why:   the drying of the fuel would be wrong.
    /// ELI18: C# gives how much water the air can still take.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void VpdKpa_WarmAir_MatchesTheReferenceValue()
    {
        // Arrange
        const double t = 30, humidity = 20;

        // Act
        double deficit = Physics.VpdKpa(t, humidity);

        // Assert
        Assert.AreEqual(3.3965, deficit, 5e-4);
    }

    /// <summary>
    /// What:  a humidity above 100 percent gives no deficit.
    /// Why:   a negative deficit would wet the fuel.
    /// ELI18: The air that is full of water can take no more.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void VpdKpa_HumidityAbove100_IsZero()
    {
        // Arrange
        const double t = 30, humidity = 120;

        // Act
        double deficit = Physics.VpdKpa(t, humidity);

        // Assert
        Assert.AreEqual(0, deficit);
    }

    /// <summary>
    /// What:  the logistic function of 0 is one half.
    /// Why:   every smooth threshold that uses it would be shifted.
    /// ELI18: The middle of the curve is one half.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    public void Logistic_Zero_IsOneHalf()
    {
        // Arrange
        const double x = 0;

        // Act
        double value = Physics.Logistic(x);

        // Assert
        Assert.AreEqual(0.5, value);
    }

    /// <summary>
    /// What:  the date of a UTC stamp is the date of New South Wales.
    /// Why:   fire history would be dated one day wrong.
    /// ELI18: C# gives the correct day for a time.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    [DataRow(2019, 10, 25, 13, "2019-10-26")]
    [DataRow(2013, 1, 12, 0, "2013-01-12")]
    [DataRow(2000, 2, 29, 0, "2000-02-29")]
    [DataRow(1969, 12, 31, 0, "1969-12-31")]
    public void LocalDate_UtcStamp_GivesTheNewSouthWalesDate(int year, int month, int day, int hour, string expected)
    {
        // Arrange
        double time = Utc(year, month, day, hour);

        // Act
        string date = Physics.LocalDate(time);

        // Assert
        Assert.AreEqual(expected, date);
    }

    /// <summary>
    /// What:  the fire season of a date starts in July.
    /// Why:   fire history would be dated one season wrong.
    /// ELI18: C# gives the correct fire season for a time.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    [DataRow(2019, 12, 19, 2019)]
    [DataRow(2020, 1, 2, 2019)]
    [DataRow(2020, 8, 2, 2020)]
    public void Season_Stamp_GivesTheFireSeason(int year, int month, int day, int expected)
    {
        // Arrange
        double time = Utc(year, month, day, 3);

        // Act
        int season = Physics.Season(time);

        // Assert
        Assert.AreEqual(expected, season);
    }

    /// <summary>
    /// What:  local mean solar time follows the longitude.
    /// Why:   the sun would rise at the wrong hour.
    /// ELI18: C# gives the time of day by the sun.
    /// </summary>
    [TestMethod]
    [TestCategory("Physics")]
    [DataRow(4, 14.02)]
    [DataRow(20, 6.02)]
    public void LmstHour_Longitude150_GivesSolarTime(int utcHour, double expected)
    {
        // Arrange
        double time = Utc(2026, 10, 15, utcHour);

        // Act
        double hour = Physics.LmstHour(time, 150.3);

        // Assert
        Assert.AreEqual(expected, hour, 5e-10);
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
        // Arrange
        double expected = gate;

        // Act
        double value = Physics.StableNightGate(u10, cloud);

        // Assert
        Assert.AreEqual(expected, value, 1e-9);
    }

    /// <summary>
    /// What:  the cold pool grows on a calm clear night.
    /// Why:   the night would have no cold air in the valleys.
    /// ELI18: The cold air grows at night.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    [DataRow(1, 3.16)]
    [DataRow(2, 4.32)]
    public void StableNight_CalmNight_GrowsTheColdPool(int stepsOfThreeHours, double expected)
    {
        // Arrange
        StableNightState calm = Fresh(0);

        // Act
        for (int i = 1; i <= stepsOfThreeHours; i++) Physics.StableNight(calm, Night(3 * i * H), 3 * 3600);

        // Assert
        Assert.AreEqual(expected, calm.DTheta, 5e-3);
    }

    /// <summary>
    /// What:  a calm clear night leaves the gate of the state fully open.
    /// Why:   the night wind would not use the cold pool.
    /// ELI18: On a calm night the state says "fully stable".
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_CalmNight_SetsAFullGate()
    {
        // Arrange
        StableNightState calm = Fresh(0);

        // Act
        Physics.StableNight(calm, Night(3 * H), 3 * 3600);

        // Assert
        Assert.AreEqual(1, calm.Sn);
    }

    /// <summary>
    /// What:  the cold pool decays in wind.
    /// Why:   a windy night would keep the cold air.
    /// ELI18: Wind removes the cold air.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_WindyNight_DecaysTheColdPool()
    {
        // Arrange
        StableNightState windy = Fresh(4);

        // Act
        Physics.StableNight(windy, Night(H, 8), 3600);

        // Assert
        Assert.AreEqual(1.47, windy.DTheta, 5e-3);
    }

    /// <summary>
    /// What:  one long step gives the same pool as many short ones.
    /// Why:   an hourly spin-up and a 10 s atmosphere step would disagree.
    /// ELI18: The step size does not change the result.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_ManyShortSteps_GiveTheSameAsOneLongStep()
    {
        // Arrange
        StableNightState one = Fresh(0), many = Fresh(0);

        // Act
        Physics.StableNight(one, Night(6 * H, 3.8, 40), 6 * 3600);
        for (int i = 1; i <= 2160; i++) Physics.StableNight(many, Night(i * 10000, 3.8, 40), 10);

        // Assert
        Assert.AreEqual(one.DTheta, many.DTheta, 5e-10);
    }

    /// <summary>
    /// What:  at sunrise the state keeps the pool that it had.
    /// Why:   the break of the pool would start from a wrong amount.
    /// ELI18: C# remembers the cold air at sunrise.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_AtSunrise_KeepsThePoolOfSunrise()
    {
        // Arrange
        StableNightState s = Fresh(4.5);

        // Act
        Physics.StableNight(s, Day(0), 0);

        // Assert
        Assert.AreEqual(4.5, s.DThetaAtSunrise, 1e-9);
    }

    /// <summary>
    /// What:  without rain the break time is 3.5 h after sunrise.
    /// Why:   the morning wind would return at the wrong time.
    /// ELI18: The sun needs three and a half hours to remove the cold air.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_AtSunrise_SetsTheBreakTime()
    {
        // Arrange
        StableNightState s = Fresh(4.5);

        // Act
        Physics.StableNight(s, Day(0), 0);

        // Assert
        Assert.AreEqual(Sunrise + 3.5 * H, s.TBreak);
    }

    /// <summary>
    /// What:  one hour after sunrise a part of the pool is left.
    /// Why:   the pool would vanish at once or not at all.
    /// ELI18: The sun removes the cold air step by step.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_OneHourAfterSunrise_HasAPartOfThePool()
    {
        // Arrange
        StableNightState s = AtSunrise();

        // Act
        Physics.StableNight(s, Day(1), 3600);

        // Assert
        Assert.AreEqual(3.21, s.DTheta, 5e-3);
    }

    /// <summary>
    /// What:  at the break time no pool is left.
    /// Why:   night air would stay during the day.
    /// ELI18: After some hours of sun the cold air is gone.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_AtTheBreakTime_HasNoPool()
    {
        // Arrange
        StableNightState s = AtSunrise();
        Physics.StableNight(s, Day(1), 3600);

        // Act
        Physics.StableNight(s, Day(3.5), 2.5 * 3600);

        // Assert
        Assert.AreEqual(0, s.DTheta);
    }

    /// <summary>
    /// What:  after rain the break comes 5 h after sunrise.
    /// Why:   a wet morning would break as early as a dry one.
    /// ELI18: After rain the sun needs more time.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_AtSunriseAfterRain_BreaksLater()
    {
        // Arrange
        StableNightState wet = Fresh(4.5);

        // Act
        Physics.StableNight(wet, Day(0, 3), 0);

        // Assert
        Assert.AreEqual(Sunrise + 5 * H, wet.TBreak);
    }

    /// <summary>
    /// What:  a given time to break (breakEta) moves the break.
    /// Why:   the forecast of the user would have no effect.
    /// ELI18: The caller can say when the cold air goes.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNight_WithABreakEta_BreaksThen()
    {
        // Arrange
        StableNightState s = Fresh(4);
        var input = new StableNightInput { Time = 10 * H, SunElevation = 3, HoursSinceSunrise = 0.1, U10 = 1, CloudPct = 0, Rain24 = 0, BreakEta = 7200 };

        // Act
        Physics.StableNight(s, input, 360);

        // Assert
        Assert.AreEqual(10 * H + 7200e3, s.TBreak);
    }

    /// <summary>
    /// What:  records sort by time, then by sequence number.
    /// Why:   a rewind would replay the user's actions in another order.
    /// ELI18: C# keeps the user actions in the correct order.
    /// </summary>
    [TestMethod]
    [TestCategory("Records")]
    public void RecordOrder_Records_SortsByTimeThenSequence()
    {
        // Arrange
        var order = Edits().Records.Values.ToList();

        // Act
        order.Sort(Records.RecordOrder);

        // Assert
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 0, 1 }, order.Select(r => r.Seq).ToArray());
    }

    /// <summary>
    /// What:  fuel edits that were removed or have one id give one active edit.
    /// Why:   a removed edit would come back, or an edit would apply two times.
    /// ELI18: A removed change is gone. A changed change counts one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Records")]
    public void ActiveEdits_RemovedAndRepeatedIds_LeavesOneFuelEdit()
    {
        // Arrange
        var (records, applied) = Edits();

        // Act
        var fuel = Records.ActiveEdits(records, applied).Fuel;

        // Assert
        CollectionAssert.AreEqual(new[] { "a" }, fuel.Select(e => e.Id).ToArray());
    }

    /// <summary>
    /// What:  a wind direction edit is in the list of direction edits.
    /// Why:   the user's wind direction would be lost.
    /// ELI18: A change of wind direction is in its own list.
    /// </summary>
    [TestMethod]
    [TestCategory("Records")]
    public void ActiveEdits_WindDirectionEdit_IsADirectionEdit()
    {
        // Arrange
        var (records, applied) = Edits();

        // Act
        var direction = Records.ActiveEdits(records, applied).WindDirection;

        // Assert
        Assert.HasCount(1, direction);
    }

    /// <summary>
    /// What:  a wind direction edit is not a wind edit.
    /// Why:   it would be applied as a change of wind speed too.
    /// ELI18: A change of direction only is not in the list of wind changes.
    /// </summary>
    [TestMethod]
    [TestCategory("Records")]
    public void ActiveEdits_WindDirectionEdit_IsNotAWindEdit()
    {
        // Arrange
        var (records, applied) = Edits();

        // Act
        var wind = Records.ActiveEdits(records, applied).Wind;

        // Assert
        Assert.IsEmpty(wind);
    }

    /// <summary>
    /// What:  the fuel sequence lists the applied records that change the fuel.
    /// Why:   a rewind would not see that the fuel is different.
    /// ELI18: C# lists the numbers of the fuel changes.
    /// </summary>
    [TestMethod]
    [TestCategory("Records")]
    public void FuelSequence_AppliedRecords_ListsTheFuelOnes()
    {
        // Arrange
        var (records, applied) = Edits();

        // Act
        int[] sequence = Records.FuelSequence(records, applied);

        // Assert
        CollectionAssert.AreEqual(new[] { 0, 2, 3, 4 }, sequence);
    }

    /// <summary>
    /// What:  two equal sequences are the same.
    /// Why:   the fuel would be rebuilt at every rewind.
    /// ELI18: Two equal lists of numbers count as equal.
    /// </summary>
    [TestMethod]
    [TestCategory("Records")]
    public void SameSequence_EqualSequences_IsTrue()
    {
        // Arrange
        int[] a = [0, 2, 3, 4], b = [0, 2, 3, 4];

        // Act
        bool same = Records.SameSequence(a, b);

        // Assert
        Assert.IsTrue(same);
    }
}
