// src/fuel/svtm.test.ts carried over.
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class SvtmTests
{
    const int Infer = Catalogue.ClassInfer;
    const string DryShrubby = "Dry Sclerophyll Forests (Shrubby sub-formation)";
    const string Montane = "Sydney Montane Dry Sclerophyll Forests";

    static readonly GridSpec G = Grid.MakeGridSpec(Synthetic.Origin, 6000, 30);
    // 1200 m at y = 0, rising north at 10 %.
    static readonly Terrain Slope = Analysis.BuildTerrain(G, Synthetic.Plane(G, 0, 0.1, 1200), "plane");

    static (double, double)[] Rect(double x0, double y0, double x1, double y1) => [(x0, y0), (x1, y0), (x1, y1), (x0, y1)];

    static VegetationRecord Veg(string formation, string className, params (double, double)[][] rings)
    {
        var proj = new LocalProjection(G.Origin);
        return new VegetationRecord
        {
            Formation = formation,
            ClassName = className,
            Rings = [.. rings.Select(r => r.Append(r[0]).Select(p =>
            {
                LatLon ll = proj.ToLatLon(p.Item1, p.Item2);
                return (ll.Lon, ll.Lat);
            }).ToArray())],
        };
    }

    static VegetationRecord Heaths(params (double, double)[][] rings) => Veg("Heathlands", "Sydney Montane Heaths", rings);

    static int ClassAt(VegetationRaster r, double x, double y) =>
        r.ClassId[(int)Math.Floor((y - G.Y0) / 30 + 0.5) * G.Nx + (int)Math.Floor((x - G.X0) / 30 + 0.5)];

    static JsonElement Json(object? value) => JsonSerializer.SerializeToElement(value);

    /// <summary>
    /// What:  every plant class of the eight demo maps.
    /// Why:   a new or misspelt name would fall back silently.
    /// ELI18: Each plant name of the demo sites has its own fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void SvtmToClass_AllDemoClasses_HaveASpecificRow()
    {
        // Arrange
        var pairs = new Dictionary<string, (string Form, string Class)>(StringComparer.Ordinal);
        foreach (string site in DemoFiles.Sites)
            foreach (JsonElement f in DemoFiles.GeoJson(site, "vegetation").GetProperty("features").EnumerateArray())
            {
                string form = f.GetProperty("properties").GetProperty("vegForm").GetString()!;
                string cls = f.GetProperty("properties").GetProperty("vegClass").GetString()!;
                pairs[form + "|" + cls] = (form, cls);
            }

        foreach (var (form, cls) in pairs.Values)
        {
            // Act
            int id = Svtm.SvtmToClass(form, cls, 800);

            // Assert
            if (cls == "Not classified") Assert.AreEqual(Infer, id);
            else
            {
                Assert.AreNotEqual(Infer, id, $"{form} | {cls}");
                AtLeast(id, 13);
            }
        }
        Assert.HasCount(43, pairs);
    }

    /// <summary>
    /// What:  the three worked classes of the specification.
    /// Why:   they are the reference of the mapping.
    /// ELI18: Three known plant names give the expected fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void SvtmToClass_SpecificationVectors_MapToTheirRows()
    {
        // Arrange
        const string lakes = "Montane Lakes";

        // Act
        int forest = Svtm.SvtmToClass(DryShrubby, Montane, 1000), herbs = Svtm.SvtmToClass("Alpine Complex", "Alpine Herbfields", 1900);
        int water = Svtm.SvtmToClass("Freshwater Wetlands", lakes, 1000);

        // Assert
        Assert.AreEqual(13, forest);
        Assert.AreEqual(FuelType.DryForestShrubby, Catalogue.ResolveClass(forest).Id);
        Assert.AreEqual(39, herbs);
        Assert.AreEqual(FuelFamily.Grass, Catalogue.ResolveClass(herbs).Family);
        Assert.AreEqual(MoistureFamily.Grass, Catalogue.ResolveClass(herbs).MoistureFamily);
        Assert.AreEqual(FuelType.Water, Catalogue.ResolveClass(water).Id);
    }

    /// <summary>
    /// What:  names with other case and extra spaces.
    /// Why:   the services write names in several ways.
    /// ELI18: Capital letters and spaces do not matter.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void SvtmToClass_OtherCaseAndSpaces_GivesTheSameRow()
    {
        // Arrange
        const string form = "  dry sclerophyll forests (shrubby sub-formation) ", name = "  SYDNEY MONTANE dry sclerophyll forests ";

        // Act
        int id = Svtm.SvtmToClass(form, name, 0);

        // Assert
        Assert.AreEqual(13, id);
    }

    /// <summary>
    /// What:  the class of a formation whose class name is not listed.
    /// Why:   new class names appear in new map releases.
    /// ELI18: An unknown name takes the fuel of its plant group.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("Rainforests", 31)]
    [DataRow("Wet Sclerophyll Forests (Shrubby sub-formation)", (int)FuelType.WetForest)]
    [DataRow("Wet Sclerophyll Forests (Grassy sub-formation)", 47)]
    [DataRow(DryShrubby, (int)FuelType.DryForestShrubby)]
    [DataRow("Dry Sclerophyll Forests (Shrub/grass sub-formation)", (int)FuelType.DryForestGrassy)]
    [DataRow("Grassy Woodlands", (int)FuelType.GrassyWoodland)]
    [DataRow("Grasslands", 46)]
    [DataRow("Heathlands", (int)FuelType.Heath)]
    [DataRow("Alpine Complex", 38)]
    [DataRow("Forested Wetlands", 43)]
    [DataRow("Saline Wetlands", 48)]
    [DataRow("Semi-arid Woodlands (Grassy sub-formation)", 45)]
    [DataRow("Arid Shrublands (Chenopod sub-formation)", (int)FuelType.Heath)]
    public void SvtmToClass_UnlistedClass_FallsBackToTheFormation(string formation, int expected)
    {
        // Arrange
        const string unlisted = "Some Unlisted Class";

        // Act
        int id = Svtm.SvtmToClass(formation, unlisted, 800);

        // Assert
        Assert.AreEqual(expected, id);
    }

    /// <summary>
    /// What:  the elevation split of wetlands, unknown names and class names that win over the formation.
    /// Why:   these are the special rules of the mapping.
    /// ELI18: A few names have their own rule.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("Freshwater Wetlands", "x", 1199.0, 34)]
    [DataRow("Freshwater Wetlands", "x", 1201.0, 35)]
    [DataRow("Not classified", "Not classified", 800.0, Infer)]
    [DataRow("", "", 800.0, Infer)]
    [DataRow("Martian Tundra", "Unknown", 800.0, Infer)]
    [DataRow("Freshwater Wetlands", "Coastal Heath Swamps", 1500.0, 34)]
    [DataRow("Grassy Woodlands", "Subalpine Woodlands", 1500.0, 40)]
    [DataRow("Rainforests", "Cool Temperate Rainforests", 0.0, 31)]
    [DataRow("Rainforests", "Dry Rainforests", 0.0, 31)]
    [DataRow("Rainforests", "Subtropical Rainforests", 0.0, 31)]
    [DataRow("Rainforests", "Littoral Rainforests", 0.0, 31)]
    [DataRow("Heathlands", "Sydney Montane Heaths", 800.0, 32)]
    public void SvtmToClass_SpecialNames_FollowTheirRule(string formation, string name, double elevation, int expected)
    {
        // Arrange
        double z = elevation;

        // Act
        int id = Svtm.SvtmToClass(formation, name, z);

        // Assert
        Assert.AreEqual(expected, id);
        Assert.AreEqual(4.0, Catalogue.ResolveClass(47).Wrf);
        Assert.AreEqual(GrassState.EatenOut, Catalogue.ResolveClass(48).GrassStateFixed);
    }

    /// <summary>
    /// What:  reading a plant map with a multi-part polygon and a feature with no geometry.
    /// Why:   the map arrives as GeoJSON.
    /// ELI18: The plant shapes are read with their fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ParseVegetation_GeoJson_SplitsPartsAndFillsTheClass()
    {
        // Arrange
        double[][][] a = [[[150, -33], [150.01, -33], [150.01, -33.01], [150, -33]]];
        double[][][] b = [[[151, -33], [151.01, -33], [151.01, -33.01], [151, -33]]];
        JsonElement geojson = Json(new
        {
            type = "FeatureCollection",
            features = new object[]
            {
                new { type = "Feature", properties = new { PCTID = 3617, vegClass = "Sydney Montane Heaths", vegForm = "Heathlands" }, geometry = new { type = "Polygon", coordinates = a } },
                new { type = "Feature", properties = new { PCTID = 1, vegClass = "Dry Rainforests", vegForm = "Rainforests" }, geometry = new { type = "MultiPolygon", coordinates = new[] { a, b } } },
                new { type = "Feature", properties = new { vegClass = "Not classified", vegForm = "Not classified" }, geometry = (object?)null },
            },
        });

        // Act
        List<VegetationRecord> records = Svtm.ParseVegetation(geojson), none = Svtm.ParseVegetation(Json(null));

        // Assert
        Assert.HasCount(3, records);
        Assert.AreEqual(32, records[0].FuelClass);
        Assert.AreEqual(FuelType.Heath, records[0].FuelType);
        Assert.AreEqual(3617, records[0].PctId);
        Assert.AreEqual(31, records[1].FuelClass);
        Assert.AreEqual((151.0, -33.0), records[2].Rings[0][0]);
        Assert.HasCount(0, none);
    }

    /// <summary>
    /// What:  the cells of a 1 km square of heath.
    /// Why:   a shifted or doubled fill changes the fuel.
    /// ELI18: A square of one kilometre covers the expected number of cells.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseVegetation_OneKilometreSquare_CoversItsArea()
    {
        // Arrange
        VegetationRecord record = Heaths(Rect(-500, -500, 500, 500));

        // Act
        VegetationRaster r = Svtm.RasteriseVegetation(G, [record], Slope);

        // Assert
        AtMost(Math.Abs(r.ClassId.Count(c => c == 32) - 1111), 67);
        Assert.IsTrue(r.MinorityWet.All(v => v == 0));
        Assert.AreEqual(Infer, r.ClassId[0]);
    }

    /// <summary>
    /// What:  a square with a hole.
    /// Why:   the map has clearings inside polygons.
    /// ELI18: The hole stays empty.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseVegetation_PolygonWithAHole_LeavesTheHole()
    {
        // Arrange
        VegetationRecord record = Heaths(Rect(-600, -600, 600, 600), Rect(-300, -300, 300, 300));

        // Act
        VegetationRaster r = Svtm.RasteriseVegetation(G, [record], Slope);

        // Assert
        Assert.AreEqual(Infer, ClassAt(r, 0, 0));
        Assert.AreEqual(32, ClassAt(r, -450, 0));
        Assert.AreEqual(32, ClassAt(r, 450, 450));
        Assert.AreEqual(Infer, ClassAt(r, 700, 0));
    }

    /// <summary>
    /// What:  a wetland polygon that crosses 1200 m.
    /// Why:   the split is by the elevation of each point, not of the polygon.
    /// ELI18: The low part and the high part get different fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseVegetation_WetlandAcross1200m_SplitsByElevation()
    {
        // Arrange
        VegetationRecord record = Veg("Freshwater Wetlands", "An unlisted swamp", Rect(-500, -1000, 500, 1000));

        // Act
        VegetationRaster r = Svtm.RasteriseVegetation(G, [record], Slope);

        // Assert
        Assert.AreEqual(34, ClassAt(r, 0, -600));
        Assert.AreEqual(35, ClassAt(r, 0, 600));
    }

    /// <summary>
    /// What:  cells shared by two or three fuels.
    /// Why:   a tie goes to the wetter fuel, and a wet minority is marked.
    /// ELI18: Half and half means wet. A small wet part is noted.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseVegetation_MixedCell_TakesTheWetterAndMarksTheMinority()
    {
        // Arrange
        double cx = G.X0 + 100 * 30, cy = G.Y0 + 100 * 30;
        int k = 100 * G.Nx + 100;
        VegetationRecord rain = Veg("Rainforests", "Dry Rainforests", Rect(cx - 16, cy - 16, cx - 4, cy + 16));
        VegetationRecord dry = Veg(DryShrubby, Montane, Rect(cx + 4, cy - 16, cx + 16, cy + 16));
        VegetationRecord wet = Veg("Wet Sclerophyll Forests (Shrubby sub-formation)", "Southern Escarpment Wet Sclerophyll Forests", Rect(cx - 16, cy - 16, cx - 4, cy + 16));
        VegetationRecord wide = Veg(DryShrubby, Montane, Rect(cx - 4, cy - 16, cx + 16, cy + 16));

        // Act
        VegetationRaster tie = Svtm.RasteriseVegetation(G, [rain, dry], Slope), minority = Svtm.RasteriseVegetation(G, [wet, wide], Slope);

        // Assert
        Assert.AreEqual(31, tie.ClassId[k]);
        Assert.AreEqual(0, tie.MinorityWet[k]);
        Assert.AreEqual(13, minority.ClassId[k]);
        Assert.AreEqual(1, minority.MinorityWet[k]);
    }

    /// <summary>
    /// What:  the real Katoomba plant map on the real terrain.
    /// Why:   it checks size, speed and cover together.
    /// ELI18: The large map is painted quickly and fills most of the area.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseVegetation_Katoomba_MapsMostCellsInLessThan300Ms()
    {
        // Arrange
        Terrain t = DemoFiles.FireTerrain("katoomba");
        List<VegetationRecord> records = Svtm.ParseVegetation(DemoFiles.GeoJson("katoomba", "vegetation"));
        Svtm.RasteriseVegetation(t.Grid, records, t);

        // Act
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        VegetationRaster r = Svtm.RasteriseVegetation(t.Grid, records, t);
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

        // Assert
        Greater(records.Count, 3059);
        Less(ms, 300);
        Greater((double)r.ClassId.Count(c => c != Infer) / r.ClassId.Length, 0.7);
    }
}
