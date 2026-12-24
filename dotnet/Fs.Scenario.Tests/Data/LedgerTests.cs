// src/data/ledger.test.ts. Not carried over: the CapacitorHttp case, and the matching of browser resource-timing
// entries (a transport gives the bytes on the wire itself: Http.WireBytes).
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Solver.Core;

using TraceOptions = Fs.Scenario.Data.TraceOptions;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class LedgerTests
{
    [TestCleanup]
    public void Reset() => Http.ResetHttpConfig();

    private static FakeHandler Use(FakeHandler handler)
    {
        Http.SetHttpConfig(c => { c.Handler = handler; c.RetryDelayMs = 1; c.Platform = HttpPlatform.Node; });
        return handler;
    }

    private static Func<HttpResponseMessage> Undeclared(byte[] data) => () =>
        new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(data) };

    private sealed class Counted(byte[] body, Func<int, long?> wire) : HttpMessageHandler
    {
        private int calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (wire(calls++) is long n) request.Options.Set(Http.WireBytes, n);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(body), RequestMessage = request });
        }
    }

    private static LedgerInput Input(string tag, string host, string path, double? status = null, double? bytes = null, LedgerSource? source = null) =>
        new() { Tag = tag, Host = host, Path = path, Status = status, Bytes = bytes, Source = source };

    /// What:  the endpoint of an address is its host and path only.
    /// Why:   keys and passwords in addresses are shown on the screen.
    /// ELI18: The list of requests keeps the server and the page. It drops secrets.
    [TestMethod]
    [TestCategory("Ledger")]
    [DataRow("https://user:pw@api.example.org/v1/forecast?apikey=SECRET&latitude=1#x", "api.example.org", "/v1/forecast")]
    [DataRow("HTTPS://Portal.Spatial.NSW.gov.au/server/rest/services/x/FeatureServer/5/query?token=abc", "portal.spatial.nsw.gov.au", "/server/rest/services/x/FeatureServer/5/query")]
    [DataRow("https://x.org/v1/a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8/data", "x.org", "/v1/…/data")]
    [DataRow("https://x.org/elevation-tiles-prod/terrarium/13/7515/4911.png", "x.org", "/elevation-tiles-prod/terrarium/13/7515/4911.png")]
    [DataRow("/proxy/chm/a.tif?x=1", "", "/proxy/chm/a.tif")]
    [DataRow("", "", "/")]
    [DataRow(null, "", "/")]
    public void EndpointOf_Address_KeepsHostAndPathOnly(string? url, string host, string path)
    {
        // Arrange

        // Act
        var endpoint = Ledger.EndpointOf(url);

        // Assert
        Assert.AreEqual((host, path), endpoint);
    }

    /// What:  tile numbers of a path become one pattern.
    /// Why:   the list of endpoints has one line for each tile.
    /// ELI18: Many tiles of the same kind are shown as one line.
    [TestMethod]
    [TestCategory("Ledger")]
    [DataRow("/terrarium/13/7515/4911.png", "/terrarium/13/{n}/{n}.png")]
    [DataRow("/v1/forecast", "/v1/forecast")]
    public void PathPattern_LongNumbers_AreReplaced(string path, string expected)
    {
        // Arrange

        // Act
        string pattern = Ledger.PathPattern(path);

        // Assert
        Assert.AreEqual(expected, pattern);
    }

    /// What:  totals by source and by endpoint stay exact when old entries are dropped.
    /// Why:   the data usage shown is wrong after a large load.
    /// ELI18: The list keeps few lines, but its sums count every request.
    [TestMethod]
    [TestCategory("Ledger")]
    public void Totals_BeyondTheEntryCap_StayExact()
    {
        // Arrange
        var ledger = new DatasetLedger(new LedgerOptions { MaxEntries = 3 });

        // Act
        for (int i = 0; i < 10; i++)
            ledger.Record(new LedgerInput { Tag = "terrain", Host = "s3", Path = $"/terrarium/13/{7000 + i}/4911.png", Status = 200, Bytes = 1000, DurationMs = 5, At = 1000 + i });
        ledger.Record(new LedgerInput { Tag = "terrain", Source = LedgerSource.Cache, Host = "s3", Path = "/terrarium/13/7515/4911.png", Bytes = 500, CachedAt = 42 });
        ledger.Record(Input("canopy-height", "bundled", "/demo/x/canopy.png", bytes: 300, source: LedgerSource.Bundled));

        // Assert
        var t = ledger.Totals("terrain");
        Assert.HasCount(3, ledger.Entries());
        Assert.AreEqual((11, 10_500.0, 10_000.0, 500.0, 42.0, 0), (t.Requests, t.Bytes, t.NetworkBytes, t.CacheBytes, t.OldestCachedAt, t.Failures));
        Assert.AreEqual((10, 1), (t.BySource.Network, t.BySource.Cache));
        Assert.AreEqual((300.0, 300.0), (ledger.Totals("canopy-height").BundledBytes, ledger.Totals("canopy-height").Bytes));
        Assert.AreEqual((12, 10_800.0), (ledger.Totals().Requests, ledger.Totals().Bytes));
        Assert.AreEqual((0, 0.0), (ledger.Totals("nothing").Requests, ledger.Totals("nothing").Bytes));
        CollectionAssert.AreEqual(new[] { "terrain", "canopy-height" }, ledger.Tags());
        var endpoint = ledger.Endpoints("terrain").Single();
        Assert.AreEqual(("s3", "/terrarium/13/{n}/{n}.png", 11, 10_500.0), (endpoint.Host, endpoint.Path, endpoint.Requests, endpoint.Bytes));
    }

    /// What:  a failed request is a failure and delivers no bytes, while its network bytes are counted.
    /// Why:   refused answers are counted as received data.
    /// ELI18: A request that fails gives no data. The list still counts what crossed the network.
    [TestMethod]
    [TestCategory("Ledger")]
    public void Record_FailedRequests_CountAsFailures()
    {
        // Arrange
        var ledger = new DatasetLedger();

        // Act
        ledger.Record(new LedgerInput { Tag = "weather", Host = "api.open-meteo.com", Path = "/v1/forecast", Status = 429, Bytes = 86, Retries = 1 });
        ledger.Record(new LedgerInput { Tag = "weather", Host = "api.open-meteo.com", Path = "/v1/forecast", Status = 0, Error = "timeout" });

        // Assert
        var t = ledger.Totals("weather");
        Assert.AreEqual((2, 2, 0.0, 86.0, 1), (t.Requests, t.Failures, t.Bytes, t.NetworkBytes, t.Retries));
    }

    /// What:  no input makes the ledger throw, and what it keeps is finite.
    /// Why:   a measurement fault breaks the loading of data.
    /// ELI18: The list accepts any wrong value and does not stop the program.
    [TestMethod]
    [TestCategory("Ledger")]
    public void Record_AnyInput_NeverThrows()
    {
        // Arrange
        var ledger = new DatasetLedger(new LedgerOptions { Clock = () => throw new InvalidOperationException("clock") });
        LedgerInput[] bad =
        [
            null!,
            new(),
            new() { Tag = null! },
            new() { Tag = "x", Bytes = double.NaN, DurationMs = -5, Status = double.PositiveInfinity, Url = "12" },
            new() { Tag = "x", At = double.NaN, Host = null, Path = null },
        ];

        // Act
        foreach (var input in bad) ledger.Record(input);
        ledger.Totals();
        ledger.Endpoints("x");
        Ledger.TraceRead(null, LedgerSource.Bundled, new LedgerWhere(), 5);
        Ledger.TraceRead(new TraceOptions { Tag = "x" }, LedgerSource.Bundled, new LedgerWhere(), 5);

        // Assert
        foreach (var e in ledger.Entries())
            Assert.IsTrue(double.IsFinite(e.Bytes) && double.IsFinite(e.DurationMs), $"entry {e.Seq}");
    }

    /// What:  no query string, key or password stays in the entries.
    /// Why:   secrets leave the computer in a report of requests.
    /// ELI18: The list never keeps a password or a key.
    [TestMethod]
    [TestCategory("Ledger")]
    public void Record_AddressWithSecrets_KeepsNone()
    {
        // Arrange
        var ledger = new DatasetLedger();

        // Act
        ledger.Record(new LedgerInput { Tag = "t", Url = "https://api.x.org/v1/forecast?apikey=TOPSECRET&token=SECRET2&latitude=-33.7#frag" });
        ledger.Record(new LedgerInput { Tag = "t", Url = "https://user:hunter2@api.x.org/data?access_token=SECRET3" });

        // Assert
        string kept = JsonSerializer.Serialize(ledger.Entries());
        foreach (string word in new[] { "SECRET", "hunter2", "apikey", "latitude", "access_token" })
            Assert.IsFalse(kept.Contains(word, StringComparison.OrdinalIgnoreCase), word);
    }

    /// What:  20 000 records take well under a second and stay bounded.
    /// Why:   the ledger slows each load or fills the memory.
    /// ELI18: The list is fast and does not grow without end.
    [TestMethod]
    [TestCategory("Ledger")]
    public void Record_ManyRequests_IsCheapAndBounded()
    {
        // Arrange
        var ledger = new DatasetLedger();
        var urls = Enumerable.Range(0, 20_000)
            .Select(i => $"https://s3.amazonaws.com/elevation-tiles-prod/terrarium/14/{15000 + i % 97}/{9800 + i % 89}.png")
            .ToArray();
        var watch = Stopwatch.StartNew();
        double after2000 = 0;

        // Act
        for (int i = 0; i < urls.Length; i++)
        {
            if (i == 2000) after2000 = watch.Elapsed.TotalMilliseconds;
            ledger.Record(new LedgerInput { Tag = i % 3 != 0 ? "terrain" : "weather", Url = urls[i], Status = 200, Bytes = 40_000, DurationMs = 12 });
        }
        double total = watch.Elapsed.TotalMilliseconds;

        // Assert
        Assert.IsLessThan(100, after2000);
        Assert.IsLessThan(1000, total);
        Assert.AreEqual((20_000, 1, 4000), (ledger.Totals().Requests, ledger.Endpoints("terrain").Count, ledger.Entries().Count));
    }

    /// What:  a request records bytes on the wire, decoded length, status and no secret.
    /// Why:   the data usage of the program can not be measured.
    /// ELI18: For each request the program notes its size and result.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchJson_WithLedger_RecordsSizesAndStatus()
    {
        // Arrange
        var body = Encoding.UTF8.GetBytes("""{"hello":"wörld","n":[1,2,3]}""");
        Use(FakeHandler.Script((Func<HttpResponseMessage>)(() =>
        {
            var r = Reply.Response(body);
            r.Content.Headers.ContentLength = 123;
            return r;
        })));
        var ledger = new DatasetLedger();
        ResponseInfo? info = null;

        // Act
        await Http.FetchJson<JsonElement>("https://api.open-meteo.com/v1/forecast?latitude=-33.7&key=SECRET",
            new RequestOptions { Tag = "weather", Ledger = ledger, Note = "model best_match", OnResponse = i => info = i });

        // Assert
        var e = ledger.Entries().Single();
        Assert.AreEqual(("weather", "api.open-meteo.com", "/v1/forecast", "GET", 200, true), (e.Tag, e.Host, e.Path, e.Method, e.Status, e.Ok));
        Assert.AreEqual((LedgerSource.Network, 123.0, (double)body.Length, 0, "model best_match"), (e.Source, e.Bytes, e.BodyBytes, e.Retries, e.Note));
        Assert.AreEqual((200, 123.0, e.BodyBytes), (info!.Status, info.Bytes, info.BodyBytes));
    }

    /// What:  without Content-Length the size is that of the body.
    /// Why:   answers without a declared length count as zero.
    /// ELI18: The server does not say the size. The program counts the bytes itself.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchBinary_NoContentLength_CountsTheBody()
    {
        // Arrange
        Use(FakeHandler.Script(Undeclared(new byte[4096])));
        var ledger = new DatasetLedger();

        // Act
        await Http.FetchBinary("https://s3.amazonaws.com/elevation-tiles-prod/terrarium/13/7515/4911.png", new RequestOptions { Tag = "terrain", Ledger = ledger });

        // Assert
        var t = ledger.Totals("terrain");
        Assert.AreEqual((1, 4096.0, 4096.0, 4096.0), (t.Requests, t.Bytes, t.BodyBytes, t.NetworkBytes));
    }

    /// What:  the failed attempt and the retry that succeeds are both on the ledger.
    /// Why:   retries are hidden and the servers look healthy.
    /// ELI18: Each request that leaves the computer has one line.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchText_Retried_RecordsEveryAttempt()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Json(new { e = 1 }, 503), Reply.Json(new { ok = true })));
        var ledger = new DatasetLedger();

        // Act
        await Http.FetchText("https://x.org/a", new RequestOptions { Tag = "t", Ledger = ledger });

        // Assert
        var entries = ledger.Entries();
        Assert.HasCount(2, handler.Calls);
        Assert.AreEqual((503, 0, false, "http"), (entries[0].Status, entries[0].Retries, entries[0].Ok, entries[0].Error));
        Assert.AreEqual((200, 1, true), (entries[1].Status, entries[1].Retries, entries[1].Ok));
        var t = ledger.Totals("t");
        Assert.AreEqual((2, 1, 1), (t.Requests, t.Failures, t.Retries));
    }

    /// What:  a final failure is recorded with its status and no bytes.
    /// Why:   missing data is invisible in the report.
    /// ELI18: A request that fails for good has a line that says so.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchJson_NotFound_RecordsTheFailure()
    {
        // Arrange
        Use(FakeHandler.Script(Reply.Json(new { e = 1 }, 404)));
        var ledger = new DatasetLedger();

        // Act
        await Kit.Throws<HttpError>(() => Http.FetchJson<object>("https://x.org/missing", new RequestOptions { Tag = "t", Ledger = ledger }));

        // Assert
        var e = ledger.Entries().Single();
        Assert.AreEqual((404, false, "http", 0), (e.Status, e.Ok, e.Error, e.Retries));
        Assert.AreEqual((1, 0.0), (ledger.Totals("t").Failures, ledger.Totals("t").Bytes));
    }

    /// What:  a network failure is recorded with status 0.
    /// Why:   offline requests are missing from the report.
    /// ELI18: With no network, the line says there was no answer.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchJson_NetworkFailure_RecordsStatusZero()
    {
        // Arrange
        Use(FakeHandler.Script(new HttpRequestException("fetch failed")));
        var ledger = new DatasetLedger();

        // Act
        await Kit.Throws<HttpError>(() => Http.FetchJson<object>("https://x.org/a", new RequestOptions { Tag = "weather", Ledger = ledger, Retries = 0 }));

        // Assert
        var e = ledger.Entries().Single();
        Assert.AreEqual((0, false, "network"), (e.Status, e.Ok, e.Error));
    }

    /// What:  a form POST and a range request are recorded, without the form values.
    /// Why:   two kinds of request escape the count.
    /// ELI18: Every kind of request has a line.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchAndRange_FormAndRange_AreRecorded()
    {
        // Arrange
        Use(FakeHandler.Script(Reply.Json(new { objectIds = new[] { 1, 2 } }), Reply.Bytes(new byte[100], 206)));
        var ledger = new DatasetLedger();

        // Act
        await Http.FetchJson<object>("https://portal.spatial.nsw.gov.au/server/rest/services/a/FeatureServer/5/query",
            new RequestOptions { Form = new OrderedDictionary<string, string> { ["where"] = "1=1", ["token"] = "SECRET" }, Retries = 0, Tag = "roads", Ledger = ledger });
        await Http.HttpRequest("https://dataforgood-fb-data.s3.amazonaws.com/forests/v1/chm/0123.tif",
            new RequestOptions { Headers = new Dictionary<string, string> { ["range"] = "bytes=0-99" }, Route = false, Tag = "canopy-height", Ledger = ledger });

        // Assert
        var entries = ledger.Entries();
        Assert.AreEqual(("roads", "POST", "portal.spatial.nsw.gov.au"), (entries[0].Tag, entries[0].Method, entries[0].Host));
        Assert.AreEqual(("canopy-height", 206, true, 100.0), (entries[1].Tag, entries[1].Status, entries[1].Ok, entries[1].Bytes));
        Assert.IsFalse(JsonSerializer.Serialize(entries).Contains("SECRET"));
    }

    /// What:  a proxied address is recorded under the real server.
    /// Why:   the report shows the relay in place of the data source.
    /// ELI18: The list names the server that holds the data.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchBinary_ProxiedAddress_IsRecordedUpstream()
    {
        // Arrange
        Use(FakeHandler.Script(Undeclared(new byte[10])));
        Http.SetHttpConfig(c => c.Platform = HttpPlatform.Browser);
        var ledger = new DatasetLedger();

        // Act
        await Http.FetchBinary("/proxy/chm/forests/v1/x/0123.tif", new RequestOptions { Tag = "canopy-height", Ledger = ledger, Route = false });

        // Assert
        var e = ledger.Entries().Single();
        Assert.AreEqual(("dataforgood-fb-data.s3.amazonaws.com", "/forests/v1/x/0123.tif"), (e.Host, e.Path));
    }

    /// What:  a ledger whose clock fails and a callback that fails do not fail a request.
    /// Why:   a measurement fault loses the data.
    /// ELI18: The measure can break. The request still works.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchJson_BrokenLedgerAndCallback_StillAnswers()
    {
        // Arrange
        Use(FakeHandler.Script(Reply.Json(new { a = 1 })));
        var ledger = new DatasetLedger(new LedgerOptions { Clock = () => throw new InvalidOperationException("boom") });

        // Act
        var doc = await Http.FetchJson<JsonElement>("https://x.org/a",
            new RequestOptions { Tag = "t", Ledger = ledger, OnResponse = _ => throw new InvalidOperationException("cb") });

        // Assert
        Assert.AreEqual(1, doc.GetProperty("a").GetInt32());
    }

    private const string TileUrl = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/13/1/1.png";

    /// What:  the download is recorded, then the stored copy with its size and its date.
    /// Why:   the report can not tell downloaded data from stored data.
    /// ELI18: The second read comes from the disk. The list says so.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task CachedFetch_SecondRead_RecordsTheStoredCopy()
    {
        // Arrange
        Use(FakeHandler.Script(Undeclared(new byte[2048])));
        var kv = Cache.CreateMemoryKV();
        var ledger = new DatasetLedger();
        CachedFetchOptions Options() => new() { Kv = kv, Tag = "terrain", Ledger = ledger };

        // Act
        var first = await Cache.CachedFetch<byte[]>(TileUrl, "terrarium/13/1/1", Http.FetchBinary, Options(), CachePolicy.CacheFirst);
        var second = await Cache.CachedFetch<byte[]>(TileUrl, "terrarium/13/1/1", Http.FetchBinary, Options(), CachePolicy.CacheFirst);

        // Assert
        var entries = ledger.Entries("terrain");
        Assert.AreEqual((CacheOrigin.Network, CacheOrigin.Cache), (first.From, second.From));
        CollectionAssert.AreEqual(new[] { LedgerSource.Network, LedgerSource.Cache }, entries.Select(e => e.Source).ToArray());
        Assert.AreEqual((2048.0, (double?)first.FetchedAt, "s3.amazonaws.com"), (entries[1].Bytes, entries[1].CachedAt, entries[1].Host));
        Assert.AreEqual(2048.0, (await kv.Get<CacheRecord<byte[]>>("terrarium/13/1/1"))!.N);
        var size = (await kv.Sizes("terrarium/"))!.Single();
        Assert.AreEqual(("terrarium/13/1/1", Cache.StoredBytes(await kv.Get<object>("terrarium/13/1/1")), (double?)first.FetchedAt), (size.Key, size.Bytes, size.T));
        Assert.IsGreaterThanOrEqualTo(2048.0, size.Bytes);
    }

    /// What:  a stored JSON copy used because the network failed is recorded as stale with the size of the text.
    /// Why:   old data is presented as fresh in the report.
    /// ELI18: With no network the program uses the old copy, and says that it is old.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task CachedFetchJson_NetworkFails_RecordsAStaleCopy()
    {
        // Arrange
        var text = JsonSerializer.SerializeToUtf8Bytes(new { rows = Enumerable.Range(0, 50).ToArray() });
        Use(FakeHandler.Script(Undeclared(text)));
        var kv = Cache.CreateMemoryKV();
        var ledger = new DatasetLedger();
        const string url = "https://api.open-meteo.com/v1/forecast?a=1";
        await Cache.CachedFetchJson<JsonElement>(url, "openmeteo/x", new CachedFetchOptions { Kv = kv, Tag = "weather", Ledger = ledger });
        Use(FakeHandler.Script(new HttpRequestException("offline")));

        // Act
        var copy = await Cache.CachedFetchJson<JsonElement>(url, "openmeteo/x", new CachedFetchOptions { Kv = kv, Tag = "weather", Ledger = ledger, Retries = 0 });

        // Assert
        var last = ledger.Entries("weather")[^1];
        Assert.AreEqual(50, copy.GetProperty("rows").GetArrayLength());
        Assert.AreEqual((LedgerSource.Stale, (double)text.Length), (last.Source, last.Bytes));
    }

    /// What:  a bundled file is recorded with its real length; an untraced or missing file is not.
    /// Why:   data shipped with the program is absent from the report, or counted twice.
    /// ELI18: Files that come with the program are also listed.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task LoadAsset_Traced_RecordsTheBundledSize()
    {
        // Arrange
        Assets.SetNodePublicDir(Kit.Public);
        var ledger = new DatasetLedger();
        const string path = "demo/katoomba/manifest.json";
        long size = new FileInfo(Path.Combine(Kit.Public, path)).Length;

        // Act
        var bytes = await Assets.LoadAsset(path, trace: new TraceOptions { Tag = "terrain", Ledger = ledger });
        await Assets.LoadAsset(path);
        var missing = await Assets.LoadAsset("demo/nowhere/none.json", trace: new TraceOptions { Tag = "t", Ledger = ledger });
        Assets.SetNodePublicDir(null);

        // Assert
        var e = ledger.Entries().Single();
        Assert.IsNull(missing);
        Assert.AreEqual((size, LedgerSource.Bundled, "bundled", "/" + path, (double)size), (bytes!.LongLength, e.Source, e.Host, e.Path, e.Bytes));
    }

    /// What:  packs keep the size of each item and a pack read is recorded.
    /// Why:   the report of an offline area is empty or wrong.
    /// ELI18: The program also notes what it reads from a saved area.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task LoadAreaPackItem_Traced_RecordsTheStoredSize()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        var meta = await Cache.SaveAreaPack(new AreaPack
        {
            Id = "p1", Name = "Home", Centre = new LatLon { Lat = -33.7, Lon = 150.3 }, Extent = 6000, CreatedAt = 1,
            Items = new Dictionary<string, object> { ["dem10"] = new byte[4000], ["note"] = new { a = "hello" } },
        }, kv);
        var ledger = new DatasetLedger();

        // Act
        var item = await Cache.LoadAreaPackItem<byte[]>("p1", "dem10", kv, new TraceOptions { Tag = "terrain", Ledger = ledger });

        // Assert
        var e = ledger.Entries().Single();
        Assert.AreEqual((4000.0, meta.ItemBytes!.Values.Sum()), (meta.ItemBytes["dem10"], meta.Bytes));
        Assert.AreEqual((4000, LedgerSource.Pack, "area-pack", 4000.0, "terrain"), (item!.Length, e.Source, e.Host, e.Bytes, e.Tag));
    }

    /// What:  a compressed answer without a length is counted decoded and marked as not measured.
    /// Why:   the network use is shown as exact when it is not.
    /// ELI18: The program says when it does not know the real size on the network.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchJson_WireSizeUnknown_IsFlagged()
    {
        // Arrange
        var body = Encoding.UTF8.GetBytes($$"""{"features":"{{new string('x', 5000)}}"}""");
        Use(FakeHandler.Script(Undeclared(body)));
        var ledger = new DatasetLedger();

        // Act
        await Http.FetchJson<object>("https://mapprod3.environment.nsw.gov.au/a/query", new RequestOptions { Tag = "vegetation-svtm", Ledger = ledger });

        // Assert
        var e = ledger.Entries().Single();
        var t = ledger.Totals("vegetation-svtm");
        Assert.AreEqual(((double)body.Length, (double)body.Length, (bool?)true), (e.Bytes, e.BodyBytes, e.WireUnknown));
        Assert.AreEqual(((double)body.Length, (double)body.Length, (double)body.Length), (t.NetworkBytes, t.NetworkBodyBytes, t.NetworkUnmeasuredBytes));
    }

    /// What:  the size counted by the transport is used for a compressed answer.
    /// Why:   compressed downloads are counted several times too large.
    /// ELI18: When the real size on the network is known, the program uses it.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchJson_TransportCountsTheWire_UsesThatSize()
    {
        // Arrange
        var body = Encoding.UTF8.GetBytes($$"""{"features":"{{new string('y', 8000)}}"}""");
        Http.SetHttpConfig(c => c.Handler = new Counted(body, _ => 1234));
        var ledger = new DatasetLedger();

        // Act
        await Http.FetchJson<object>("https://mapprod3.environment.nsw.gov.au/a/query", new RequestOptions { Tag = "fire-history", Ledger = ledger });

        // Assert
        var e = ledger.Entries().Single();
        var t = ledger.Totals("fire-history");
        Assert.AreEqual((1234.0, (double)body.Length, (bool?)null), (e.Bytes, e.BodyBytes, e.WireUnknown));
        Assert.AreEqual((1234.0, (double)body.Length, 0.0), (t.NetworkBytes, t.NetworkBodyBytes, t.NetworkUnmeasuredBytes));
    }

    /// What:  a declared length is used and not flagged.
    /// Why:   good sizes are reported as uncertain.
    /// ELI18: The server says the size. The program trusts it.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchBinary_DeclaredLength_IsNotFlagged()
    {
        // Arrange
        Use(FakeHandler.Script(Reply.Bytes(new byte[4096])));
        var ledger = new DatasetLedger();

        // Act
        await Http.FetchBinary("https://s3.amazonaws.com/elevation-tiles-prod/terrarium/14/1/2.png", new RequestOptions { Tag = "terrain", Ledger = ledger });

        // Assert
        Assert.IsNull(ledger.Entries().Single().WireUnknown);
        Assert.AreEqual((4096.0, 0.0), (ledger.Totals("terrain").NetworkBytes, ledger.Totals("terrain").NetworkUnmeasuredBytes));
    }

    /// What:  three refusals for load and one success are counted as separate requests.
    /// Why:   the number of requests made to a limited service is under-counted.
    /// ELI18: Each try counts, also the ones the server refuses.
    [TestMethod]
    [TestCategory("Ledger")]
    public async Task FetchJson_Repeated429_CountsEveryRequest()
    {
        // Arrange
        var tooMany = Reply.Text("{\"reason\":\"Too many\"}", 429);
        var handler = Use(FakeHandler.Script(tooMany, tooMany, Reply.Text("{\"ok\":true}")));
        var ledger = new DatasetLedger();
        RequestOptions Options() => new() { Tag = "drought-history", Ledger = ledger, Retries = 1 };
        const string url = "https://archive-api.open-meteo.com/v1/archive?a=1";

        // Act
        await Kit.Throws<HttpError>(() => Http.FetchJson<object>(url, Options()));
        await Http.FetchJson<object>(url, Options());

        // Assert
        var t = ledger.Totals("drought-history");
        Assert.HasCount(3, handler.Calls);
        Assert.AreEqual((3, 2, 21.0 + 21 + 11), (t.Requests, t.Failures, t.NetworkBytes));
    }

    /// What:  one file keeps its path; two tiles of a kind become one pattern.
    /// Why:   the name of a single file is lost, or each tile has its line.
    /// ELI18: One file is shown by name. Many similar files are shown as one.
    [TestMethod]
    [TestCategory("Ledger")]
    public void Endpoints_OneFileOrMany_KeepsOrFoldsThePath()
    {
        // Arrange
        var ledger = new DatasetLedger();

        // Act
        ledger.Record(Input("weather", "bundled", "/replays/grose-2019-12-19.json", bytes: 10, source: LedgerSource.Bundled));
        ledger.Record(Input("terrain", "s3", "/terrarium/14/15042/9821.png", 200, 5));
        string one = ledger.Endpoints("terrain")[0].Path;
        ledger.Record(Input("terrain", "s3", "/terrarium/14/15042/9822.png", 200, 5));

        // Assert
        Assert.AreEqual("/replays/grose-2019-12-19.json", ledger.Endpoints("weather").Single().Path);
        Assert.AreEqual("/terrarium/14/15042/9821.png", one);
        var folded = ledger.Endpoints("terrain").Single();
        Assert.AreEqual(("/terrarium/14/{n}/{n}.png", 2, 10.0), (folded.Path, folded.Requests, folded.Bytes));
    }
}
