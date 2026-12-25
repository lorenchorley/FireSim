// The data plan, the saved areas and the storage report of this device, from Fs.Scenario. One object serves Setup (ISetupData)
// and the Data sets screen (IPhoneStorage). A shell registers it, after Assets.SetNodePublicDir and Cache.SetCacheFolder.
using Fs.Scenario.Data;
using Fs.Solver;
using Build = Fs.Scenario;

namespace Fs.App;

public sealed class LocalData : ISetupData, IPhoneStorage
{
    public async Task<IReadOnlyList<DatasetRecord>> Estimate(ScenarioRequest request, CancellationToken cancel = default)
    {
        var asked = ScenarioBuilder.ToBuild(request);
        return await Task.Run(() => Build.Estimate.EstimateScenarioData(asked, new Build.EstimateOptions { Signal = cancel }), cancel);
    }

    public async Task<SavedArea> DownloadAreaPack(AreaWanted wanted, Action<double, string> onProgress, CancellationToken cancel = default)
    {
        var made = await Task.Run(() => Build.AreaPacks.DownloadAreaPack(
            new Build.AreaPackRequest { Name = wanted.Name, Centre = wanted.Centre, Extent = wanted.Extent, DemoSiteId = wanted.DemoSiteId },
            p => onProgress(p.Fraction, p.Message), cancel), cancel);
        return new SavedArea(made.Meta.Name, made.Meta.Bytes, made.Warnings.Count);
    }

    async Task<StorageView> ISetupData.Report()
    {
        var r = await Read();
        return new StorageView
        {
            BundledAvailable = r.Bundled.Available,
            BundledBytes = r.Bundled.TotalBytes,
            Caches = [.. r.Caches.Select(c => new StoredGroup(Wire<StorageKind>.Name(c.Kind), c.Title, c.Bytes))],
            CacheBytes = r.CacheBytes,
            Packs = [.. r.Packs.Select(p => new StoredArea(p.Id, p.Name, p.ExtentM, p.CreatedAt, p.Bytes))],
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
            new BundledReport(r.Bundled.Available, r.Bundled.TotalBytes, r.Bundled.ReplaysBytes, [.. r.Bundled.Sites.Select(s => new BundledSiteReport(s.Id, s.Name, s.Bytes, s.CapturedOn))]),
            [.. r.Caches.Select(c => new CacheReport(Wire<StorageKind>.Name(c.Kind), c.Title, c.What, c.Bytes, c.Entries, c.Oldest, c.Newest, [.. c.Places.Select(p => new PlaceBytes(p.Label, p.Bytes))]))],
            r.CacheBytes,
            [.. r.Packs.Select(p => new PackReport(p.Id, p.Name, p.Bytes, p.CreatedAt, p.Items.Count, p.ExtentM, p.Centre.Lat, p.Centre.Lon))],
            r.PackBytes,
            r.BrowserEstimate is { } b ? (b.UsageBytes, b.QuotaBytes) : null,
            [.. r.Warnings], [.. r.Notes]);
    }

    public Task<bool> DeleteAreaPack(string id) => Task.Run(() => Storage.RemoveAreaPack(id));

    async Task<double> ISetupData.ClearCache(string kind) => (await Clear(kind)).Bytes;

    async Task<(double Removed, double Bytes)> IPhoneStorage.ClearCache(string kind) => await Clear(kind);

    private static Task<StorageReport> Read() => Task.Run(() => Storage.StorageReport());

    private static Task<(int Removed, double Bytes)> Clear(string kind)
    {
        var asked = Wire<StorageKind>.Parse(kind);
        return Task.Run(() => Storage.ClearCacheKind(asked));
    }
}
