// src/data/http.test.ts. The CapacitorHttp cases have no equivalent: .NET has one transport.
using System.Diagnostics;
using System.Text;
using Fs.Scenario.Data;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class HttpTests
{
    [TestCleanup]
    public void Reset() => Http.ResetHttpConfig();

    private static FakeHandler Use(FakeHandler handler, double retryDelayMs = 1)
    {
        Http.SetHttpConfig(c => { c.Handler = handler; c.RetryDelayMs = retryDelayMs; });
        return handler;
    }

    private const string Url = "https://example.org/x";

    /// What:  the absolute address of each known service outside a browser.
    /// Why:   a wrong base sends every request of a service to the wrong place.
    /// ELI18: The program knows the address of each data service. The test reads each address.
    [TestMethod]
    [TestCategory("Http")]
    [DataRow(ServiceId.OpenMeteo, "/v1/forecast?latitude=-33.7", "https://api.open-meteo.com/v1/forecast?latitude=-33.7")]
    [DataRow(ServiceId.OpenMeteoArchive, "/v1/archive", "https://archive-api.open-meteo.com/v1/archive")]
    [DataRow(ServiceId.NswEnv, "/arcgis/rest/services", "https://mapprod3.environment.nsw.gov.au/arcgis/rest/services")]
    [DataRow(ServiceId.Rfs, "feeds/majorIncidents.json", "https://www.rfs.nsw.gov.au/feeds/majorIncidents.json")]
    [DataRow(ServiceId.NswSpatial, "/a", "https://portal.spatial.nsw.gov.au/a")]
    [DataRow(ServiceId.Terrarium, "/terrarium/13/7515/4911.png", "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/13/7515/4911.png")]
    [DataRow(ServiceId.Chm, "/forests/x.tif", "https://dataforgood-fb-data.s3.amazonaws.com/forests/x.tif")]
    [DataRow(ServiceId.Generic, "https://example.org/a?b=1", "https://example.org/a?b=1")]
    public void ServiceUrl_OutsideABrowser_IsDirect(ServiceId service, string path, string expected)
    {
        // Arrange
        Http.SetHttpConfig(c => c.Platform = HttpPlatform.Native);

        // Act
        string url = Http.ServiceUrl(service, path);

        // Assert
        Assert.AreEqual(expected, url);
    }

    /// What:  in a browser, only the service without a CORS rule goes through the proxy.
    /// Why:   the canopy download fails in a browser, or every other download needs a proxy.
    /// ELI18: A browser can not read one of the services directly. The program asks a relay for that one only.
    [TestMethod]
    [TestCategory("Http")]
    [DataRow(ServiceId.NswEnv, "/arcgis/x?f=json", "https://mapprod3.environment.nsw.gov.au/arcgis/x?f=json")]
    [DataRow(ServiceId.Rfs, "/feeds/majorIncidents.json", "https://www.rfs.nsw.gov.au/feeds/majorIncidents.json")]
    [DataRow(ServiceId.Chm, "/forests/a.tif", "/proxy/chm/forests/a.tif")]
    [DataRow(ServiceId.OpenMeteo, "/v1/forecast", "https://api.open-meteo.com/v1/forecast")]
    [DataRow(ServiceId.Terrarium, "/terrarium/1/2/3.png", "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/1/2/3.png")]
    public void ServiceUrl_InABrowser_ProxiesOnlyWithoutCors(ServiceId service, string path, string expected)
    {
        // Arrange
        Http.SetHttpConfig(c => c.Platform = HttpPlatform.Browser);

        // Act
        string url = Http.ServiceUrl(service, path);

        // Assert
        Assert.AreEqual(expected, url);
    }

    /// What:  a configured proxy base is used, without its last slash.
    /// Why:   a self-hosted proxy gets addresses with two slashes, or none at all.
    /// ELI18: The user can give the address of the relay. The program uses it.
    [TestMethod]
    [TestCategory("Http")]
    public void ServiceUrl_WithProxyBase_PrefixesIt()
    {
        // Arrange
        Http.SetHttpConfig(c => { c.Platform = HttpPlatform.Browser; c.ProxyBase = "https://proxy.example.org/"; });

        // Act
        string url = Http.ServiceUrl(ServiceId.Chm, "/forests/a.tif");

        // Assert
        Assert.AreEqual("https://proxy.example.org/proxy/chm/forests/a.tif", url);
    }

    /// What:  forceDirect ignores the CORS rule.
    /// Why:   a browser with its own CORS handling is sent to a proxy that is not there.
    /// ELI18: A setting stops the use of the relay. The test turns the setting on.
    [TestMethod]
    [TestCategory("Http")]
    public void ServiceUrl_ForceDirect_SkipsTheProxy()
    {
        // Arrange
        Http.SetHttpConfig(c => { c.Platform = HttpPlatform.Browser; c.ForceDirect = true; });

        // Act
        string url = Http.ServiceUrl(ServiceId.Chm, "/forests/a.tif");

        // Assert
        Assert.AreEqual("https://dataforgood-fb-data.s3.amazonaws.com/forests/a.tif", url);
    }

    /// What:  only the absolute addresses of known services are rewritten in a browser.
    /// Why:   a foreign host that starts like a service would be treated as that service.
    /// ELI18: The program changes an address only when it is one of its own services.
    [TestMethod]
    [TestCategory("Http")]
    [DataRow("https://dataforgood-fb-data.s3.amazonaws.com/forests/a.tif", "/proxy/chm/forests/a.tif")]
    [DataRow("https://www.rfs.nsw.gov.au/feeds/majorIncidents.json", "https://www.rfs.nsw.gov.au/feeds/majorIncidents.json")]
    [DataRow("https://portal.spatial.nsw.gov.au/a?b=1", "https://portal.spatial.nsw.gov.au/a?b=1")]
    [DataRow("https://example.org/x", "https://example.org/x")]
    [DataRow("/proxy/rfs/x", "/proxy/rfs/x")]
    [DataRow("https://www.rfs.nsw.gov.au.evil.example/x", "https://www.rfs.nsw.gov.au.evil.example/x")]
    public void RouteUrl_InABrowser_RewritesKnownServicesOnly(string url, string expected)
    {
        // Arrange
        Http.SetHttpConfig(c => c.Platform = HttpPlatform.Browser);

        // Act
        string routed = Http.RouteUrl(url);

        // Assert
        Assert.AreEqual(expected, routed);
    }

    /// What:  a JSON answer becomes an object and the headers of the caller are sent.
    /// Why:   no data source can be read.
    /// ELI18: The program asks for a document and reads the values in it.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_WithHeaders_ReadsTheDocumentAndSendsThem()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Json(new { a = 1 })));

        // Act
        var doc = await Http.FetchJson<System.Text.Json.JsonElement>(Url, new RequestOptions { Headers = new Dictionary<string, string> { ["x-test"] = "1" } });

        // Assert
        Assert.AreEqual((1, "1"), (doc.GetProperty("a").GetInt32(), handler.Calls[0].Headers["x-test"]));
    }

    /// What:  text and binary answers come back unchanged.
    /// Why:   tiles and feeds are damaged on the way.
    /// ELI18: The program receives bytes and gives the same bytes.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchTextAndBinary_Answer_IsUnchanged()
    {
        // Arrange
        Use(FakeHandler.Script(Reply.Text("hello"), Reply.Bytes([1, 2, 3, 250])));

        // Act
        string text = await Http.FetchText(Url);
        var bytes = await Http.FetchBinary(Url);

        // Assert
        Assert.AreEqual("hello", text);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 250 }, bytes);
    }

    /// What:  one retry after a server that is busy.
    /// Why:   a passing fault of a server stops the loading of a scenario.
    /// ELI18: The server says it is busy. The program asks one more time.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_Busy503Once_RetriesAndSucceeds()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Text("busy", 503), Reply.Json(new { ok = true })));

        // Act
        var doc = await Http.FetchJson<System.Text.Json.JsonElement>(Url);

        // Assert
        Assert.IsTrue(doc.GetProperty("ok").GetBoolean());
        Assert.HasCount(2, handler.Calls);
    }

    /// What:  after one retry the failure is a typed error with its status.
    /// Why:   callers can not tell a fault that passes from one that stays.
    /// ELI18: The server stays busy. The program stops after two requests and says why.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_Busy503Twice_ThrowsTransientHttpError()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Text("busy", 503)));

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchJson<object>(Url));

        // Assert
        Assert.AreEqual((HttpErrorKind.Http, 503, true, 2), (error.Kind, error.Status, error.Transient, handler.Calls.Count));
    }

    /// What:  no retry after a client error.
    /// Why:   a missing file is asked for again and again.
    /// ELI18: The server says the file does not exist. The program does not ask again.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchBinary_NotFound404_FailsAtOnce()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Text("nope", 404)));

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchBinary(Url));

        // Assert
        Assert.AreEqual((HttpErrorKind.Http, 404, false, 1), (error.Kind, error.Status, error.Transient, handler.Calls.Count));
        StringAssert.Contains(error.Message, "404");
    }

    /// What:  a connection that fails is a network error, tried twice, and marked offline.
    /// Why:   the program does not fall back to stored data when there is no network.
    /// ELI18: There is no network. The program tries two times and then says it is offline.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_ConnectionFails_ThrowsOfflineNetworkError()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(new HttpRequestException("connect failed")));

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchJson<object>(Url));

        // Assert
        Assert.AreEqual((HttpErrorKind.Network, true, 2), (error.Kind, error.Offline, handler.Calls.Count));
    }

    /// What:  a request without an answer ends at its time limit.
    /// Why:   one stalled server freezes the loading for ever.
    /// ELI18: The server gives no answer. The program stops waiting.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_Stalled_TimesOut()
    {
        // Arrange
        Use(FakeHandler.Hanging());
        var watch = Stopwatch.StartNew();

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchJson<object>(Url, new RequestOptions { TimeoutMs = 30, Retries = 0 }));

        // Assert
        Assert.AreEqual(HttpErrorKind.Timeout, error.Kind);
        Assert.IsLessThan(10_000, watch.ElapsedMilliseconds);
    }

    /// What:  a limit of 0 or infinity means no limit.
    /// Why:   to turn the limit off makes every request fail at once.
    /// ELI18: A limit of zero is no limit. A slow answer is accepted.
    [TestMethod]
    [TestCategory("Http")]
    [DataRow(double.PositiveInfinity)]
    [DataRow(0.0)]
    public async Task FetchJson_NoTimeLimit_WaitsForASlowAnswer(double limit)
    {
        // Arrange
        Use(new FakeHandler(async (_, _, signal) =>
        {
            await Task.Delay(30, signal);
            return Reply.Json(new { ok = true })();
        }));

        // Act
        var doc = await Http.FetchJson<System.Text.Json.JsonElement>(Url, new RequestOptions { TimeoutMs = limit, Retries = 0 });

        // Assert
        Assert.IsTrue(doc.GetProperty("ok").GetBoolean());
    }

    /// What:  a binary request without its own limit uses the binary limit, not the text limit.
    /// Why:   large tiles are cut at the short limit of the documents.
    /// ELI18: Files of bytes get more time than documents.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchBinary_NoOwnLimit_UsesTheBinaryLimit()
    {
        // Arrange
        Use(FakeHandler.Hanging());
        Http.SetHttpConfig(c => { c.TimeoutMs = 5; c.BinaryTimeoutMs = 60; });

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchBinary(Url, new RequestOptions { Retries = 0 }));

        // Assert
        StringAssert.Contains(error.Message, "60 ms");
    }

    /// What:  an abort by the caller ends the request at once, without a retry.
    /// Why:   a cancelled loading keeps asking the servers.
    /// ELI18: The user stops the work. The program stops and does not ask again.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_AbortedInFlight_FailsWithoutRetry()
    {
        // Arrange
        var handler = Use(FakeHandler.Hanging());
        using var abort = new CancellationTokenSource(10);

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchJson<object>(Url, new RequestOptions { Signal = abort.Token, TimeoutMs = 10_000 }));

        // Assert
        Assert.AreEqual((HttpErrorKind.Aborted, 1), (error.Kind, handler.Calls.Count));
    }

    /// What:  a signal that is already cancelled sends nothing.
    /// Why:   a stopped work still reaches the servers.
    /// ELI18: The work is stopped before it starts. No request leaves.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_AlreadyAborted_SendsNothing()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Json(new { })));

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchJson<object>(Url, new RequestOptions { Signal = new CancellationToken(true) }));

        // Assert
        Assert.AreEqual((HttpErrorKind.Aborted, 0), (error.Kind, handler.Calls.Count));
    }

    /// What:  an answer that is not JSON is a parse error and is not asked again.
    /// Why:   an error page is read as data, or fetched twice for nothing.
    /// ELI18: The server sends a web page in place of data. The program says it can not read it.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_InvalidJson_ThrowsParseErrorOnce()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Text("<html>oops</html>")));

        // Act
        var error = await Kit.Throws<HttpError>(() => Http.FetchJson<object>(Url));

        // Assert
        Assert.AreEqual((HttpErrorKind.Parse, 1), (error.Kind, handler.Calls.Count));
    }

    /// What:  in a browser an absolute address of the canopy service is proxied, unless routing is off.
    /// Why:   addresses read from a document bypass the proxy and fail.
    /// ELI18: The program also uses the relay for a full address of that one service.
    [TestMethod]
    [TestCategory("Http")]
    [DataRow(true, "/proxy/chm/forests/tiles.json")]
    [DataRow(false, "https://dataforgood-fb-data.s3.amazonaws.com/forests/tiles.json")]
    public async Task FetchJson_InABrowser_RoutesUnlessOff(bool route, string expected)
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Json(Array.Empty<int>())));
        Http.SetHttpConfig(c => c.Platform = HttpPlatform.Browser);

        // Act
        await Http.FetchJson<object>("https://dataforgood-fb-data.s3.amazonaws.com/forests/tiles.json", new RequestOptions { Route = route });

        // Assert
        Assert.AreEqual(expected, handler.Calls[0].Url);
    }

    /// What:  httpRequest gives any status back, with header names in lower case, and does not retry.
    /// Why:   range requests can not read the size of the file or their own failure.
    /// ELI18: The program asks for a part of a file and receives the answer as it is.
    [TestMethod]
    [TestCategory("Http")]
    public async Task HttpRequest_AnyStatus_ReturnsItWithLowerCaseHeaders()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(
            Reply.Bytes([9, 8], 206, ("Content-Range", "bytes 0-1/100"), ("Content-Type", "binary/octet-stream")),
            Reply.Text("x", 500)));

        // Act
        var part = await Http.HttpRequest("https://example.org/cog.tif", new RequestOptions { Headers = new Dictionary<string, string> { ["Range"] = "bytes=0-1" } });
        var failed = await Http.HttpRequest("https://example.org/cog.tif");

        // Assert
        Assert.AreEqual((206, "bytes 0-1/100", 500, 2), (part.Status, part.Headers["content-range"], failed.Status, handler.Calls.Count));
        CollectionAssert.AreEqual(new byte[] { 9, 8 }, part.Data);
    }

    /// What:  form fields are sent as a POST body, percent encoded, in the order given.
    /// Why:   the NSW services refuse the object-id queries.
    /// ELI18: The program sends a list of values in the body of the request.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_WithForm_PostsItEncoded()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Json(new { ok = true })));
        var form = new OrderedDictionary<string, string> { ["objectIds"] = "1,2,3", ["outFields"] = "a,b", ["f"] = "json" };

        // Act
        await Http.FetchJson<object>("https://portal.spatial.nsw.gov.au/q", new RequestOptions { Form = form });

        // Assert
        var call = handler.Calls[0];
        Assert.AreEqual(("POST", "objectIds=1%2C2%2C3&outFields=a%2Cb&f=json", "application/x-www-form-urlencoded"), (call.Method, call.Body, call.Headers["content-type"]));
    }

    /// What:  a request without form is a GET without body.
    /// Why:   every read becomes a POST.
    /// ELI18: A request with nothing to send only asks.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_WithoutForm_IsAPlainGet()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Json(new { })));

        // Act
        await Http.FetchJson<object>("https://portal.spatial.nsw.gov.au/q");

        // Assert
        Assert.AreEqual(("GET", (string?)null), (handler.Calls[0].Method, handler.Calls[0].Body));
    }

    /// What:  a POST is retried on HTTP 429.
    /// Why:   one busy moment of the NSW services loses a layer.
    /// ELI18: The server says to slow down. The program sends the same request again.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchJson_Post429_IsRetried()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Text("slow down", 429), Reply.Json(new { ok = 1 })));

        // Act
        await Http.FetchJson<object>("https://portal.spatial.nsw.gov.au/q", new RequestOptions { Form = new OrderedDictionary<string, string> { ["f"] = "json" } });

        // Assert
        CollectionAssert.AreEqual(new[] { "POST", "POST" }, handler.Calls.Select(c => c.Method).ToArray());
    }

    /// What:  every request names the program and nothing else.
    /// Why:   details of the user leave the computer in the headers.
    /// ELI18: The program tells the server its own name only.
    [TestMethod]
    [TestCategory("Http")]
    public async Task FetchText_Default_SendsOnlyTheProgramName()
    {
        // Arrange
        var handler = Use(FakeHandler.Script(Reply.Text("x")));

        // Act
        await Http.FetchText(Url);

        // Assert
        CollectionAssert.AreEqual(new[] { "User-Agent=FireSim" }, handler.Calls[0].Headers.Select(h => $"{h.Key}={h.Value}").ToArray());
    }

    /// What:  base64 decoding of standard, URL-safe and data-URI forms.
    /// Why:   bytes kept as text come back damaged.
    /// ELI18: The program turns text back into the same bytes.
    [TestMethod]
    [TestCategory("Http")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(255)]
    [DataRow(1000)]
    public void Base64ToBytes_EveryForm_GivesTheBytes(int length)
    {
        // Arrange
        var bytes = new byte[length];
        for (int i = 0; i < length; i++) bytes[i] = (byte)((i * 73 + 11) & 255);
        string standard = Convert.ToBase64String(bytes);
        string urlSafe = standard.Replace('+', '-').Replace('/', '_').TrimEnd('=');

        // Act
        var decoded = new[] { Http.Base64ToBytes(standard), Http.Base64ToBytes(urlSafe), Http.Base64ToBytes($"data:image/png;base64,{standard}") };

        // Assert
        foreach (var d in decoded) CollectionAssert.AreEqual(bytes, d);
    }

    /// What:  toArrayBuffer of arrays, text, objects and nothing.
    /// Why:   items of an area pack can not be read as bytes.
    /// ELI18: The program turns a value of any kind into bytes.
    [TestMethod]
    [TestCategory("Http")]
    public void ToArrayBuffer_ArraysTextObjectsNull_GivesBytes()
    {
        // Arrange
        byte[] same = [1, 2];

        // Act
        var fromBytes = Http.ToArrayBuffer(same);
        var fromShorts = Http.ToArrayBuffer(new ushort[] { 0x0201 });
        var fromObject = Http.ToArrayBuffer(new { a = 1 });
        var fromNull = Http.ToArrayBuffer(null);

        // Assert
        Assert.AreSame(same, fromBytes);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, fromShorts);
        Assert.AreEqual("{\"a\":1}", Encoding.UTF8.GetString(fromObject));
        Assert.IsEmpty(fromNull);
    }
}
