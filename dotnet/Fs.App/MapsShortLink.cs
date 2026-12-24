// Ask Google where a short Maps link leads (maps.app.goo.gl/<id>, goo.gl/maps/<id>). From src/ui/mapsShortLink.ts.
//
// This is the one place the "paste a Google Maps link" feature uses the network, and only on the phone:
//   - Only a Google short link is ever requested. Redirects are followed by hand, a hop at a time, and only while they stay
//     on Google's own hosts; any other address is refused.
//   - The phone's native HTTP is used (no CORS) without following redirects: the place is read from the Location header. The
//     map page is read, capped, only when the address holds no coordinates.
//   - Nothing identifying is sent: no custom headers, no cookies, no account; 15 s per request, one retry.
//   - A web page cannot read the redirect: a host without a transport requests nothing and says so.
namespace Fs.App;

public sealed record ShortLinkResponse(int Status, IReadOnlyDictionary<string, string> Headers, byte[] Data, string? FinalUrl = null);

/// <summary>
/// One GET that does not follow redirects and sends nothing of its own. A shell with native HTTP registers one; a web host
/// registers none. Throws <see cref="HttpRequestException"/> when there is no answer.
/// </summary>
public interface IShortLinkTransport
{
    Task<ShortLinkResponse> Get(string url, CancellationToken cancel);
}

/// <summary>The transport of the phone and desktop shells.</summary>
public sealed class NativeShortLinkTransport : IShortLinkTransport, IDisposable
{
    private readonly HttpClient _client;

    public NativeShortLinkTransport(HttpMessageHandler? handler = null) =>
        _client = new HttpClient(handler ?? NewHandler()) { Timeout = Timeout.InfiniteTimeSpan };

    public static HttpClientHandler NewHandler() => new() { AllowAutoRedirect = false, UseCookies = false };

    public async Task<ShortLinkResponse> Get(string url, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, values) in response.Headers) headers[key] = string.Join(", ", values);
        var status = (int)response.StatusCode;
        var body = new MemoryStream();
        if (status == 200)
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancel);
            var chunk = new byte[16 * 1024];
            int n;
            while (body.Length < MapsLink.MAX_PAGE_CHARS && (n = await stream.ReadAsync(chunk, cancel)) > 0) body.Write(chunk, 0, n);
        }

        return new ShortLinkResponse(status, headers, body.ToArray());
    }

    public void Dispose() => _client.Dispose();
}

public enum ShortLinkFailReason
{
    /// <summary>Not a Google short link: nothing was requested.</summary>
    NotShortLink,
    /// <summary>A web page cannot read the redirect: nothing was requested.</summary>
    Web,
    Unreachable,
    NotFound,
    /// <summary>The link led somewhere that is not Google Maps and was not opened.</summary>
    Refused,
    NoCoordinates,
    Route,
    Other,
    Aborted,
}

/// <summary>A position (<see cref="Found"/>), or why not (the message is "" when the person cancelled).</summary>
public sealed record ShortLinkResult(LocationFound? Found, ShortLinkFailReason Reason = default, string Message = "", string? Name = null)
{
    public bool Ok => Found is not null;
}

public sealed record ResolveOptions
{
    public CancellationToken Signal { get; init; }
    /// <summary>A place name from the text around the link.</summary>
    public string? NameHint { get; init; }
    public int TimeoutMs { get; init; } = 15_000;
    public int RetryDelayMs { get; init; } = 600;
}

public static class MapsShortLink
{
    public const string WEB = "Short links only work inside the Android app. Open the link in a browser and paste the long address, or paste the coordinates.";
    public const string UNREACHABLE = "Could not reach Google Maps. Check your connection, or paste the coordinates.";
    public const string NOT_FOUND = "Google Maps does not know this short link any more. Ask for a new link, or paste the coordinates.";
    public const string REFUSED = "This short link leads somewhere that is not Google Maps, so it was not opened. Paste the coordinates instead.";
    public const string OTHER = "This short link did not lead to a place. Open it in Google Maps and share the place again, or paste the coordinates.";

    /// <summary>Requests made by hand, one per hop.</summary>
    private const int MaxHops = 5;

    private static ShortLinkResult Fail(ShortLinkFailReason reason, string message, string? name = null) =>
        new(null, reason, message, string.IsNullOrEmpty(name) ? null : name);

    private static async Task Sleep(int ms, CancellationToken signal)
    {
        try
        {
            await Task.Delay(ms, signal);
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// The address a request may go to: https on Google's own hosts, on the default port, with no user name or password. A
    /// plain http address of Google is asked for over https. This is the one gate, so nothing pasted or named by a redirect
    /// can reach another host.
    /// </summary>
    private static string? AllowedAddress(string url)
    {
        var u = WebUrl.TryParse(url);
        if (u is null || u.Protocol is not ("https:" or "http:") || u.Username.Length > 0 || u.Password.Length > 0 || u.Port.Length > 0) return null;
        var host = u.Hostname.EndsWith('.') ? u.Hostname[..^1] : u.Hostname;
        return MapsLink.IsGoogleFamilyHost(host) ? $"https://{u.Hostname}{u.Pathname}{u.Search}{u.Hash}" : null;
    }

    // One GET with a timeout and one retry of a transient failure.
    private static async Task<(ShortLinkResponse? Response, ShortLinkResult? Failure)> Get(IShortLinkTransport transport, string url, ResolveOptions o)
    {
        var target = AllowedAddress(url);
        if (target is null) return (null, Fail(ShortLinkFailReason.Refused, REFUSED));
        for (var attempt = 0; ; attempt++)
        {
            if (o.Signal.IsCancellationRequested) return (null, Fail(ShortLinkFailReason.Aborted, ""));
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(o.Signal);
                timeout.CancelAfter(o.TimeoutMs);
                var res = await transport.Get(target, timeout.Token).WaitAsync(timeout.Token);
                if ((res.Status == 429 || res.Status >= 500) && attempt < 1)
                {
                    await Sleep(o.RetryDelayMs, o.Signal);
                    continue;
                }

                return (res, null);
            }
            catch (Exception)
            {
                if (o.Signal.IsCancellationRequested) return (null, Fail(ShortLinkFailReason.Aborted, ""));
                if (attempt < 1)
                {
                    await Sleep(o.RetryDelayMs, o.Signal);
                    continue;
                }

                return (null, Fail(ShortLinkFailReason.Unreachable, UNREACHABLE));
            }
        }
    }

    private static string PageText(ShortLinkResponse res) =>
        System.Text.Encoding.UTF8.GetString(res.Data, 0, Math.Min(res.Data.Length, MapsLink.MAX_PAGE_CHARS));

    /// <summary>Where a 3xx answer says to go, as an absolute address (null: none, or not an address).</summary>
    private static string? RedirectTarget(ShortLinkResponse res, string from)
    {
        if (res.Status < 300 || res.Status >= 400) return null;
        var location = res.Headers.FirstOrDefault(h => h.Key.Equals("location", StringComparison.OrdinalIgnoreCase)).Value;
        return string.IsNullOrEmpty(location) ? null : WebUrl.TryParse(location.Trim(), WebUrl.TryParse(from))?.Href;
    }

    /// <summary>Resolve a Google short link to a position. Never throws.</summary>
    public static async Task<ShortLinkResult> ResolveMapsShortLink(string input, IShortLinkTransport? transport, ResolveOptions? opts = null)
    {
        try
        {
            return await Resolve(input, transport, opts ?? new ResolveOptions());
        }
        catch (Exception)
        {
            return Fail(ShortLinkFailReason.Other, OTHER);
        }
    }

    private sealed record Verdict(ShortLinkResult? Done = null, string? Next = null, string? Page = null);

    private static async Task<ShortLinkResult> Resolve(string input, IShortLinkTransport? transport, ResolveOptions opts)
    {
        var parsed = MapsLink.ParseLocationText(input);
        // A link that already holds its coordinates needs no request at all.
        if (parsed is LocationFound already) return new ShortLinkResult(already);
        if (parsed is not LocationNeedsNetwork link) return Fail(ShortLinkFailReason.NotShortLink, ((LocationFailed)parsed).Message, parsed.Name);
        if (transport is null) return Fail(ShortLinkFailReason.Web, WEB, link.Name);

        var hint = MapsLink.CleanPlaceName(opts.NameHint) ?? link.Name;
        ShortLinkResult Named(LocationFound r) => new(hint is null ? r : r with { Name = hint });

        // What an address Google handed over means: a position, a failure, the next short link, or a page to read.
        Verdict Judge(string address)
        {
            // Only an address on Google's own hosts is believed.
            if (AllowedAddress(address) is null) return new(Fail(ShortLinkFailReason.Refused, REFUSED, hint));
            switch (MapsLink.ParseLocationText(address))
            {
                case LocationFound f:
                    return new(f.Source == LocationSource.GoogleMapsLink ? Named(f) : Fail(ShortLinkFailReason.Refused, REFUSED, hint));
                case LocationNeedsNetwork n:
                    return new(Next: n.Url);
                case LocationFailed { Reason: FailReason.NoCoordinates } r:
                    var host = WebUrl.TryParse(address)?.Hostname ?? "";
                    return MapsLink.IsGoogleHost(host) ? new(Page: address) : new(Fail(ShortLinkFailReason.NoCoordinates, LocationMessages.NoCoordinates, hint ?? r.Name));
                case LocationFailed { Reason: FailReason.NotAMapLink }:
                    return new(Fail(ShortLinkFailReason.Refused, REFUSED, hint));
                case LocationFailed { Reason: FailReason.Route } r:
                    return new(Fail(ShortLinkFailReason.Route, r.Message, hint));
                case var r:
                    return new(Fail(ShortLinkFailReason.Other, ((LocationFailed)r).Message, hint ?? r.Name));
            }
        }

        // One request per hop, every redirect followed by hand and only while it stays on Google.
        var current = link.Url;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var hop = 0; hop < MaxHops; hop++)
        {
            if (!seen.Add(current)) break;
            var (res, failure) = await Get(transport, current, opts);
            if (res is null) return failure!;
            if (RedirectTarget(res, current) is { } target)
            {
                var v = Judge(target);
                if (v.Done is not null) return v.Done;
                current = v.Next ?? v.Page!;
                continue;
            }

            if (res.Status is 404 or 410) return Fail(ShortLinkFailReason.NotFound, NOT_FOUND, hint);
            if (res.Status >= 400) return Fail(ShortLinkFailReason.Unreachable, UNREACHABLE, hint);
            if (res.Status >= 300) return Fail(ShortLinkFailReason.Other, OTHER, hint);
            // A 200: the platform followed the redirects anyway (or the link leads straight to a page). Its final address
            // first, and never the body of a page that is not Google's.
            if (!string.IsNullOrEmpty(res.FinalUrl) && res.FinalUrl != current)
            {
                var v = Judge(res.FinalUrl);
                if (v.Done is not null) return v.Done;
                if (v.Next is not null)
                {
                    current = v.Next;
                    continue;
                }
            }

            var found = MapsLink.ScanMapsPage(PageText(res));
            return found is not null ? Named(found) : Fail(ShortLinkFailReason.NoCoordinates, LocationMessages.NoCoordinates, hint);
        }

        return Fail(ShortLinkFailReason.Other, OTHER, hint);
    }
}
