// The classification and envelope cases of src/data/nswContext.test.ts.
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Solver;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
public class NswContextCoreTests
{
    private static Dictionary<string, JsonElement> Attributes(object value) => JsonSerializer.SerializeToElement(value).EnumerateObject().ToDictionary(p => p.Name, p => p.Value);

    /// What:  the road hierarchy gives the road class, unknown values give a local road.
    /// Why:   highways are drawn as tracks.
    /// ELI18: A number from the map says what kind of road it is.
    [TestMethod]
    [TestCategory("Places")]
    public void RoadClassOf_Hierarchy_GivesTheClass()
    {
        // Arrange
        RoadClass[] expected =
        [
            RoadClass.Motorway, RoadClass.Primary, RoadClass.Arterial, RoadClass.Subarterial, RoadClass.Distributor,
            RoadClass.Local, RoadClass.Service, RoadClass.Track, RoadClass.Path, RoadClass.Local, RoadClass.Service,
        ];

        // Act
        var classes = Enumerable.Range(1, 11).Select(n => NswContextCore.RoadClassOf(n)).ToArray();

        // Assert
        CollectionAssert.AreEqual(expected, classes);
        Assert.AreEqual((RoadClass.Local, RoadClass.Local), (NswContextCore.RoadClassOf(99), NswContextCore.RoadClassOf(null)));
    }

    /// What:  the surface code gives the surface.
    /// Why:   unsealed roads are shown as sealed.
    /// ELI18: A number says if the road is sealed or not.
    [TestMethod]
    [TestCategory("Places")]
    public void SurfaceOf_Code_GivesTheSurface()
    {
        // Arrange
        int[] codes = [0, 1, 2, 3, 4, 9];

        // Act
        var surfaces = codes.Select(n => NswContextCore.SurfaceOf(n)).ToArray();

        // Assert
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 3, 0 }, surfaces);
    }

    /// What:  road names are joined and title-cased; no base name gives no name.
    /// Why:   roads are shown in capitals or with an empty label.
    /// ELI18: The program writes the road name in normal letters.
    [TestMethod]
    [TestCategory("Places")]
    public void RoadName_Parts_AreJoinedAndCased()
    {
        // Arrange
        var highway = Attributes(new { roadnamebase = "GREAT WESTERN", roadnametype = "HIGHWAY" });
        var suffixed = Attributes(new { roadnamebase = "MEGALONG", roadnametype = "ROAD", roadnamesuffix = "EAST" });

        // Act
        string? a = NswContextCore.RoadName(highway);
        string? b = NswContextCore.RoadName(suffixed);

        // Assert
        Assert.AreEqual(("Great Western Highway", "Megalong Road East"), (a, b));
        Assert.IsNull(NswContextCore.RoadName(Attributes(new { roadnamebase = (string?)null })));
        Assert.IsNull(NswContextCore.RoadName(Attributes(new { })));
    }

    /// What:  Mc and O' prefixes get a capital, possessives do not.
    /// Why:   names are written wrongly on the map.
    /// ELI18: Capital letters are put in the correct places in names.
    [TestMethod]
    [TestCategory("Places")]
    [DataRow("MCNICOL", "McNicol")]
    [DataRow("O'GRADYS HUT", "O'Gradys Hut")]
    [DataRow("D'AGUILAR", "D'Aguilar")]
    [DataRow("GOVETT'S LEAP", "Govett's Leap")]
    [DataRow("DEVIL'S HOLE", "Devil's Hole")]
    [DataRow("ST MARYS", "St Marys")]
    public void TitleCase_Name_IsCased(string raw, string expected)
    {
        // Arrange

        // Act
        string cased = NswContextCore.TitleCase(raw);

        // Assert
        Assert.AreEqual(expected, cased);
    }

    /// What:  zone codes give kinds; zones a firefighter does not need give none.
    /// Why:   homes areas are missing or farmland is shown as town.
    /// ELI18: A short code says what the land is used for.
    [TestMethod]
    [TestCategory("Places")]
    [DataRow("R1 R2 R3 R4 R5", ZoneKind.Residential)]
    [DataRow("RU5", ZoneKind.Village)]
    [DataRow("C4", ZoneKind.EnvLiving)]
    [DataRow("RU4 RU6", ZoneKind.RuralSmall)]
    [DataRow("B1 B2 B4 B7 E1 E2 MU1", ZoneKind.Commercial)]
    [DataRow("IN1 IN2 E3 E4 E5", ZoneKind.Industrial)]
    [DataRow("SP3", ZoneKind.Tourist)]
    [DataRow("RU1 RU2 C1 C2 C3 E1x W1 SP2 RE1 R6 -", null)]
    public void ZoneKindOf_Code_GivesTheKind(string codes, ZoneKind? kind)
    {
        // Arrange
        var list = codes.Split(' ').Select(c => c == "-" ? "" : c).ToArray();

        // Act
        var kinds = list.Select(NswContextCore.ZoneKindOf).ToArray();

        // Assert
        for (int i = 0; i < list.Length; i++) Assert.AreEqual(kind, kinds[i], list[i]);
    }

    /// What:  place type numbers give kinds; none gives a locality.
    /// Why:   a suburb is labelled as a city.
    /// ELI18: A number says how large the place is.
    [TestMethod]
    [TestCategory("Places")]
    public void PlaceKindOf_Type_GivesTheKind()
    {
        // Arrange
        PlaceKind[] expected = [PlaceKind.Region, PlaceKind.City, PlaceKind.Town, PlaceKind.Village, PlaceKind.Locality, PlaceKind.Suburb];

        // Act
        var kinds = Enumerable.Range(1, 6).Select(n => NswContextCore.PlaceKindOf(n)).ToArray();

        // Assert
        CollectionAssert.AreEqual(expected, kinds);
        Assert.AreEqual(PlaceKind.Locality, NswContextCore.PlaceKindOf(null));
    }

    /// What:  lines are delta-coded at 1e-5 degree and repeated points are dropped.
    /// Why:   the file grows or lines are decoded in the wrong place.
    /// ELI18: A line is kept as a start and small steps.
    [TestMethod]
    [TestCategory("Places")]
    public void EncodeLine_Points_AreDeltaCoded()
    {
        // Arrange
        double[][] line = [[150.285, -33.715], [150.286, -33.714], [150.286, -33.714], [150.2865, -33.7145]];

        // Act
        var coded = NswContextCore.EncodeLine(line);

        // Assert
        CollectionAssert.AreEqual(new[] { 15028500, -3371500, 100, 100, 50, -50 }, coded);
    }

    /// What:  the centroid of a ring; a ring without area gives its first point.
    /// Why:   suburb labels are placed far from the suburb.
    /// ELI18: The program finds the middle of a shape.
    [TestMethod]
    [TestCategory("Places")]
    public void RingCentroid_Ring_GivesTheMiddle()
    {
        // Arrange
        double[][] box = [[0, 0], [4, 0], [4, 2], [0, 2]];
        double[][] flat = [[1, 1], [2, 2], [3, 3]];

        // Act
        var centre = NswContextCore.RingCentroid(box);
        var degenerate = NswContextCore.RingCentroid(flat);

        // Assert
        Assert.AreEqual(2, centre.X, 1e-9);
        Assert.AreEqual(1, centre.Y, 1e-9);
        Assert.AreEqual((1.0, 1.0), degenerate);
    }

    /// What:  suburbs are labelled inside a box inset by 15 %.
    /// Why:   names are cut at the edge of the map.
    /// ELI18: Names are kept away from the edge.
    [TestMethod]
    [TestCategory("Places")]
    public void SuburbLabelBox_Box_IsInset()
    {
        // Arrange
        double[] box = [150, -34, 151, -33];

        // Act
        var inner = NswContextCore.SuburbLabelBox(box);

        // Assert
        Assert.AreEqual(150.075, inner[0], 1e-9);
        Assert.AreEqual(-33.925, inner[1], 1e-9);
        Assert.AreEqual(150.925, inner[2], 1e-9);
        Assert.AreEqual(-33.075, inner[3], 1e-9);
    }

    /// What:  the recorded Blackheath answers become the expected file.
    /// Why:   roads, homes or zones are lost in the packing.
    /// ELI18: Real answers that were saved give the expected list of roads and houses.
    [TestMethod]
    [TestCategory("Places")]
    public void BuildContextFile_RecordedAnswers_GivesTheFile()
    {
        // Arrange
        var features = FakeNsw.Features();

        // Act
        var f = NswContextCore.BuildContextFile("live", FakeNsw.Bbox, FakeNsw.Fetched, features);

        // Assert
        Assert.AreEqual(1, f.Version);
        CollectionAssert.AreEqual(FakeNsw.Bbox, f.Bbox);
        Assert.HasCount(379, f.Roads);
        Assert.IsTrue(f.Roads.Any(r => r.N == "Great Western Highway") && f.Roads.Any(r => r.N == "Megalong Road"));
        Assert.IsGreaterThan(5, f.Roads.Count(r => r.C == RoadClass.Primary));
        Assert.IsTrue(f.Roads.Any(r => r.C == RoadClass.Track) && f.Roads.Any(r => r.C == RoadClass.Path));
        Assert.IsTrue(f.Roads.All(r => r.S is >= 0 and <= 3 && r.P.Length >= 4));
        Assert.IsNotEmpty(f.FireTrails);
        Assert.AreEqual((1718, 1603), (features[ContextQueryId.Homes].Count, f.Homes.Length / 2)); // units share a point
        CollectionAssert.AreEquivalent(new[] { ZoneKind.Commercial, ZoneKind.EnvLiving, ZoneKind.Industrial, ZoneKind.Residential }, f.Zones.Select(z => z.K).Distinct().ToArray());
        Assert.HasCount(20, f.Zones);
        var place = f.Places.Single();
        Assert.AreEqual(("Blackheath", PlaceKind.Town, 150.28484, -33.63556), (place.N, place.K, place.X, place.Y));
        CollectionAssert.AreEqual(new[] { ContextSourceId.Roads, ContextSourceId.FireTrails, ContextSourceId.Homes, ContextSourceId.Zones, ContextSourceId.Places }, f.Sources.Select(s => s.Id).ToArray());
        Assert.AreEqual("© State of NSW and Department of Planning, Housing and Infrastructure", f.Sources.Single(s => s.Id == ContextSourceId.Zones).Attribution);
        Assert.AreEqual("https://portal.spatial.nsw.gov.au/server/rest/services/NSW_Transport_Theme/FeatureServer/5", f.Sources.Single(s => s.Id == ContextSourceId.Roads).Url);
    }

    /// What:  a road is written with its fields in the order of the TypeScript: class, surface, points, name.
    /// Why:   the program and the script that builds the bundled files give different files.
    /// ELI18: The saved text is the same, letter for letter.
    [TestMethod]
    [TestCategory("Places")]
    public void ToJson_Road_HasTheTypeScriptOrder()
    {
        // Arrange
        var features = FakeNsw.Features();

        // Act
        string json = ContextLayersExt.ToJson(NswContextCore.BuildContextFile("live", FakeNsw.Bbox, FakeNsw.Fetched, features));

        // Assert
        StringAssert.Contains(json, "\"roads\":[{\"c\":\"local\",\"s\":1,\"p\":[15029048,-3364344,7,-100],\"n\":\"Prince Edward Street\"}");
    }

    /// What:  tunnels and one-point roads are left out; a suburb is labelled only inside the inset box.
    /// Why:   roads under the ground are shown as escape routes.
    /// ELI18: Roads in tunnels are not shown.
    [TestMethod]
    [TestCategory("Places")]
    public void BuildContextFile_TunnelAndEdges_AreLeftOut()
    {
        // Arrange
        double[][] line = [[150.28, -33.63], [150.281, -33.631]];
        EsriFeature Road(object attributes, params double[][][] paths) => new() { Attributes = Attributes(attributes), Geometry = new EsriGeometry { Paths = paths } };
        EsriFeature Suburb(string name, double west, double east) =>
            new() { Attributes = Attributes(new { suburbname = name }), Geometry = new EsriGeometry { Rings = [[[west, -33.6], [east, -33.6], [east, -33.4], [west, -33.4]]] } };
        var features = new ContextFeatures
        {
            [ContextQueryId.Roads] =
            [
                Road(new { functionhierarchy = 6, surface = 1, roadontype = 3, roadnamebase = "TUNNEL" }, line),
                Road(new { functionhierarchy = 6, surface = 1, roadontype = 1, roadnamebase = "DOT" }, [[150.28, -33.63]]),
                Road(new { functionhierarchy = 8, surface = 4, roadontype = 1 }, line, line),
            ],
            [ContextQueryId.Suburbs] = [Suburb("INSIDE", 150.4, 150.6), Suburb("EDGE", 150.0, 150.1)],
        };

        // Act
        var f = NswContextCore.BuildContextFile("t", [150, -34, 151, -33], FakeNsw.Fetched, features);

        // Assert
        Assert.HasCount(2, f.Roads);
        foreach (var road in f.Roads)
        {
            Assert.AreEqual((RoadClass.Track, 3), (road.C, road.S));
            CollectionAssert.AreEqual(new[] { 15028000, -3363000, 100, -100 }, road.P);
        }
        var place = f.Places.Single();
        Assert.AreEqual(("Inside", PlaceKind.Suburb), (place.N, place.K));
    }

    /// What:  the query box holds the domain and 400 m, rounded outward to 0.005 degree.
    /// Why:   roads at the edge are missing, or each request has its own cache entry.
    /// ELI18: The area that is asked for is a bit larger than the map and on a fixed grid.
    [TestMethod]
    [TestCategory("Places")]
    public void ContextQueryBBox_Domain_IsRoundedOutward()
    {
        // Arrange
        var exact = NswContextCore.ContextBBox(FakeNsw.Centre.Lat, FakeNsw.Centre.Lon, 6000, 400);

        // Act
        var q = NswContext.ContextQueryBBox(FakeNsw.Centre, 6000);

        // Assert
        Assert.IsTrue(q[0] <= exact[0] && q[1] <= exact[1] && q[2] >= exact[2] && q[3] >= exact[3]);
        Assert.IsTrue(exact[0] - q[0] < 0.005 + 1e-9 && q[3] - exact[3] < 0.005 + 1e-9);
        Assert.IsGreaterThan(0.0035, FakeNsw.Centre.Lat - 3000.0 / 111195 - q[1]);
        foreach (double v in q) Assert.IsLessThan(1e-6, Math.Abs(Math.Round(v / 0.005) * 0.005 - v));
    }

    /// What:  near centres share a cache key, far ones and other sizes do not.
    /// Why:   each small move downloads again, or another area is served.
    /// ELI18: Two requests for almost the same place use the same saved copy.
    [TestMethod]
    [TestCategory("Places")]
    public void ContextCacheKey_NearbyCentres_ShareAKey()
    {
        // Arrange
        static string Key(double lat, double lon, double extent = 6000) => NswContext.ContextCacheKey(NswContext.ContextQueryBBox(new LatLon { Lat = lat, Lon = lon }, extent));

        // Act
        string key = Key(-33.6347, 150.2846);

        // Assert
        Assert.AreEqual(key, Key(-33.6348, 150.2847));
        Assert.AreNotEqual(key, Key(-33.7, 150.2846));
        Assert.AreNotEqual(key, Key(-33.6347, 150.2846, 9000));
        Assert.MatchesRegex(new Regex(@"^context/v1/150\.\d{3},-33\.\d{3},150\.\d{3},-33\.\d{3}$"), key);
    }

    /// What:  the envelope of the bundled Katoomba file is the one the program computes for that site.
    /// Why:   the bundled and the live data cover different areas.
    /// ELI18: The saved map and a new download cover the same ground.
    [TestMethod]
    [TestCategory("Places")]
    public void ContextBBox_DemoSite_MatchesTheBundledFile()
    {
        // Arrange
        var site = DemoSites.All.Single(s => s.Id == "katoomba").Centre;
        using var file = JsonDocument.Parse(Kit.PublicFile("demo/katoomba/context.json"));
        var bundled = file.RootElement.GetProperty("bbox").EnumerateArray().Select(v => v.GetDouble()).ToArray();

        // Act
        var bbox = NswContextCore.ContextBBox(site.Lat, site.Lon, 9000, 400);

        // Assert
        CollectionAssert.AreEqual(bundled, bbox.Select(v => double.Parse(JsFormat.ToFixed(v, 5), System.Globalization.CultureInfo.InvariantCulture)).ToArray());
    }
}
