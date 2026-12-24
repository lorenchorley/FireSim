// What the Setup screen reads from the scenario builder and the device storage (src/scenario/estimate.ts,
// src/scenario/areaPack.ts and src/data/storage.ts). The library that does it is not referenced by Fs.App: a shell
// registers an implementation. Without one, Setup says the data plan is not available and shows no storage rows.
namespace Fs.App;

public interface ISetupData
{
    /// <summary>The data sets a run of this request would read, before anything is downloaded.</summary>
    Task<IReadOnlyList<DatasetRecord>> Estimate(ScenarioRequest request, CancellationToken cancel = default);

    /// <summary>Download an area for offline use; <paramref name="onProgress"/> gets a fraction (0 to 1) and a message.</summary>
    Task<SavedArea> DownloadAreaPack(AreaWanted wanted, Action<double, string> onProgress, CancellationToken cancel = default);

    Task<StorageView> Report();

    /// <summary>False: it was already gone. Throws when the device refused to remove it.</summary>
    Task<bool> DeleteAreaPack(string id);

    /// <summary>Remove one kind of stored copy; returns the bytes freed.</summary>
    Task<double> ClearCache(string kind);
}

public sealed record AreaWanted(string Name, LatLon Centre, double Extent, string? DemoSiteId = null);

public sealed record SavedArea(string Name, double Bytes, int Warnings);

/// <summary>One kind of stored copy.</summary>
public sealed record StoredGroup(string Kind, string Title, double Bytes);

public sealed record StoredArea(string Id, string Name, double ExtentM, double CreatedAt, double Bytes);

/// <summary>The part of the storage report that Setup shows.</summary>
public sealed record StorageView
{
    public bool BundledAvailable { get; init; }
    public double BundledBytes { get; init; }
    public IReadOnlyList<StoredGroup> Caches { get; init; } = [];
    public double CacheBytes { get; init; }
    public IReadOnlyList<StoredArea> Packs { get; init; } = [];
    public double PackBytes { get; init; }
    public double OnDeviceBytes { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
