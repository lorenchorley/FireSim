// src/scenario/layers.test.ts: vegetation, fire-history and canopy layers (spec §11.6 chains; doc 08b §3–4 query patterns): live
// ArcGIS queries (paged, stored), bundled demo data, partial coverage and the offline fallbacks.
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class LayersTests
{
    private static readonly LatLon Far = new() { Lat = -34.9, Lon = 149.9 };
    private const string Empty = """{"type":"FeatureCollection","features":[]}""";

    [ClassInitialize]
    public static void Assets_(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    private static List<JsonElement> Features(string site, string name)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Kit.Public, "demo", site, name)));
        return [.. doc.RootElement.GetProperty("features").EnumerateArray().Select(f => f.Clone())];
    }

    private static int Count(JsonElement? fc) => fc!.Value.GetProperty("features").GetArrayLength();

    /// <summary>A network that serves a FeatureCollection page by page like ArcGIS (resultOffset / resultRecordCount).</summary>
    private static FakeHandler Paged(List<JsonElement> features, params string[] match) => FakeHandler.Of(call =>
    {
        if (!match.All(m => call.Url.Contains(m, StringComparison.Ordinal))) throw new HttpRequestException($"no route for {call.Url}");
        var query = call.Url[(call.Url.IndexOf('?') + 1)..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
        int off = int.Parse(query["resultOffset"]);
        int n = int.Parse(query["resultRecordCount"]);
        var page = new Dictionary<string, object> { ["type"] = "FeatureCollection", ["features"] = features.Skip(off).Take(n).ToList() };
        if (off + n < features.Count) page["exceededTransferLimit"] = true;
        return Reply.Response(JsonSerializer.SerializeToUtf8Bytes(page));
    });

    private static void Use(FakeHandler handler) => Http.SetHttpConfig(c =>
    {
        c.Handler = handler;
        c.Platform = HttpPlatform.Native;
        c.RetryDelayMs = 1;
    });

    private static LayerContext Context(LatLon centre, double extent, bool online, IKV kv, string? site = null) =>
        new() { Centre = centre, Extent = extent, Online = online, Kv = kv, DemoSiteId = site };

    /// What:  the query box around the domain.
    /// Why:   features at the edge of the area would be missing.
    /// ELI18: The app asks for a box a little bigger than the area.
    [TestMethod]
    [TestCategory("Layers")]
    public void DomainBBox_ADomain_AddsTheMargin()
    {
        // Arrange
        // Act
        double[] b = Layers.DomainBBox(ScenarioKit.Katoomba, 9000, 300);

        // Assert
        Assert.IsTrue(b[0] < 150.285 && b[2] > 150.285 && b[1] < -33.715);
        Assert.AreEqual(9600, (b[3] - b[1]) * 111195, 5);
    }

    /// What:  the ArcGIS query text.
    /// Why:   the service would answer in another map system or skip pages.
    /// ELI18: The question to the map service must have the right words.
    [TestMethod]
    [TestCategory("Layers")]
    public void ArcgisQuery_ABox_HasTheDocumentedParameters()
    {
        // Arrange
        double[] b = Layers.DomainBBox(ScenarioKit.Katoomba, 9000, 300);

        // Act
        string q = Layers.ArcgisQuery(b, "OBJECTID,PCTID", 0.0002, 5, 2000);

        // Assert
        StringAssert.Contains(q, "geometryType=esriGeometryEnvelope&inSR=4326");
        StringAssert.Contains(q, "outSR=4326");
        StringAssert.Contains(q, "maxAllowableOffset=0.0002");
        StringAssert.Contains(q, "resultOffset=2000&resultRecordCount=1000&f=geojson");
        StringAssert.Contains(q, "orderByFields=OBJECTID");
    }

    /// What:  which demo sites cover a domain, fully or partly.
    /// Why:   bundled data would be used outside its area, or not used inside.
    /// ELI18: The app knows if an example place covers all or a part of the area.
    [TestMethod]
    [TestCategory("Layers")]
    public void DemoCoverage_InsideOverlappingAndFar_IsFullPartialAndNone()
    {
        // Arrange
        // Act
        var full = Layers.DemoCoverage(ScenarioKit.Katoomba, 9000, null);
        var partial = Layers.DemoCoverage(new LatLon { Lat = -33.715, Lon = 150.33 }, 9000, null);
        var none = Layers.DemoCoverage(Far, 6000, null);

        // Assert
        CollectionAssert.AreEqual(new[] { "katoomba" }, full.Full);
        Assert.IsEmpty(partial.Full);
        CollectionAssert.Contains(partial.Partial, "katoomba");
        Assert.AreEqual((0, 0), (none.Full.Count, none.Partial.Count));
    }

    /// What:  SVTM features are read in pages, and the stored copy answers when the network is gone.
    /// Why:   large areas would be cut at 1000 polygons, or lost offline.
    /// ELI18: The app asks page after page, and keeps a copy for later.
    [TestMethod]
    [TestCategory("Layers")]
    public async Task LoadVegetationLayer_AfterALiveRead_PagesAndAnswersFromTheStoreOffline()
    {
        // Arrange
        List<JsonElement> veg = Features("katoomba", "vegetation.geojson");
        FakeHandler live = Paged(veg, "VIS/SVTM_NSW_Extant_PCT/MapServer/3/query", "outFields=OBJECTID,PCTID,PCTName,vegClass,vegForm");
        Use(live);
        IKV kv = Data.Cache.CreateMemoryKV();
        LayerContext ctx = Context(Far, 6000, true, kv);
        try
        {
            // Act
            JsonElement fetched = await Layers.FetchSvtm(ctx);
            int requests = live.Calls.Count;
            VectorLayer layer = await Layers.LoadVegetationLayer(ctx);
            Use(FakeHandler.Script(new HttpRequestException("offline")));
            VectorLayer again = await Layers.LoadVegetationLayer(ctx);

            // Assert
            Assert.AreEqual(veg.Count, Count(fetched));
            Assert.AreEqual((veg.Count + 999) / 1000, requests);
            StringAssert.StartsWith(live.Calls[0].Url, "https://mapprod3.environment.nsw.gov.au/arcgis/rest/services/VIS/SVTM_NSW_Extant_PCT/MapServer/3/query?");
            Assert.AreEqual(LayerOrigin.Network, layer.Origin);
            Assert.AreEqual(veg.Count, Count(layer.Geojson));
            Assert.AreEqual(veg.Count, Count(again.Geojson));
        }
        finally { Http.ResetHttpConfig(); }
    }

    /// What:  the fire history query, and the answer when the service is unreachable.
    /// Why:   a failed read would pass for "no past fires".
    /// ELI18: If the fire history cannot be read, the app says so.
    [TestMethod]
    [TestCategory("Layers")]
    public async Task LoadFireHistoryLayer_LiveThenUnreachable_ReportsTheNetworkFailure()
    {
        // Arrange
        List<JsonElement> fh = Features("katoomba", "fire-history.geojson");
        try
        {
            Use(Paged(fh, "Fire/NPWS_Fire_History/MapServer/0/query", "outFields=*", "maxAllowableOffset=0.00005"));

            // Act
            VectorLayer live = await Layers.LoadFireHistoryLayer(Context(Far, 6000, true, Data.Cache.CreateMemoryKV()));
            Use(FakeHandler.Script(new HttpRequestException("offline")));
            VectorLayer none = await Layers.LoadFireHistoryLayer(Context(Far, 6000, true, Data.Cache.CreateMemoryKV()));

            // Assert
            Assert.AreEqual(LayerOrigin.Network, live.Origin);
            Assert.AreEqual(fh.Count, Count(live.Geojson));
            Assert.AreEqual(LayerOrigin.None, none.Origin);
            CollectionAssert.Contains(none.Warnings, Messages.NetworkFailed("Fire history (NPWS)"));
        }
        finally { Http.ResetHttpConfig(); }
    }

    /// What:  an empty answer of the service, read again offline.
    /// Why:   "nothing mapped here" would turn into "could not be read".
    /// ELI18: An empty answer is also an answer, and the app keeps it.
    [TestMethod]
    [TestCategory("Layers")]
    public async Task LoadFireHistoryLayer_AStoredEmptyAnswerOffline_IsAStoredCopy()
    {
        // Arrange
        IKV kv = Data.Cache.CreateMemoryKV();
        try
        {
            Use(FakeHandler.Of(_ => Reply.Response(System.Text.Encoding.UTF8.GetBytes(Empty))));
            VectorLayer live = await Layers.LoadFireHistoryLayer(Context(Far, 6000, true, kv));
            FakeHandler off = FakeHandler.Script(new HttpRequestException("offline"));
            Use(off);

            // Act
            VectorLayer again = await Layers.LoadFireHistoryLayer(Context(Far, 6000, false, kv));
            VectorLayer other = await Layers.LoadFireHistoryLayer(Context(new LatLon { Lat = -35.5, Lon = 148.5 }, 6000, false, kv));

            // Assert
            Assert.AreEqual((LayerOrigin.Network, 0), (live.Origin, Count(live.Geojson)));
            Assert.AreEqual((LayerOrigin.Cache, 0), (again.Origin, Count(again.Geojson)));
            Assert.IsGreaterThan(0, again.Info!.StoredAt!.Value);
            Assert.IsEmpty(off.Calls);
            Assert.AreEqual(LayerOrigin.None, other.Origin);
        }
        finally { Http.ResetHttpConfig(); }
    }

    /// What:  a demo site serves vegetation and canopy from the bundle.
    /// Why:   offline training would use guessed vegetation.
    /// ELI18: The example place brings its own maps.
    [TestMethod]
    [TestCategory("Layers")]
    public async Task LoadVegetationAndCanopy_ADemoSite_AreBundledWithNoRequest()
    {
        // Arrange
        using var net = new ScenarioKit.Network();
        LayerContext ctx = Context(new LatLon { Lat = -33.62, Lon = 150.33 }, 6000, true, net.Kv, "grose");

        // Act
        VectorLayer v = await Layers.LoadVegetationLayer(ctx);
        CanopyLayer c = await Layers.LoadCanopyLayer(Grid.MakeGridSpec(ctx.Centre, 6000, 30), ctx);

        // Assert
        Assert.AreEqual(LayerOrigin.Demo, v.Origin);
        StringAssert.Contains(v.Source, "grose");
        Assert.AreEqual(LayerOrigin.Demo, c.Origin);
        Assert.IsGreaterThan(0.99, c.Canopy!.Coverage);
        Assert.IsEmpty(net.Calls.ToArray());
    }

    /// What:  offline far from any data.
    /// Why:   the app would invent vegetation or trees.
    /// ELI18: With no data the app says there is none.
    [TestMethod]
    [TestCategory("Layers")]
    public async Task LoadVegetationAndCanopy_OfflineFarFromData_AreNoneWithTheCanopyWarning()
    {
        // Arrange
        using var net = new ScenarioKit.Network();
        LayerContext ctx = Context(Far, 3000, false, net.Kv);

        // Act
        VectorLayer v = await Layers.LoadVegetationLayer(ctx);
        CanopyLayer c = await Layers.LoadCanopyLayer(Grid.MakeGridSpec(Far, 3000, 30), ctx);

        // Assert
        Assert.AreEqual(LayerOrigin.None, v.Origin);
        Assert.IsNull(c.Canopy);
        CollectionAssert.Contains(c.Warnings, Messages.CanopyUnavailable);
        Assert.IsEmpty(net.Calls.ToArray());
    }
}
