// src/scenario/context.test.ts: the order of the places loader (bundled site, area pack, stored copy, live, older data, none), the
// warnings, cancellation, the area packs and the build. The live NSW services are the recorded Blackheath answers (Data/NswKit.cs).
// Not carried: the warm load time, structuredClone and the texts of Settings > About (the screens are not part of this project).
using System.Diagnostics;
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class ContextTests
{
    private const double BhExtent = 3000;
    private const double DayMs = 86_400_000;
    private static readonly double Now = ScenarioKit.Utc(2026, 9, 29, 3);

    private static LatLon Kat => ScenarioKit.Katoomba;
    private static LatLon Far => new() { Lat = -34.9, Lon = 149.9 };
    private static LatLon Blackheath => FakeNsw.Centre;
    private static double[] BhBox => NswContext.ContextQueryBBox(Blackheath, BhExtent);
    private static string BhKey => NswContext.ContextCacheKey(BhBox);

    [ClassInitialize]
    public static void PublicFolder(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    [TestCleanup]
    public void Reset()
    {
        Http.ResetHttpConfig();
        Data.Cache.SetDefaultCache(null);
    }

    // The false NSW services and a new memory store; every other URL fails like a network error.
    private static (IKV Kv, FakeNsw Nsw) Net(FakeNsw? server = null)
    {
        var nsw = server ?? new FakeNsw();
        IKV kv = Data.Cache.CreateMemoryKV();
        Data.Cache.SetDefaultCache(kv);
        Http.SetHttpConfig(c =>
        {
            c.Handler = nsw.Handler;
            c.Platform = HttpPlatform.Native;
            c.RetryDelayMs = 1;
        });
        return (kv, nsw);
    }

    private static Dictionary<ContextQueryId, int> Every(int failure) => NswContextCore.ContextQueryIds.ToDictionary(id => id, _ => failure);

    private static FakeNsw Down(int status = 503) => new() { Always = Every(status) };

    private static FakeNsw OneLayer(int failure) => new() { Always = new() { [ContextQueryId.Zones] = failure } };

    // A context file of the Blackheath box; the id tells which source a result came from.
    private static JsonElement BlackheathFile(string id)
    {
        using JsonDocument doc = JsonDocument.Parse(FakeNsw.Json(NswContextCore.BuildContextFile(id, BhBox, "2026-09-20", FakeNsw.Features())));
        return doc.RootElement.Clone();
    }

    private static ContextRequest Req(IKV? kv, LatLon? centre = null, double extent = BhExtent, bool online = true, double? now = null,
        string? demoSiteId = null, double? liveTimeoutMs = null, CancellationToken signal = default) =>
        new() { Centre = centre ?? Blackheath, Extent = extent, Online = online, Now = now ?? Now, Kv = kv, DemoSiteId = demoSiteId, LiveTimeoutMs = liveTimeoutMs, Signal = signal };

    private static Task<AreaPackMeta> Pack(IKV kv, string id, LatLon centre, double extent, string item, object value) =>
        Data.Cache.SaveAreaPack(new AreaPack { Id = id, Name = id, Centre = centre, Extent = extent, CreatedAt = Now, Items = new() { [item] = value } }, kv);

    private static Task Stored(IKV kv, double t, string id, string? key = null) => kv.Put(key ?? BhKey, new { t, file = BlackheathFile(id) });

    private static double Homes(ContextResult r) => r.Context!.Homes.Length / 2;

    /// What:  the bundled places of a demo site with no signal.
    /// Why:   the demo would need the network.
    /// ELI18: The demo sites carry their own roads and houses.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_ADemoSiteOffline_ReadsTheBundleWithoutTheNetwork()
    {
        // Arrange
        var (kv, nsw) = Net();

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, Kat, 9000, online: false, demoSiteId: "katoomba"));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Bundled, r.Origin);
        Assert.IsEmpty(r.Warnings);
        Assert.AreEqual(ContextOrigin.Bundled, r.Context!.Origin);
        Assert.IsGreaterThan(1500, r.Context.Roads.Length);
        Assert.IsGreaterThan(5000, Homes(r));
        Assert.IsTrue(Context.IsContextFile(r.File));
        Assert.IsEmpty(nsw.Calls);
    }

    /// What:  every demo site, with and without a signal.
    /// Why:   a site would ask the network for data it carries.
    /// ELI18: All demo sites work from their own files.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [TestCategory("Places")]
    public async Task LoadContext_EveryDemoSite_IsServedFromItsBundle(bool online)
    {
        // Arrange
        var (kv, nsw) = Net();

        // Act
        List<(string Id, ContextResult R)> all = [];
        foreach (DemoSite s in DemoSites.All) all.Add((s.Id, await Context.LoadContext(Req(kv, s.Centre, 9000, online, demoSiteId: s.Id))));

        // Assert
        foreach (var (id, r) in all)
        {
            Assert.AreEqual((ContextOrigin?)ContextOrigin.Bundled, r.Origin, id);
            Assert.IsNotEmpty(r.Context!.Roads, id);
            Assert.IsEmpty(r.Warnings, id);
        }
        Assert.IsEmpty(nsw.Calls);
    }

    /// What:  a demo site that also has an area pack.
    /// Why:   an old saved copy would replace the bundled data.
    /// ELI18: The data carried with the app comes first.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithABundleAndAPack_PrefersTheBundle()
    {
        // Arrange
        var (kv, _) = Net();
        await Pack(kv, "kat", Kat, 9000, Context.ContextPackItem, BlackheathFile("pack"));

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, Kat, 6000));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Bundled, r.Origin);
        Assert.AreEqual("katoomba", r.File!.Id);
    }

    /// What:  the local frame of the places.
    /// Why:   roads and houses would be drawn a kilometre off.
    /// ELI18: The map is measured from the centre of your area, not of the demo site.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_AShiftedCentre_ProjectsAboutTheScenarioOrigin()
    {
        // Arrange
        Net();
        var off = new LatLon { Lat = Kat.Lat + 0.01, Lon = Kat.Lon + 0.01 };

        // Act
        ContextResult a = await Context.LoadContext(Req(null, Kat, online: false));
        ContextResult b = await Context.LoadContext(Req(null, off, online: false));

        // Assert
        Assert.AreEqual((off.Lat, off.Lon), (b.Context!.ProjectionOrigin.Lat, b.Context.ProjectionOrigin.Lon));
        RoadLine ra = a.Context!.Roads.First(r => r.Name == "Megalong Road"), rb = b.Context.Roads.First(r => r.Name == "Megalong Road");
        Assert.IsGreaterThan(800, ra.Xy[0] - rb.Xy[0]);
        Assert.IsGreaterThan(1000, ra.Xy[1] - rb.Xy[1]);
    }

    /// What:  an area pack, a stored copy and a signal all present.
    /// Why:   the saved area would be ignored in the field.
    /// ELI18: A saved area is used before anything else.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithACoveringPack_UsesItBeforeTheStoredCopyAndTheNetwork()
    {
        // Arrange
        var (kv, nsw) = Net();
        await Pack(kv, "bh", Blackheath, 6000, Context.ContextPackItem, BlackheathFile("pack"));
        await Stored(kv, Now, "cache");

        // Act
        ContextResult r = await Context.LoadContext(Req(kv));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.AreaPack, r.Origin);
        Assert.AreEqual(ContextOrigin.AreaPack, r.Context!.Origin);
        Assert.AreEqual("pack", r.File!.Id);
        Assert.IsEmpty(r.Warnings);
        Assert.IsEmpty(nsw.Calls);
    }

    /// What:  packs that cannot serve the area.
    /// Why:   an old or too small pack would give an empty or cut map.
    /// ELI18: A saved area is used only if it has the map and covers your area.
    [TestMethod]
    [DataRow("dem10", 6000.0, BhExtent)]
    [DataRow(Context.ContextPackItem, 3000.0, 6000.0)]
    [TestCategory("Places")]
    public async Task LoadContext_WithAPackThatCannotServe_GoesToTheNetwork(string item, double packExtent, double extent)
    {
        // Arrange
        var (kv, _) = Net();
        await Pack(kv, "old", Blackheath, packExtent, item, BlackheathFile("pack"));

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, extent: extent));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Live, r.Origin);
    }

    /// What:  a stored copy that is seven days old.
    /// Why:   the services would be asked again for no reason.
    /// ELI18: A map from this week is good enough.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithACopyOfSevenDays_UsesItWithoutAsking()
    {
        // Arrange
        var (kv, nsw) = Net();
        await Stored(kv, Now - 7 * DayMs, "cache");

        // Act
        ContextResult r = await Context.LoadContext(Req(kv));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Cache, r.Origin);
        Assert.AreEqual(ContextOrigin.Cache, r.Context!.Origin);
        Assert.AreEqual("cache", r.File!.Id);
        Assert.IsEmpty(r.Warnings);
        Assert.IsEmpty(nsw.Calls);
    }

    /// What:  a stored copy older than seven days with a signal.
    /// Why:   the map would never be refreshed.
    /// ELI18: An old copy is downloaded again and replaced.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithAnOlderCopyOnline_RefreshesAndReplacesIt()
    {
        // Arrange
        var (kv, nsw) = Net();
        await Stored(kv, Now - 7 * DayMs - 1, "cache");

        // Act
        ContextResult r = await Context.LoadContext(Req(kv));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Live, r.Origin);
        Assert.AreEqual("live", r.File!.Id);
        Assert.IsGreaterThan(6, nsw.Calls.Count);
        JsonElement entry = await kv.Get<JsonElement>(BhKey);
        Assert.AreEqual(Now, entry.GetProperty("t").GetDouble());
    }

    /// What:  a live result and the next loads of about the same place.
    /// Why:   the download would be lost, so no offline use.
    /// ELI18: What was downloaded once works later without a signal.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_AfterALiveQuery_ServesTheStoredCopyOffline()
    {
        // Arrange
        var (kv, nsw) = Net();
        ContextResult first = await Context.LoadContext(Req(kv));
        int before = nsw.Calls.Count;

        // Act
        ContextResult second = await Context.LoadContext(Req(kv, online: false, now: Now + 3 * DayMs));
        ContextResult third = await Context.LoadContext(Req(kv, new LatLon { Lat = Blackheath.Lat + 0.0002, Lon = Blackheath.Lon - 0.00003 }, online: false));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Live, first.Origin);
        Assert.AreEqual(ContextOrigin.Live, first.Context!.Origin);
        Assert.HasCount(379, first.Context.Roads);
        Assert.AreEqual(1603, Homes(first));
        Assert.IsEmpty(first.Warnings);
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Cache, second.Origin);
        Assert.HasCount(379, second.Context!.Roads);
        Assert.AreEqual(before, nsw.Calls.Count);
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Cache, third.Origin);
    }

    /// What:  the size stated for the stored copy.
    /// Why:   the storage report would show the memory size, not the stored size.
    /// ELI18: The app says how big the kept copy is on the disk.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_ALiveResult_IsStoredWithTheSizeOfItsText()
    {
        // Arrange
        var (kv, _) = Net();
        ContextResult first = await Context.LoadContext(Req(kv));
        int json = ContextLayersExt.ToJson(first.File!).Length;

        // Act
        List<KVSize>? sizes = await kv.Sizes("context/v1/");
        ContextResult again = await Context.LoadContext(Req(kv, online: false));

        // Assert
        Assert.AreEqual(json + 64, sizes!.Single().Bytes);
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Cache, again.Origin);
        Assert.HasCount(379, again.Context!.Roads);
    }

    /// What:  a stored entry that is not a context file.
    /// Why:   a damaged store would break every build of that place.
    /// ELI18: A broken copy is thrown away and the map is downloaded again.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_AMalformedCopy_IsIgnored()
    {
        // Arrange
        var (kv, _) = Net();
        await kv.Put(BhKey, new { t = Now, file = new { version = 2, roads = Array.Empty<int>() } });

        // Act
        ContextResult r = await Context.LoadContext(Req(kv));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Live, r.Origin);
    }

    /// What:  more than ten stored places.
    /// Why:   the store would grow without limit.
    /// ELI18: Only the ten newest maps are kept.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithTooManyCopies_DropsTheOldest()
    {
        // Arrange
        var (kv, _) = Net();
        for (int i = 0; i < 12; i++) await Stored(kv, Now - (30 - i) * DayMs, $"old{i}", $"context/v1/old-{i:00}");

        // Act
        await Context.LoadContext(Req(kv));

        // Assert
        List<string> keys = await kv.Keys("context/v1/");
        Assert.HasCount(10, keys);
        Assert.Contains(BhKey, keys);
        Assert.DoesNotContain("context/v1/old-00", keys);
        Assert.Contains("context/v1/old-11", keys);
    }

    /// What:  one layer that fails.
    /// Why:   a partial map would be kept as complete.
    /// ELI18: The app uses what it got, says what is missing and does not keep it.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithAFailingLayer_UsesTheRestWithAWarning()
    {
        // Arrange
        var (kv, _) = Net(OneLayer(500));

        // Act
        ContextResult r = await Context.LoadContext(Req(kv));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Live, r.Origin);
        Assert.IsEmpty(r.Context!.Zones);
        Assert.HasCount(379, r.Context.Roads);
        CollectionAssert.AreEqual(new[] { Messages.ContextMissing("residential zones") }, r.Warnings);
        Assert.IsEmpty(await kv.Keys("context/v1/"));
    }

    /// What:  every layer failing with nothing stored.
    /// Why:   a build would fail for a missing map.
    /// ELI18: With no map at all the app says so and goes on.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithEveryLayerFailing_GivesNoContextAndOneWarning()
    {
        // Arrange
        var (kv, _) = Net(Down(Fail.Network));

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, Far));

        // Assert
        Assert.AreEqual((false, false, false), (r.Context != null, r.Origin != null, r.File != null));
        CollectionAssert.AreEqual(new[] { Messages.ContextFailed }, r.Warnings);
    }

    /// What:  the services down near a demo site.
    /// Why:   a usable bundled map would be left unused.
    /// ELI18: A nearby demo map is better than no map.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_ServicesDownNearADemoSite_UsesThePartialBundle()
    {
        // Arrange
        var (kv, _) = Net(Down());

        // Act
        ContextResult r = await Context.LoadContext(Req(kv));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Bundled, r.Origin);
        Assert.AreEqual("grose", r.File!.Id);
        CollectionAssert.AreEqual(new[] { Messages.ContextPartial }, r.Warnings);
    }

    /// What:  an old copy when the services do not answer, with its date in New South Wales.
    /// Why:   the user would not know the map is old, or see the wrong day.
    /// ELI18: An old map is used and the app says from which day it is.
    [TestMethod]
    [DataRow(2026, 8, 20, 3, true, "2026-08-20")]
    [DataRow(2026, 7, 14, 19, true, "2026-07-15")]
    [DataRow(2026, 7, 14, 19, false, "2026-07-15")]
    [TestCategory("Places")]
    public async Task LoadContext_WithOnlyAStaleCopy_SaysItsDate(int y, int m, int d, int h, bool online, string date)
    {
        // Arrange
        var (kv, _) = Net(Down());
        await Stored(kv, ScenarioKit.Utc(y, m, d, h), "cache");

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, online: online));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Cache, r.Origin);
        CollectionAssert.AreEqual(new[] { Messages.ContextStale(date) }, r.Warnings);
    }

    /// What:  one layer slower than the time limit.
    /// Why:   one slow layer would hold the whole build.
    /// ELI18: The app does not wait for a slow layer, and says which one it left out.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithASlowLayer_LeavesItOutAtTheLimit()
    {
        // Arrange
        var (kv, _) = Net(new FakeNsw { SlowMs = new() { [ContextQueryId.Zones] = 60_000 } });

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, Far, liveTimeoutMs: 100));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Live, r.Origin);
        Assert.HasCount(379, r.Context!.Roads);
        Assert.IsEmpty(r.Context.Zones);
        CollectionAssert.AreEqual(new[] { Messages.ContextSlow("residential zones", 0.1) }, r.Warnings);
        Assert.IsEmpty(await kv.Keys("context/v1/"));
    }

    /// What:  services that never answer.
    /// Why:   the build would hang for ever.
    /// ELI18: After the time limit the app gives up and warns.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithServicesThatHang_GivesUpWithAWarning()
    {
        // Arrange
        var (kv, nsw) = Net(new FakeNsw { Hang = true });
        var clock = Stopwatch.StartNew();

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, Far, liveTimeoutMs: 40));

        // Assert
        Assert.IsLessThan(2000, clock.ElapsedMilliseconds);
        Assert.IsNull(r.Context);
        Assert.HasCount(1, r.Warnings);
        StringAssert.Contains(r.Warnings[0], "took longer than");
        Assert.IsNotEmpty(nsw.Calls);
    }

    private sealed class BrokenKv : IKV
    {
        private static Exception Boom() => new InvalidOperationException("the store is unavailable");
        public Task<T?> Get<T>(string key) => Task.FromException<T?>(Boom());
        public Task Put(string key, object value) => Task.FromException(Boom());
        public Task Del(string key) => Task.FromException(Boom());
        public Task<List<string>> Keys(string prefix = "") => Task.FromException<List<string>>(Boom());
    }

    /// What:  a store that fails on every call.
    /// Why:   a broken store on a device would stop every build.
    /// ELI18: The app works even when it cannot keep anything.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_WithABrokenStore_StillAnswers()
    {
        // Arrange
        Net();
        var kv = new BrokenKv();

        // Act
        ContextResult r = await Context.LoadContext(Req(kv));
        ContextResult off = await Context.LoadContext(Req(kv, Far, online: false));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Live, r.Origin);
        Assert.HasCount(379, r.Context!.Roads);
        Assert.IsEmpty(r.Warnings);
        Assert.IsNull(off.Context);
        CollectionAssert.AreEqual(new[] { Messages.ContextOffline }, off.Warnings);
    }

    /// What:  an unknown place with no signal and nothing stored.
    /// Why:   the user would not learn how to get the map for the field.
    /// ELI18: The app says to save the area while you have a signal.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_OfflineWithNothing_NamesTheRemedy()
    {
        // Arrange
        var (kv, nsw) = Net();

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, Far, 6000, online: false));

        // Assert
        Assert.AreEqual((false, false, false), (r.Context != null, r.Origin != null, r.File != null));
        CollectionAssert.AreEqual(new[] { "Roads and homes are not available offline for this place — save an area pack in Setup while you have signal" }, r.Warnings);
        Assert.IsEmpty(nsw.Calls);
    }

    /// What:  an area that overlaps a demo site only in part, offline.
    /// Why:   half a map would pass for a whole one.
    /// ELI18: The app uses the part it has and says it is only a part.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_OfflinePartlyOverADemoSite_UsesThatBundleAndSaysSo()
    {
        // Arrange
        var (kv, _) = Net();
        var east = new LatLon { Lat = Kat.Lat, Lon = Kat.Lon + 0.06 };

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, east, 6000, online: false));
        ContextResult far = await Context.LoadContext(Req(kv, Far, 6000, online: false));

        // Assert
        Assert.AreEqual((ContextOrigin?)ContextOrigin.Bundled, r.Origin);
        Assert.AreEqual("katoomba", r.File!.Id);
        CollectionAssert.AreEqual(new[] { Messages.ContextPartial }, r.Warnings);
        Assert.IsNull(far.Origin);
    }

    /// What:  a cancel before the load starts.
    /// Why:   a cancelled build would still ask the services.
    /// ELI18: A stopped load sends nothing.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_AlreadyCancelled_ThrowsWithoutARequest()
    {
        // Arrange
        var (kv, nsw) = Net();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        Func<Task> act = () => Context.LoadContext(Req(kv, signal: cts.Token));

        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(act);
        Assert.IsEmpty(nsw.Calls);
    }

    /// What:  a cancel while the services are being asked.
    /// Why:   requests would go on after the user left.
    /// ELI18: Stopping the load stops its requests and keeps nothing.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_CancelledDuringTheQuery_StopsTheRequests()
    {
        // Arrange
        var (kv, nsw) = Net(new FakeNsw { LatencyMs = 25 });
        using var cts = new CancellationTokenSource();

        // Act
        Task<ContextResult> load = Context.LoadContext(Req(kv, signal: cts.Token));
        await Task.Delay(40);
        cts.Cancel();

        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => load);
        int after = nsw.Calls.Count;
        await Task.Delay(80);
        Assert.AreEqual(after, nsw.Calls.Count);
        Assert.IsEmpty(await kv.Keys(BhKey));
    }

    private static AreaPackRequest PackRequest(IKV kv, string name, LatLon centre, double now, string? site = null) =>
        new() { Name = name, Centre = centre, Extent = BhExtent, DemoSiteId = site, Weather = false, Now = now, Kv = kv };

    private static async Task<bool> PackHasContext(IKV kv, string id) =>
        Context.IsContextFile(ContextLayersExt.FromJson((await Data.Cache.LoadAreaPackItem<JsonElement>(id, Context.ContextPackItem, kv)).GetRawText()));

    /// What:  an area pack of a demo site.
    /// Why:   the pack would be saved without roads and houses.
    /// ELI18: Saving a demo area keeps its map too.
    [TestMethod]
    [TestCategory("Places")]
    public async Task DownloadAreaPack_ADemoSite_StoresTheBundledContext()
    {
        // Arrange
        var (kv, _) = Net();

        // Act
        AreaPackResult kat = await AreaPacks.DownloadAreaPack(PackRequest(kv, "Katoomba", Kat, Now, "katoomba"));

        // Assert
        Assert.Contains(Context.ContextPackItem, kat.Meta.ItemNames);
        Assert.DoesNotContain("Roads", string.Join(' ', kat.Warnings));
        Assert.IsTrue(await PackHasContext(kv, "katoomba"));
    }

    /// What:  an area pack of an unknown place, used later offline.
    /// Why:   the field crew would find no map without a signal.
    /// ELI18: Save the area at home and the map is there in the bush.
    [TestMethod]
    [TestCategory("Places")]
    public async Task DownloadAreaPack_AnUnknownPlace_WorksOfflineLater()
    {
        // Arrange
        var (kv, nsw) = Net();
        AreaPackResult bh = await AreaPacks.DownloadAreaPack(PackRequest(kv, "Blackheath field pack", Blackheath, Now));
        await kv.Del(BhKey);
        int before = nsw.Calls.Count;

        // Act
        ContextResult r = await Context.LoadContext(Req(kv, extent: BhExtent - 600, online: false, now: Now + 30 * DayMs));

        // Assert
        Assert.Contains(Context.ContextPackItem, bh.Meta.ItemNames);
        Assert.IsGreaterThan(6, before);
        CollectionAssert.Contains((await Data.Cache.ListAreaPacks(kv)).Select(p => p.Id).ToArray(), "blackheath-field-pack");
        Assert.AreEqual((ContextOrigin?)ContextOrigin.AreaPack, r.Origin);
        Assert.AreEqual(ContextOrigin.AreaPack, r.Context!.Origin);
        Assert.HasCount(379, r.Context.Roads);
        Assert.IsEmpty(r.Warnings);
        Assert.AreEqual(before, nsw.Calls.Count);
    }

    /// What:  a refresh of a pack while the services are down.
    /// Why:   a refresh would erase the map the pack had.
    /// ELI18: A failed update keeps the old map.
    [TestMethod]
    [TestCategory("Places")]
    public async Task DownloadAreaPack_RefreshedWithServicesDown_KeepsItsContext()
    {
        // Arrange
        var (kv, _) = Net();
        await AreaPacks.DownloadAreaPack(PackRequest(kv, "Blackheath", Blackheath, Now));
        await kv.Del(BhKey);
        var down = Down();
        Http.SetHttpConfig(c => c.Handler = down.Handler);

        // Act
        AreaPackResult again = await AreaPacks.DownloadAreaPack(PackRequest(kv, "Blackheath", Blackheath, Now + DayMs));

        // Assert
        Assert.Contains(Context.ContextPackItem, again.Meta.ItemNames);
        Assert.IsTrue(await PackHasContext(kv, "blackheath"));
    }

    /// What:  the context for a pack with no source at all.
    /// Why:   a pack download would fail for the map alone.
    /// ELI18: With no map, saving the area goes on with a warning.
    [TestMethod]
    [TestCategory("Places")]
    public async Task ContextForPack_WithNoSource_WarnsAndGoesOn()
    {
        // Arrange
        var (kv, _) = Net(Down(Fail.Network));

        // Act
        var r = await Context.ContextForPack(Req(kv, Far));

        // Assert
        Assert.IsNull(r.File);
        CollectionAssert.AreEqual(new[] { Messages.ContextFailed }, r.Warnings);
    }

    private static ScenarioRequest Scenario(LatLon centre, double extent, bool online, string? site = null) => new()
    {
        Centre = centre, Extent = extent, DemoSiteId = site, Online = online, Now = Now, Duration = 3 * 3600,
        Weather = new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = Presets.WeatherPresets["hot-nw-sw-change"].CanonicalStart(Kat.Lon, 2026) },
    };

    /// What:  the places step of a build of a demo site offline.
    /// Why:   the scenario would have no map, or the progress would go backwards.
    /// ELI18: The build puts the map in the scenario and counts up to the end.
    [TestMethod]
    [TestCategory("Places")]
    public async Task BuildScenario_ADemoSiteOffline_CarriesTheBundledContext()
    {
        // Arrange
        var (_, nsw) = Net();
        List<BuildProgress> progress = [];

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(Scenario(Kat, 9000, false, "katoomba"), progress.Add);

        // Assert
        Assert.AreEqual(ContextOrigin.Bundled, s.Context!.Origin);
        Assert.IsGreaterThan(1500, s.Context.Roads.Length);
        Assert.AreEqual((s.Origin.Lat, s.Origin.Lon), (s.Context.ProjectionOrigin.Lat, s.Context.ProjectionOrigin.Lon));
        Assert.DoesNotContain(Messages.ContextOffline, s.Weather.Warnings ?? []);
        CollectionAssert.AreEqual(new[] { BuildStep.Fuel, BuildStep.Places, BuildStep.Done }, progress.Select(p => p.Step).Distinct().TakeLast(3).ToArray());
        for (int i = 1; i < progress.Count; i++) Assert.IsGreaterThanOrEqualTo(progress[i - 1].Fraction, progress[i].Fraction);
        Assert.IsEmpty(nsw.Calls);
    }

    /// What:  a build of an unknown place offline.
    /// Why:   a missing map would fail the build.
    /// ELI18: With no map the scenario is still built and says so.
    [TestMethod]
    [TestCategory("Places")]
    public async Task BuildScenario_OfflineAwayFromTheDemoSites_SucceedsWithAWarning()
    {
        // Arrange
        Net();
        List<BuildProgress> progress = [];

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(Scenario(Far, 3000, false), progress.Add);

        // Assert
        Assert.IsNull(s.Context);
        Assert.Contains(Messages.ContextOffline, s.Weather.Warnings!);
        Assert.Contains(Messages.ContextOffline, progress[^1].Warnings);
    }

    /// What:  the live query of a build.
    /// Why:   the map would be asked at the end and slow every build.
    /// ELI18: The map is downloaded while the rest is built.
    [TestMethod]
    [TestCategory("Places")]
    public async Task BuildScenario_OnlineAwayFromTheDemoSites_QueriesInParallel()
    {
        // Arrange
        var (kv, nsw) = Net();
        var callsAtStep = new Dictionary<BuildStep, int>();

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(Scenario(Blackheath, BhExtent, true), p => callsAtStep.TryAdd(p.Step, nsw.Calls.Count));

        // Assert
        Assert.AreEqual(ContextOrigin.Live, s.Context!.Origin);
        Assert.HasCount(379, s.Context.Roads);
        CollectionAssert.AreEqual(
            new[] { ContextSourceId.Roads, ContextSourceId.FireTrails, ContextSourceId.Homes, ContextSourceId.Zones, ContextSourceId.Places },
            s.Context.Sources.Select(x => x.Id).ToArray());
        Assert.IsGreaterThan(0, callsAtStep[BuildStep.Canopy]);
        Assert.IsGreaterThan(6, nsw.Calls.Count);
        Assert.IsFalse((s.Weather.Warnings ?? []).Any(w => w.Contains("Roads") || w.Contains("map data")));
        Assert.IsNotEmpty(await kv.Keys(BhKey));
    }

    /// What:  a build with the place services down.
    /// Why:   a service outage would block every build.
    /// ELI18: The build goes on without the map and says so.
    [TestMethod]
    [TestCategory("Places")]
    public async Task BuildScenario_WithThePlaceServicesDown_SucceedsWithAWarning()
    {
        // Arrange
        Net(Down());

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(Scenario(Far, BhExtent, true));

        // Assert
        Assert.IsNull(s.Context);
        Assert.Contains(Messages.ContextFailed, s.Weather.Warnings!);
    }

    /// What:  a build cancelled during its first steps.
    /// Why:   the place queries would go on after the cancel.
    /// ELI18: Cancel stops the map download too.
    [TestMethod]
    [TestCategory("Places")]
    public async Task BuildScenario_Cancelled_StopsThePlaceQueries()
    {
        // Arrange
        var (_, nsw) = Net(new FakeNsw { LatencyMs = 15 });
        using var cts = new CancellationTokenSource();

        // Act
        Func<Task> act = () => Fs.Scenario.Build.BuildScenario(Scenario(Blackheath, BhExtent, true), p => { if (p.Step == BuildStep.Canopy) cts.Cancel(); }, cts.Token);

        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(act);
        int after = nsw.Calls.Count;
        await Task.Delay(100);
        Assert.AreEqual(after, nsw.Calls.Count);
    }

    /// What:  the attribution and licence of the bundled places.
    /// Why:   data would be shown without the credit its licence asks for.
    /// ELI18: The app names who made the map data.
    [TestMethod]
    [TestCategory("Places")]
    public async Task LoadContext_EveryDemoSite_CreditsItsSources()
    {
        // Arrange
        Net();
        HashSet<string> credits = [];
        HashSet<string> licences = [];

        // Act
        foreach (DemoSite s in DemoSites.All)
        {
            ContextResult r = await Context.LoadContext(Req(null, s.Centre, 9000, online: false));
            foreach (ContextSource src in r.Context!.Sources)
            {
                credits.Add(src.Attribution);
                licences.Add(src.Licence);
            }
        }

        // Assert
        CollectionAssert.AreEqual(new[] { "© Spatial Services NSW", "© State of NSW and Department of Planning, Housing and Infrastructure" }, credits.Order(StringComparer.Ordinal).ToArray());
        CollectionAssert.AreEqual(new[] { "CC BY 4.0" }, licences.ToArray());
    }
}
