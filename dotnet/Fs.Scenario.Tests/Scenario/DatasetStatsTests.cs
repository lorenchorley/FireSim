// src/scenario/datasetStats.test.ts: the data-set statistics on synthetic grids with known answers and the histogram helpers
// against exact sorting. Not carried: the 30 ms time budget (the test machine is shared).
using Fs.Solver.Core;
using Fs.Solver.Terrain;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
public sealed class DatasetStatsTests
{
    private static readonly LatLon Origin = new() { Lat = -33.7, Lon = 150.3 };

    private static Fs.Solver.Core.Terrain Plane(int n, double cell, double slopeDeg)
    {
        GridSpec g = Grid.MakeGridSpec(Origin, n * cell, cell);
        double tan = Math.Tan(slopeDeg * Math.PI / 180);
        var z = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++) z[j * g.Nx + i] = (float)(500 + (g.X0 + i * cell) * tan);
        return Analysis.BuildTerrain(g, z, "plane");
    }

    private static FuelMap Uniform(GridSpec grid, FuelType type = FuelType.DryForestShrubby)
    {
        int n = grid.Nx * grid.Ny;
        float[] Nan() => [.. Enumerable.Repeat(float.NaN, n)];
        return new FuelMap
        {
            Grid = grid, Type = [.. Enumerable.Repeat((byte)type, n)], SurfaceHazard = Nan(), NearSurfaceHazard = Nan(), NearSurfaceHeight = Nan(),
            ElevatedHazard = Nan(), ElevatedHeight = Nan(), BarkHazard = Nan(), SurfaceLoad = Nan(), NearSurfaceLoad = Nan(), ElevatedLoad = Nan(),
            BarkLoad = Nan(), CanopyHeight = Nan(), CanopyCover = Nan(), Curing = Nan(), TimeSinceFire = Nan(), LastFireKind = new byte[n], Sources = ["test"],
        };
    }

    private static FuelMap Fuel() => Uniform(Grid.MakeGridSpec(Origin, 3000, 30));

    private static string Value(IEnumerable<DatasetStat> stats, string label) => stats.Single(s => s.Label == label).Value;

    /// What:  the histogram's quantiles, mean and share above against exact sorting.
    /// Why:   every median and percentile of the data screen could drift.
    /// ELI18: The quick count gives almost the same numbers as a full sort.
    [TestMethod]
    [TestCategory("Datasets")]
    public void Quantile_OfManyValues_IsWithinOneBinOfTheSortedOne()
    {
        // Arrange
        long seed = 7;
        double Rnd() => (seed = seed * 16807 % 2147483647) / 2147483647.0;
        double[] xs = [.. Enumerable.Range(0, 20_000).Select(_ => 90 * Math.Pow(Rnd(), 2))];
        var h = new Hist(0, 0.25, 400);

        // Act
        foreach (double x in xs) h.Add(x);
        h.Add(double.NaN);
        h.Add(double.PositiveInfinity);

        // Assert
        Assert.AreEqual(xs.Length, h.Total);
        double[] sorted = [.. xs.Order()];
        foreach (double p in new[] { 0.1, 0.5, 0.9, 0.99 }) Assert.IsLessThan(0.25, Math.Abs(h.Quantile(p) - sorted[(int)Math.Floor(p * (sorted.Length - 1))]));
        Assert.AreEqual(xs.Sum() / xs.Length, h.Mean, 5e-7);
        Assert.AreEqual(xs.Count(x => x >= 45) / (double)xs.Length, h.ShareAbove(45), 5e-3);
    }

    /// What:  the shares of a binned grid with a gap, a value out of range and a mask.
    /// Why:   a distribution would not add up to the whole.
    /// ELI18: The bars of the chart add up to all the cells that have a value.
    [TestMethod]
    [TestCategory("Datasets")]
    public void BinShares_WithNaNAndAMask_AddsUpToOne()
    {
        // Arrange
        float[] v = [1, 2, 3, 4, float.NaN, 100];

        // Act
        BinShareResult b = DatasetStats.BinShares(v, 0, 10, 5);
        BinShareResult masked = DatasetStats.BinShares(v, 0, 10, 5, [1, 0, 0, 0, 0, 0]);

        // Assert
        Assert.HasCount(6, b.Edges);
        Assert.AreEqual(5, b.Count);
        Assert.AreEqual(1, b.Shares.Sum(), 5e-5);
        Assert.AreEqual(0.2, b.Shares[4], 5e-6);
        Assert.AreEqual(1, masked.Count);
    }

    /// What:  the terrain figures of an even 22 degree slope.
    /// Why:   the screen could say a slope is steeper or gentler than it is.
    /// ELI18: A slope of 22 degrees is reported as 22 degrees.
    [TestMethod]
    [TestCategory("Datasets")]
    public void TerrainStats_APlaneOf22Degrees_HasThatSlopeEverywhere()
    {
        // Arrange
        var t = Plane(100, 30, 22);

        // Act
        StatsResult<TerrainFacts> r = DatasetStats.TerrainStats(t);

        // Assert
        Assert.AreEqual(22, r.Facts.MedianSlopeDeg, 0.5);
        Assert.AreEqual(22, r.Facts.P90SlopeDeg, 0.5);
        Assert.IsGreaterThan(0.97, r.Facts.ShareSteeper20);
        Assert.AreEqual(0, r.Facts.ShareSteeper25);
        Assert.AreEqual(99 * 30 * Math.Tan(22 * Math.PI / 180), r.Facts.Relief, 5);
        Assert.AreEqual(0, r.Facts.FlatShare);
        Assert.AreEqual(1, r.Distribution!.Values.Sum(), 5e-5);
        Assert.AreEqual("0 %", Value(r.Stats, "Ground steeper than 25°"));
    }

    /// What:  the terrain figures of flat ground.
    /// Why:   a flat area would show NaN on the screen.
    /// ELI18: Flat ground has no slope and every number is written.
    [TestMethod]
    [TestCategory("Datasets")]
    public void TerrainStats_FlatGround_HasNoSlopeAndNoBrokenValue()
    {
        // Arrange
        var t = Plane(50, 30, 0);

        // Act
        StatsResult<TerrainFacts> r = DatasetStats.TerrainStats(t);

        // Assert
        Assert.AreEqual((0.0, 1.0, 0.0), (r.Facts.MedianSlopeDeg, r.Facts.FlatShare, r.Facts.Relief));
        Assert.IsFalse(r.Stats.Any(s => s.Value.Contains("NaN") || s.Value.Contains("undefined")));
    }

    /// What:  the fuel figures of a map with one fuel type.
    /// Why:   the shares of the fuel types could be wrong.
    /// ELI18: A map with one kind of bush reports only that kind.
    [TestMethod]
    [TestCategory("Datasets")]
    public void FuelStats_AUniformMap_HasOneTypeWithTheWholeShare()
    {
        // Arrange
        FuelMap f = Fuel();

        // Act
        StatsResult<FuelFacts> r = DatasetStats.FuelStats(f);

        // Assert
        Assert.AreEqual(1, r.Facts.TypeShares[(int)FuelType.DryForestShrubby]);
        Assert.AreEqual(0, r.Facts.NonFuelShare);
        Assert.IsNotEmpty(DatasetStats.VegetationStats(f).Stats);
    }

    /// What:  the canopy percentiles of an even ramp of tree heights.
    /// Why:   the tree heights of the screen would not match the data.
    /// ELI18: Trees from 0 to 40 metres give a middle of 20 metres.
    [TestMethod]
    [TestCategory("Datasets")]
    public void CanopyStats_ARamp_HasItsPercentiles()
    {
        // Arrange
        FuelMap f = Fuel();
        int n = f.Type.Length;
        for (int k = 0; k < n; k++)
        {
            f.CanopyHeight[k] = (float)(40.0 * k / (n - 1));
            f.CanopyCover[k] = 0.5f;
        }

        // Act
        StatsResult<CanopyFacts> r = DatasetStats.CanopyStats(f);

        // Assert
        Assert.AreEqual(20, r.Facts.P50, 0.5);
        Assert.AreEqual(36, r.Facts.P90, 0.5);
        Assert.AreEqual(0.25, r.Facts.ShareOver30, 5e-3);
        Assert.IsFalse(r.Stats.Any(s => s.Value.Contains("NaN") || s.Value.Contains("undefined")));
        Assert.AreEqual(0.5, r.Facts.MeanCover, 5e-4);
    }

    /// What:  the fire history shares of a map half unrecorded, a quarter burnt 3 years ago and a quarter 30 years ago.
    /// Why:   the screen could call unrecorded ground long unburnt.
    /// ELI18: The app counts how much ground burnt, when and how.
    [TestMethod]
    [TestCategory("Datasets")]
    public void FireHistoryStats_KnownQuarters_HasTheirShares()
    {
        // Arrange
        FuelMap f = Fuel();
        for (int k = 0; k < f.Type.Length; k++)
        {
            int q = k % 4;
            f.TimeSinceFire[k] = q < 2 ? float.NaN : q == 2 ? 3 : 30;
            f.LastFireKind[k] = (byte)(q == 2 ? FireHistoryKind.Wildfire : q == 3 ? FireHistoryKind.PrescribedBurn : FireHistoryKind.Unknown);
        }

        // Act
        StatsResult<FireHistoryFacts> r = DatasetStats.FireHistoryStats(f, new FireHistoryStatsOptions { RawFeatures = 2, VerDate = ScenarioKit.Utc(2026, 9, 7) });

        // Assert
        Assert.AreEqual((0.5, 0.25, 0.25, 0.25, 0.25), (r.Facts.NoRecordShare, r.Facts.BurntUnder5Share, r.Facts.BurntUnder10Share, r.Facts.WildfireShare, r.Facts.PrescribedShare));
        Assert.IsTrue(r.Facts.MedianYearsSinceFire is >= 3 and <= 30);
        Assert.AreEqual("2026-09-07", Value(r.Stats, "Data current to"));
    }

    /// What:  the weather ranges of a run with a cold, rainy spin-up.
    /// Why:   the spin-up days would widen the ranges of the run.
    /// ELI18: Only the hours of the run count, not the days before it.
    [TestMethod]
    [TestCategory("Datasets")]
    public void WeatherStats_WithSpinUpHours_RangesOverTheRunOnly()
    {
        // Arrange
        double t0 = ScenarioKit.Utc(2026, 1, 10, 2);
        List<WeatherHour> hours = [];
        for (int h = -72; h <= 6; h++)
            hours.Add(new WeatherHour
            {
                Time = t0 + h * 3.6e6, Temperature = h < 0 ? 10 : 30 + h, RelativeHumidity = h < 0 ? 90 : 20 - h, WindSpeed10 = 10, WindDir10 = 300,
                CloudCover = 20, Precipitation = h == -5 ? 4 : 0,
            });
        var s = new WeatherSeries { Kind = WeatherSourceKind.Forecast, Source = "test", Location = Origin, Timezone = "Australia/Sydney", Hours = [.. hours], DroughtFactor = 9 };

        // Act
        WeatherFacts r = DatasetStats.WeatherStats(s, t0, 4 * 3600).Facts;

        // Assert
        Assert.AreEqual((30.0, 34.0, 16.0, 72.0, 6.0, 0.0), (r.TMin, r.TMax, r.RhMin, r.HoursBeforeStart, r.HoursAfterStart, r.RainTotalMm));
        Assert.AreEqual(36, r.WindMeanKmh, 0.05);
        Assert.IsGreaterThan(30, r.PeakFfdi!.Value);
    }

    /// What:  the moisture shares of an even ramp.
    /// Why:   the share of very dry fuel could be wrong.
    /// ELI18: The app counts how much fuel is very dry and how much is wet.
    [TestMethod]
    [TestCategory("Datasets")]
    public void MoistureStats_ARamp_HasItsShares()
    {
        // Arrange
        float[] m = [.. Enumerable.Range(0, 100).Select(i => i / 2f)];

        // Act
        MoistureFacts r = DatasetStats.MoistureStats(m).Facts;

        // Assert
        Assert.AreEqual((0.12, 0.59), (r.ShareUnder6, r.ShareOver20));
        Assert.AreEqual(25, r.Median, 0.5);
    }

    /// What:  the length of a line inside a square.
    /// Why:   roads outside the model area would be counted.
    /// ELI18: Only the part of a road inside the square is measured.
    [TestMethod]
    [DataRow(new float[] { -10, 0, 10, 0 }, 20.0)]
    [DataRow(new float[] { -100, 0, 100, 0 }, 100.0)]
    [DataRow(new float[] { 0, 0, 200, 0 }, 50.0)]
    [DataRow(new float[] { 60, -100, 60, 100 }, 0.0)]
    [DataRow(new float[] { -100, -100, 100, 100 }, 141.4213562373095)]
    [DataRow(new float[] { -60, -60, 60, -60, 60, 60 }, 0.0)]
    [DataRow(new float[] { 0, 0 }, 0.0)]
    [TestCategory("Datasets")]
    public void LengthInsideSquare_ALine_MeasuresTheInsidePart(float[] xy, double want)
    {
        // Arrange
        // Act
        double got = DatasetStats.LengthInsideSquare(xy, 50);

        // Assert
        Assert.AreEqual(want, got, 5e-7);
    }

    /// What:  the area of a polygon inside a square, also a concave one.
    /// Why:   the zone areas would include ground outside the model.
    /// ELI18: Only the part of a zone inside the square is measured.
    [TestMethod]
    [DataRow(new float[] { -10, -10, 10, -10, 10, 10, -10, 10 }, 400.0)]
    [DataRow(new float[] { 0, 0, 100, 0, 100, 100, 0, 100 }, 2500.0)]
    [DataRow(new float[] { -500, -500, 500, -500, 500, 500, -500, 500 }, 10000.0)]
    [DataRow(new float[] { 60, 60, 90, 60, 90, 90, 60, 90 }, 0.0)]
    [DataRow(new float[] { 0, 0, 80, 0, 80, 20, 20, 20, 20, 80, 0, 80 }, 1600.0)]
    [TestCategory("Datasets")]
    public void RingAreaInsideSquare_APolygon_MeasuresTheInsidePart(float[] ring, double want)
    {
        // Arrange
        // Act
        double got = DatasetStats.RingAreaInsideSquare(ring, 50);

        // Assert
        Assert.AreEqual(want, Math.Abs(got), 5e-7);
    }

    private static ContextLayers Context() => new()
    {
        Roads =
        [
            new RoadLine { Cls = RoadClass.Local, Surface = 1, Xy = [-1000, 0, 1000, 0], LengthM = 2000 },
            new RoadLine { Cls = RoadClass.Track, Surface = 2, Xy = [500, 500, 600, 500], LengthM = 100 },
        ],
        FireTrails = [new FireTrailLine { Xy = [0, -80, 0, 500], LengthM = 580 }],
        Zones =
        [
            new ZonePolygon { Code = "R2", Kind = ZoneKind.Residential, Name = "x", Rings = [[0, 0, 200, 0, 200, 200, 0, 200]] },
            new ZonePolygon { Code = "RU6", Kind = ZoneKind.RuralSmall, Name = "y", Rings = [[300, 300, 400, 300, 400, 400, 300, 400]] },
        ],
        Homes = [0, 0, 40, -40, 51, 0, 0, 900],
        Places = [new PlaceLabel { Name = "In", Kind = PlaceKind.Town, X = 10, Y = 10 }, new PlaceLabel { Name = "Out", Kind = PlaceKind.Suburb, X = 5000, Y = 0 }],
        Sources = [],
        Origin = ContextOrigin.Bundled,
        Fetched = "",
        ProjectionOrigin = Origin,
    };

    /// What:  the places figures with the model area given.
    /// Why:   the screen would count homes and roads the fire cannot reach.
    /// ELI18: With the area given, only what is inside it counts.
    [TestMethod]
    [TestCategory("Datasets")]
    public void ContextStats_WithTheModelArea_CountsOnlyWhatIsInside()
    {
        // Arrange
        ContextLayers c = Context();

        // Act
        ContextStatsResult s = DatasetStats.ContextStats(c, 50);

        // Assert
        ContextFacts f = s.Facts;
        Assert.AreEqual((1, 1, 2, 1, 1), (f.RoadCount, f.FireTrailCount, f.Homes, f.ZoneCount, f.Places));
        Assert.AreEqual(0.1, f.RoadKm, 5e-7);
        Assert.AreEqual(0, f.UnsealedKm);
        Assert.AreEqual(0.1, f.FireTrailKm, 5e-7);
        Assert.AreEqual(2500 / 1e6, f.ZoneAreaKm2, 5e-10);
        CollectionAssert.AreEqual(new[] { "town:1" }, f.PlaceKinds.Select(p => $"{p.Key}:{p.Value}").ToArray());
        Assert.AreEqual("1", Value(s.Roads, "Road and track segments"));
        Assert.AreEqual("2", Value(s.Homes, "Home address points"));
        StringAssert.Contains(s.Roads[0].Hint, "Inside the model area only");
    }

    /// What:  the places figures with no model area.
    /// Why:   the whole map would be clipped by accident.
    /// ELI18: With no area given, all of the loaded map counts.
    [TestMethod]
    [TestCategory("Datasets")]
    public void ContextStats_WithNoArea_CountsTheWholeMap()
    {
        // Arrange
        ContextLayers c = Context();

        // Act
        ContextStatsResult s = DatasetStats.ContextStats(c);

        // Assert
        ContextFacts f = s.Facts;
        Assert.AreEqual((2, 1, 4, 2, 2), (f.RoadCount, f.FireTrailCount, f.Homes, f.ZoneCount, f.Places));
        Assert.AreEqual(2.1, f.RoadKm, 5e-7);
        Assert.IsNull(s.Roads[0].Hint);
    }
}
