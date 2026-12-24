// Polygons, the vegetation map and the fire history against the TypeScript in Node 22 (raster.json.gz): random rings
// (also with points on cell centres) and random GeoJSON features.
using System.Globalization;
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Golden;
using Node = System.Collections.Generic.OrderedDictionary<string, object?>;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class RasterGoldenTests
{
    static Node Root => Load("raster");
    static GridSpec TheGrid => Grid(Root["grid"]);
    static double[][] Rings(object? node) => [.. List(node).Select(Doubles)];
    static JsonElement Json(object? text) => JsonDocument.Parse(S(text)).RootElement.Clone();

    /// <summary>
    /// What:  the scanline rasteriser and the ring bounds on 60 sets of random rings.
    /// Why:   a span that starts one cell later moves the edge of a fire or of a plant area.
    /// ELI18: C# paints shapes on the grid. It paints the same cells as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Rasterise_RandomRings_GivesTheTypeScriptSpans()
    {
        // Arrange
        var rasteriser = new ScanlineRasteriser();

        foreach (Node c in Maps(Root["polygons"]))
        {
            double[][] rings = Rings(c["rings"]);
            Lattice lattice = B(c["sub"]) ? Polygon.SubPointLattice(TheGrid, 3) : Polygon.CellCentreLattice(TheGrid);
            var spans = new List<int>();

            // Act
            int filled = rasteriser.Rasterise(rings, lattice, (j, i0, i1) => spans.AddRange([j, i0, i1]));
            var bounds = Polygon.RingsBounds(rings);

            // Assert
            Exact.Same(c["spans"], spans.ToArray<int>().ToList(), "spans");
            Assert.AreEqual(I(c["filled"]), filled);
            Exact.Same(c["bounds"], new List<double> { bounds.MinX, bounds.MinY, bounds.MaxX, bounds.MaxY }, "bounds");
        }
    }

    /// <summary>
    /// What:  pointInRings at random points of the random rings.
    /// Why:   the brush and the fire start use this test.
    /// ELI18: C# says if a point is inside a shape. It says the same as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void PointInRings_RandomPoints_GivesTheTypeScriptAnswer()
    {
        foreach (Node c in Maps(Root["polygons"]))
        {
            // Arrange
            double[][] rings = Rings(c["rings"]);

            foreach (var test in List(c["tests"]).Select(List))
            {
                // Act
                bool inside = Polygon.PointInRings(D(test[0]), D(test[1]), rings);

                // Assert
                Assert.AreEqual(B(test[2]), inside, $"({test[0]}, {test[1]})");
            }
        }
    }

    /// <summary>
    /// What:  projectRings of longitude and latitude rings, with rings that are too short.
    /// Why:   every GeoJSON polygon passes here before it reaches the grid.
    /// ELI18: C# moves map points to metres. It gives the same points as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ProjectRings_LonLatRings_GivesTheTypeScriptMetres()
    {
        // Arrange
        var projection = new LocalProjection(TheGrid.Origin);

        foreach (Node c in Maps(Root["polygons"]))
        {
            var rings = List(c["lonLat"]).Select(ring => List(ring).Select(p => (D(List(p)[0]), D(List(p)[1]))).ToArray()).ToList();

            // Act
            double[][] projected = Polygon.ProjectRings(rings, projection, I(c["minPoints"]));

            // Assert
            Exact.Same(c["projected"], projected, "rings");
        }
    }

    /// <summary>
    /// What:  svtmToClass on 500 forms, class names and heights, with odd spaces and capitals.
    /// Why:   a name that no longer matches turns a mapped forest into another fuel.
    /// ELI18: C# reads plant names from the state map. It picks the same fuel as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void SvtmToClass_FormsAndClassNames_GivesTheTypeScriptClass()
    {
        foreach (var row in List(Root["svtmToClass"]).Select(List))
        {
            // Arrange
            string form = S(row[0]), name = S(row[1]);
            double elevation = D(row[2]);

            // Act
            int cls = Svtm.SvtmToClass(form, name, elevation);

            // Assert
            Assert.AreEqual(I(row[3]), cls, $"'{form}' / '{name}' at {elevation} m");
        }
    }

    /// <summary>
    /// What:  parseVegetation and rasteriseVegetation on random features with holes and bad geometry.
    /// Why:   the overlap order of the polygons decides the class of a cell.
    /// ELI18: C# reads a plant map and paints it on the grid. The result is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseVegetation_RandomFeatures_GivesTheTypeScriptClasses()
    {
        // Arrange
        Node v = Map(Root["vegetation"]);
        Terrain terrain = Analysis.BuildTerrain(TheGrid, Floats(v["elevation"]), "golden vegetation");

        // Act
        var records = Svtm.ParseVegetation(Json(v["text"]));
        VegetationRaster raster = Svtm.RasteriseVegetation(TheGrid, records, terrain);

        // Assert
        Exact.Same(v["records"], records, "records");
        Exact.Same(v["classId"], raster.ClassId, "class of each cell");
        Exact.Same(v["minorityWet"], raster.MinorityWet, "wet minority");
    }

    static ParsedFireHistory Parsed() => History.ParseFireHistoryWithMeta(Json(Map(Root["history"])["text"]));

    /// <summary>
    /// What:  parseFireHistory on random features: missing dates, odd years and labels.
    /// Why:   a date read wrongly changes the fuel age of the whole polygon.
    /// ELI18: C# reads a list of old fires. Each fire is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ParseFireHistory_RandomFeatures_GivesTheTypeScriptRecords()
    {
        // Arrange
        Node h = Map(Root["history"]);

        // Act
        ParsedFireHistory parsed = Parsed();

        // Assert
        Exact.Same(h["records"], parsed.Records, "records");
        Assert.AreEqual(I(h["skipped"]), parsed.Skipped);
        Exact.Same(h.GetValueOrDefault("verDate"), parsed.VerDate, "version date");
    }

    static string Short(FireHistoryRecord r) => r.Label + "|" + History.BurnTime(r).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// What:  inclusionAt and selectFires at five start times.
    /// Why:   a fire that is counted as past when it still burns resets the fuel wrongly.
    /// ELI18: C# picks the old fires that count at a date. It picks the same as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void SelectFires_SeveralStartTimes_GivesTheTypeScriptSelection()
    {
        // Arrange
        var records = Parsed().Records;

        foreach (Node at in Maps(Map(Root["history"])["at"]))
        {
            double t0 = D(at["t0"]);

            // Act
            var status = records.Select(r => History.InclusionAt(r, t0)).ToArray();
            IncludedFires selected = History.SelectFires(records, t0);

            // Assert
            Exact.Same(at["status"], status.ToList(), $"status at {t0}");
            Exact.Same(at["included"], selected.Included.Select(Short).ToList(), $"included at {t0}");
            Exact.Same(at["active"], selected.ActiveFires.Select(Short).ToList(), $"active at {t0}");
            Exact.Same(at["warnings"], selected.Warnings, $"warnings at {t0}");
        }
    }

    static void SameRaster(object? expected, HistoryRaster actual, string what)
    {
        Node e = Map(expected);
        Exact.Same(e["timeSinceFire"], actual.TimeSinceFire, what + " time since fire");
        Exact.Same(e["lastFireKind"], actual.LastFireKind, what + " last fire kind");
        Exact.Same(e["fireCount30"], actual.FireCount30, what + " fires in 30 years");
        Exact.Same(e["fireCountTfi"], actual.FireCountTfi, what + " short intervals");
        Exact.Same(e["compact"], actual.Compact, what + " records per cell");
        Assert.AreEqual(I(e["included"]), actual.Included.Count, what);
        Assert.AreEqual(I(e["activeFires"]), actual.ActiveFires.Count, what);
        Exact.Same(e["warnings"], actual.Warnings, what + " warnings");
        Exact.Same(e.GetValueOrDefault("source"), actual.Source, what + " source");
    }

    /// <summary>
    /// What:  rasteriseFireHistory at five start times, with and without the class of each cell.
    /// Why:   the fuel age and the fire count of every cell come from this raster.
    /// ELI18: C# paints old fires on the grid. Each cell gets the same history as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseFireHistory_SeveralStartTimes_GivesTheTypeScriptRaster()
    {
        // Arrange
        ParsedFireHistory parsed = Parsed();
        Node h = Map(Root["history"]);
        byte[] classId = Bytes(h["classId"]);

        foreach (Node at in Maps(h["at"]))
        {
            double t0 = D(at["t0"]);

            // Act
            HistoryRaster plain = History.RasteriseFireHistory(TheGrid, parsed.Records, t0, new RasteriseHistoryOptions { VerDate = parsed.VerDate });
            HistoryRaster withClass = History.RasteriseFireHistory(TheGrid, parsed.Records, t0, new RasteriseHistoryOptions { ClassId = classId });
            int[] shortIntervals = [.. Enumerable.Range(0, classId.Length).Select(k => History.CountShortIntervals(plain.Compact, k, 8))];

            // Assert
            SameRaster(at["raster"], plain, $"t0={t0}");
            SameRaster(at["withClass"], withClass, $"t0={t0} with classes");
            Exact.Same(at["short"], shortIntervals, $"t0={t0} short intervals");
        }
    }

    /// <summary>
    /// What:  emptyHistory of a grid.
    /// Why:   a site with no fire record starts from it.
    /// ELI18: A grid with no old fire looks the same in C# and in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void EmptyHistory_Grid_GivesTheTypeScriptRaster()
    {
        // Arrange
        Node h = Map(Root["history"]);

        // Act
        HistoryRaster empty = History.EmptyHistory(TheGrid);

        // Assert
        Exact.Same(h["empty"], empty, "empty history", new ExactOptions { AllowExtra = true });
        Assert.AreEqual(0, empty.Included.Count + empty.ActiveFires.Count + empty.Warnings.Count);
    }

    /// <summary>
    /// What:  aestTime, addDays and seasonMid on 120 dates from before and after 1970.
    /// Why:   date text and time numbers must agree with JavaScript's UTC calendar.
    /// ELI18: C# counts days and hours like TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void HistoryDates_RandomDates_GivesTheTypeScriptTimes()
    {
        foreach (Node c in Maps(Map(Root["history"])["dates"]))
        {
            // Arrange
            string date = S(c["date"]);
            string what = $"{date} +{c["n"]} h={c["hour"]} season {c["season"]}";

            // Act
            double time = History.AestTime(date, D(c["hour"]));
            string added = History.AddDays(date, I(c["n"]));
            double mid = History.SeasonMid(D(c["season"]));

            // Assert
            Exact.Same(c["aest"], time, what);
            Assert.AreEqual(S(c["added"]), added, what);
            Exact.Same(c["mid"], mid, what);
        }
    }
}
