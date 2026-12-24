// src/data/http.ts: requests to the data services, with time-outs, one retry of a transient failure and typed errors.
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum ServiceId
{
    [Wire("openmeteo")] OpenMeteo,
    [Wire("openmeteo-archive")] OpenMeteoArchive,
    [Wire("nswenv")] NswEnv,
    [Wire("nswspatial")] NswSpatial,
    [Wire("rfs")] Rfs,
    [Wire("terrarium")] Terrarium,
    [Wire("chm")] Chm,
    [Wire("generic")] Generic,
}

/// <summary>A known upstream service: base URL without trailing slash, and whether it allows a browser to call it.</summary>
public sealed record ServiceInfo(string Base, bool Cors);

/// <summary>Where the request leaves from. Only a browser has a CORS rule: there the canopy bucket goes through a proxy.</summary>
public enum HttpPlatform { Native, Browser, Node }

public sealed class HttpConfig
{
    public string ProxyBase { get; set; } = "";
    public bool ForceDirect { get; set; }
    public HttpPlatform? Platform { get; set; }
    public double TimeoutMs { get; set; } = 20_000;
    public double BinaryTimeoutMs { get; set; } = 30_000;
    public double RetryDelayMs { get; set; } = 500;
    /// <summary>The injectable transport (the TypeScript's <c>fetch</c>; tests give one that answers from memory).</summary>
    public HttpMessageHandler? Handler { get; set; }
    /// <summary>User-Agent sent with every request: the name of the program, nothing about the user.</summary>
    public string? UserAgent { get; set; } = "FireSim";
    public HttpConfig Copy() => (HttpConfig)MemberwiseClone();
}

public enum HttpRedirect { Follow, Manual }

public class RequestOptions : TraceOptions
{
    /// <summary>Time-out of the whole request, body included (ms); 0 or Infinity disables it.</summary>
    public double? TimeoutMs { get; set; }
    public CancellationToken Signal { get; set; }
    public IReadOnlyDictionary<string, string>? Headers { get; set; }
    public int? Retries { get; set; }
    public HttpRedirect Redirect { get; set; }
    public bool Route { get; set; } = true;
    /// <summary>POST these fields as a form, in the order given (use an <see cref="OrderedDictionary{TKey,TValue}"/>).</summary>
    public IReadOnlyDictionary<string, string>? Form { get; set; }
    public Action<ResponseInfo>? OnResponse { get; set; }
    public RequestOptions CopyRequest() => (RequestOptions)MemberwiseClone();
}

public sealed class ResponseInfo
{
    public required int Status { get; init; }
    public required double Bytes { get; init; }
    public required bool WireKnown { get; init; }
    public required double BodyBytes { get; init; }
    public required double DurationMs { get; init; }
    public required int Retries { get; init; }
}

/// <summary>An answer of any status. Header names are lower-case.</summary>
public sealed class RawResponse
{
    public required int Status { get; init; }
    public required Dictionary<string, string> Headers { get; init; }
    public required byte[] Data { get; init; }
    public required string Url { get; init; }
    public string? FinalUrl { get; init; }
}

public enum HttpErrorKind
{
    [Wire("http")] Http,
    [Wire("network")] Network,
    [Wire("timeout")] Timeout,
    [Wire("aborted")] Aborted,
    [Wire("parse")] Parse,
}

/// <summary>A failed request (the TypeScript <c>HttpError</c>). <see cref="Status"/> is 0 when no answer was received.</summary>
public sealed class HttpError(HttpErrorKind kind, string url, string message, int status = 0, Exception? cause = null) : Exception(message, cause)
{
    public HttpErrorKind Kind { get; } = kind;
    public int Status { get; } = status;
    public string Url { get; } = url;

    /// <summary>Worth a retry: connection problem, time-out, rate limit, server error.</summary>
    public bool Transient => Kind is HttpErrorKind.Network or HttpErrorKind.Timeout
        || (Kind == HttpErrorKind.Http && (Status == 408 || Status == 429 || Status >= 500));

    /// <summary>No answer at all: callers fall back to stored or bundled data.</summary>
    public bool Offline => Kind is HttpErrorKind.Network or HttpErrorKind.Timeout;
}

public static partial class Http
{
    // In the order of the TypeScript (RouteUrl tries them in turn).
    private static readonly OrderedDictionary<ServiceId, ServiceInfo> services = new()
    {
        [ServiceId.OpenMeteo] = new("https://api.open-meteo.com", true),
        [ServiceId.OpenMeteoArchive] = new("https://archive-api.open-meteo.com", true),
        [ServiceId.NswEnv] = new("https://mapprod3.environment.nsw.gov.au", true),
        [ServiceId.Rfs] = new("https://www.rfs.nsw.gov.au", true),
        [ServiceId.NswSpatial] = new("https://portal.spatial.nsw.gov.au", true),
        [ServiceId.Terrarium] = new("https://s3.amazonaws.com/elevation-tiles-prod", true),
        // The canopy bucket has no CORS policy: a browser needs the proxy.
        [ServiceId.Chm] = new("https://dataforgood-fb-data.s3.amazonaws.com", false),
    };

    public static IReadOnlyDictionary<ServiceId, ServiceInfo> Services => services;

    private static HttpConfig config = new();

    public static void SetHttpConfig(Action<HttpConfig> patch)
    {
        var next = config.Copy();
        patch(next);
        if (next.ProxyBase.EndsWith('/')) next.ProxyBase = next.ProxyBase.TrimEnd('/');
        config = next;
    }

    public static void ResetHttpConfig() => config = new HttpConfig();

    public static HttpConfig GetHttpConfig() => config;

    public static HttpPlatform DetectPlatform() => config.Platform ?? (OperatingSystem.IsBrowser() ? HttpPlatform.Browser : HttpPlatform.Native);

    public static string ServiceUrl(ServiceId service, string pathAndQuery)
    {
        if (service == ServiceId.Generic) return pathAndQuery;
        var info = services[service];
        string path = pathAndQuery.StartsWith('/') || pathAndQuery.Length == 0 ? pathAndQuery : "/" + pathAndQuery;
        if (!info.Cors && !config.ForceDirect && DetectPlatform() == HttpPlatform.Browser)
            return $"{config.ProxyBase}/proxy/{Wire<ServiceId>.Name(service)}{path}";
        return info.Base + path;
    }

    /// <summary>An absolute URL of a known service, routed for the platform; anything else is returned unchanged.</summary>
    public static string RouteUrl(string url)
    {
        foreach (var (id, info) in services)
        {
            string b = info.Base;
            if (url == b || url.StartsWith(b + "/", StringComparison.Ordinal) || url.StartsWith(b + "?", StringComparison.Ordinal))
                return ServiceUrl(id, url[b.Length..]);
        }
        return url;
    }

    public static bool IsHttpError(Exception? e) => e is HttpError;

    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        IncludeFields = true,
        MaxDepth = 512,
    };

    /// <summary>GET (or form POST) of a JSON document; property names match without regard to case. <c>JsonElement</c> gives the raw document.</summary>
    public static async Task<T> FetchJson<T>(string url, RequestOptions? opts = null)
    {
        var o = opts ?? new RequestOptions();
        return await Request(url, o, o.TimeoutMs ?? config.TimeoutMs, (body, target) => ParseJson<T>(Utf8Text(body), target)).ConfigureAwait(false);
    }

    public static async Task<byte[]> FetchBinary(string url, RequestOptions? opts = null)
    {
        var o = opts ?? new RequestOptions();
        return await Request(url, o, o.TimeoutMs ?? config.BinaryTimeoutMs, (body, _) => body).ConfigureAwait(false);
    }

    public static async Task<string> FetchText(string url, RequestOptions? opts = null)
    {
        var o = opts ?? new RequestOptions();
        return await Request(url, o, o.TimeoutMs ?? config.TimeoutMs, (body, _) => Utf8Text(body)).ConfigureAwait(false);
    }

    /// <summary>One request that gives back any status, with no retry (range requests).</summary>
    public static async Task<RawResponse> HttpRequest(string url, RequestOptions? opts = null)
    {
        var o = opts ?? new RequestOptions();
        string target = o.Route ? RouteUrl(url) : url;
        bool measure = o.Ledger != null || o.OnResponse != null;
        var probe = new Probe();
        long t0 = Stopwatch.GetTimestamp();
        double at = o.Ledger?.Now() ?? 0;
        try
        {
            var r = await Attempt(target, o, o.TimeoutMs ?? config.BinaryTimeoutMs, true, probe).ConfigureAwait(false);
            if (measure) FinishMeasure(o, url, probe, at, Elapsed(t0), 0, null, r.Status);
            return new RawResponse { Status = r.Status, Headers = r.Headers, Data = r.Body, Url = target, FinalUrl = r.FinalUrl };
        }
        catch (Exception e)
        {
            if (measure) FinishMeasure(o, url, probe, at, Elapsed(t0), 0, e, null);
            throw;
        }
    }

    private static double Elapsed(long since) => Stopwatch.GetElapsedTime(since).TotalMilliseconds;

    // ── Requests ────────────────────────────────────────────────────────────

    private sealed class Probe
    {
        public int Status;
        /// <summary>Body bytes on the wire, -1 when the transport does not say.</summary>
        public double Wire = -1;
        public double Body;
    }

    private sealed record Answer(int Status, string? Reason, Dictionary<string, string> Headers, byte[] Body, string? FinalUrl);

    private static async Task<T> Request<T>(string url, RequestOptions opts, double timeoutMs, Func<byte[], string, T> read)
    {
        string target = opts.Route ? RouteUrl(url) : url;
        int retries = Math.Max(0, opts.Retries ?? 1);
        bool measure = opts.Ledger != null || opts.OnResponse != null;
        // Every attempt is recorded as a request of its own; the successful or final one carries the number of retries.
        for (int n = 0; ; n++)
        {
            var probe = new Probe();
            long t0 = Stopwatch.GetTimestamp();
            double at = opts.Ledger?.Now() ?? 0;
            HttpError err;
            try
            {
                var r = await Attempt(target, opts, timeoutMs, false, probe).ConfigureAwait(false);
                var value = read(r.Body, target);
                if (measure) FinishMeasure(opts, url, probe, at, Elapsed(t0), n, null, null);
                return value;
            }
            catch (Exception e)
            {
                err = e as HttpError ?? new HttpError(HttpErrorKind.Network, target, e.Message, 0, e);
            }
            bool final = n >= retries || !err.Transient || opts.Signal.IsCancellationRequested;
            if (measure) FinishMeasure(opts, url, probe, at, Elapsed(t0), final ? n : 0, err, null);
            if (final) throw err;
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, config.RetryDelayMs * (n + 1))), opts.Signal).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new HttpError(HttpErrorKind.Aborted, target, "Request aborted: " + target);
            }
        }
    }

    private static bool HasTimeout(double ms) => ms > 0 && ms < 2_147_483_647;

    private const string FormType = "application/x-www-form-urlencoded";

    /// <summary>A transport that counts the bytes on the wire itself puts them here (the resource timing of a browser).</summary>
    internal static readonly HttpRequestOptionsKey<long> WireBytes = new("firesim.wireBytes");
    /// <summary>Set on a request that must not follow a redirect.</summary>
    internal static readonly HttpRequestOptionsKey<bool> NoRedirect = new("firesim.manualRedirect");

    private static readonly Lazy<HttpMessageInvoker> follow = new(() => DefaultTransport(true));
    private static readonly Lazy<HttpMessageInvoker> manual = new(() => DefaultTransport(false));

    private static HttpMessageInvoker DefaultTransport(bool redirects)
    {
        // A browser build has no sockets: the browser's own stack follows redirects, keeps cookies to itself and decompresses.
        if (OperatingSystem.IsBrowser()) return new HttpMessageInvoker(new HttpClientHandler());
        var sockets = new SocketsHttpHandler
        {
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            AllowAutoRedirect = redirects,
            MaxAutomaticRedirections = 20,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        return new HttpMessageInvoker(new DecodingHandler(sockets));
    }

    /// <summary>One attempt. With <paramref name="raw"/> any status is an answer; else a failed status throws.</summary>
    private static async Task<Answer> Attempt(string url, RequestOptions opts, double timeoutMs, bool raw, Probe probe)
    {
        var signal = opts.Signal;
        if (signal.IsCancellationRequested) throw new HttpError(HttpErrorKind.Aborted, url, "Request aborted: " + url);
        var cfg = config;
        using var timer = new CancellationTokenSource();
        if (HasTimeout(timeoutMs)) timer.CancelAfter(TimeSpan.FromMilliseconds(timeoutMs));
        using var both = CancellationTokenSource.CreateLinkedTokenSource(signal, timer.Token);
        try
        {
            using var request = new HttpRequestMessage(opts.Form != null ? HttpMethod.Post : HttpMethod.Get, new Uri(url, UriKind.RelativeOrAbsolute));
            if (opts.Form != null)
            {
                request.Content = new ByteArrayContent(Encoding.ASCII.GetBytes(FormEncode(opts.Form)));
                request.Content.Headers.TryAddWithoutValidation("Content-Type", FormType);
            }
            if (cfg.UserAgent != null) request.Headers.TryAddWithoutValidation("User-Agent", cfg.UserAgent);
            foreach (var (name, value) in opts.Headers ?? new Dictionary<string, string>())
            {
                if (opts.Form != null && name.Equals("content-type", StringComparison.OrdinalIgnoreCase)) continue;
                request.Headers.Remove(name);
                if (!request.Headers.TryAddWithoutValidation(name, value)) request.Content?.Headers.TryAddWithoutValidation(name, value);
            }
            bool manualRedirect = opts.Redirect == HttpRedirect.Manual && opts.Form == null;
            if (manualRedirect) request.Options.Set(NoRedirect, true);
            var invoker = cfg.Handler != null ? new HttpMessageInvoker(cfg.Handler, disposeHandler: false) : (manualRedirect ? manual : follow).Value;

            // WaitAsync: a time-out or an abort stops the wait even when the transport ignores it.
            using var response = await invoker.SendAsync(request, both.Token).WaitAsync(both.Token).ConfigureAwait(false);
            int status = unchecked((int)response.StatusCode);
            probe.Status = status;
            // Read before the content: ContentLength would otherwise be computed from a buffered body.
            long declared = DeclaredLength(response);
            probe.Wire = request.Options.TryGetValue(WireBytes, out long counted) ? counted : declared;

            byte[] body;
            try
            {
                using var buffer = new MemoryStream();
                using (var stream = await response.Content.ReadAsStreamAsync(both.Token).ConfigureAwait(false))
                    await stream.CopyToAsync(buffer, both.Token).WaitAsync(both.Token).ConfigureAwait(false);
                body = buffer.ToArray();
            }
            catch (Exception) when (!raw && !response.IsSuccessStatusCode && !both.IsCancellationRequested)
            {
                body = [];
            }

            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var h in response.Headers.NonValidated) headers[h.Key.ToLowerInvariant()] = string.Join(", ", h.Value);
            foreach (var h in response.Content.Headers.NonValidated) headers[h.Key.ToLowerInvariant()] = string.Join(", ", h.Value);
            var answer = new Answer(status, response.ReasonPhrase, headers, body, response.RequestMessage?.RequestUri?.OriginalString);
            if (raw)
            {
                probe.Body = body.Length;
                return answer;
            }
            if (!response.IsSuccessStatusCode)
            {
                string text = Utf8Text(body);
                probe.Body = Encoding.UTF8.GetByteCount(text);
                string tail = text.Length > 0 ? ": " + (text.Length > 200 ? text[..200] : text) : "";
                throw new HttpError(HttpErrorKind.Http, url, $"HTTP {status} {answer.Reason ?? ""} for {url}{tail}".Trim(), status);
            }
            probe.Body = body.Length;
            return answer;
        }
        catch (HttpError)
        {
            throw;
        }
        catch (Exception e)
        {
            if (timer.IsCancellationRequested) throw new HttpError(HttpErrorKind.Timeout, url, $"Timed out after {timeoutMs.ToString(CultureInfo.InvariantCulture)} ms: {url}", 0, e);
            if (signal.IsCancellationRequested) throw new HttpError(HttpErrorKind.Aborted, url, "Request aborted: " + url, 0, e);
            throw new HttpError(HttpErrorKind.Network, url, $"Network error for {url}: {e.Message}", 0, e);
        }
    }

    private static long DeclaredLength(HttpResponseMessage response) =>
        response.Content.Headers.NonValidated.TryGetValues("Content-Length", out var values)
        && long.TryParse(values.ToString(), out long n) && n >= 0 ? n : -1;

    /// <summary>Records a finished request on the ledger and tells <c>OnResponse</c>; never throws.</summary>
    private static void FinishMeasure(RequestOptions opts, string url, Probe probe, double at, double durationMs, int retries, Exception? error, int? statusOverride)
    {
        try
        {
            int status = statusOverride ?? (error is HttpError h ? h.Status : probe.Status);
            double body = probe.Body;
            bool wireKnown = probe.Wire >= 0 || body == 0;
            double wire = probe.Wire >= 0 ? probe.Wire : body;
            if (error == null && opts.OnResponse != null)
            {
                try
                {
                    opts.OnResponse(new ResponseInfo { Status = status, Bytes = wire, WireKnown = wireKnown, BodyBytes = body, DurationMs = durationMs, Retries = retries });
                }
                catch (Exception)
                {
                    // a callback must not break the request
                }
            }
            if (opts.Ledger == null) return;
            var (host, path) = LedgerEndpoint(url);
            opts.Ledger.Record(new LedgerInput
            {
                Tag = opts.Tag ?? "other",
                Host = host,
                Path = path,
                Method = opts.Form != null ? "POST" : "GET",
                Status = status,
                Source = LedgerSource.Network,
                Bytes = wire,
                BodyBytes = body,
                DurationMs = durationMs,
                Retries = retries,
                At = at,
                WireUnknown = !wireKnown,
                Note = opts.Note,
                Error = error == null ? null : Wire<HttpErrorKind>.Name(error is HttpError k ? k.Kind : HttpErrorKind.Network),
            });
        }
        catch (Exception)
        {
            // measuring never breaks a request
        }
    }

    [GeneratedRegex(@"^\/proxy\/([a-z0-9-]+)(\/.*)?\z", RegexOptions.ECMAScript)]
    private static partial Regex ProxyPath();

    /// <summary>Host and path of the upstream service of a URL that may go through the proxy.</summary>
    private static (string Host, string Path) LedgerEndpoint(string url)
    {
        var ep = Ledger.EndpointOf(url);
        var m = ProxyPath().Match(ep.Path);
        if (m.Success)
        {
            foreach (var (id, info) in services)
            {
                if (Wire<ServiceId>.Name(id) != m.Groups[1].Value) continue;
                var b = Ledger.EndpointOf(info.Base);
                return (b.Host, (b.Path == "/" ? "" : b.Path) + m.Groups[2].Value);
            }
        }
        // A relative URL keeps its path: the host is the application's own.
        return ep.Host.Length == 0 ? ("", ep.Path) : ep;
    }

    private static string Utf8Text(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf
            ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
            : Encoding.UTF8.GetString(bytes);

    private static T ParseJson<T>(string text, string url)
    {
        try
        {
            if (typeof(T) == typeof(JsonElement))
            {
                using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 512 });
                return (T)(object)doc.RootElement.Clone();
            }
            return JsonSerializer.Deserialize<T>(text, jsonOptions)!;
        }
        catch (JsonException e)
        {
            throw new HttpError(HttpErrorKind.Parse, url, $"Invalid JSON from {url}: {(text.Length > 120 ? text[..120] : text)}", 200, e);
        }
    }

    // ── Binary and form helpers ─────────────────────────────────────────────

    /// <summary>The bytes of what a transport gave for a binary body (bytes, a typed array, base64 text, parsed JSON).</summary>
    public static byte[] ToArrayBuffer(object? data)
    {
        switch (data)
        {
            case null: return [];
            case byte[] b: return b;
            case ReadOnlyMemory<byte> m: return m.ToArray();
            case Memory<byte> m: return m.ToArray();
            case ArraySegment<byte> s: return s.ToArray();
            case string s: return Base64ToBytes(s);
            case Array a when a.GetType().GetElementType() is { IsPrimitive: true }:
                var bytes = new byte[Buffer.ByteLength(a)];
                Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
                return bytes;
            default: return JsonSerializer.SerializeToUtf8Bytes(data, jsonOptions);
        }
    }

    /// <summary>Standard or URL-safe base64; white space, padding and a data: prefix are ignored.</summary>
    public static byte[] Base64ToBytes(string b64)
    {
        int comma = b64.StartsWith("data:", StringComparison.Ordinal) ? b64.IndexOf(',') : -1;
        var s = b64.AsSpan(comma >= 0 ? comma + 1 : 0);
        var output = new byte[s.Length * 3L / 4 + 3];
        int acc = 0, bits = 0, o = 0;
        foreach (char c in s)
        {
            int k = c & 255;
            int v = k switch
            {
                >= 'A' and <= 'Z' => k - 'A',
                >= 'a' and <= 'z' => k - 'a' + 26,
                >= '0' and <= '9' => k - '0' + 52,
                '+' or '-' => 62,
                '/' or '_' => 63,
                _ => -1,
            };
            if (v < 0) continue;
            acc = ((acc << 6) | v) & 0xffffff;
            bits += 6;
            if (bits >= 8)
            {
                bits -= 8;
                output[o++] = unchecked((byte)(acc >> bits));
            }
        }
        return output.AsSpan(0, o).ToArray();
    }

    /// <summary><c>new URLSearchParams(fields).toString()</c>: the text of a form body or of a query.</summary>
    public static string FormEncode(IEnumerable<KeyValuePair<string, string>> fields)
    {
        var sb = new StringBuilder();
        bool first = true;
        foreach (var (name, value) in fields)
        {
            if (!first) sb.Append('&');
            first = false;
            Encode(sb, name);
            sb.Append('=');
            Encode(sb, value);
        }
        return sb.ToString();

        static void Encode(StringBuilder sb, string text)
        {
            foreach (byte b in Encoding.UTF8.GetBytes(text))
            {
                char c = (char)b;
                if (c == ' ') sb.Append('+');
                else if (char.IsAsciiLetterOrDigit(c) || c is '*' or '-' or '.' or '_') sb.Append(c);
                else sb.Append('%').Append(b.ToString("X2"));
            }
        }
    }

    /// <summary>Decompresses as a browser does, and keeps the number of bytes that crossed the wire.</summary>
    internal sealed class DecodingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // A range of a compressed stream cannot be decoded, so a range request asks for the bytes as they are.
            if (!request.Headers.Contains("Accept-Encoding"))
                request.Headers.TryAddWithoutValidation("Accept-Encoding", request.Headers.Contains("Range") ? "identity" : "gzip, deflate, br");
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var codings = response.Content.Headers.ContentEncoding.Select(c => c.ToLowerInvariant()).ToList();
            if (codings.Count == 0 || codings.Any(c => c is not ("gzip" or "x-gzip" or "br" or "deflate" or "identity"))) return response;

            long declared = DeclaredLength(response);
            var encoded = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var bytes = encoded;
            for (int i = codings.Count - 1; i >= 0; i--)
            {
                if (codings[i] == "identity" || bytes.Length == 0) continue;
                using var source = new MemoryStream(bytes);
                using Stream decoder = codings[i] switch
                {
                    "br" => new BrotliStream(source, CompressionMode.Decompress),
                    "deflate" => new ZLibStream(source, CompressionMode.Decompress),
                    _ => new GZipStream(source, CompressionMode.Decompress),
                };
                using var target = new MemoryStream();
                decoder.CopyTo(target);
                bytes = target.ToArray();
            }
            var content = new ByteArrayContent(bytes);
            foreach (var h in response.Content.Headers.NonValidated)
                if (!h.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) content.Headers.TryAddWithoutValidation(h.Key, h.Value);
            response.Content.Dispose();
            response.Content = content;
            request.Options.Set(WireBytes, declared >= 0 ? declared : encoded.Length);
            return response;
        }
    }
}
