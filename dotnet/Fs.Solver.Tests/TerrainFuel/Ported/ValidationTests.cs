// src/fuel/validation.test.ts carried over. Its buildDemoFuel cases belong to the scenario layer (src/fuel/demo.ts).
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using static Fs.Solver.Tests.TerrainFuel.FuelFixtures;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class ValidationTests
{
    static readonly double Now = Ms("2026-09-27T00:00:00Z");
    static readonly double[] Taus = [0, 0.25, 0.5, 1, 2, 3, 5, 8, 12, 15, 20, 30, 60];
    const int W = (int)FireHistoryKind.Wildfire, Pb = (int)FireHistoryKind.PrescribedBurn;

    static FuelState After(ResolvedFuelClass cls, double years, int kind, FuelParams p)
    {
        CellHistory h = Accumulation.MakeCellHistory();
        h.N = 1;
        h.Tb[0] = Now - years * FuelParams.YearMs;
        h.Kind[0] = (byte)kind;
        return Accumulation.Accumulate(cls, h, Now, p, 0, Accumulation.MakeFuelState());
    }

    static FuelParams Regime(double weight) => FuelParams.ResolveFuelParams(p => p.PostFireWeightUnknownSeverity = weight);

    static void Finite(CellFuelParams p)
    {
        foreach (var property in typeof(CellFuelParams).GetProperties().Where(x => x.PropertyType == typeof(double) && x.Name != nameof(CellFuelParams.TimeSinceFire)))
            Assert.IsTrue(double.IsFinite((double)property.GetValue(p)!), property.Name);
    }

    /// <summary>
    /// What:  a 2-year-old prescribed burn, from GeoJSON to the values of a cell inside and outside.
    /// Why:   it is the end-to-end check of the fuel part (V13).
    /// ELI18: A burn of two years ago leaves about half of the fine fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_PrescribedBurnFromGeoJson_GivesTheResidualFuel()
    {
        // Arrange
        GridSpec grid = Grid.MakeGridSpec(Synthetic.Origin, 3000, 30);
        Terrain terrain = Analysis.BuildTerrain(grid, Synthetic.Plane(grid, 0, 0, 800), "flat");
        var proj = new LocalProjection(grid.Origin);
        double[] LonLat(double x, double y)
        {
            LatLon ll = proj.ToLatLon(x, y);
            return [ll.Lon, ll.Lat];
        }
        // 13:00Z / 14:00Z is local midnight of the next date: a 2024-09-25 to 2024-09-27 burn.
        JsonElement geojson = JsonSerializer.SerializeToElement(new
        {
            type = "FeatureCollection",
            features = new[]
            {
                new
                {
                    type = "Feature",
                    properties = new
                    {
                        FireType = 2, FireName = "Test HR", FireYear = 202425, Label = "2024-25 Prescribed Burn",
                        StartDate = Ms("2024-09-24T14:00:00Z"), EndDate = Ms("2024-09-26T14:00:00Z"),
                    },
                    geometry = new { type = "Polygon", coordinates = new[] { new[] { LonLat(-500, -500), LonLat(500, -500), LonLat(500, 500), LonLat(-500, 500), LonLat(-500, -500) } } },
                },
            },
        });

        // Act
        List<FireHistoryRecord> records = History.ParseFireHistory(geojson);
        HistoryRaster history = History.RasteriseFireHistory(grid, records, Now);
        byte[] cls = Filled(grid.Nx * grid.Ny, (byte)13);
        FuelMapExt fuel = Build(terrain, Analysis.TerrainDerived(terrain), cls, history, droughtFactor: 8, month: 9);
        int inside = Grid.CellAt(grid, 0, 0), outside = Grid.CellAt(grid, 1200, 1200);
        double tsf = (Now - History.BurnTime(records[0])) / FuelParams.YearMs;
        CellFuelParams pin = FuelMapExt.FuelParamsAt(fuel, inside), pout = FuelMapExt.FuelParamsAt(fuel, outside);

        // Assert
        Assert.HasCount(1, records);
        Assert.AreEqual("2024-09-25", records[0].StartDate);
        Assert.AreEqual("2024-09-27", records[0].EndDate);
        Close(tsf, 2, 2);
        double patch = FuelParams.Default.Patchiness;
        double Residual(double steady, double keep, double k) => steady - (steady - keep * steady) * Math.Exp(-k * tsf);
        Close(pin.SurfaceLoad, Residual(14.5, 1 - patch, 0.17), 5);
        Close(pin.SurfaceLoad, 8.31, 1);
        Close(pin.NearSurfaceLoad, Residual(1.9, 1 - patch, 0.17), 5);
        Close(pin.ElevatedLoad, Residual(4.9, 1 - 0.5 * patch, 0.2), 5);
        Close(pin.BarkLoad, Residual(2.67, 1 - 0.5 * patch, 0.1), 5);
        Close(pin.CanopyLoad, 3.5, 6);
        Close(pin.FhsS, Residual(3.4, 1 - patch, 0.17), 5);
        Close(pin.TimeSinceFire, tsf, 5);
        Assert.AreEqual(Pb, fuel.LastFireKind[inside]);
        Assert.AreEqual(0, pin.Flags & (int)FuelFlag.PostFire);
        Assert.AreEqual(0, pin.Flags & (int)FuelFlag.NoFireRecord);
        Close(pout.SurfaceLoad, 14.5, 6);
        Assert.AreNotEqual(0, pout.Flags & (int)FuelFlag.NoFireRecord);
        Assert.IsTrue(double.IsNaN(pout.TimeSinceFire));
        double ratio = (pin.SurfaceLoad + pin.NearSurfaceLoad) / (pout.SurfaceLoad + pout.NearSurfaceLoad);
        Greater(ratio, 0.5);
        Less(ratio, 0.65);
    }

    /// <summary>
    /// What:  fuel growth after a wildfire for every class and 13 ages.
    /// Why:   a wrong rate could make fuel shrink with time.
    /// ELI18: After a fire the fuel starts at zero and only grows, up to the maximum.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_EveryClassAfterAWildfire_GrowsFromZeroToTheSteadyState()
    {
        // Arrange
        FuelParams p = Regime(0);

        for (int c = 0; c < Catalogue.FuelClassCount; c++)
        {
            ResolvedFuelClass cls = Catalogue.ResolveClass(c);
            double[] previous = new double[8];
            foreach (double tau in Taus)
            {
                // Act
                FuelState st = After(cls, tau, W, p);

                // Assert
                double[] now = [st.S, st.Ns, st.El, st.B, st.O, st.FhsS, st.FhsNs, st.FhsEl];
                double[] steady =
                [
                    cls.Surface.Load, cls.NearSurface.Load, cls.Elevated.Load, cls.Bark.Load, cls.Canopy.Load,
                    cls.FhsMax.Surface, cls.FhsMax.NearSurface, cls.FhsMax.Elevated,
                ];
                for (int i = 0; i < 8; i++)
                {
                    Assert.IsTrue(now[i] >= 0, $"class {c} age {tau}");
                    AtMost(now[i], steady[i] + 1e-9);
                    if (tau > 0) AtLeast(now[i], previous[i] - 1e-12);
                    if (tau == 0) Assert.AreEqual(0, now[i]);
                }
                previous = now;
            }
        }
    }

    /// <summary>
    /// What:  prescribed burn against wildfire at the same date, and the heath total.
    /// Why:   a prescribed burn is milder than a wildfire.
    /// ELI18: A planned burn leaves more fuel than a wildfire.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_PrescribedBurn_LeavesAtLeastTheWildfireFuel()
    {
        // Arrange
        FuelParams wild = Regime(0);

        for (int c = 0; c < Catalogue.FuelClassCount; c++)
        {
            ResolvedFuelClass cls = Catalogue.ResolveClass(c);
            foreach (double tau in new double[] { 0, 1, 4, 10 })
            {
                // Act
                FuelState w = After(cls, tau, W, wild), pb = After(cls, tau, Pb, FuelParams.Default);

                // Assert
                AtLeast(pb.S + pb.Ns + pb.El + pb.B + pb.O, w.S + w.Ns + w.El + w.B + w.O - 1e-9);
                if (cls.Family == FuelFamily.Heath && cls.Surface.K == cls.NearSurface.K && cls.Surface.K == cls.Elevated.K)
                    Close((w.S + w.Ns + w.El) / cls.TotalFineLoad, 1 - Math.Exp(-cls.Surface.K * tau), 9);
            }
        }
    }

    /// <summary>
    /// What:  the post-fire regime of nine forest classes at five ages.
    /// Why:   dense regrowth must raise the shrubs only, within limits.
    /// ELI18: After a hot fire there are more shrubs, less litter and less bark.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Accumulate_PostFireRegime_RaisesShrubsOnlyWithinLimits()
    {
        // Arrange
        FuelParams off = Regime(0), on = Regime(1);
        int[] classes = [(int)FuelType.DryForestShrubby, 13, 14, 17, 18, 19, (int)FuelType.SnowGumWoodland, 40, 30];

        foreach (int c in classes)
        {
            ResolvedFuelClass cls = Catalogue.ResolveClass(c);
            foreach (double tau in new double[] { 1, 2, 5, 10, 15 })
            {
                // Act
                FuelState std = After(cls, tau, W, off), pf = After(cls, tau, W, on);

                // Assert
                Assert.AreEqual(1, pf.PostFireW);
                AtLeast(pf.Ns, std.Ns - 1e-12);
                AtLeast(pf.El, std.El - 1e-12);
                AtMost(pf.S, std.S + 1e-12);
                AtMost(pf.B, std.B + 1e-12);
                AtMost(pf.Ns, cls.NearSurface.Load * FuelParams.Default.PostFireNsMult + 1e-9);
                AtMost(pf.El, cls.Elevated.Load * FuelParams.Default.PostFireElMult + 1e-9);
                foreach (double h in new[] { pf.FhsS, pf.FhsNs, pf.FhsEl }) Assert.IsTrue(h >= 0 && h <= 4, $"class {c} age {tau}");
            }
        }
    }

    /// <summary>
    /// What:  every class that changes a load also carries hazard maxima.
    /// Why:   a changed load with the old hazard gives a wrong spread.
    /// ELI18: Each special fuel has both its amounts and its scores.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelClasses_LoadOverrides_CarryHazardMaxima()
    {
        // Arrange
        var changed = Catalogue.FuelClasses.Where(c => c.Overrides.Surface != null || c.Overrides.NearSurface != null || c.Overrides.Elevated != null).ToList();

        // Act
        FhsMax heath = Catalogue.FuelClasses[32].Overrides.FhsMax!, lut = Catalogue.FuelClasses[17].Overrides.FhsMax!;
        FhsMax type = Catalogue.FuelTypes[(int)FuelType.Heath].FhsMax;

        // Assert
        foreach (var c in changed)
        {
            FhsMax? o = c.Overrides.FhsMax;
            Assert.IsNotNull(o, $"class {c.Id}");
            foreach (double v in new[] { o.Surface, o.NearSurface, o.Elevated }) Assert.IsTrue(v >= 0 && v <= 4, $"class {c.Id}");
            FhsMax resolved = Catalogue.ResolveClass(c.Id).FhsMax;
            Assert.AreEqual((o.Surface, o.NearSurface, o.Elevated), (resolved.Surface, resolved.NearSurface, resolved.Elevated), $"class {c.Id}");
        }
        Close(heath.Surface, Hazard.FhsFromLoad(HazardLayer.Surface, 3), 2);
        Close(heath.NearSurface, 3.5, 6);
        Close(heath.Elevated, Hazard.FhsFromLoad(HazardLayer.Elevated, 5.3), 2);
        Assert.AreEqual((3.4, 3.1, 2.5), (lut.Surface, lut.NearSurface, lut.Elevated));
        Assert.AreEqual((2.0, 3.5, 4.0), (type.Surface, type.NearSurface, type.Elevated));
    }

    static Terrain Sloped(out GridSpec grid)
    {
        grid = Grid.MakeGridSpec(Synthetic.Origin, 1500, 30);
        return Analysis.BuildTerrain(grid, Synthetic.Plane(grid, 0.05, 0, 900), "plane");
    }

    /// <summary>
    /// What:  a map built with no vegetation, no fire history and no canopy.
    /// Why:   a new site may have none of them.
    /// ELI18: With no data the map is guessed, and every value is a number.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void BuildFuelMap_NoInputData_GivesAFiniteInferredMap()
    {
        // Arrange
        Terrain terrain = Sloped(out GridSpec grid);
        JsonElement empty = JsonSerializer.SerializeToElement(new { });
        JsonElement nothing = JsonSerializer.SerializeToElement((object?)null);

        // Act
        var records = History.ParseFireHistory(nothing).Concat(History.ParseFireHistory(empty)).ToList();
        List<VegetationRecord> vegetation = Svtm.ParseVegetation(nothing);
        VegetationRaster raster = Svtm.RasteriseVegetation(grid, [], terrain);
        HistoryRaster history = History.RasteriseFireHistory(grid, [], Now);
        FuelMapExt fuel = Build(terrain, Analysis.TerrainDerived(terrain), raster.ClassId, history, month: 9);

        // Assert
        Assert.HasCount(0, records);
        Assert.HasCount(0, vegetation);
        Assert.IsTrue(raster.ClassId.All(c => c == Catalogue.ClassInfer));
        Assert.IsTrue(raster.MinorityWet.All(c => c == 0));
        Assert.IsTrue(Regex.IsMatch(string.Join(" ", history.Warnings), "steady-state"));
        for (int k = 0; k < grid.Nx * grid.Ny; k++)
        {
            CellFuelParams p = FuelMapExt.FuelParamsAt(fuel, k);
            Assert.AreNotEqual(0, p.Flags & (int)FuelFlag.InferredVegetation);
            Assert.AreNotEqual(0, p.Flags & (int)FuelFlag.NoFireRecord);
            Finite(p);
        }
    }

    /// <summary>
    /// What:  a polygon much larger than the grid.
    /// Why:   the edge rows and columns are easy to miss.
    /// ELI18: A huge shape fills every cell, edges included.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseVegetation_PolygonLargerThanTheGrid_ClassifiesEveryCell()
    {
        // Arrange
        Terrain terrain = Sloped(out GridSpec grid);
        var proj = new LocalProjection(grid.Origin);
        (double, double) LonLat(double x, double y)
        {
            LatLon ll = proj.ToLatLon(x, y);
            return (ll.Lon, ll.Lat);
        }
        var big = new VegetationRecord
        {
            Formation = "Heathlands", ClassName = "Sydney Montane Heaths",
            Rings = [[LonLat(-5000, -5000), LonLat(5000, -5000), LonLat(5000, 5000), LonLat(-5000, 5000), LonLat(-5000, -5000)]],
        };

        // Act
        VegetationRaster r = Svtm.RasteriseVegetation(grid, [big], terrain);

        // Assert
        Assert.IsTrue(r.ClassId.All(c => c == 32));
    }

    /// <summary>
    /// What:  polygon parts whose outer ring is too short.
    /// Why:   a hole must never be painted as a polygon.
    /// ELI18: A part with no real outline is dropped.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ParseVegetation_PartWithoutOuterRing_IsSkipped()
    {
        // Arrange
        double[][] line = [[150, -33], [150.01, -33]];
        double[][] ring = [[150, -33], [150.01, -33], [150.01, -33.01], [150, -33]];
        JsonElement geojson = JsonSerializer.SerializeToElement(new
        {
            features = new[]
            {
                new
                {
                    properties = new { vegForm = "Heathlands", vegClass = "Sydney Montane Heaths", PCTID = 1 },
                    geometry = new { type = "MultiPolygon", coordinates = new double[][][][] { [line, ring], [ring] } },
                },
            },
        });

        // Act
        List<VegetationRecord> records = Svtm.ParseVegetation(geojson);

        // Assert
        Assert.HasCount(1, records);
        Assert.AreEqual(32, records[0].FuelClass);
    }

    /// <summary>
    /// What:  an undated record whose published end date is after the start of the run.
    /// Why:   it would give a negative time since fire.
    /// ELI18: A fire that ends in the future is not used.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("2026-12-01T02:00:00Z", InclusionStatus.Future)]
    [DataRow("2025-02-01T02:00:00Z", InclusionStatus.Included)]
    public void InclusionAt_UndatedRecordWithAnEndDate_UsesTheEnd(string end, InclusionStatus expected)
    {
        // Arrange
        var record = new FireHistoryRecord
        {
            Kind = FireHistoryKind.Wildfire, Label = "x", Rings = [], StartTime = 0, EndTime = Ms(end), Season = 2024, DatesKnown = false,
        };

        // Act
        InclusionStatus status = History.InclusionAt(record, Now);

        // Assert
        Assert.AreEqual(expected, status);
    }
}
