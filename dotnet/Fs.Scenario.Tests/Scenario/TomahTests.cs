// src/scenario/tomah.test.ts: the bundled Mount Tomah demo (public/demo/tomah): a build from the bundle alone, the Bilpin ridge it
// covers, and its card's teaching sentence against the files. Not carried: the 30-minute fire (the Simulation is not ported yet).
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class TomahTests
{
    private static readonly DemoSite Tomah = DemoSites.All.Single(s => s.Id == "tomah");
    private static readonly LatLon BilpinRidge = new() { Lat = -33.52, Lon = 150.42 };

    [ClassInitialize]
    public static void PublicFolder(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    private static string Text(string name) => File.ReadAllText(Path.Combine(Kit.Public, "demo", "tomah", name));

    private static async Task<ScenarioData> Offline(LatLon centre, double extent, string? siteId, double duration)
    {
        using var n = new ScenarioKit.Network();
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(new ScenarioRequest
        {
            Centre = centre, Extent = extent, DemoSiteId = siteId, Duration = duration, Online = false,
            Weather = new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = Presets.WeatherPresets["hot-nw-sw-change"].CanonicalStart(centre.Lon, 2026) },
        });
        Assert.IsEmpty(n.Calls);
        return s;
    }

    private static Task<ScenarioData>? _square;
    private static Task<ScenarioData> Square() => _square ??= Offline(Tomah.Centre, 9000, "tomah", 2 * 3600);

    private static DatasetRecord Rec(ScenarioData s, string id) =>
        Datasets.FindDataset(s.Datasets, id) ?? throw new AssertFailedException($"no record '{id}'");

    /// What:  the place of Mount Tomah in the list of demos.
    /// Why:   the site would vanish from its region or move in the list.
    /// ELI18: Mount Tomah is listed after Blackheath.
    [TestMethod]
    [TestCategory("DemoSites")]
    public void DemoSites_MountTomah_FollowsItsNeighbour()
    {
        // Arrange
        var ids = DemoSites.All.Select(s => s.Id).ToList();

        // Act
        int at = ids.IndexOf("tomah");

        // Assert
        Assert.AreEqual(("Mount Tomah", "Blue Mountains", ids.IndexOf("grose") + 1), (Tomah.Name, Tomah.Region, at));
    }

    /// What:  the data sets of the offline build of the site.
    /// Why:   a data set would silently come from the network or from a coarse stand-in.
    /// ELI18: All the data of this place is in the app.
    [TestMethod]
    [TestCategory("DemoSites")]
    public async Task BuildScenario_MountTomahOffline_TakesEveryDataSetFromTheBundle()
    {
        // Arrange
        // Act
        ScenarioData s = await Square();

        // Assert
        foreach (string id in new[] { "terrain", "imagery", "vegetation-svtm", "canopy-height", "fire-history", "roads", "fire-trails", "homes", "zones", "place-names" })
        {
            Assert.AreEqual(DatasetOrigin.Bundled, Rec(s, id).Origin, id);
            // 'partial' only for the vegetation map: its "Not classified" land is inferred by the fuel model.
            Assert.AreEqual(id == "vegetation-svtm" ? DatasetStatus.Partial : DatasetStatus.Used, Rec(s, id).Status, id);
        }
    }

    /// What:  the terrain of the site against the bundle's own range.
    /// Why:   the coarse satellite heights would replace the 5 m model unseen.
    /// ELI18: The ground of Mount Tomah has the right heights.
    [TestMethod]
    [TestCategory("DemoSites")]
    public async Task BuildScenario_MountTomah_UsesTheFiveMetreModel()
    {
        // Arrange
        DemoDem dem = (await DemoRasters.LoadDemoDem("tomah"))!;

        // Act
        ScenarioData s = await Square();

        // Assert
        StringAssert.Contains(s.Terrain.Source, "NSW_5M_Elevation");
        Assert.DoesNotMatchRegex(new Regex("SRTM|synthetic", RegexOptions.IgnoreCase), s.Terrain.Source);
        Assert.AreEqual(900, s.TerrainHiRes!.Grid.Nx);
        Assert.IsGreaterThan(250, dem.Meta.MinElevation!.Value);
        Assert.IsTrue(dem.Meta.MaxElevation is > 950 and < 1100);
        Assert.IsLessThanOrEqualTo(dem.Meta.MaxElevation!.Value + 1, s.Terrain.MaxElevation);
        Assert.IsGreaterThanOrEqualTo(dem.Meta.MinElevation!.Value - 1, s.Terrain.MinElevation);
        Assert.IsGreaterThan(600, s.Terrain.MaxElevation - s.Terrain.MinElevation);
    }

    /// What:  the fuel inputs, places and rainfall of the site.
    /// Why:   the site would build without its road, homes or vegetation data.
    /// ELI18: The map shows Bells Line of Road and the houses.
    [TestMethod]
    [TestCategory("DemoSites")]
    public async Task BuildScenario_MountTomah_CarriesItsFuelAndPlaces()
    {
        // Arrange
        // Act
        ScenarioData s = await Square();
        string sources = string.Join(" | ", s.Fuel.Sources);

        // Assert
        StringAssert.Contains(sources, "SVTM");
        StringAssert.Contains(sources, "NPWS");
        StringAssert.Matches(sources, new Regex("[Cc]anopy"));
        Assert.IsTrue(s.Context!.Roads.Any(r => Regex.IsMatch(r.Name ?? "", "Bells Line", RegexOptions.IgnoreCase)));
        Assert.IsGreaterThan(100, s.Context.Homes.Length / 2);
        Assert.IsTrue(s.Context.Places.Any(p => p.Name == "Mount Tomah"));
        Assert.AreEqual(1100, s.Weather.AnnualRainfall);
    }

    /// What:  a 6 km area on the Bilpin ridge.
    /// Why:   the ridge would fall back to made-up ground offline.
    /// ELI18: Bilpin ridge is covered by the Mount Tomah data.
    [TestMethod]
    [TestCategory("DemoSites")]
    public async Task BuildScenario_TheBilpinRidge_IsServedByTheBundle()
    {
        // Arrange
        // Act
        ScenarioData s = await Offline(BilpinRidge, 6000, null, 3600);

        // Assert
        Assert.AreEqual("tomah", ContextLayersExt.DemoSiteCovering(BilpinRidge, 6000));
        StringAssert.Contains(s.Terrain.Source, "NSW_5M_Elevation");
        foreach (string id in new[] { "terrain", "vegetation-svtm", "fire-history", "canopy-height", "roads", "homes" })
            Assert.AreEqual(DatasetOrigin.Bundled, Rec(s, id).Origin, id);
    }

    /// What:  places near the edge of the square.
    /// Why:   the bundle would claim a village it does not hold.
    /// ELI18: Bilpin village is outside the data of this place.
    [TestMethod]
    [TestCategory("DemoSites")]
    public void DemoSiteCovering_BeyondTheSquare_IsNull()
    {
        // Arrange
        var village = new LatLon { Lat = -33.498, Lon = 150.522 };

        // Act
        string? beyond = ContextLayersExt.DemoSiteCovering(village, 6000);

        // Assert
        Assert.IsNull(beyond);
        Assert.AreEqual("tomah", ContextLayersExt.DemoSiteCovering(new LatLon { Lat = -33.53, Lon = 150.425 }, 9000));
        Assert.AreEqual(300, Grid.MakeGridSpec(Tomah.Centre, 9000, 30).Nx);
    }

    /// What:  the gap between this square and Blackheath's.
    /// Why:   two demos would overlap and the wrong one could answer.
    /// ELI18: The two squares do not touch.
    [TestMethod]
    [TestCategory("DemoSites")]
    public void DemoSites_MountTomahAndGrose_DoNotOverlap()
    {
        // Arrange
        LatLon grose = DemoSites.All.Single(x => x.Id == "grose").Centre;

        // Act
        double gap = Math.Abs(new LocalProjection(Tomah.Centre).ToLocal(grose).Y) - 9000;

        // Assert
        Assert.IsTrue(gap is > 900 and < 1100);
    }

    private const double Step = 50;
    private const int N = 180; // 9000 / Step

    private sealed record Feature(JsonElement Properties, List<List<(double X, double Y)[]>> Polygons);

    private static List<Feature> Features(string name)
    {
        var proj = new LocalProjection(Tomah.Centre);
        using JsonDocument doc = JsonDocument.Parse(Text(name));
        var list = new List<Feature>();
        foreach (JsonElement f in doc.RootElement.GetProperty("features").EnumerateArray())
        {
            JsonElement g = f.GetProperty("geometry"), c = g.GetProperty("coordinates");
            IEnumerable<JsonElement> polys = g.GetProperty("type").GetString() == "Polygon" ? [c] : c.EnumerateArray();
            list.Add(new Feature(f.GetProperty("properties").Clone(), [.. polys.Select(p => p.EnumerateArray()
                .Select(r => r.EnumerateArray().Select(q => proj.ToLocal(new LatLon { Lat = q[1].GetDouble(), Lon = q[0].GetDouble() })).ToArray()).ToList())]));
        }
        return list;
    }

    private static bool InRing(double x, double y, (double X, double Y)[] ring)
    {
        bool c = false;
        for (int a = 0, b = ring.Length - 1; a < ring.Length; b = a++)
        {
            (double xa, double ya) = ring[a];
            (double xb, double yb) = ring[b];
            if (ya > y != yb > y && x < (xb - xa) * (y - ya) / (yb - ya) + xa) c = !c;
        }
        return c;
    }

    // For every sample point of the square (row-major, row 0 south): the index of the last feature that covers it, or -1.
    private static int[] Paint(IReadOnlyList<Feature> features)
    {
        var painted = new int[N * N];
        Array.Fill(painted, -1);
        for (int fi = 0; fi < features.Count; fi++)
            foreach (var poly in features[fi].Polygons)
            {
                var outer = poly[0];
                int i0 = (int)Math.Max(0, Math.Ceiling((outer.Min(p => p.X) + 4500 - Step / 2) / Step));
                int i1 = (int)Math.Min(N - 1, Math.Floor((outer.Max(p => p.X) + 4500 - Step / 2) / Step));
                int j0 = (int)Math.Max(0, Math.Ceiling((outer.Min(p => p.Y) + 4500 - Step / 2) / Step));
                int j1 = (int)Math.Min(N - 1, Math.Floor((outer.Max(p => p.Y) + 4500 - Step / 2) / Step));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double x = -4500 + (i + 0.5) * Step, y = -4500 + (j + 0.5) * Step;
                        if (InRing(x, y, outer) && !poly.Skip(1).Any(h => InRing(x, y, h))) painted[j * N + i] = fi;
                    }
            }
        return painted;
    }

    private static double Median(IEnumerable<double> v)
    {
        double[] sorted = [.. v.Order()];
        return sorted[sorted.Length / 2];
    }

    /// What:  the card's sentence about the vegetation against the polygons and the 5 m heights, sampled every 50 m.
    /// Why:   the card could teach something the data does not show.
    /// ELI18: The text about Mount Tomah is true to its maps.
    [TestMethod]
    [TestCategory("DemoSites")]
    public async Task MountTomahCard_ItsForests_AreWhereTheSentenceSays()
    {
        // Arrange
        DemoDem dem = (await DemoRasters.LoadDemoDem("tomah"))!;
        GridSpec g = dem.Grid;
        float[] e = dem.Elevation;
        int Sample(int i, int lo, int hi) => (int)Math.Min(hi, Math.Max(lo, Math.Floor(i * Step / g.CellSize + Step / g.CellSize / 2)));
        double Z(int k) => e[Sample(k / N, 0, g.Ny - 1) * g.Nx + Sample(k % N, 0, g.Nx - 1)];
        double Slope(int k)
        {
            int ci = Sample(k % N, 1, g.Nx - 2), cj = Sample(k / N, 1, g.Ny - 2);
            double dx = ((double)e[cj * g.Nx + ci + 1] - e[cj * g.Nx + ci - 1]) / (2 * g.CellSize);
            double dy = ((double)e[(cj + 1) * g.Nx + ci] - e[(cj - 1) * g.Nx + ci]) / (2 * g.CellSize);
            return Math.Atan(double.Hypot(dx, dy)) * 180 / Math.PI;
        }
        List<Feature> veg = Features("vegetation.geojson");

        // Act
        int[] cover = Paint(veg);
        string Property(int k, string name) =>
            cover[k] >= 0 && veg[cover[k]].Properties.TryGetProperty(name, out JsonElement v) ? v.ToString() : "";
        int[] every = [.. Enumerable.Range(0, N * N)];
        int[] Where(Func<int, bool> wanted) => [.. every.Where(k => cover[k] >= 0 && wanted(k))];
        int[] cap = Where(k => Property(k, "PCTName") == "Blue Mountains Basalt Cap Forest");
        int[] dry = Where(k => Property(k, "vegForm").StartsWith("Dry Sclerophyll", StringComparison.Ordinal));
        int[] rain = Where(k => Property(k, "vegForm") == "Rainforests");
        int[] heath = Where(k => Property(k, "vegForm") == "Heathlands");
        int[] wet = Where(k => Property(k, "vegForm").StartsWith("Wet Sclerophyll", StringComparison.Ordinal));
        int[] high = [.. every.Where(k => Z(k) > 900)];
        double wetHigh = high.Count(k => Property(k, "vegForm").StartsWith("Wet Sclerophyll", StringComparison.Ordinal));
        double dryHigh = high.Count(k => Property(k, "vegForm").StartsWith("Dry Sclerophyll", StringComparison.Ordinal));

        // Assert
        Assert.IsGreaterThan(5e6, cap.Length * Step * Step);
        Assert.IsGreaterThan(dry.Average(Z) + 80, cap.Average(Z));
        Assert.IsGreaterThan(every.Average(Z) + 80, cap.Average(Z));
        Assert.IsGreaterThan(0.4, wetHigh / high.Length);
        Assert.IsGreaterThan(4 * dryHigh, wetHigh);
        Assert.IsGreaterThan(1e7, wet.Length * Step * Step);
        Assert.IsGreaterThan(Median(every.Select(Slope)) + 5, Median(rain.Select(Slope)));
        Assert.IsLessThan(Median(cap.Select(Z)) - 100, Median(rain.Select(Z)));
        Assert.IsGreaterThan(0.45, (dry.Length + heath.Length) / (double)every.Length);
        Assert.IsGreaterThan(rain.Length, dry.Length);
        Assert.IsGreaterThan(0, heath.Length);
    }

    /// What:  the 2019/20 Gospers Mountain perimeter over the square.
    /// Why:   the card would claim a fire that did not cover the place.
    /// ELI18: The whole square burnt in that fire.
    [TestMethod]
    [TestCategory("DemoSites")]
    public void MountTomahCard_TheSquare_LiesInsideTheGospersFire()
    {
        // Arrange
        Feature[] gospers = [.. Features("fire-history.geojson").Where(f =>
            f.Properties.GetProperty("FireYear").ToString() == "201920" && f.Properties.GetProperty("FireName").ToString() == "Gospers Mountain")];

        // Act
        int[] covered = Paint(gospers);

        // Assert
        Assert.HasCount(1, gospers);
        Assert.IsTrue(covered.All(v => v == 0));
    }

    /// What:  the arterial road of the square.
    /// Why:   the road the card names would be missing or cut short.
    /// ELI18: One main road crosses the place for more than 10 km.
    [TestMethod]
    [TestCategory("DemoSites")]
    public void MountTomahContext_ItsOneArterialRoad_IsBellsLineOfRoad()
    {
        // Arrange
        using JsonDocument ctx = JsonDocument.Parse(Text("context.json"));
        JsonElement[] arterial = [.. ctx.RootElement.GetProperty("roads").EnumerateArray().Where(r => r.GetProperty("c").GetString() == "arterial")];

        // Act
        double km = 0;
        foreach (JsonElement r in arterial)
        {
            double[] p = [.. r.GetProperty("p").EnumerateArray().Select(v => v.GetDouble())];
            // The points are deltas in 1e-5 degrees.
            for (int k = 2; k < p.Length; k += 2)
                km += double.Hypot(p[k] / 1e5 * 111195 * Math.Cos(Tomah.Centre.Lat * Math.PI / 180), p[k + 1] / 1e5 * 111195) / 1000;
        }

        // Assert
        Assert.IsNotEmpty(arterial);
        CollectionAssert.AreEqual(new[] { "Bells Line Of Road" }, arterial.Select(r => r.GetProperty("n").GetString()).Distinct().ToArray());
        Assert.IsGreaterThan(10, km);
    }
}
