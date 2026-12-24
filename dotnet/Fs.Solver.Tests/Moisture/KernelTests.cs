// The moisture kernel against an independent evaluation with the point functions, carried over from
// src/fuel/moisture/kernel.test.ts, with its physical and robustness checks. They call lanes K (physics, weather) and P1 (terrain).
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.Moisture;

using static Kit;

[TestClass]
public sealed class KernelTests
{
    const double KernelLon = 150.3;
    static readonly FuelType[] Mixed =
        [FuelType.DryForestShrubby, FuelType.WetForest, FuelType.Heath, FuelType.Grassland, FuelType.PinePlantation, FuelType.DryForestGrassy, FuelType.Rainforest];

    static FuelType MixedType(int k) => Mixed[k % 7];
    static double MixedCover(int k) => 0.05 + 0.9 * ((k * 7919 % 101) / 100.0);
    static StableNightState NoNight => Physics.InitialStableNight(null);
    static float[] Filled(int n, double value)
    {
        var a = new float[n];
        Array.Fill(a, (float)value);
        return a;
    }

    static MoistureModel Model(Core.Terrain terrain, FuelMap fuel, MoistureCellResolver? resolve = null) =>
        new(terrain, fuel, Analysis.TerrainDerived(terrain), null, resolve);

    static WeatherHour At(WeatherHour w, double time) => new()
    {
        Time = time, Temperature = w.Temperature, RelativeHumidity = w.RelativeHumidity, DewPoint = w.DewPoint, WindSpeed10 = w.WindSpeed10, WindDir10 = w.WindDir10,
        CloudCover = w.CloudCover, Precipitation = w.Precipitation,
    };

    static (MoistureContext Ctx, InsolationResult Sun) ContextAt(Core.Terrain terrain, double t, WeatherHour w, StableNightState night, float[] u10, byte[]? burnt = null,
        float[]? airT = null)
    {
        InsolationResult sun = Solar.Insolation(terrain, t, new InsolationOptions { CloudCover = w.CloudCover });
        var ctx = new MoistureContext
        {
            Time = t, LmstHour = Physics.LmstHour(t, KernelLon), Month = Month(t, KernelLon), SunElevation = Solar.SolarPosition(t, Kit.Lat, KernelLon).Elevation,
            CloudFrac = (w.CloudCover ?? 0) / 100, U10 = u10, AirT = airT, Burnt = burnt ?? new byte[terrain.Elevation.Length], Kbdi = 80, Df = 8.8, Night = night,
        };
        return (ctx, sun);
    }

    // ── Kernel against the point functions ──

    /// <summary>
    /// What:  one 600 s update of every cell of a hilly, mixed-fuel grid against the chain of exact point functions.
    /// Why:   the kernel repeats the table look-ups inline; a slip there gives plausible but wrong moisture.
    /// ELI18: A slow and simple calculation for each cell gives the same result as the fast code.
    /// </summary>
    [TestMethod]
    [DataRow(2026, 10, 15, 14.33, 9, 27, 4, 1.6, DisplayName = "sunny afternoon, low drought")]
    [DataRow(2026, 10, 16, 3.17, 9, 22, 8.5, 2.0, DisplayName = "clear humid night with dew and a cold pool")]
    [DataRow(2026, 10, 16, 7.08, 9, 22, 6, 0.8, DisplayName = "low morning sun")]
    [TestCategory("Moisture")]
    public void Update_HillyMixedFuel_MatchesThePointFunctions(int year, int month, int day, double hour, double tMin, double tMax, double td, double dTheta)
    {
        // Arrange
        Core.Terrain terrain = MakeTerrain(2400, 30, RandomHills(11, 30, 300));
        TerrainDerived derived = Analysis.TerrainDerived(terrain);
        int n = terrain.Elevation.Length;
        FuelMap fuel = Fuel(terrain, MixedType, MixedCover);
        for (int k = 0; k < n; k += 97) fuel.MoistureOffset![k] = 2.5f;
        var u10 = new float[n];
        for (int k = 0; k < n; k++) u10[k] = (float)(0.3 + k % 11 * 0.7);
        double t = LmstMs(year, month, day, hour);
        WeatherSeries series = Diurnal(LmstMs(2026, 10, 8, 0), 9 * 24, new Preset(tMin, tMax, td, 3, 1, 10, 300), Kit.Lat, KernelLon, 650);
        var m = new MoistureModel(terrain, fuel, derived);
        m.Initialise(series, t - 600e3, (80, 8.8), NoNight);
        MoistureCheckpoint before = m.Checkpoint();
        WeatherHour w = At(series.Hours.First(x => x.Time >= t), t);
        StableNightState night = NoNight;
        night.DTheta = dTheta;
        night.Sn = Math.Min(1, dTheta / 3);
        var (ctx, sun) = ContextAt(terrain, t, w, night, u10);

        // Act
        m.Update(w, sun, 600, ctx);

        // Assert
        MoistureParams p = MoistureParams.Default;
        double relief = Math.Max(1, terrain.MaxElevation - terrain.MinElevation);
        var air = new double[2];
        double worstAir = 0, worstRh = 0, worstTf = 0, worstAfdrs = 0, worstAnomaly = 0, worstField = 0;
        for (int k = 0; k < n; k++)
        {
            CellFuelParams c = FuelMapExt.FuelParamsAt(fuel, k);
            double td0 = w.DewPoint ?? Physics.DewPointC(w.Temperature, w.RelativeHumidity);
            Air.CellAir(new AirForcing
            {
                TS = w.Temperature, TdS = td0, ZS = 650, Lapse = Air.LapseRate(ctx.SunElevation, relief, w.BoundaryLayerHeight), DTheta = ctx.Night.DTheta,
                HInv = ctx.Night.HInv, DewLapse = p.DewLapse,
            }, terrain.Elevation[k], derived.HeightAboveValley[k], air);
            double tAir = air[0], tdAir = air[1];
            double rh = 100 * Physics.Esat(tdAir) / Physics.Esat(tAir);
            double mA = Afdrs.AfdrsMoisture(c.MoistureFamily, tAir, rh, ctx.LmstHour, ctx.Month, ctx.CloudFrac, 0, 1000);
            double cover = Math.Min(1, Math.Max(0, c.Cover));
            FuelTypeInfo ft = Catalogue.FuelTypes[(int)c.Type];
            double laiRef = ft.CanopyCover > 1e-3 ? ft.Lai * c.CRef / ft.CanopyCover : ft.Lai;
            double uF = ctx.U10[k] / (p.UFDivisor * c.Wrf);
            double h = ctx.SunElevation;
            double sinH = Math.Sin(h * Math.PI / 180);
            var cell = FuelPhysics.ColumnEmc(new ColumnInput
            {
                TC = tAir, Rh = rh, Direct = sun.Direct[k], Diffuse = Math.Max(0, sun.Total[k] - sun.Direct[k]), Cover = cover, Lai = c.Lai, SunElevDeg = h, UF = uF,
                CloudFrac = ctx.CloudFrac,
            });
            var open = FuelPhysics.ColumnEmc(new ColumnInput
            {
                TC = tAir, Rh = rh, Direct = h > 0 ? sun.Dni * sinH : 0, Diffuse = h > 0 ? sun.Dhi : 0, Cover = c.CRef, Lai = laiRef, SunElevDeg = h, UF = uF,
                CloudFrac = ctx.CloudFrac,
            });
            Landform lf = (Landform)terrain.Landform[k];
            double g = c.Family == FuelFamily.Vesta2
                ? FuelPhysics.GullyOffsetBase(derived.TpiSmall[k], lf == Landform.Gully || lf == Landform.ValleyFloor) * FuelPhysics.GullyKbdiFade(ctx.Kbdi)
                : 0;
            double a = (cell.E - open.E) * FuelPhysics.DroughtDamping(ctx.Df) + g;
            double mEq = Math.Max(p.MEqMin, mA + a);
            double m0 = before.MLag[k];
            double fTau = FuelPhysics.TimeLagRatio(cell.HF, ctx.U10[k] * 3.6, cell.TF, m0 < mEq);
            double lag = FuelPhysics.RelaxMoisture(m0, mEq, fTau, 600);
            double dew = FuelPhysics.DewStore(before.LDew[k], cell.TF, tdAir, cell.SF, 600.0 / 3600);
            double moisture = Math.Min(p.MMax, Math.Max(p.MMin, lag + FuelPhysics.DewTerm(dew) + c.MoistureOffset));

            worstAir = Math.Max(worstAir, Math.Abs(m.AirT[k] - tAir));
            worstRh = Math.Max(worstRh, Math.Abs(m.AirRH[k] - rh));
            worstTf = Math.Max(worstTf, Math.Abs(m.FuelTemp[k] - cell.TF));
            worstAfdrs = Math.Max(worstAfdrs, Math.Abs(m.Afdrs[k] - mA));
            worstAnomaly = Math.Max(worstAnomaly, Math.Abs(m.Anomaly[k] - a));
            worstField = Math.Max(worstField, Math.Abs(m.Field[k] - moisture));
        }
        Assert.IsLessThan(1e-3, worstAir, "air temperature");
        Assert.IsLessThan(2e-3, worstRh, "air humidity");
        Assert.IsLessThan(1e-3, worstTf, "fuel temperature");
        Assert.IsLessThan(1e-3, worstAfdrs, "AFDRS moisture");
        Assert.IsLessThan(2e-3, worstAnomaly, "anomaly");
        Assert.IsLessThan(3e-3, worstField, "moisture");
    }

    static (MoistureModel Model, int N) UniformForest()
    {
        Core.Terrain flat = MakeTerrain(900, 30, Plane(0, 0, 650));
        MoistureModel m = Model(flat, Fuel(flat, _ => FuelType.DryForestShrubby, MixedCover));
        double t = LmstMs(2026, 10, 15, 14);
        WeatherSeries series = Diurnal(LmstMs(2026, 10, 8, 0), 9 * 24, new Preset(10, 26, 3, 3, 1, 0, 300), Kit.Lat, KernelLon, 650);
        m.Initialise(series, t, (60, 7), NoNight);
        return (m, flat.Elevation.Length);
    }

    /// <summary>
    /// What:  on flat forest, a cell with the reference canopy cover has no anomaly.
    /// Why:   the reference column would depend on the cell and the map would leave the official value.
    /// ELI18: A cell with the usual tree cover shows the official moisture.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_CellAtTheReferenceCover_HasNoAnomaly()
    {
        // Arrange
        int k06 = Enumerable.Range(0, 900).First(k => Math.Abs(MixedCover(k) - 0.6) < 0.005);

        // Act
        var (m, _) = UniformForest();

        // Assert
        Assert.IsLessThan(0.03f, Math.Abs(m.Anomaly[k06]));
    }

    /// <summary>
    /// What:  on flat forest by day, the anomaly grows with the canopy cover.
    /// Why:   more shade must give cooler and wetter litter.
    /// ELI18: More trees over a cell make the litter wetter.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_FlatForestByDay_AnomalyGrowsWithCover()
    {
        // Arrange
        // Act
        var (m, n) = UniformForest();

        // Assert
        var pairs = Enumerable.Range(0, n).Select(k => (Cover: MixedCover(k), Anomaly: m.Anomaly[k])).OrderBy(x => x.Cover).ToList();
        for (int i = 1; i < pairs.Count; i++)
            if (pairs[i].Cover > pairs[i - 1].Cover + 1e-6) Assert.IsGreaterThanOrEqualTo(pairs[i - 1].Anomaly - 1e-4f, pairs[i].Anomaly);
        Assert.IsGreaterThan(1f, pairs[^1].Anomaly - pairs[0].Anomaly);
    }

    /// <summary>
    /// What:  the family, cover, leaf area, wind reduction and reference cover of the local table against the catalogue.
    /// Why:   the two tables would drift apart without an error.
    /// ELI18: The two lists of fuel types agree.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void MoistureTypeDefaults_EveryType_MatchesTheCatalogue()
    {
        // Arrange
        var table = CellParams.MoistureTypeDefaults;

        // Act
        var catalogue = Enumerable.Range(0, table.Count).Select(t => Catalogue.FuelTypes[t])
            .Select(f => (f.Family, f.MoistureFamily, f.CanopyCover, f.Lai, f.Wrf, f.MoistureRefCanopy)).ToList();

        // Assert
        CollectionAssert.AreEqual(catalogue, table.Select(d => (d.Family, d.MoistureFamily, d.Cover, d.Lai, d.Wrf, d.CRef)).ToList());
    }

    // ── Physical validation of the anomaly (spec 5.4) ──

    static readonly double T14 = LmstMs(2026, 10, 15, 14);
    static readonly double T03 = LmstMs(2026, 10, 16, 3);
    static WeatherSeries Clear => Diurnal(LmstMs(2026, 10, 8, 0), 9 * 24, new Preset(8, 26, 5, 3, 0.5, 0, 300), Kit.Lat, KernelLon, 650);

    static MoistureModel Canopy(double cover, double t, FuelType type = FuelType.DryForestShrubby, bool? chm = null)
    {
        Core.Terrain flat = MakeTerrain(600, 30, Plane(0, 0, 650));
        MoistureCellResolver? resolve = chm is not { } fromChm ? null : (f, q) =>
        {
            CellFuelParams c = FuelMapExt.FuelParamsAt(f, q);
            return new MoistureCellParams
            {
                Type = c.Type, Family = c.Family, MoistureFamily = c.MoistureFamily, Cover = c.Cover, Lai = c.Lai, Wrf = c.Wrf, CRef = c.CRef,
                MoistureOffset = c.MoistureOffset, CoverFromChm = fromChm,
            };
        };
        MoistureModel m = Model(flat, Fuel(flat, type, cover), resolve);
        m.Initialise(Clear, t, (60, 7), NoNight);
        return m;
    }

    const int Mid = 110;

    /// <summary>
    /// What:  by day, litter under a closed canopy is cooler and wetter than open litter.
    /// Why:   the shade of the trees would have no effect on the map.
    /// ELI18: Under thick trees the litter stays cooler and wetter in the afternoon.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_ClosedCanopyByDay_IsCoolerAndWetter()
    {
        // Arrange
        MoistureModel open = Canopy(0.1, T14);

        // Act
        MoistureModel closed = Canopy(0.95, T14);

        // Assert
        Assert.IsGreaterThan(closed.FuelTemp[Mid] + 4, open.FuelTemp[Mid]);
        Assert.IsGreaterThan(open.Field[Mid] + 1, closed.Field[Mid]);
    }

    /// <summary>
    /// What:  the AFDRS moisture does not change with the canopy cover.
    /// Why:   the official value has no canopy term.
    /// ELI18: The official number ignores the trees.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_AnyCover_AfdrsMoistureIsCanopyBlind()
    {
        // Arrange
        MoistureModel open = Canopy(0.1, T14);

        // Act
        MoistureModel closed = Canopy(0.95, T14);

        // Assert
        Assert.AreEqual(closed.Afdrs[Mid], open.Afdrs[Mid], 0.5e-6f);
    }

    /// <summary>
    /// What:  at night, open litter is colder and has a larger anomaly than litter under a closed canopy.
    /// Why:   the long-wave cooling to the clear sky would be lost.
    /// ELI18: At night the ground without trees gets colder and wetter.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_ClearNight_OpenLitterIsColderAndWetter()
    {
        // Arrange
        MoistureModel closed = Canopy(0.95, T03);

        // Act
        MoistureModel open = Canopy(0.1, T03);

        // Assert
        Assert.IsLessThan(closed.FuelTemp[Mid] - 1.5f, open.FuelTemp[Mid]);
        Assert.IsGreaterThan(closed.Anomaly[Mid], open.Anomaly[Mid]);
    }

    /// <summary>
    /// What:  a forest cell with a canopy-height cover of 1 has no anomaly on flat ground.
    /// Why:   the cover from the height model is not a crown cover; used as one, it wets every sunny slope.
    /// ELI18: A measured tree cover of 100 percent means a normal forest.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_ChmCoverFull_MatchesTheReference()
    {
        // Arrange
        // Act
        MoistureModel m = Canopy(1, T14, chm: true);

        // Assert
        Assert.IsLessThan(0.03f, Math.Abs(m.Anomaly[Mid]));
    }

    /// <summary>
    /// What:  a real crown cover of 1 still shades the litter.
    /// Why:   the mapping of the height-model cover would also apply to crown cover.
    /// ELI18: A closed forest roof still makes the litter wetter.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_CrownCoverFull_ShadesTheLitter()
    {
        // Arrange
        // Act
        MoistureModel m = Canopy(1, T14, chm: false);

        // Assert
        Assert.IsGreaterThan(1f, m.Anomaly[Mid]);
    }

    /// <summary>
    /// What:  a gap in the height-model cover thins the canopy by a small amount only.
    /// Why:   the gaps of the data would open the gullies on the map.
    /// ELI18: A hole in the measured data does not remove the forest.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_ChmGap_ThinsTheCanopyByLittle()
    {
        // Arrange
        MoistureModel crownOpen = Canopy(0, T14, chm: false);

        // Act
        MoistureModel gap = Canopy(0, T14, chm: true);

        // Assert
        Assert.IsLessThan(0f, gap.Anomaly[Mid]);
        Assert.IsGreaterThan(-0.6f, gap.Anomaly[Mid]);
        Assert.IsLessThan(gap.Anomaly[Mid] - 0.5f, crownOpen.Anomaly[Mid]);
    }

    /// <summary>
    /// What:  a cell painted as grass under a height-model canopy is open litter.
    /// Why:   a fuel edit to grass would keep the shade of the removed trees.
    /// ELI18: Grass has no tree shade, even where the data shows trees.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Initialise_GrassUnderChmCanopy_IsOpenLitter()
    {
        // Arrange
        MoistureModel open = Canopy(0, T14, FuelType.Grassland, chm: false);

        // Act
        MoistureModel painted = Canopy(1, T14, FuelType.Grassland, chm: true);

        // Assert
        Assert.AreEqual(open.FuelTemp[Mid], painted.FuelTemp[Mid], 0.5e-6f);
    }

    /// <summary>
    /// What:  wind lowers the heating of sunlit litter and the negative anomaly that comes with it.
    /// Why:   the wind would have no effect on the fuel temperature.
    /// ELI18: Wind cools the litter in the sun.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_WindOnASunlitFlank_ReducesTheHeating()
    {
        // Arrange
        const double r = 900;
        Core.Terrain terrain = MakeTerrain(2400, 30, Cone(r * Math.Tan(30 * Math.PI / 180), r, 500));
        int n = terrain.Elevation.Length;
        MoistureModel m = Model(terrain, Fuel(terrain, FuelType.DryForestShrubby, 0.3));
        m.Initialise(Clear, T14 - 600e3, (60, 7), NoNight);
        WeatherHour w = At(Clear.Hours.First(x => x.Time >= T14), T14);
        var calm = ContextAt(terrain, T14, w, NoNight, Filled(n, 0.5));
        var windy = ContextAt(terrain, T14, w, NoNight, Filled(n, 10));
        MoistureCheckpoint before = m.Checkpoint();
        m.Update(w, calm.Sun, 0, calm.Ctx);
        var tfCalm = (float[])m.FuelTemp.Clone();
        var anomalyCalm = (float[])m.Anomaly.Clone();
        m.Restore(before);

        // Act
        m.Update(w, calm.Sun, 0, windy.Ctx);

        // Assert
        int selected = 0;
        for (int k = 0; k < n; k++)
        {
            if (terrain.SlopeDeg[k] < 25 || Math.Abs((terrain.AspectDeg[k] - 300 + 540) % 360 - 180) > 15) continue;
            selected++;
            Assert.IsGreaterThan(m.FuelTemp[k] - m.AirT[k] + 3, tfCalm[k] - m.AirT[k]);
            Assert.IsLessThan(m.Anomaly[k], anomalyCalm[k]);
        }
        Assert.IsGreaterThan(20, selected);
    }

    const int Shaded = 55;

    // One cell without the beam, the forcing held for 8 h so that the lagged moisture reaches the new equilibrium.
    static MoistureModel ShadedCellRun()
    {
        Core.Terrain flat = MakeTerrain(600, 30, Plane(0, 0, 650));
        int n = flat.Elevation.Length;
        MoistureModel m = Model(flat, Fuel(flat, FuelType.DryForestShrubby, 0.6));
        m.Initialise(Clear, T14 - 600e3, (60, 7), NoNight);
        WeatherHour w = At(Clear.Hours.First(x => x.Time >= T14), T14);
        var (ctx, sun) = ContextAt(flat, T14, w, NoNight, Filled(n, 2));
        var total = (float[])sun.Total.Clone();
        var direct = (float[])sun.Direct.Clone();
        total[Shaded] = sun.Total[Shaded] - sun.Direct[Shaded];
        direct[Shaded] = 0;
        var shaded = new InsolationResult
        {
            Total = total, Direct = direct, Shaded = sun.Shaded, SunAzimuth = sun.SunAzimuth, SunElevation = sun.SunElevation, Ghi = sun.Ghi, Dni = sun.Dni, Dhi = sun.Dhi,
        };
        for (int i = 1; i <= 48; i++)
        {
            ctx.Time = T14 + i * 600e3;
            m.Update(w, shaded, 600, ctx);
        }
        return m;
    }

    /// <summary>
    /// What:  a cell in cast shadow is wetter than the same cell in the sun.
    /// Why:   the shaded gullies would dry like the open slopes.
    /// ELI18: A place in the shadow of a hill stays wetter.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_CellInCastShadow_IsWetter()
    {
        // Arrange
        // Act
        MoistureModel m = ShadedCellRun();

        // Assert
        Assert.IsGreaterThan(1f, m.Anomaly[Shaded]);
        Assert.IsGreaterThan(m.Field[Shaded + 1] + 0.8f * m.Anomaly[Shaded], m.Field[Shaded]);
    }

    /// <summary>
    /// What:  a flat cell with open sky and the reference cover has no anomaly.
    /// Why:   flat ground must agree with the official value.
    /// ELI18: A flat place in the sun shows the official moisture.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_FlatSunlitCell_HasNoAnomaly()
    {
        // Arrange
        // Act
        MoistureModel m = ShadedCellRun();

        // Assert
        Assert.IsLessThan(0.05f, Math.Abs(m.Anomaly[Shaded + 1]));
    }

    // ── Robustness and determinism ──

    sealed record Hills(Core.Terrain Terrain, FuelMap Fuel, double T0, WeatherSeries Series, WeatherHour W)
    {
        public int N => Terrain.Elevation.Length;

        public MoistureModel Start()
        {
            MoistureModel m = Model(Terrain, Fuel);
            m.Initialise(Series, T0, (60, 8), NoNight);
            return m;
        }

        public (MoistureContext Ctx, InsolationResult Sun) Context(float[] u10, byte[]? burnt = null, float[]? airT = null) =>
            ContextAt(Terrain, T0 + 600e3, W, NoNight, u10, burnt, airT);
    }

    static Hills MakeHills()
    {
        Core.Terrain terrain = MakeTerrain(1500, 30, RandomHills(5, 15, 200));
        double t0 = LmstMs(2026, 11, 20, 13);
        WeatherSeries series = Diurnal(t0 - 200 * H, 210, new Preset(12, 31, 6, 5, 1.5, 10, 300, t => Math.Abs(t - (t0 - 20 * H)) < 1 ? 4 : 0), Kit.Lat, KernelLon, 600);
        WeatherHour w = At(series.Hours.First(x => x.Time >= t0 + 600e3), t0 + 600e3);
        return new Hills(terrain, Fuel(terrain, MixedType, MixedCover), t0, series, w);
    }

    /// <summary>
    /// What:  a NaN or negative cell wind and a NaN air temperature fall back to the grid-point wind and the lapse rate.
    /// Why:   one bad value from the atmosphere model would set the cell to the minimum moisture.
    /// ELI18: A wrong wind number does not make the fuel dry.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_NanWindAndAirTemperature_UseTheFallbackValues()
    {
        // Arrange
        Hills h = MakeHills();
        float[] u = Filled(h.N, h.W.WindSpeed10);
        MoistureModel a = h.Start();
        var good = h.Context(u);
        a.Update(h.W, good.Sun, 600, good.Ctx);
        var uBad = (float[])u.Clone();
        uBad[17] = float.NaN;
        uBad[18] = -1;
        MoistureModel b = h.Start();
        var bad = h.Context(uBad, airT: Filled(h.N, double.NaN));

        // Act
        b.Update(h.W, bad.Sun, 600, bad.Ctx);

        // Assert
        Assert.IsTrue(b.Field.All(float.IsFinite));
        Assert.AreEqual(a.Field[17], b.Field[17], 0.5e-5f);
        Assert.AreEqual(a.Field[18], b.Field[18], 0.5e-5f);
        CollectionAssert.AreEqual(a.AirT, b.AirT);
    }

    /// <summary>
    /// What:  an empty burnt mask gives the same result as a mask with no fire.
    /// Why:   the update would fail or wet the cells before the first ignition.
    /// ELI18: An empty list of burnt places means that nothing burns.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_EmptyBurntMask_MeansNoFire()
    {
        // Arrange
        Hills h = MakeHills();
        MoistureModel m = h.Start();
        MoistureCheckpoint before = m.Checkpoint();
        var full = h.Context(Filled(h.N, 3));
        m.Update(h.W, full.Sun, 600, full.Ctx);
        var reference = (float[])m.Field.Clone();
        m.Restore(before);
        var empty = h.Context(Filled(h.N, 3), burnt: []);

        // Act
        m.Update(h.W, empty.Sun, 600, empty.Ctx);

        // Assert
        CollectionAssert.AreEqual(reference, m.Field);
    }

    /// <summary>
    /// What:  a wind array of the wrong size is refused.
    /// Why:   the kernel would use the grid-point wind and hide the wiring error.
    /// ELI18: A list of the wrong length gives an error.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_WindArrayOfTheWrongSize_Throws()
    {
        // Arrange
        Hills h = MakeHills();
        MoistureModel m = h.Start();
        var (ctx, sun) = h.Context(new float[3]);

        // Act
        var error = Assert.Throws<ArgumentException>(() => m.Update(h.W, sun, 600, ctx));

        // Assert
        Assert.Contains("u10", error.Message);
    }

    /// <summary>
    /// What:  insolation arrays of the wrong size are refused.
    /// Why:   the kernel would run without the sun and hide the wiring error.
    /// ELI18: A sun map of the wrong size gives an error.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_InsolationOfTheWrongSize_Throws()
    {
        // Arrange
        Hills h = MakeHills();
        MoistureModel m = h.Start();
        var (ctx, sun) = h.Context(Filled(h.N, 3));
        var bad = new InsolationResult
        {
            Total = sun.Total, Direct = new float[3], Shaded = sun.Shaded, SunAzimuth = sun.SunAzimuth, SunElevation = sun.SunElevation, Ghi = sun.Ghi, Dni = sun.Dni, Dhi = sun.Dhi,
        };

        // Act
        var error = Assert.Throws<ArgumentException>(() => m.Update(h.W, bad, 600, ctx));

        // Assert
        Assert.Contains("insolation", error.Message);
    }

    /// <summary>
    /// What:  a negative time step does not move the lagged moisture.
    /// Why:   a rewind with a wrong step would change the state and give a different fire.
    /// ELI18: Time does not go back inside the model.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_NegativeStep_DoesNotAdvanceTheState()
    {
        // Arrange
        Hills h = MakeHills();
        MoistureModel m = h.Start();
        MoistureCheckpoint before = m.Checkpoint();
        var (ctx, sun) = h.Context(Filled(h.N, 3));

        // Act
        m.Update(h.W, sun, -600, ctx);

        // Assert
        CollectionAssert.AreEqual(before.MLag, m.Checkpoint().MLag);
        Assert.IsTrue(m.Field.All(float.IsFinite));
    }

    static MoistureModel OneRun(Hills h)
    {
        MoistureModel m = h.Start();
        var (ctx, sun) = h.Context(Filled(h.N, 2.5));
        m.Update(h.W, sun, 600, ctx);
        return m;
    }

    /// <summary>
    /// What:  two identical runs give the same bits in every cell.
    /// Why:   a replay of a saved scenario would give another fire.
    /// ELI18: The same input gives the same output.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_TwoIdenticalRuns_AreBitwiseEqual()
    {
        // Arrange
        Hills h = MakeHills();
        MoistureModel a = OneRun(h);

        // Act
        MoistureModel b = OneRun(h);

        // Assert
        CollectionAssert.AreEqual(a.Field, b.Field);
        CollectionAssert.AreEqual(a.Anomaly, b.Anomaly);
    }

    /// <summary>
    /// What:  every fuel cell has a finite moisture between 2 and 250 %.
    /// Why:   the fire models would get values outside their range.
    /// ELI18: The moisture stays in a sensible range.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void Update_HillyTerrain_KeepsTheMoistureInRange()
    {
        // Arrange
        Hills h = MakeHills();

        // Act
        MoistureModel m = OneRun(h);

        // Assert
        Assert.IsTrue(m.Field.All(float.IsFinite));
        for (int k = 0; k < h.N; k++)
        {
            if (m.FamilyAt(k) == MoistureFamily.None) continue;
            Assert.IsGreaterThanOrEqualTo(2f, m.Field[k]);
            Assert.IsLessThanOrEqualTo(250f, m.Field[k]);
        }
    }
}
