// What is asked of Google for a short link, of whom, and what comes back: src/ui/mapsShortLink.test.ts and
// src/ui/mapsShortLink.audit.test.ts. A scripted transport stands for the phone's HTTP, so no test reaches the network.
using System.Diagnostics;
using System.Net;
using System.Text;

namespace Fs.App.Tests;

[TestClass]
public sealed class MapsShortLinkTests
{
    private const string Place = "https://www.google.com/maps/place/Mount+Tomah+Botanic+Garden/@-33.5400,150.4000,15z/data=!3m1!4b1!4m6!3m5!1s0x6b1292f3c1e5d9e1:0x5017d681632a3b0!8m2!3d-33.5447!4d150.4097!16s%2Fm%2F0gxk9xn?entry=tts&g_ep=EgoyMDI2MDYyOS4wIPu8ASoASAFQAw%3D%3D&skid=03fac211";
    private const string NoCoords = "https://www.google.com/maps/place/Kr%C3%B3lowa+Shoppingu,+Stawowa+61,+31-346+Krak%C3%B3w/data=!4m2!3m1!1s0x47165b0c5d6eb017:0x9558c47aa6f47982!18m1!1e1?utm_source=mstt_1&entry=gps&coh=192189";
    private const string Nowhere = "https://www.google.com/maps/place/Nowhere/data=!4m2!3m1!1s0x1:0x2";
    private const string Short = "https://maps.app.goo.gl/AbCdEf123";

    /// <summary>A transport that answers by address or by call number and records every request.</summary>
    private sealed class Script(Func<string, int, Task<ShortLinkResponse>> answer) : IShortLinkTransport
    {
        public readonly List<string> Calls = [];

        public Task<ShortLinkResponse> Get(string url, CancellationToken cancel)
        {
            int n;
            lock (Calls)
            {
                Calls.Add(url);
                n = Calls.Count;
            }

            return answer(url, n);
        }
    }

    private static Script Answers(Func<string, int, ShortLinkResponse> answer) => new((url, n) => Task.FromResult(answer(url, n)));

    private static ShortLinkResponse Redirect(string location, string header = "Location") =>
        new(302, new Dictionary<string, string> { [header] = location }, []);

    private static ShortLinkResponse Status(int status) => new(status, new Dictionary<string, string>(), []);

    private static ShortLinkResponse Html(string body, string? finalUrl = null) =>
        new(200, new Dictionary<string, string> { ["Content-Type"] = "text/html" }, Encoding.UTF8.GetBytes(body), finalUrl);

    private static Task<ShortLinkResult> Resolve(string input, IShortLinkTransport? transport, ResolveOptions? opts = null) =>
        MapsShortLink.ResolveMapsShortLink(input, transport, opts ?? new ResolveOptions { RetryDelayMs = 1 });

    private static void AssertFound(ShortLinkResult r, double lat, double lon)
    {
        Assert.IsTrue(r.Ok, $"{r.Reason}: {r.Message}");
        Assert.AreEqual(lat, r.Found!.Position.Lat, 1e-9);
        Assert.AreEqual(lon, r.Found.Position.Lon, 1e-9);
    }

    private static void AssertFailed(ShortLinkResult r, ShortLinkFailReason reason, string? message = null)
    {
        Assert.IsFalse(r.Ok);
        Assert.AreEqual(reason, r.Reason);
        if (message is not null) Assert.AreEqual(message, r.Message);
    }

    /// <summary>
    /// What:  one redirect to the place address gives the pin, the name and one request only.
    /// Why:   the short link, the usual share of the phone, would give the wrong spot or ask too much.
    /// ELI18: A short link asks Google one time and gives the exact place.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_OneRedirect_GivesThePinWithOneRequest()
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(Place));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
        Assert.AreEqual(("Mount Tomah Botanic Garden", LocationSource.GoogleMapsLink, 1), (r.Found!.Name, r.Found.Source, transport.Calls.Count));
    }

    /// <summary>
    /// What:  the ten answers that live short links really gave are each read with one request.
    /// Why:   a change of the parser could break the addresses that Google really sends.
    /// ELI18: Ten real answers of Google give the correct places.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsShortLinkCases.Real), typeof(MapsShortLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public async Task ResolveMapsShortLink_RealAnswer_GivesThePinWithOneRequest(string id, string location, double lat, double lon)
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(location));

        // Act
        var r = await Resolve($"https://maps.app.goo.gl/{id}", transport);

        // Assert
        AssertFound(r, lat, lon);
        CollectionAssert.AreEqual(new[] { $"https://maps.app.goo.gl/{id}" }, transport.Calls);
    }

    private sealed class Handler(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, string Url, int Headers, bool Content)> Seen = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Seen.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Count(), request.Content is not null));
            return Task.FromResult(answer());
        }
    }

    private static HttpResponseMessage Found302(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.TryAddWithoutValidation("Location", location);
        return response;
    }

    /// <summary>
    /// What:  the shell's transport sends a GET with no header of its own and no body.
    /// Why:   something about the person or the phone would reach Google.
    /// ELI18: The question to Google holds only the address of the link.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public async Task Get_NativeTransport_SendsOnlyTheAddress()
    {
        // Arrange
        var handler = new Handler(() => Found302(Place));
        using var transport = new NativeShortLinkTransport(handler);

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        Assert.IsTrue(r.Ok, r.Message);
        CollectionAssert.AreEqual(new[] { (HttpMethod.Get, Short, 0, false) }, handler.Seen);
    }

    /// <summary>
    /// What:  the shell's HTTP handler follows no redirect and keeps no cookie, and a request waits 15 s.
    /// Why:   the platform could follow a redirect off Google, or send a cookie, without the program seeing it.
    /// ELI18: The program follows every step by hand and remembers nothing from Google.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public void NewHandler_Default_NoRedirectFollowingNoCookies()
    {
        // Arrange and nothing else: the defaults.

        // Act
        using var handler = NativeShortLinkTransport.NewHandler();

        // Assert
        Assert.AreEqual((false, false, 15_000), (handler.AllowAutoRedirect, handler.UseCookies, new ResolveOptions().TimeoutMs));
    }

    /// <summary>
    /// What:  the redirect to a dropped pin and the consent page of Google both give the place.
    /// Why:   these two usual answers of Google would end in "no place".
    /// ELI18: A dropped pin works. The cookie page of Google does not stop the program.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("https://www.google.com/maps/search/-33.5447,+150.4097?entry=tts&g_ep=EgoyMDI1MDEyOS4xIPu8ASoASAFQAw%3D%3D")]
    [DataRow("https://consent.google.com/m?continue=https%3A%2F%2Fwww.google.com%2Fmaps%2F%40-33.5447%2C150.4097%2C17z&gl=DE&m=0&pc=m&uxe=eomtm&cm=2&hl=de&src=1")]
    public async Task ResolveMapsShortLink_UsualRedirect_GivesThePlace(string location)
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(location));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
    }

    /// <summary>
    /// What:  a name written above the link, or given by the caller, beats the name in the address.
    /// Why:   the person's own name for the place would be replaced.
    /// ELI18: The name that the person pasted is the name of the place.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("Mount Tomah lookout\nhttps://maps.app.goo.gl/AbCdEf123", null, "Mount Tomah lookout")]
    [DataRow(Short, "The garden", "The garden")]
    public async Task ResolveMapsShortLink_NameGiven_KeepsIt(string input, string? hint, string expected)
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(Place));

        // Act
        var r = await Resolve(input, transport, new ResolveOptions { NameHint = hint });

        // Assert
        Assert.AreEqual(expected, r.Found!.Name);
    }

    /// <summary>
    /// What:  a chain of two short links is followed one request at a time.
    /// Why:   old goo.gl links would stop at the first hop.
    /// ELI18: An old short link that leads to a new short link still works.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_TwoShortLinks_FollowsBothByHand()
    {
        // Arrange
        var transport = Answers((url, _) => url.StartsWith("https://goo.gl/maps/", StringComparison.Ordinal) ? Redirect("https://maps.app.goo.gl/XyZ12345") : Redirect(Place));

        // Act
        var r = await Resolve("https://goo.gl/maps/AbCdEf123456", transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
        CollectionAssert.AreEqual(new[] { "https://goo.gl/maps/AbCdEf123456", "https://maps.app.goo.gl/XyZ12345" }, transport.Calls);
    }

    /// <summary>
    /// What:  a route link is said to be a route.
    /// Why:   the start of a route would be taken for the place.
    /// ELI18: A link to a route gives a message, not a place.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_RouteAddress_SaysRoute()
    {
        // Arrange
        var transport = Answers((_, _) => Redirect("https://www.google.com/maps/dir/Sydney/Katoomba/@-33.7,150.5,9z"));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Route, "This link is a route. Open the place and share that.");
    }

    /// <summary>
    /// What:  a 200 answer whose final address holds the place is read from that address.
    /// Why:   a platform that follows redirects by itself would give "no place".
    /// ELI18: The last address that the phone reached gives the place.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_FinalAddressOfA200_GivesThePlace()
    {
        // Arrange
        var transport = Answers((url, _) => Html("<html></html>", url == Short ? Place : url));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
    }

    /// <summary>
    /// What:  an address without coordinates is fetched and its canonical address is read.
    /// Why:   a place shared by name would never be found.
    /// ELI18: When the address has no numbers, the program reads the page.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_AddressWithoutCoordinates_ReadsThePage()
    {
        // Arrange
        var page = "<link rel=\"canonical\" href=\"https://www.google.com/maps/place/Kr%C3%B3lowa/@50.06,19.93,17z/data=!3d50.0647!4d19.945\">";
        var transport = Answers((url, _) => url == Short ? Redirect(NoCoords) : Html(page));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFound(r, 50.0647, 19.945);
        CollectionAssert.AreEqual(new[] { Short, NoCoords }, transport.Calls);
    }

    /// <summary>
    /// What:  the page request can itself lead to an address that holds the coordinates.
    /// Why:   the second hop would be lost.
    /// ELI18: The page can lead one step more, and the program follows it.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_PageLeadsOn_GivesThePlace()
    {
        // Arrange
        var transport = Answers((url, _) => url == Short ? Redirect(NoCoords) : Html("", Place));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
    }

    /// <summary>
    /// What:  Google's empty app shell gives "no coordinates" and keeps the name.
    /// Why:   the middle of the USA of the shell picture would be taken for the place.
    /// ELI18: A page that does not say where the place is gives no place.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_BareShellPage_SaysNoCoordinatesAndKeepsTheName()
    {
        // Arrange
        const string shell = "<meta content=\"https://maps.google.com/maps/api/staticmap?center=37.0625%2C-95.677068&amp;zoom=4&amp;size=900x900&amp;key=K\" property=\"og:image\"><script>APP_INITIALIZATION_STATE=[[[2.6E7,-95.677068,37.06250000000001]]]</script>";
        var transport = Answers((url, _) => url == Short ? Redirect(NoCoords) : Html(shell));

        // Act
        var r = await Resolve("Królowa Shoppingu\n" + Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.NoCoordinates, LocationMessages.NoCoordinates);
        Assert.AreEqual("Królowa Shoppingu", r.Name);
    }

    /// <summary>
    /// What:  only the first 512 kB of a page are read.
    /// Why:   a huge page could fill the memory of the phone.
    /// ELI18: The program stops reading a very long page.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow(600 * 1024, "<link rel=\"canonical\" href=\"https://www.google.com/maps/@-33.5447,150.4097,17z\">")]
    [DataRow(1024 * 1024, "")]
    public async Task ResolveMapsShortLink_PlaceBeyond512Kb_IsNotRead(int padding, string tail)
    {
        // Arrange
        var page = new string('x', padding) + tail;
        var transport = Answers((url, _) => url == Short ? Redirect(Nowhere) : Html(page));
        var clock = Stopwatch.StartNew();

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.NoCoordinates);
        Assert.IsLessThan(500, clock.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// What:  text that is not a Google short link makes no request.
    /// Why:   a pasted address of another site would be contacted.
    /// ELI18: The program asks nothing for a link that is not a Google short link.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    [DataRow("https://example.com/x")]
    [DataRow("https://evil.example/maps.app.goo.gl/AbCdEf123")]
    [DataRow("https://maps.app.goo.gl.evil.example/AbCdEf123")]
    [DataRow("https://g.co/kgs/AbCdEf1")]
    [DataRow("hello")]
    [DataRow("")]
    public async Task ResolveMapsShortLink_NotAShortLink_RequestsNothing(string input)
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(Place));

        // Act
        var r = await Resolve(input, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.NotShortLink);
        Assert.IsEmpty(transport.Calls);
    }

    /// <summary>
    /// What:  a long link is answered from its own text, with no request.
    /// Why:   the network would be used when there is no need.
    /// ELI18: A long link already holds the place, so nothing is asked.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public async Task ResolveMapsShortLink_LongLink_RequestsNothing()
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(Place));

        // Act
        var r = await Resolve(Place, transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
        Assert.IsEmpty(transport.Calls);
    }

    /// <summary>
    /// What:  a redirect that does not stay on Google's own hosts over https is refused, and only the short link was asked.
    /// Why:   a hostile answer could send the phone to any site.
    /// ELI18: The program never follows Google's answer to another site.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    [DataRow("https://evil.example/steal?x=1")]
    [DataRow("https://evil.example/maps/place/X/data=!4m2")]
    [DataRow("https://www.google.com.evil.example/maps/@-33.5447,150.4097,17z")]
    [DataRow("https://www.google.com.evil.example/maps/place/X/data=!4m2")]
    [DataRow("https://user:pw@www.google.com/maps/place/X/data=!4m2")]
    [DataRow("https://www.google.com:8443/maps/place/X/data=!4m2")]
    [DataRow("https://www.openstreetmap.org/#map=15/-33.5/150.4")]
    [DataRow("geo:-33.5,150.4")]
    [DataRow("https://www.google.com/url?q=https%3A%2F%2Fevil.example%2Fx")]
    public async Task ResolveMapsShortLink_RedirectOffGoogle_IsRefused(string target)
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(target));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Refused, MapsShortLink.REFUSED);
        CollectionAssert.AreEqual(new[] { Short }, transport.Calls);
    }

    /// <summary>
    /// What:  a redirect from the map page to another site is refused and never requested.
    /// Why:   the second request would leave Google.
    /// ELI18: The page of Google cannot send the program to another site.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public async Task ResolveMapsShortLink_PageRedirectsAway_IsRefused()
    {
        // Arrange
        var transport = Answers((url, _) => url.StartsWith("https://maps.app.goo.gl/", StringComparison.Ordinal)
            ? Redirect(Nowhere)
            : url.StartsWith("https://www.google.com/", StringComparison.Ordinal)
                ? Redirect("https://evil.example/landing")
                : Html("<link rel=\"canonical\" href=\"https://www.google.com/maps/@-33.5,150.4,15z\">"));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Refused);
        CollectionAssert.AreEqual(new[] { Short, Nowhere }, transport.Calls);
    }

    /// <summary>
    /// What:  a 200 whose final address is another site is not read for coordinates.
    /// Why:   a foreign page could choose the place of the model.
    /// ELI18: A page that is not Google's is not believed.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public async Task ResolveMapsShortLink_FinalAddressOffGoogle_IsRefused()
    {
        // Arrange
        var transport = Answers((url, _) => Html("<link rel=\"canonical\" href=\"https://www.google.com/maps/@-33.5,150.4,15z\">", url == Short ? "https://evil.example/landing" : url));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Refused);
    }

    /// <summary>
    /// What:  a pasted http short link and an http redirect are asked over https.
    /// Why:   the link would travel in clear.
    /// ELI18: The program always uses the safe connection.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    [DataRow("http://maps.app.goo.gl/AbCdEf123", "http://www.google.com/maps/place/Nowhere/data=!4m2!3m1!1s0x1:0x2")]
    public async Task ResolveMapsShortLink_HttpAddresses_AreAskedOverHttps(string input, string location)
    {
        // Arrange
        var transport = Answers((url, _) => url.StartsWith("https://maps.app.goo.gl/", StringComparison.Ordinal) ? Redirect(location) : Html(""));

        // Act
        await Resolve(input, transport);

        // Assert
        CollectionAssert.AreEqual(new[] { Short, Nowhere }, transport.Calls);
    }

    /// <summary>
    /// What:  a redirect loop and a long chain end within five requests.
    /// Why:   the phone would ask without end.
    /// ELI18: The program stops after a few steps.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow(true, 2)]
    [DataRow(false, 5)]
    public async Task ResolveMapsShortLink_EndlessRedirects_Stops(bool loop, int requests)
    {
        // Arrange
        var transport = Answers((url, n) => Redirect(!loop ? $"https://maps.app.goo.gl/Hop{n}abcdefg" : url == Short ? "https://maps.app.goo.gl/Other123" : Short));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Other);
        Assert.HasCount(requests, transport.Calls);
    }

    /// <summary>
    /// What:  without a transport (the web build) nothing is requested and the message says to use the app.
    /// Why:   the web page would fail without a word, or try a request that cannot work.
    /// ELI18: In a browser, the program says that short links need the phone app.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public async Task ResolveMapsShortLink_NoTransport_SaysAndroidApp()
    {
        // Arrange
        const string input = "Mount Tomah\n" + Short;

        // Act
        var r = await Resolve(input, null);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Web, "Short links only work inside the Android app. Open the link in a browser and paste the long address, or paste the coordinates.");
        Assert.AreEqual("Mount Tomah", r.Name);
    }

    /// <summary>
    /// What:  404 and 410 say that Google no longer knows the link.
    /// Why:   the person would think that the connection is down.
    /// ELI18: A dead link gets its own message.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow(404)]
    [DataRow(410)]
    public async Task ResolveMapsShortLink_UnknownLink_SaysNotFound(int status)
    {
        // Arrange
        var transport = Answers((_, _) => Status(status));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.NotFound, MapsShortLink.NOT_FOUND);
    }

    /// <summary>
    /// What:  no connection, a busy server and a refusing server are tried as specified, then said in plain words.
    /// Why:   a passing fault would not be retried, or the retries would not stop.
    /// ELI18: The program tries two times at most, then says that it could not reach Google.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow(0, 2)]
    [DataRow(429, 2)]
    [DataRow(500, 2)]
    [DataRow(503, 2)]
    [DataRow(403, 1)]
    public async Task ResolveMapsShortLink_ServerUnavailable_SaysUnreachable(int status, int requests)
    {
        // Arrange
        var transport = Answers((_, _) => status == 0 ? throw new HttpRequestException("Unable to resolve host") : Status(status));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Unreachable, "Could not reach Google Maps. Check your connection, or paste the coordinates.");
        Assert.HasCount(requests, transport.Calls);
    }

    /// <summary>
    /// What:  a lost connection or a busy server that works the second time gives the place.
    /// Why:   one dropped packet would fail the paste.
    /// ELI18: The second try can succeed.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow(0)]
    [DataRow(503)]
    public async Task ResolveMapsShortLink_FirstTryFails_RetriesOnce(int first)
    {
        // Arrange
        var transport = Answers((_, n) => n > 1 ? Redirect(Place) : first == 0 ? throw new HttpRequestException("connection reset") : Status(first));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
        Assert.HasCount(2, transport.Calls);
    }

    /// <summary>
    /// What:  a server that never answers ends after two time limits.
    /// Why:   the box would say "looking up" for ever.
    /// ELI18: The program does not wait without end.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_NoAnswer_TimesOut()
    {
        // Arrange
        var transport = new Script((_, _) => new TaskCompletionSource<ShortLinkResponse>().Task);

        // Act
        var r = await Resolve(Short, transport, new ResolveOptions { TimeoutMs = 20, RetryDelayMs = 1 });

        // Assert
        AssertFailed(r, ShortLinkFailReason.Unreachable, MapsShortLink.UNREACHABLE);
        Assert.HasCount(2, transport.Calls);
    }

    /// <summary>
    /// What:  cancelling a lookup stops it and gives no message.
    /// Why:   the answer for an old text would show over the new text.
    /// ELI18: When the person types again, the old question stops in silence.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_Cancelled_SaysNothing()
    {
        // Arrange
        using var cancel = new CancellationTokenSource();
        var transport = new Script((_, _) => new TaskCompletionSource<ShortLinkResponse>().Task);
        var lookup = Resolve(Short, transport, new ResolveOptions { Signal = cancel.Token, TimeoutMs = 5000 });

        // Act
        cancel.CancelAfter(10);
        var r = await lookup;

        // Assert
        AssertFailed(r, ShortLinkFailReason.Aborted, "");
        Assert.HasCount(1, transport.Calls);
    }

    /// <summary>
    /// What:  a lookup that is already cancelled asks nothing.
    /// Why:   a request would leave the phone after the person gave up.
    /// ELI18: A stopped question is not sent.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public async Task ResolveMapsShortLink_AlreadyCancelled_RequestsNothing()
    {
        // Arrange
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var transport = Answers((_, _) => Redirect(Place));

        // Act
        var r = await Resolve(Short, transport, new ResolveOptions { Signal = cancel.Token });

        // Assert
        AssertFailed(r, ShortLinkFailReason.Aborted);
        Assert.IsEmpty(transport.Calls);
    }

    /// <summary>
    /// What:  cancelling during the pause before the retry ends at once.
    /// Why:   the screen would wait for the whole pause and then ask again.
    /// ELI18: Stop means stop, also between two tries.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_CancelledInRetryPause_EndsAtOnce()
    {
        // Arrange
        using var cancel = new CancellationTokenSource();
        var transport = Answers((_, _) => Status(503));
        var lookup = Resolve(Short, transport, new ResolveOptions { Signal = cancel.Token, RetryDelayMs = 60_000 });
        var clock = Stopwatch.StartNew();

        // Act
        cancel.CancelAfter(20);
        var r = await lookup;

        // Assert
        AssertFailed(r, ShortLinkFailReason.Aborted);
        Assert.HasCount(1, transport.Calls);
        Assert.IsLessThan(2000, clock.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// What:  a redirect to a position outside the world gives the parser's message.
    /// Why:   a model would be built at an impossible place.
    /// ELI18: Impossible numbers from Google are refused.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_PositionOutOfTheWorld_SaysOutOfRange()
    {
        // Arrange
        var transport = Answers((_, _) => Redirect("https://www.google.com/maps/@-133.5,350.4,10z"));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.Other, LocationMessages.OutOfRange);
    }

    /// <summary>
    /// What:  a location header in lower case, as HTTP/2 sends it, is read.
    /// Why:   every real answer would look empty.
    /// ELI18: Capital letters in the header name do not matter.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_LowerCaseLocationHeader_IsRead()
    {
        // Arrange
        var transport = Answers((_, _) => Redirect(Place, "location"));

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFound(r, -33.5447, 150.4097);
    }

    /// <summary>
    /// What:  odd or broken answers give a failure with a sentence and never throw.
    /// Why:   one strange answer would leave the box without an end.
    /// ELI18: A strange answer gives a clear message.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("throws")]
    [DataRow("throws later")]
    [DataRow("no headers")]
    [DataRow("no data")]
    [DataRow("garbage body")]
    [DataRow("status 0")]
    [DataRow("302 without location")]
    [DataRow("location that is not an address")]
    [DataRow("location of 100 000 characters")]
    [DataRow("relative location")]
    public async Task ResolveMapsShortLink_OddAnswer_FailsWithAMessage(string kind)
    {
        // Arrange
        var transport = new Script((url, _) => kind switch
        {
            "throws" => throw new InvalidOperationException("boom"),
            "throws later" => Task.FromException<ShortLinkResponse>(new InvalidOperationException("boom")),
            "no headers" => Task.FromResult(new ShortLinkResponse(302, null!, [])),
            "no data" => Task.FromResult(new ShortLinkResponse(200, new Dictionary<string, string>(), null!)),
            "garbage body" => Task.FromResult(Html("!!!\0\uFFFD not a page")),
            "status 0" => Task.FromResult(Status(0)),
            "302 without location" => Task.FromResult(Status(302)),
            "location that is not an address" => Task.FromResult(Redirect("http://[bad")),
            "location of 100 000 characters" => Task.FromResult(Redirect("https://www.google.com/maps/" + new string('a', 100_000))),
            _ => Task.FromResult(url == Short ? Redirect("/maps/place/X/@-33.5,150.4,15z/data=!3d-33.51!4d150.41") : Status(500)),
        });

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        Assert.IsFalse(r.Ok, kind);
        Assert.IsGreaterThan(10, r.Message.Length);
        Assert.IsLessThanOrEqualTo(5, transport.Calls.Count);
    }

    /// <summary>
    /// What:  a hostile page of 512 kB is scanned in less than a second.
    /// Why:   one link could freeze the phone.
    /// ELI18: A page made to be slow is still read quickly.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_HostilePage_IsFast()
    {
        // Arrange
        var page = string.Concat(Enumerable.Repeat("<link ", 90000));
        var transport = Answers((url, _) => url == Short ? Redirect(Nowhere) : Html(page));
        var clock = Stopwatch.StartNew();

        // Act
        var r = await Resolve(Short, transport);

        // Assert
        AssertFailed(r, ShortLinkFailReason.NoCoordinates);
        Assert.IsLessThan(1000, clock.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// What:  two lookups at the same time each get their own answer.
    /// Why:   a newer paste could take the answer of an older one.
    /// ELI18: Two questions do not mix their answers.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public async Task ResolveMapsShortLink_TwoAtOnce_KeepTheirAnswers()
    {
        // Arrange
        const string a = "https://maps.app.goo.gl/AAAAAAAA1", b = "https://maps.app.goo.gl/BBBBBBBB2";
        var transport = new Script(async (url, _) =>
        {
            await Task.Delay(url == a ? 30 : 5);
            return Redirect(url == a ? "https://www.google.com/maps/@-33.1,150.1,15z" : "https://www.google.com/maps/@-33.2,150.2,15z");
        });

        // Act
        var both = await Task.WhenAll(Resolve(a, transport), Resolve(b, transport));

        // Assert
        Assert.AreEqual((-33.1, -33.2), (both[0].Found!.Position.Lat, both[1].Found!.Position.Lat));
    }
}
