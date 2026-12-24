// src/data/assets.ts: the files shipped with the application (the public/ folder).
using System.Text.Json;

namespace Fs.Scenario.Data;

/// <summary>The bytes of a bundled file (path relative to public/, no leading slash), or null when there is none.</summary>
public delegate Task<byte[]?> AssetLoader(string path, CancellationToken signal);

public static class Assets
{
    public static void SetAssetLoader(AssetLoader? loader) => throw new NotImplementedException();
    /// <summary>Base of the addresses the screens use to show a bundled file (default "/").</summary>
    public static void SetAssetBase(string? @base) => throw new NotImplementedException();
    public static Task<byte[]?> LoadAsset(string path, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
    public static Task<T?> LoadAssetJson<T>(string path, CancellationToken signal = default, TraceOptions? trace = null) where T : class => throw new NotImplementedException();
    public static Task<JsonElement?> LoadAssetJson(string path, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
    public static string ResolveAssetBase() => throw new NotImplementedException();
    /// <summary>The folder the files are read from (TypeScript <c>setNodePublicDir</c>; default "public" beside the program).</summary>
    public static void SetNodePublicDir(string? dir) => throw new NotImplementedException();
}
