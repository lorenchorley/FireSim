// MoistureModel scenarios, carried over from src/fuel/moisture/model.test.ts. They call lanes K (physics, weather) and P1 (terrain).
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.Moisture;

using static Kit;

[TestClass]
public sealed class ModelTests
{
    static readonly (double Kbdi, double Df) Drought = (60, 8);

    static float Cell(float[] a, int k) => a[k];

    /// <summary>Calibration-afternoon weather (spec 5.4): 25 C, 30 %, 15 km/h, clear.</summary>
    static WeatherSeries Calib(double t0, double z) =>
        Diurnal(t0 - 170 * H, 180, new Preset(25, 25, 0, 15 / 3.6, 15 / 3.6, 0, 270, Rh: 30), Lat, Lon, z);

    static MoistureModel Model(Core.Terrain terrain, FuelMap fuel) => new(terrain, fuel, Analysis.TerrainDerived(terrain));

    static MoistureModel Flat(double z0, double t0)
    {
        Core.Terrain terrain = MakeTerrain(600, 30, Plane(0, 0, z0));
        MoistureModel m = Model(terrain, Fuel(terrain, FuelType.DryForestShrubby));
        m.Initialise(Calib(t0, 700), t0, Drought, Physics.InitialStableNight(null));
        return m;
    }

    /// <summary>
    /// What:  a flat dry forest in constant calibration weather has the AFDRS moisture and no anomaly.
    /// Why:   flat ground must agree with the official value; a bias would move every map.
    /// ELI18: On flat ground the map shows the official moisture.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_FlatDryForest_MatchesAfdrs()
    {
        // Arrange
        double t0 = LmstMs(2026, 10, 15, 14);

        // Act
        MoistureModel m = Flat(700, t0);

        // Assert
        const int k = 210;
        Assert.AreEqual(25, Cell(m.AirT, k), 1e-4);
        Assert.AreEqual(30, Cell(m.AirRH, k), 1e-3);
        Assert.AreEqual(Afdrs.ForestMoisture(1, 25, 30), Cell(m.Afdrs, k), 1e-3);
        Assert.IsLessThan(0.02f, Math.Abs(m.Anomaly[k]));
        Assert.IsLessThan(0.3f, Math.Abs(m.Field[k] - m.Afdrs[k]));
        Assert.AreEqual(0.95, Cell(m.Availability, k), 0.005);
        Assert.IsEmpty(m.Warnings.Where(w => w.Contains("calibration")).ToList());
        Assert.IsGreaterThan(30f, m.FuelTemp[k]);
    }

    /// <summary>
    /// What:  a cell 300 m above the weather point is colder by the lapse rate.
    /// Why:   the plateau would have the temperature of the valley.
    /// ELI18: High ground is colder and more humid.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_CellAboveTheWeatherPoint_IsColder()
    {
        // Arrange
        double t0 = LmstMs(2026, 10, 15, 14);

        // Act
        MoistureModel m = Flat(1000, t0);

        // Assert
        Assert.AreEqual(25 - 9.8 * 0.3, Cell(m.AirT, 100), 1e-3);
        Assert.IsGreaterThan(30f, m.AirRH[100]);
    }

    /// <summary>
    /// What:  in the afternoon, the south-east side of a 30 degree cone is wetter than the north-west side.
    /// Why:   it is the lesson of the app about aspect (V7).
    /// ELI18: In the afternoon, the slope that faces the sun is drier.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_ConeInTheAfternoon_SunnySideIsDrier()
    {
        // Arrange
        const double radius = 1200;
        Core.Terrain terrain = MakeTerrain(3000, 20, Cone(radius * Math.Tan(30 * Math.PI / 180), radius, 500));
        MoistureModel m = Model(terrain, Fuel(terrain, FuelType.DryForestShrubby));
        double t0 = LmstMs(2026, 10, 15, 14);
        Func<int, bool> Side(double azimuth) => k =>
        {
            GridSpec grid = terrain.Grid;
            double x = grid.X0 + k % grid.Nx * grid.CellSize;
            double y = grid.Y0 + k / grid.Nx * grid.CellSize;
            double r = Math.Sqrt(x * x + y * y);
            double d = Math.Abs(((terrain.AspectDeg[k] - azimuth) % 360 + 540) % 360 - 180);
            return r > 300 && r < 1000 && d < 10;
        };

        // Act
        m.Initialise(Calib(t0, 700), t0, (60, 7), Physics.InitialStableNight(null));

        // Assert
        var nw = MeanWhere(m.Field, Side(315));
        var se = MeanWhere(m.Field, Side(135));
        Assert.IsGreaterThan(50, nw.N);
        Assert.IsGreaterThan(1.2, se.Mean - nw.Mean);
        Assert.IsLessThan(3.5, se.Mean - nw.Mean);
        Assert.IsGreaterThan(MeanWhere(m.Field, Side(0)).Mean + 0.5, MeanWhere(m.Field, Side(180)).Mean);
        Assert.IsGreaterThan(1.2, MeanWhere(m.Anomaly, Side(135)).Mean - MeanWhere(m.Anomaly, Side(315)).Mean);
    }

    static readonly Preset NightShape = new(8, 24, 6, 2, 1.5, 0, 270);

    static WeatherSeries GorgeNight(double uNight = 1.5, double uDay = 2) =>
        Diurnal(LmstMs(2026, 3, 8, 0), 9 * 24, NightShape with { UNight = uNight, UDay = uDay }, -33.715, Lon, 900,
            uNight < 3 ? new NightTemplate { DThetaMax = 6, HInv = 150 } : null);

    /// <summary>
    /// What:  on a calm night the thermal belt of a gorge is much drier than the floor and recovers from the day.
    /// Why:   it is the lesson of the app about night fire (V8).
    /// ELI18: At night the valley floor gets wet. The slope above it stays dry.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_CalmNightInAGorge_BeltIsDrierThanTheFloor()
    {
        // Arrange
        Core.Terrain terrain = MakeTerrain(4000, 30, EwGorge(400, 350, 1000));
        TerrainDerived derived = Analysis.TerrainDerived(terrain);
        FuelMap fuel = Fuel(terrain, FuelType.DryForestShrubby);
        WeatherSeries series = GorgeNight();
        var m = new MoistureModel(terrain, fuel, derived);
        var m15 = new MoistureModel(terrain, fuel, derived);
        double t0 = LmstMs(2026, 3, 16, 5), t15 = LmstMs(2026, 3, 15, 15);
        StableNightState night = Night.SpinUpStableNight(series, t0);
        float[] hav = derived.HeightAboveValley;

        // Act
        m.Initialise(series, t0, (60, 7), night);
        m15.Initialise(series, t15, (60, 7), Night.SpinUpStableNight(series, t15));

        // Assert
        Assert.IsGreaterThan(5, night.DTheta);
        var floor = MeanWhere(m.Field, k => hav[k] < 20);
        var belt = MeanWhere(m.Field, k => Math.Abs(hav[k] - 150) <= 75 && terrain.SlopeDeg[k] > 5);
        Assert.IsGreaterThan(20, floor.N);
        Assert.IsGreaterThan(20, belt.N);
        Assert.IsGreaterThanOrEqualTo(3, floor.Mean - belt.Mean);
        Assert.IsGreaterThan(MeanWhere(m.AirT, k => hav[k] < 20).Mean + 4, MeanWhere(m.AirT, k => Math.Abs(hav[k] - 150) <= 75).Mean);
        Assert.IsGreaterThan(MeanWhere(m15.Field, k => hav[k] > 300).Mean + 5, MeanWhere(m.Field, k => hav[k] > 300).Mean);
    }

    /// <summary>
    /// What:  a gully floor is wetter than the plateau on a sunny afternoon.
    /// Why:   gullies are the refuges and barriers that the app shows.
    /// ELI18: A shady gully stays wetter than open high ground.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_GullyOnASunnyAfternoon_IsWetterThanThePlateau()
    {
        // Arrange
        Core.Terrain terrain = MakeTerrain(3000, 30, g => Surface(g, (x, y) => 1000 + 0.15 * x - 150 * Math.Max(0, 1 - Math.Abs(y) / 250)));
        TerrainDerived derived = Analysis.TerrainDerived(terrain);
        WeatherSeries series = Diurnal(LmstMs(2026, 3, 8, 0), 9 * 24, NightShape with { UNight = 4, UDay = 4 }, -33.715, Lon, 1000);
        var m = new MoistureModel(terrain, Fuel(terrain, FuelType.DryForestShrubby), derived);
        double t0 = LmstMs(2026, 3, 15, 14);
        double Y(int k) => terrain.Grid.Y0 + k / terrain.Grid.Nx * terrain.Grid.CellSize;
        bool Floor(int k) => Math.Abs(Y(k)) < 20 && terrain.Landform[k] == (byte)Landform.Gully;
        bool Plateau(int k) => Math.Abs(Y(k)) > 600 && Math.Abs(Y(k)) < 1200;

        // Act
        m.Initialise(series, t0, (60, 7), Night.SpinUpStableNight(series, t0));

        // Assert
        var floor = MeanWhere(m.Field, Floor);
        var plateau = MeanWhere(m.Field, Plateau);
        Assert.IsGreaterThan(50, floor.N);
        Assert.IsLessThan(-15f, derived.TpiSmall[terrain.Grid.Nx * ((terrain.Grid.Ny - 1) >> 1) + 50]);
        Assert.IsGreaterThan(plateau.Mean + 1.5, floor.Mean);
        Assert.IsGreaterThan(MeanWhere(m.Anomaly, Plateau).Mean + 1.5, MeanWhere(m.Anomaly, Floor).Mean);
    }

    /// <summary>
    /// What:  10 mm of rain raises the moisture and the excess fades out as the rain leaves the 48 h window.
    /// Why:   without the memory a forest would burn the day after heavy rain.
    /// ELI18: After rain, the fuel stays wet for some time and dries slowly.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_AfterTenMillimetres_ExcessFadesOverTwoDays()
    {
        // Arrange
        Core.Terrain terrain = MakeTerrain(300, 30, Plane(0, 0, 700));
        FuelMap fuel = Fuel(terrain, FuelType.DryForestShrubby);
        TerrainDerived derived = Analysis.TerrainDerived(terrain);
        double stamp = Math.Round(LmstMs(2026, 10, 15, 12) / H) * H;
        var shape = new Preset(10, 24, 5, 3, 1, 0, 270);
        double start = stamp - 180 * H;
        WeatherSeries dry = Diurnal(start, 260, shape, Lat, Lon, 700);
        WeatherSeries wet = Diurnal(start, 260, shape with { Rain = t => t == stamp ? 10 : 0 }, Lat, Lon, 700);
        double t0 = stamp - 2 * H;
        (MoistureModel Model, StableNightState Night) Make(WeatherSeries s)
        {
            var m = new MoistureModel(terrain, fuel, derived);
            m.Initialise(s, t0, Drought, Night.SpinUpStableNight(s, t0));
            return (m, Night.SpinUpStableNight(s, t0));
        }
        var a = Make(dry);
        var b = Make(wet);
        const int k = 40;
        var excess = new List<(double T, double D)>();

        // Act
        for (double t = t0; t < stamp + 49 * H - 1; t += 600e3)
        {
            Run(a.Model, terrain, dry, a.Night, t, t + 600e3, Drought);
            Run(b.Model, terrain, wet, b.Night, t, t + 600e3, Drought);
            excess.Add((t + 600e3, (double)b.Model.Field[k] - a.Model.Field[k]));
        }

        // Assert
        double At(double t) => excess.First(e => Math.Abs(e.T - t) < 1000).D;
        Assert.IsGreaterThanOrEqualTo(30, At(stamp + H));
        Assert.IsGreaterThan(5, At(stamp + 24 * H));
        Assert.IsLessThan(15, At(stamp + 24 * H));
        Assert.IsLessThan(3, At(stamp + 47.5 * H));
        Assert.IsGreaterThan(0, At(stamp + 47.5 * H));
        for (int i = 1; i < excess.Count; i++)
            if (excess[i].T > stamp + 47 * H) Assert.IsLessThan(3, excess[i - 1].D - excess[i].D);
        Assert.IsLessThan(0.05, Math.Abs(At(stamp + 49 * H)));
        Assert.AreEqual(0, b.Model.Breakdown(k).RainMemory, 1e-6);
    }

    /// <summary>
    /// What:  for heath, rain acts through the AFDRS term MC2 and not through the forest rain memory.
    /// Why:   counting both would keep a heath wet twice.
    /// ELI18: A heath uses its own rule for rain.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_HeathAfterRain_AddsMc2Only()
    {
        // Arrange
        Core.Terrain terrain = MakeTerrain(300, 30, Plane(0, 0, 700));
        FuelMap fuel = Fuel(terrain, FuelType.Heath);
        double stamp = Math.Round(LmstMs(2026, 10, 15, 9) / H) * H;
        var shape = new Preset(12, 26, 6, 4, 2, 0, 270);
        WeatherSeries wet = Diurnal(stamp - 180 * H, 200, shape with { Rain = t => t == stamp ? 5 : 0 }, Lat, Lon, 700);
        WeatherSeries dry = Diurnal(stamp - 180 * H, 200, shape, Lat, Lon, 700);
        double t0 = stamp + 12 * H;
        MoistureModel Start(WeatherSeries s)
        {
            MoistureModel m = Model(terrain, fuel);
            m.Initialise(s, t0, Drought, Night.SpinUpStableNight(s, t0));
            return m;
        }

        // Act
        MoistureModel a = Start(dry);
        MoistureModel b = Start(wet);

        // Assert
        const int k = 40;
        double air = (double)b.Afdrs[k] - a.Afdrs[k];
        double fuelDifference = (double)b.Field[k] - a.Field[k];
        Assert.AreEqual(67.128 * Math.Exp(-0.0858 * 12), air, 0.05);
        Assert.AreEqual(0, b.Breakdown(k).RainMemory);
        Assert.IsGreaterThan(15, fuelDifference);
        Assert.IsLessThan(air + 8, fuelDifference);
        Assert.IsGreaterThan(0, b.Breakdown(k).Lag);
    }

    /// <summary>
    /// What:  the air temperature of the atmosphere replaces the lapse temperature, and the belt-kit offset shifts it.
    /// Why:   the 3-D air and the belt kit readings would have no effect.
    /// ELI18: A better air temperature, when there is one, is used.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_AtmosphereTemperatureAndOffset_AreUsed()
    {
        // Arrange
        Core.Terrain terrain = MakeTerrain(300, 30, Plane(0, 0, 700));
        double t0 = LmstMs(2026, 10, 15, 14);
        WeatherSeries s = Calib(t0, 700);
        MoistureModel m = Model(terrain, Fuel(terrain, FuelType.DryForestShrubby));
        m.Initialise(s, t0, Drought, Physics.InitialStableNight(null));
        int n = terrain.Elevation.Length;
        WeatherHour w = s.Hours.First(h => h.Time >= t0);
        var sun = new InsolationResult { Total = new float[n], Direct = new float[n], Shaded = new byte[n], SunAzimuth = 300, SunElevation = 50, Ghi = 0, Dni = 0, Dhi = 0 };
        var u10 = new float[n];
        Array.Fill(u10, 4f);
        var air = new float[n];
        Array.Fill(air, 30f);
        MoistureContext Context(double time, float[]? airT) => new()
        {
            Time = time, LmstHour = 14.2, Month = 10, SunElevation = 50, CloudFrac = 0, U10 = u10, Burnt = new byte[n], Kbdi = 60, Df = 8, Night = Physics.InitialStableNight(null), AirT = airT,
        };

        // Act
        m.Update(w, sun, 600, Context(t0 + 600e3, air));
        float withAtmosphere = m.AirT[10];
        float humidity = m.AirRH[10];
        m.SetAirOffset(2, 0);
        m.Update(w, sun, 600, Context(t0 + 1200e3, null));

        // Assert
        Assert.AreEqual(30, withAtmosphere, 1e-5);
        Assert.IsLessThan(30f, humidity);
        Assert.AreEqual(w.Temperature + 2, Cell(m.AirT, 10), 1e-4);
    }

    /// <summary>
    /// What:  dew on grass before sunrise after a clear calm night, and none in the afternoon.
    /// Why:   dew is why a morning fire starts slowly.
    /// ELI18: In the early morning the grass is wet with dew. Later it is dry.
    /// </summary>
    [TestMethod]
    [DataRow(5.5, 5.0, 1000.0)]
    [DataRow(13, 0.0, 0.0)]
    [TestCategory("Moisture")]
    public void Initialise_ClearCalmNight_DewOnlyBeforeSunrise(double hour, double min, double max)
    {
        // Arrange
        Core.Terrain terrain = MakeTerrain(300, 30, Plane(0, 0, 700));
        WeatherSeries s = Diurnal(LmstMs(2026, 4, 1, 0), 10 * 24, new Preset(6, 20, 5, 2, 0.5, 0, 0), Lat, Lon, 700);
        MoistureModel m = Model(terrain, Fuel(terrain, FuelType.Grassland));
        double t = LmstMs(2026, 4, 8, hour);

        // Act
        m.Initialise(s, t, Drought, Night.SpinUpStableNight(s, t));

        // Assert
        double dew = m.Breakdown(40).Dew;
        Assert.IsGreaterThanOrEqualTo(min, dew);
        Assert.IsLessThanOrEqualTo(max, dew);
    }

    sealed class Hills
    {
        public readonly Core.Terrain Terrain = MakeTerrain(2400, 30, RandomHills(7, 25, 250));
        public readonly TerrainDerived Derived;
        public readonly FuelMap Mixed;
        public readonly double T0 = LmstMs(2026, 11, 20, 15);
        public readonly WeatherSeries Series;

        public Hills()
        {
            Derived = Analysis.TerrainDerived(Terrain);
            Mixed = Fuel(Terrain,
                k => Terrain.Elevation[k] > 700 ? FuelType.Heath : Terrain.Tpi[k] < -10 ? FuelType.WetForest : k % 17 == 0 ? FuelType.Grassland : FuelType.DryForestShrubby,
                k => 0.2 + 0.7 * (k * 7919 % 100) / 100);
            double t0 = T0;
            Series = Diurnal(t0 - 190 * H, 200,
                new Preset(12, 31, 6, 5, 1.5, 10, 300, t => Math.Abs(t - (t0 - 120 * H)) < 1 ? 6 : Math.Abs(t - (t0 - 30 * H)) < 1 ? 3 : 0), Lat, Lon, 600);
        }

        public StableNightState NightAt(double t) => Night.SpinUpStableNight(Series, t);

        public MoistureModel Start(FuelMap fuel, double t, Action<MoistureParams>? options = null)
        {
            var m = new MoistureModel(Terrain, fuel, Derived, options);
            m.Initialise(Series, t, Drought, NightAt(t));
            return m;
        }
    }

    static Hills? hills;

    static Hills H0 => hills ??= new Hills();

    /// <summary>
    /// What:  the spin-up with the look-up table agrees with the spin-up of every cell.
    /// Why:   the table is a shortcut; a wrong key would give some cells the moisture of others.
    /// ELI18: The fast start and the slow start give almost the same map.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_LookUpTable_AgreesWithEveryCellSpinUp()
    {
        // Arrange
        Hills h = H0;

        // Act
        MoistureModel a = h.Start(h.Mixed, h.T0);
        MoistureModel b = h.Start(h.Mixed, h.T0, p => p.SpinUpLut = false);

        // Assert
        double max = 0;
        for (int k = 0; k < a.Field.Length; k++) max = Math.Max(max, Math.Abs((double)a.Field[k] - b.Field[k]));
        Assert.IsLessThanOrEqualTo(0.3, max);
    }

    /// <summary>
    /// What:  burnt cells keep their last moisture while the others change.
    /// Why:   the ash would get dew and rain and confuse the fire.
    /// ELI18: A burnt place does not change its moisture.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_BurntCell_KeepsItsValue()
    {
        // Arrange
        Hills h = H0;
        MoistureModel m = h.Start(h.Mixed, h.T0);
        var burnt = new byte[m.Field.Length];
        burnt[5] = 1;
        float before = m.Field[5], other = m.Field[6];

        // Act
        Run(m, h.Terrain, h.Series, h.NightAt(h.T0), h.T0, h.T0 + 2 * H, Drought, 600, burnt);

        // Assert
        Assert.AreEqual(before, m.Field[5]);
        Assert.AreNotEqual(other, m.Field[6]);
    }

    /// <summary>
    /// What:  a moisture offset painted on a cell adds those points after a fuel refresh.
    /// Why:   the edit panel would have no effect.
    /// ELI18: When the user makes one place wetter, the model shows it.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void RefreshFuel_MoistureOffset_AddsThePoints()
    {
        // Arrange
        Hills h = H0;
        FuelMap edited = Fuel(h.Terrain, FuelType.DryForestShrubby, 0.6);
        MoistureModel m = h.Start(edited, h.T0);
        MoistureModel plain = h.Start(Fuel(h.Terrain, FuelType.DryForestShrubby, 0.6), h.T0);

        // Act
        edited.MoistureOffset![100] = 5;
        m.RefreshFuel([100]);
        Run(m, h.Terrain, h.Series, h.NightAt(h.T0), h.T0, h.T0 + 600e3, Drought);
        Run(plain, h.Terrain, h.Series, h.NightAt(h.T0), h.T0, h.T0 + 600e3, Drought);

        // Assert
        Assert.AreEqual(5, (double)m.Field[100] - plain.Field[100], 1e-4);
    }

    /// <summary>
    /// What:  the fuel availability follows a change of the drought factor in an update.
    /// Why:   a drought changed by the user would not change the fire.
    /// ELI18: A new drought value changes how much fuel can burn.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_NewDroughtFactor_ChangesTheAvailability()
    {
        // Arrange
        Hills h = H0;
        MoistureModel m = h.Start(Fuel(h.Terrain, FuelType.DryForestShrubby, 0.6), h.T0);
        float before = m.Availability[100];

        // Act
        Run(m, h.Terrain, h.Series, h.NightAt(h.T0), h.T0, h.T0 + 600e3, (60, 5));

        // Assert
        Assert.AreEqual(0.95, before, 0.005);
        Assert.AreEqual(0.504, Cell(m.Availability, 100), 0.0005);
    }

    /// <summary>
    /// What:  two updates with a zero step give the same outputs and leave the state.
    /// Why:   the refresh at the start time would advance the lag and the dew.
    /// ELI18: A step of zero seconds changes nothing in the memory.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_ZeroStep_DoesNotAdvanceTheState()
    {
        // Arrange
        Hills h = H0;
        MoistureModel m = h.Start(h.Mixed, h.T0);
        MoistureCheckpoint saved = m.Checkpoint();
        int n = h.Terrain.Elevation.Length;
        WeatherHour w = h.Series.Hours.First(x => x.Time >= h.T0);
        float[] Filled(float v)
        {
            var a = new float[n];
            Array.Fill(a, v);
            return a;
        }
        var ctx = new MoistureContext { Time = h.T0, LmstHour = 15, Month = 11, SunElevation = 40, CloudFrac = 0.1, U10 = Filled(2), Burnt = new byte[n], Kbdi = 60, Df = 8, Night = h.NightAt(h.T0) };
        var sun = new InsolationResult { Total = Filled(600), Direct = Filled(500), Shaded = new byte[n], SunAzimuth = 300, SunElevation = 40, Ghi = 600, Dni = 700, Dhi = 100 };

        // Act
        m.Update(w, sun, 0, ctx);
        float[] once = (float[])m.Field.Clone();
        m.Update(w, sun, 0, ctx);

        // Assert
        CollectionAssert.AreEqual(once, m.Field);
        CollectionAssert.AreEqual(saved.MLag, m.Checkpoint().MLag);
        CollectionAssert.AreEqual(saved.LDew, m.Checkpoint().LDew);
    }

    /// <summary>
    /// What:  3 h steps over two days stay finite and within 2 to 250 %.
    /// Why:   a long step would oscillate and give impossible values.
    /// ELI18: Long time steps still give sensible numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_ThreeHourSteps_StayInRange()
    {
        // Arrange
        Hills h = H0;
        double from = h.T0 - 48 * H;
        MoistureModel m = h.Start(h.Mixed, from);

        // Act
        Run(m, h.Terrain, h.Series, h.NightAt(from), from, h.T0, Drought, 3 * 3600);

        // Assert
        Assert.IsEmpty(m.Field.Where(v => !(float.IsFinite(v) && v >= 2 && v <= 250)).ToList());
    }

    /// <summary>
    /// What:  a cell with no fuel has moisture and availability zero and still has air values.
    /// Why:   water and rock would burn, or the air layer would have holes.
    /// ELI18: A place with no fuel has no fuel moisture, but it has weather.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_NonFuelCell_HasNoMoistureButAir()
    {
        // Arrange
        Hills h = H0;
        FuelMap fuel = Fuel(h.Terrain, k => k == 3 ? FuelType.NonFuel : FuelType.Heath);

        // Act
        MoistureModel m = h.Start(fuel, h.T0);

        // Assert
        Assert.AreEqual(0f, m.Field[3]);
        Assert.AreEqual(0f, m.Availability[3]);
        Assert.IsGreaterThan(0f, m.AirRH[3]);
        Assert.AreEqual(MoistureFamily.Heath, m.FamilyAt(4));
        Assert.AreEqual(1f, m.Availability[4]);
    }
}
