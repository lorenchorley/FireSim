// src/data/cache.ts: the offline key/value store (memory, or files in a folder the application gives), area packs and read-through fetch.
using Fs.Solver;

namespace Fs.Scenario.Data;

/// <summary>The TypeScript <c>KV</c>. A stored value is a copy: it is written and read back through JSON, typed arrays as their bytes.</summary>
public interface IKV
{
    /// <summary>default (null) when absent. For a number ask for <c>double?</c>. <c>object</c> gives back byte[], float[] ... or a JsonElement.</summary>
    Task<T?> Get<T>(string key);
    Task Put(string key, object value);
    Task Del(string key);
    /// <summary>Keys (ordinal order) that start with the prefix.</summary>
    Task<List<string>> Keys(string prefix = "");
    /// <summary>null when the store cannot say: the storage report then reads each entry.</summary>
    Task<List<KVSize>?> Sizes(string prefix = "") => Task.FromResult<List<KVSize>?>(null);
}

public sealed record KVSize(string Key, double Bytes, double? T = null);

/// <summary>What <see cref="Cache.CachedFetch{T}"/> stores.</summary>
public sealed class CacheRecord<TValue>
{
    public double T { get; set; }
    public string Url { get; set; } = "";
    public TValue V { get; set; } = default!;
    public double? N { get; set; }
}

public sealed class AreaPack
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required LatLon Centre { get; set; }
    public required double Extent { get; set; }
    public required double CreatedAt { get; set; }
    public required Dictionary<string, object> Items { get; set; }
}

public sealed class AreaPackMeta
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required LatLon Centre { get; set; }
    public required double Extent { get; set; }
    public required double CreatedAt { get; set; }
    public required string[] ItemNames { get; set; }
    public required double Bytes { get; set; }
    public Dictionary<string, double>? ItemBytes { get; set; }
}

public enum CachePolicy
{
    [Wire("cache-first")] CacheFirst,
    [Wire("network-first")] NetworkFirst,
}

public sealed class CachedFetchOptions : RequestOptions
{
    public CachePolicy? Policy { get; set; }
    public double? MaxAgeMs { get; set; }
    /// <summary>The TypeScript <c>kv</c>; null is the shared cache.</summary>
    public IKV? Kv { get; set; }
}

public enum CacheOrigin
{
    [Wire("network")] Network,
    [Wire("cache")] Cache,
    [Wire("stale")] Stale,
}

public sealed class CachedResult<T>
{
    public required T Data { get; init; }
    public required CacheOrigin From { get; init; }
    public required double FetchedAt { get; init; }
}

public static class Cache
{
    public const string CacheDbName = "firesim";
    public const string CacheStoreName = "kv";

    public static double? StoredAt(object? v) => throw new NotImplementedException();
    /// <summary>The shared cache: files in the folder given by <see cref="SetCacheFolder"/>, memory when none was given.</summary>
    public static IKV OpenCache() => throw new NotImplementedException();
    public static void SetDefaultCache(IKV? kv) => throw new NotImplementedException();
    /// <summary>The application gives the folder of the shared cache (in the place of IndexedDB).</summary>
    public static void SetCacheFolder(string? folder) => throw new NotImplementedException();
    public static IKV CreateMemoryKV() => throw new NotImplementedException();
    /// <summary>In the place of <c>createIndexedDbKV</c>. A folder that cannot be used degrades to memory and says so once.</summary>
    public static IKV CreateFileKV(string folder) => throw new NotImplementedException();
    public static Task<int> ClearCache(string prefix, IKV? kv = null) => throw new NotImplementedException();
    public static double ApproxBytes(object? v) => throw new NotImplementedException();
    public static double StoredBytes(object? v) => throw new NotImplementedException();
    public static Task<AreaPackMeta> SaveAreaPack(AreaPack pack, IKV? kv = null) => throw new NotImplementedException();
    public static Task<List<AreaPackMeta>> ListAreaPacks(IKV? kv = null) => throw new NotImplementedException();
    public static Task<AreaPack?> LoadAreaPack(string id, IKV? kv = null) => throw new NotImplementedException();
    public static Task<T?> LoadAreaPackItem<T>(string id, string name, IKV? kv = null, TraceOptions? trace = null) => throw new NotImplementedException();
    public static Task<bool> DeleteAreaPack(string id, IKV? kv = null) => throw new NotImplementedException();
    public static Task<List<AreaPackMeta>> FindAreaPacks(LatLon centre, double extent, IKV? kv = null) => throw new NotImplementedException();
    public static bool AreaPackCovers(AreaPackMeta p, LatLon centre, double extent) => throw new NotImplementedException();
    public static bool AreaPackCovers(LatLon packCentre, double packExtent, LatLon centre, double extent) => throw new NotImplementedException();
    public static Task<CachedResult<T>> CachedFetch<T>(string url, string key, Func<string, RequestOptions, Task<T>> fetcher, CachedFetchOptions? opts = null, CachePolicy defaultPolicy = CachePolicy.CacheFirst) => throw new NotImplementedException();
    public static Task<byte[]> CachedFetchBinary(string url, string key, CachedFetchOptions? opts = null) => throw new NotImplementedException();
    public static Task<T> CachedFetchJson<T>(string url, string key, CachedFetchOptions? opts = null) => throw new NotImplementedException();
}
