// src/data/cache.ts: the offline key/value store (memory, or files in a folder the application gives), area packs and read-through fetch.
using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    /// <summary>Bytes of the response body when it was downloaded.</summary>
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

    private const string PackMetaPrefix = "pack/meta/";
    private static string PackItemPrefix(string id) => $"pack/item/{id}/";

    private static readonly Lock gate = new();
    private static IKV? defaultKv;
    private static string? folder;

    private static double UtcNowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // ── Values ──────────────────────────────────────────────────────────────

    private static double? Number(object? v) => v switch
    {
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        uint u => u,
        ulong u => u,
        short s => s,
        ushort s => s,
        byte b => b,
        sbyte b => b,
        JsonElement { ValueKind: JsonValueKind.Number } e => e.GetDouble(),
        _ => null,
    };

    private static object? Member(object record, string name)
    {
        switch (record)
        {
            case JsonElement e:
                if (e.ValueKind != JsonValueKind.Object) return null;
                foreach (var p in e.EnumerateObject())
                    if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value;
                return null;
            case IDictionary d:
                return d.Contains(name) ? d[name] : null;
            default:
                return record.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetValue(record);
        }
    }

    private static bool IsRecord(object? v) => v is not (null or string or Array) && !v.GetType().IsPrimitive;

    /// <summary>When an entry was stored, if it says (<c>t</c> of a fetch record, <c>createdAt</c> of an area pack).</summary>
    public static double? StoredAt(object? v)
    {
        if (!IsRecord(v)) return null;
        if (Number(Member(v!, "t")) is double t && double.IsFinite(t)) return t;
        if (Number(Member(v!, "createdAt")) is double c && double.IsFinite(c)) return c;
        return null;
    }

    /// <summary>Rough stored size of a value. A shared or cyclic reference is counted once.</summary>
    public static double ApproxBytes(object? v) => ApproxBytes(v, new HashSet<object>(ReferenceEqualityComparer.Instance));

    private static double ApproxBytes(object? v, HashSet<object> seen)
    {
        switch (v)
        {
            case null: return 8;
            case string s: return s.Length * 2;
            case JsonElement e: return ApproxJson(e);
            case Enum e: return e.ToString().Length * 2;
            case Delegate: return 8;
        }
        var type = v.GetType();
        if (type.IsPrimitive || v is decimal) return 8;
        if (!type.IsValueType && !seen.Add(v)) return 8;
        if (v is Array a && type.GetElementType() is { IsPrimitive: true }) return Buffer.ByteLength(a);
        double n = 16;
        if (v is IDictionary d)
        {
            foreach (var x in d.Values) n += ApproxBytes(x, seen);
        }
        else if (v is IEnumerable list)
        {
            foreach (var x in list) n += ApproxBytes(x, seen);
        }
        else
        {
            // A null member is an absent key of the TypeScript, unless it is one that JSON writes as null.
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0 || !p.CanRead) continue;
                var x = p.GetValue(v);
                if (x != null || p.IsDefined(typeof(WireNullAttribute))) n += ApproxBytes(x, seen);
            }
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var x = f.GetValue(v);
                if (x != null || f.IsDefined(typeof(WireNullAttribute))) n += ApproxBytes(x, seen);
            }
        }
        return n;
    }

    private static double ApproxJson(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.String: return e.GetString()!.Length * 2;
            case JsonValueKind.Object:
                double o = 16;
                foreach (var p in e.EnumerateObject()) o += ApproxJson(p.Value);
                return o;
            case JsonValueKind.Array:
                double a = 16;
                foreach (var x in e.EnumerateArray()) a += ApproxJson(x);
                return a;
            default: return 8;
        }
    }

    /// <summary>Bytes a cache entry occupies: a fetch record that knows the size of its body (<c>n</c>) counts that plus a small overhead.</summary>
    public static double StoredBytes(object? v)
    {
        if (IsRecord(v) && Number(Member(v!, "n")) is double n && double.IsFinite(n) && Number(Member(v!, "t")) != null)
        {
            string? url = Member(v!, "url") switch
            {
                string s => s,
                JsonElement { ValueKind: JsonValueKind.String } e => e.GetString(),
                _ => null,
            };
            return n + 64 + (url?.Length ?? 0);
        }
        return ApproxBytes(v);
    }

    // ── Serialisation (the structured clone of IndexedDB) ───────────────────

    private sealed class TypedArrayConverter<TElement> : JsonConverter<TElement[]> where TElement : unmanaged
    {
        public override TElement[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            MemoryMarshal.Cast<byte, TElement>(reader.GetBytesFromBase64()).ToArray();

        public override void Write(Utf8JsonWriter writer, TElement[] value, JsonSerializerOptions options) =>
            writer.WriteBase64StringValue(MemoryMarshal.AsBytes(value.AsSpan()));
    }

    private static readonly JsonSerializerOptions valueOptions = new()
    {
        IncludeFields = true,
        MaxDepth = 512,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        // IndexedDB keeps cycles; here the reference that closes one is written as null.
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        Converters =
        {
            new TypedArrayConverter<float>(), new TypedArrayConverter<double>(), new TypedArrayConverter<int>(), new TypedArrayConverter<uint>(),
            new TypedArrayConverter<short>(), new TypedArrayConverter<ushort>(), new TypedArrayConverter<sbyte>(),
        },
    };

    private sealed record Entry(string Kind, byte[] Data, double Bytes, double? T);

    private static readonly (string Kind, Type Type)[] arrayKinds =
    [
        ("u8", typeof(byte[])), ("i8", typeof(sbyte[])), ("i16", typeof(short[])), ("u16", typeof(ushort[])),
        ("i32", typeof(int[])), ("u32", typeof(uint[])), ("f32", typeof(float[])), ("f64", typeof(double[])),
    ];

    private static Entry Encode(object value)
    {
        var type = value.GetType();
        foreach (var (kind, t) in arrayKinds)
        {
            // Exact type: "is byte[]" would also take an sbyte[].
            if (type != t) continue;
            var a = (Array)value;
            var bytes = new byte[Buffer.ByteLength(a)];
            Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
            return new Entry(kind, bytes, bytes.Length, null);
        }
        return new Entry("json", JsonSerializer.SerializeToUtf8Bytes(value, type, valueOptions), StoredBytes(value), StoredAt(value));
    }

    private static T? Decode<T>(Entry e)
    {
        var wanted = typeof(T);
        if (e.Kind == "json")
        {
            if (wanted == typeof(object))
            {
                using var doc = JsonDocument.Parse(e.Data, new JsonDocumentOptions { MaxDepth = 512 });
                return (T)(object)doc.RootElement.Clone();
            }
            return JsonSerializer.Deserialize<T>(e.Data, valueOptions);
        }
        // Typed array: the stored type for object, else the bytes read as the type asked for (an ArrayBuffer view).
        if (wanted == typeof(object)) wanted = Array.Find(arrayKinds, k => k.Kind == e.Kind).Type;
        if (!wanted.IsArray || !wanted.GetElementType()!.IsPrimitive)
            throw new InvalidCastException($"A stored {e.Kind} array cannot be read as {typeof(T).Name}");
        var element = wanted.GetElementType()!;
        var array = Array.CreateInstance(element, e.Data.Length / Buffer.ByteLength(Array.CreateInstance(element, 1)));
        Buffer.BlockCopy(e.Data, 0, array, 0, Buffer.ByteLength(array));
        return (T)(object)array;
    }

    // ── Stores ──────────────────────────────────────────────────────────────

    private sealed class MemoryKV : IKV
    {
        private readonly Dictionary<string, Entry> map = new(StringComparer.Ordinal);
        private readonly Lock sync = new();

        public Task<T?> Get<T>(string key)
        {
            Entry? e;
            lock (sync) map.TryGetValue(key, out e);
            return Task.FromResult(e == null ? default : Decode<T>(e));
        }

        public Task Put(string key, object value)
        {
            var e = Encode(value);
            lock (sync) map[key] = e;
            return Task.CompletedTask;
        }

        public Task Del(string key)
        {
            lock (sync) map.Remove(key);
            return Task.CompletedTask;
        }

        public Task<List<string>> Keys(string prefix = "")
        {
            lock (sync) return Task.FromResult(map.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList());
        }

        public Task<List<KVSize>?> Sizes(string prefix = "")
        {
            lock (sync)
                return Task.FromResult<List<KVSize>?>(map
                    .Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal))
                    .OrderBy(p => p.Key, StringComparer.Ordinal)
                    .Select(p => new KVSize(p.Key, p.Value.Bytes, p.Value.T))
                    .ToList());
        }
    }

    // One file per key, named by the SHA-256 of the key (a key never becomes a path). The first line is a JSON header.
    private sealed class FileKV(string directory) : IKV
    {
        private sealed record Header(string Key, string Kind, double Bytes, double? T);

        private readonly Lock sync = new();
        private IKV? fallback;
        private bool opened;

        private IKV? Fallback()
        {
            lock (sync)
            {
                if (!opened)
                {
                    opened = true;
                    try
                    {
                        Directory.CreateDirectory(directory);
                    }
                    catch (Exception e)
                    {
                        Console.Error.WriteLine($"[cache] the cache folder cannot be used, using memory cache: {e.Message}");
                        fallback = new MemoryKV();
                    }
                }
                return fallback;
            }
        }

        private string FileOf(string key) => Path.Combine(directory, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".kv");

        private static FileStream OpenRead(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

        private static Header? ReadHeader(Stream s)
        {
            using var line = new MemoryStream();
            for (int b = s.ReadByte(); b != '\n'; b = s.ReadByte())
            {
                if (b < 0) return null;
                line.WriteByte(unchecked((byte)b));
            }
            try
            {
                return JsonSerializer.Deserialize<Header>(line.ToArray(), valueOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public Task<T?> Get<T>(string key)
        {
            if (Fallback() is { } memory) return memory.Get<T>(key);
            return Task.Run(() =>
            {
                Entry e;
                lock (sync)
                {
                    string path = FileOf(key);
                    if (!File.Exists(path)) return default;
                    using var s = OpenRead(path);
                    var h = ReadHeader(s);
                    if (h == null || h.Key != key) return default;
                    var data = new byte[s.Length - s.Position];
                    s.ReadExactly(data);
                    e = new Entry(h.Kind, data, h.Bytes, h.T);
                }
                return Decode<T>(e);
            });
        }

        public Task Put(string key, object value)
        {
            if (Fallback() is { } memory) return memory.Put(key, value);
            var e = Encode(value);
            return Task.Run(() =>
            {
                lock (sync)
                {
                    string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        using (var s = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                        {
                            JsonSerializer.Serialize(s, new Header(key, e.Kind, e.Bytes, e.T), valueOptions);
                            s.WriteByte((byte)'\n');
                            s.Write(e.Data);
                        }
                        File.Move(temporary, FileOf(key), overwrite: true);
                    }
                    finally
                    {
                        File.Delete(temporary); // no effect once moved
                    }
                }
            });
        }

        public Task Del(string key)
        {
            if (Fallback() is { } memory) return memory.Del(key);
            return Task.Run(() =>
            {
                lock (sync) File.Delete(FileOf(key));
            });
        }

        private List<Header> Headers(string prefix)
        {
            var found = new List<Header>();
            lock (sync)
            {
                foreach (string path in Directory.EnumerateFiles(directory, "*.kv"))
                {
                    try
                    {
                        using var s = OpenRead(path);
                        var h = ReadHeader(s);
                        if (h != null && h.Key.StartsWith(prefix, StringComparison.Ordinal)) found.Add(h);
                    }
                    catch (IOException)
                    {
                        // removed or replaced by another program meanwhile
                    }
                }
            }
            found.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return found;
        }

        public Task<List<string>> Keys(string prefix = "") =>
            Fallback() is { } memory ? memory.Keys(prefix) : Task.Run(() => Headers(prefix).Select(h => h.Key).ToList());

        public Task<List<KVSize>?> Sizes(string prefix = "") =>
            Fallback() is { } memory ? memory.Sizes(prefix) : Task.Run<List<KVSize>?>(() => Headers(prefix).Select(h => new KVSize(h.Key, h.Bytes, h.T)).ToList());
    }

    /// <summary>The shared cache: files in the folder given by <see cref="SetCacheFolder"/>, memory when none was given.</summary>
    public static IKV OpenCache()
    {
        lock (gate) return defaultKv ??= folder != null ? CreateFileKV(folder) : CreateMemoryKV();
    }

    public static void SetDefaultCache(IKV? kv)
    {
        lock (gate) defaultKv = kv;
    }

    /// <summary>The application gives the folder of the shared cache (in the place of IndexedDB).</summary>
    public static void SetCacheFolder(string? folder)
    {
        lock (gate)
        {
            Cache.folder = folder;
            defaultKv = null;
        }
    }

    public static IKV CreateMemoryKV() => new MemoryKV();

    /// <summary>In the place of <c>createIndexedDbKV</c>. A folder that cannot be used degrades to memory and says so once.</summary>
    public static IKV CreateFileKV(string folder) => new FileKV(folder);

    public static async Task<int> ClearCache(string prefix, IKV? kv = null)
    {
        kv ??= OpenCache();
        var keys = await kv.Keys(prefix).ConfigureAwait(false);
        foreach (string k in keys) await kv.Del(k).ConfigureAwait(false);
        return keys.Count;
    }

    // ── Area packs ──────────────────────────────────────────────────────────

    /// <summary>Stores an area pack in the place of any pack with the same id.</summary>
    public static async Task<AreaPackMeta> SaveAreaPack(AreaPack pack, IKV? kv = null)
    {
        kv ??= OpenCache();
        if (string.IsNullOrEmpty(pack.Id) || pack.Id.Contains('/')) throw new ArgumentException($"Invalid area pack id '{pack.Id}'");
        await DeleteAreaPack(pack.Id, kv).ConfigureAwait(false);
        var names = pack.Items.Keys.Order(StringComparer.Ordinal).ToArray();
        double bytes = 0;
        var itemBytes = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (string name in names)
        {
            var v = pack.Items[name];
            double b = ApproxBytes(v);
            itemBytes[name] = b;
            bytes += b;
            await kv.Put(PackItemPrefix(pack.Id) + name, v).ConfigureAwait(false);
        }
        var meta = new AreaPackMeta
        {
            Id = pack.Id,
            Name = pack.Name,
            Centre = new LatLon { Lat = pack.Centre.Lat, Lon = pack.Centre.Lon },
            Extent = pack.Extent,
            CreatedAt = pack.CreatedAt,
            ItemNames = names,
            Bytes = bytes,
            ItemBytes = itemBytes,
        };
        // Written last: a pack is seen only when all its items are stored.
        await kv.Put(PackMetaPrefix + pack.Id, meta).ConfigureAwait(false);
        return meta;
    }

    /// <summary>All stored packs, newest first.</summary>
    public static async Task<List<AreaPackMeta>> ListAreaPacks(IKV? kv = null)
    {
        kv ??= OpenCache();
        var found = new List<AreaPackMeta>();
        foreach (string k in await kv.Keys(PackMetaPrefix).ConfigureAwait(false))
        {
            var m = await kv.Get<AreaPackMeta>(k).ConfigureAwait(false);
            if (m != null) found.Add(m);
        }
        return found.OrderByDescending(m => m.CreatedAt).ToList();
    }

    /// <summary>A pack with all its items; null when it does not exist or is not complete.</summary>
    public static async Task<AreaPack?> LoadAreaPack(string id, IKV? kv = null)
    {
        kv ??= OpenCache();
        var meta = await kv.Get<AreaPackMeta>(PackMetaPrefix + id).ConfigureAwait(false);
        if (meta == null) return null;
        var items = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (string name in meta.ItemNames)
        {
            var v = await kv.Get<object>(PackItemPrefix(id) + name).ConfigureAwait(false);
            if (v == null) return null;
            items[name] = v;
        }
        return new AreaPack { Id = meta.Id, Name = meta.Name, Centre = meta.Centre, Extent = meta.Extent, CreatedAt = meta.CreatedAt, Items = items };
    }

    public static async Task<T?> LoadAreaPackItem<T>(string id, string name, IKV? kv = null, TraceOptions? trace = null)
    {
        kv ??= OpenCache();
        double t0 = trace?.Ledger?.Now() ?? 0;
        var v = await kv.Get<T>(PackItemPrefix(id) + name).ConfigureAwait(false);
        if (trace?.Ledger != null && v != null)
        {
            var ep = Ledger.EndpointOf($"pack://area-pack/{id}/{name}");
            AreaPackMeta? meta = null;
            try
            {
                meta = await kv.Get<AreaPackMeta>(PackMetaPrefix + id).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // the size is then measured
            }
            double bytes = meta?.ItemBytes != null && meta.ItemBytes.TryGetValue(name, out double b) ? b : ApproxBytes(v);
            Ledger.TraceRead(trace, LedgerSource.Pack, new LedgerWhere { Host = "area-pack", Path = ep.Path }, bytes,
                new TraceReadExtra { At = t0, DurationMs = trace.Ledger.Now() - t0, CachedAt = meta is { CreatedAt: not 0 } ? meta.CreatedAt : null });
        }
        return v;
    }

    /// <summary>true when the pack existed.</summary>
    public static async Task<bool> DeleteAreaPack(string id, IKV? kv = null)
    {
        kv ??= OpenCache();
        bool existed = await kv.Get<object>(PackMetaPrefix + id).ConfigureAwait(false) != null;
        await kv.Del(PackMetaPrefix + id).ConfigureAwait(false); // hidden first
        foreach (string k in await kv.Keys(PackItemPrefix(id)).ConfigureAwait(false)) await kv.Del(k).ConfigureAwait(false);
        return existed;
    }

    /// <summary>Packs whose square contains the square of side <paramref name="extent"/> at <paramref name="centre"/>, smallest first.</summary>
    public static async Task<List<AreaPackMeta>> FindAreaPacks(LatLon centre, double extent, IKV? kv = null)
    {
        var packs = await ListAreaPacks(kv).ConfigureAwait(false);
        return packs.Where(p => AreaPackCovers(p, centre, extent)).OrderBy(p => p.Extent).ToList();
    }

    public static bool AreaPackCovers(AreaPackMeta p, LatLon centre, double extent) => AreaPackCovers(p.Centre, p.Extent, centre, extent);

    public static bool AreaPackCovers(LatLon packCentre, double packExtent, LatLon centre, double extent)
    {
        const double ky = 111195;
        double kx = ky * FsMath.Cos((packCentre.Lat * Math.PI) / 180);
        double dx = Math.Abs((centre.Lon - packCentre.Lon) * kx);
        double dy = Math.Abs((centre.Lat - packCentre.Lat) * ky);
        double slack = packExtent / 2 - extent / 2;
        return dx <= slack + 1e-6 && dy <= slack + 1e-6;
    }

    // ── Read-through fetch ──────────────────────────────────────────────────

    /// <summary>Cached GET. The tag and ledger of the options record a stored copy that is used and, through HTTP, a download.</summary>
    public static async Task<CachedResult<T>> CachedFetch<T>(string url, string key, Func<string, RequestOptions, Task<T>> fetcher, CachedFetchOptions? opts = null, CachePolicy defaultPolicy = CachePolicy.CacheFirst)
    {
        var req = opts ?? new CachedFetchOptions();
        var policy = req.Policy ?? defaultPolicy;
        double maxAgeMs = req.MaxAgeMs ?? double.PositiveInfinity;
        var kv = req.Kv ?? OpenCache();
        double t0 = req.Ledger?.Now() ?? 0;
        CacheRecord<T>? cached = null;
        try
        {
            cached = await kv.Get<CacheRecord<T>>(key).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // an entry that cannot be read is no entry
        }

        CachedResult<T> Hit(CacheOrigin from)
        {
            if (req.Ledger != null)
            {
                var ep = Ledger.EndpointOf(string.IsNullOrEmpty(cached!.Url) ? url : cached.Url);
                double size = cached.N ?? ApproxBytes(cached.V);
                req.Ledger.Record(new LedgerInput
                {
                    Tag = req.Tag ?? "other", Host = ep.Host, Path = ep.Path, Source = from == CacheOrigin.Cache ? LedgerSource.Cache : LedgerSource.Stale,
                    Bytes = size, BodyBytes = size, CachedAt = cached.T, At = t0, DurationMs = req.Ledger.Now() - t0, Note = req.Note,
                });
            }
            return new CachedResult<T> { Data = cached!.V, From = from, FetchedAt = cached.T };
        }

        if (cached != null && policy == CachePolicy.CacheFirst && UtcNowMs() - cached.T <= maxAgeMs) return Hit(CacheOrigin.Cache);

        double? bodyBytes = null;
        var userOnResponse = req.OnResponse;
        var fetchOptions = req.CopyRequest();
        fetchOptions.OnResponse = info =>
        {
            bodyBytes = info.BodyBytes;
            userOnResponse?.Invoke(info);
        };
        try
        {
            var data = await fetcher(url, fetchOptions).ConfigureAwait(false);
            double t = UtcNowMs();
            // A failed cache write must not fail the request.
            bool written = true;
            try
            {
                await kv.Put(key, new CacheRecord<T> { T = t, Url = url, V = data, N = bodyBytes }).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                written = false;
                Console.Error.WriteLine($"[cache] write failed {key}: {e.Message}");
            }
            if (written && req.Ledger != null) req.Ledger.Stored(req.Tag ?? "other", bodyBytes ?? 0);
            return new CachedResult<T> { Data = data, From = CacheOrigin.Network, FetchedAt = t };
        }
        catch (Exception e) when (cached != null && e is not (HttpError { Kind: HttpErrorKind.Aborted } or OperationCanceledException))
        {
            return Hit(CacheOrigin.Stale);
        }
    }

    public static async Task<byte[]> CachedFetchBinary(string url, string key, CachedFetchOptions? opts = null) =>
        (await CachedFetch<byte[]>(url, key, Http.FetchBinary, opts, CachePolicy.CacheFirst).ConfigureAwait(false)).Data;

    public static async Task<T> CachedFetchJson<T>(string url, string key, CachedFetchOptions? opts = null) =>
        (await CachedFetch<T>(url, key, Http.FetchJson<T>, opts, CachePolicy.NetworkFirst).ConfigureAwait(false)).Data;
}
