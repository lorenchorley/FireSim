// src/data/assets.ts: the files shipped with the application (the public/ folder).
using System.Text.Json;

namespace Fs.Scenario.Data;

/// <summary>The bytes of a bundled file (path relative to public/, no leading slash), or null when there is none.</summary>
public delegate Task<byte[]?> AssetLoader(string path, CancellationToken signal);

public static class Assets
{
    private static AssetLoader? customLoader;
    private static string? assetBase;
    private static string? publicDir;

    private static readonly JsonSerializerOptions json = new() { PropertyNameCaseInsensitive = true, IncludeFields = true, MaxDepth = 512 };

    public static void SetAssetLoader(AssetLoader? loader) => customLoader = loader;

    /// <summary>Base of the addresses the screens use to show a bundled file (default "/"). In a browser build it is also where the files are fetched from.</summary>
    public static void SetAssetBase(string? @base) => assetBase = @base;

    public static async Task<byte[]?> LoadAsset(string path, CancellationToken signal = default, TraceOptions? trace = null)
    {
        string p = path.TrimStart('/');
        double t0 = trace?.Ledger?.Now() ?? 0;
        var loader = customLoader ?? (OperatingSystem.IsBrowser() ? Fetch : ReadFile);
        var bytes = await loader(p, signal).ConfigureAwait(false);
        if (bytes != null && trace?.Ledger != null)
        {
            Ledger.TraceRead(trace, LedgerSource.Bundled, new LedgerWhere { Host = "bundled", Path = Ledger.EndpointOf($"http://bundled/{p}").Path }, bytes.Length,
                new TraceReadExtra { At = t0, DurationMs = trace.Ledger.Now() - t0 });
        }
        return bytes;
    }

    /// <summary>A bundled JSON file, or null when it is absent or not valid.</summary>
    public static async Task<T?> LoadAssetJson<T>(string path, CancellationToken signal = default, TraceOptions? trace = null) where T : class
    {
        var bytes = await LoadAsset(path, signal, trace).ConfigureAwait(false);
        return bytes == null ? null : Parse<T>(bytes);
    }

    public static async Task<JsonElement?> LoadAssetJson(string path, CancellationToken signal = default, TraceOptions? trace = null)
    {
        var bytes = await LoadAsset(path, signal, trace).ConfigureAwait(false);
        if (bytes == null) return null;
        try
        {
            using var doc = JsonDocument.Parse(WithoutBom(bytes), new JsonDocumentOptions { MaxDepth = 512 });
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static T? Parse<T>(byte[] bytes) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(WithoutBom(bytes).Span, json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ReadOnlyMemory<byte> WithoutBom(byte[] bytes) =>
        bytes is [0xef, 0xbb, 0xbf, ..] ? bytes.AsMemory(3) : bytes;

    public static string ResolveAssetBase() => string.IsNullOrEmpty(assetBase) ? "/" : assetBase.EndsWith('/') ? assetBase : assetBase + "/";

    /// <summary>The folder the files are read from (TypeScript <c>setNodePublicDir</c>; default "public" beside the program).</summary>
    public static void SetNodePublicDir(string? dir) => publicDir = dir;

    private static async Task<byte[]?> ReadFile(string path, CancellationToken signal)
    {
        string root = Path.GetFullPath(publicDir ?? Path.Combine(AppContext.BaseDirectory, "public"));
        string file = Path.GetFullPath(Path.Combine(root, path));
        // A path that leaves the folder is no bundled file.
        if (!file.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return null;
        try
        {
            return await File.ReadAllBytesAsync(file, signal).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<byte[]?> Fetch(string path, CancellationToken signal)
    {
        try
        {
            var r = await Http.HttpRequest(ResolveAssetBase() + path, new RequestOptions { Signal = signal, Route = false }).ConfigureAwait(false);
            if (r.Status is < 200 or >= 300) return null;
            // A single-page server answers an unknown path with its index.html (200).
            if (r.Headers.GetValueOrDefault("content-type", "").Contains("text/html", StringComparison.Ordinal) && !path.EndsWith(".html", StringComparison.Ordinal)) return null;
            return r.Data;
        }
        catch (HttpError e) when (e.Kind != HttpErrorKind.Aborted)
        {
            return null;
        }
    }
}
