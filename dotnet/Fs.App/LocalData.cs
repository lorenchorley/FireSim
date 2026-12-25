// The data plan and the storage of the device as the screens read them: Fs.Scenario behind ISetupData (Setup) and
// IPhoneStorage (Data sets). Both screens read the same store. Downloads happen only in DownloadAreaPack.
using Fs.Scenario.Data;
using Fs.Solver;
using Build = Fs.Scenario;

namespace Fs.App;

/// <param name="kv">The store; null: the application's own (Cache.SetCacheFolder).</param>
public sealed class LocalData(IKV? kv = null) : ISetupData, IPhoneStorage
{
    public async Task<IReadOnlyList<DatasetRecord>> Estimate(ScenarioRequest request, CancellationToken cancel = default)
    {
        var asked = ScenarioBuilder.ToBuild(request);
        return await Task.Run(() => Build.Estimate.EstimateScenarioData(asked, new Build.EstimateOptions { Kv = kv, Signal = cancel }), cancel);
    }

    public async Task<SavedArea> DownloadAreaPack(AreaWanted wanted, Action<double, string> onProgress, CancellationToken cancel = default)
    {
        var asked = new Build.AreaPackRequest { Name = wanted.Name, Centre = wanted.Centre, Extent = wanted.Extent, DemoSiteId = wanted.DemoSiteId, Kv = kv };
        var saved = await Task.Run(() => Build.AreaPacks.DownloadAreaPack(asked, p => onProgress(p.Fraction, p.Message), cancel), cancel);
        return new SavedArea(saved.Meta.Name, saved.Meta.Bytes, saved.Warnings.Count);
    }

    /// <summary>False: it was already gone.</summary>
    public Task<bool> DeleteAreaPack(string id) => Task.Run(() => Storage.RemoveAreaPack(id, kv));

    async Task<StorageView> ISetupData.Report()
    {
        var r = await Read();
        return new StorageView
        {
            BundledAvailable = r.Bundled.Available,
            BundledBytes = r.Bundled.TotalBytes,
            Caches = r.Caches.Select(g => new StoredGroup(Wire<StorageKind>.Name(g.Kind), g.Title, g.Bytes)).ToList(),
            CacheBytes = r.CacheBytes,
            Packs = r.Packs.Select(p => new StoredArea(p.Id, p.Name, p.ExtentM, p.CreatedAt, p.Bytes)).ToList(),
            PackBytes = r.PackBytes,
            OnDeviceBytes = r.OnDeviceBytes,
            Warnings = r.Warnings,
        };
    }

    async Task<PhoneStorage> IPhoneStorage.Report()
    {
        var r = await Read();
        return new PhoneStorage(
            r.OnDeviceBytes,
            new BundledReport(r.Bundled.Available, r.Bundled.TotalBytes, r.Bundled.ReplaysBytes,
                r.Bundled.Sites.Select(s => new BundledSiteReport(s.Id, s.Name, s.Bytes, s.CapturedOn)).ToArray()),
            r.Caches.Select(g => new CacheReport(Wire<StorageKind>.Name(g.Kind), g.Title, g.What, g.Bytes, g.Entries, g.Oldest, g.Newest,
                g.Places.Select(p => new PlaceBytes(p.Label, p.Bytes)).ToArray())).ToArray(),
            r.CacheBytes,
            r.Packs.Select(p => new PackReport(p.Id, p.Name, p.Bytes, p.CreatedAt, p.Items.Count, p.ExtentM, p.Centre.Lat, p.Centre.Lon)).ToArray(),
            r.PackBytes,
            r.BrowserEstimate is { } b ? (b.UsageBytes, b.QuotaBytes) : null,
            [.. r.Warnings],
            [.. r.Notes]);
    }

    async Task<double> ISetupData.ClearCache(string kind) => (await Clear(kind)).Bytes;

    async Task<(double Removed, double Bytes)> IPhoneStorage.ClearCache(string kind) => await Clear(kind);

    private Task<StorageReport> Read() => Task.Run(() => Storage.StorageReport(new StorageReportOptions { Kv = kv }));

    private Task<(int Removed, double Bytes)> Clear(string kind) => Task.Run(() => Storage.ClearCacheKind(Wire<StorageKind>.Parse(kind), kv));
}
