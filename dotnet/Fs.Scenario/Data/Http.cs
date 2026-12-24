// src/data/http.ts: requests to the data services, with time-outs, one retry of a transient failure and typed errors.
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

/// <summary>Where the request leaves from. A .NET program has no CORS rule, so it is Native unless the configuration says otherwise.</summary>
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
public sealed class HttpError : Exception
{
    public HttpError(HttpErrorKind kind, string url, string message, int status = 0, Exception? cause = null) : base(message, cause) => throw new NotImplementedException();
    public HttpErrorKind Kind { get; }
    public int Status { get; }
    public string Url { get; }
    public bool Transient => throw new NotImplementedException();
    public bool Offline => throw new NotImplementedException();
}

public static class Http
{
    public static IReadOnlyDictionary<ServiceId, ServiceInfo> Services => throw new NotImplementedException();
    public static void SetHttpConfig(Action<HttpConfig> patch) => throw new NotImplementedException();
    public static void ResetHttpConfig() => throw new NotImplementedException();
    public static HttpConfig GetHttpConfig() => throw new NotImplementedException();
    public static HttpPlatform DetectPlatform() => throw new NotImplementedException();
    public static string ServiceUrl(ServiceId service, string pathAndQuery) => throw new NotImplementedException();
    public static string RouteUrl(string url) => throw new NotImplementedException();
    public static bool IsHttpError(Exception? e) => throw new NotImplementedException();
    /// <summary>GET (or form POST) of a JSON document; property names match without regard to case. <c>JsonElement</c> gives the raw document.</summary>
    public static Task<T> FetchJson<T>(string url, RequestOptions? opts = null) => throw new NotImplementedException();
    public static Task<byte[]> FetchBinary(string url, RequestOptions? opts = null) => throw new NotImplementedException();
    public static Task<string> FetchText(string url, RequestOptions? opts = null) => throw new NotImplementedException();
    public static Task<RawResponse> HttpRequest(string url, RequestOptions? opts = null) => throw new NotImplementedException();
    public static byte[] ToArrayBuffer(object? data) => throw new NotImplementedException();
    public static byte[] Base64ToBytes(string b64) => throw new NotImplementedException();
    /// <summary><c>new URLSearchParams(fields).toString()</c>: the text of a form body or of a query.</summary>
    public static string FormEncode(IEnumerable<KeyValuePair<string, string>> fields) => throw new NotImplementedException();
}
