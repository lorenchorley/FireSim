// The live query cases of src/data/nswContext.test.ts (the two cases that run the Node script are not here).
using System.Diagnostics;
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class NswContextTests
{
    [TestCleanup]
    public void Reset() => Http.ResetHttpConfig();

    private static FakeNsw Serve(FakeNsw? server = null)
    {
        var s = server ?? new FakeNsw();
        Http.SetHttpConfig(c => { c.Handler = s.Handler; c.RetryDelayMs = 1; });
        return s;
    }

    private static Dictionary<ContextQueryId, int> Every(int failure) => NswContextCore.ContextQueryIds.ToDictionary(id => id, _ => failure);

    private static Task<NswContextFileResult> Fetch(NswContextOptions? o = null) => NswContext.FetchNswContextFile(FakeNsw.Bbox, o);

    private static int IdQueries(FakeNsw s, ContextQueryId id) => s.Calls.Count(c => c.Layer == id && c.Ids);

    /// What:  the live query gives the same file as the recorded answers packed directly.
    /// Why:   features are lost or reordered between the service and the file.
    /// ELI18: A download gives the same map as the saved answers.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_AllLayers_GivesTheRecordedFile()
    {
        // Arrange
        Serve();

        // Act
        var r = await Fetch(new NswContextOptions { Now = FakeNsw.Now });

        // Assert
        Assert.IsEmpty(r.Failed);
        Assert.AreEqual(FakeNsw.Json(FakeNsw.RecordedFile()), FakeNsw.Json(r.File));
        Assert.AreEqual(FakeNsw.Fetched, r.File.Fetched);
    }

    /// What:  the file is dated with the day in New South Wales.
    /// Why:   "captured" shows another day than "downloaded".
    /// ELI18: The date on the map is the date in Sydney.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_EveningUtc_IsDatedInSydney()
    {
        // Arrange
        Serve();
        double now = new DateTimeOffset(2026, 10, 4, 19, 47, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // Act
        var r = await Fetch(new NswContextOptions { Now = now });

        // Assert
        Assert.AreEqual("2026-10-05", r.File.Fetched);
        Assert.IsTrue(r.File.Sources.All(s => s.Fetched == "2026-10-05"));
    }

    /// What:  POST forms, object ids first, then each id once in chunks with the recorded parameters.
    /// Why:   the service refuses the requests or returns only its first page.
    /// ELI18: The program asks for the list first and then for the items in small groups.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_Requests_AreIdsThenChunks()
    {
        // Arrange
        var s = Serve(new FakeNsw { Multiply = { [ContextQueryId.Homes] = 3, [ContextQueryId.Zones] = 3, [ContextQueryId.Roads] = 2 } });

        // Act
        await Fetch(new NswContextOptions { Now = FakeNsw.Now });

        // Assert
        var calls = s.Calls;
        foreach (var c in calls)
        {
            Assert.AreEqual(("POST", "application/x-www-form-urlencoded", "json"), (c.Request.Method, c.Request.Headers["content-type"], c.Form["f"]));
        }
        foreach (var id in NswContextCore.ContextQueryIds)
        {
            var q = NswContextCore.ContextQueries[id];
            var mine = calls.Where(c => c.Layer == id).ToList();
            var ids = mine.Single(c => c.Ids);
            Assert.AreSame(ids, mine[0]);
            Assert.AreEqual("150.273800,-33.643700,150.295400,-33.625700", ids.Form["geometry"]);
            Assert.AreEqual(("esriGeometryEnvelope", "4326", "esriSpatialRelIntersects", q.Where, "true"),
                (ids.Form["geometryType"], ids.Form["inSR"], ids.Form["spatialRel"], ids.Form["where"], ids.Form["returnIdsOnly"]));
            foreach (var c in mine.Where(c => !c.Ids))
            {
                Assert.AreEqual((q.OutFields, "4326", "true", "5"), (c.Form["outFields"], c.Form["outSR"], c.Form["returnGeometry"], c.Form["geometryPrecision"]));
                Assert.AreEqual(q.Offset, double.Parse(c.Form["maxAllowableOffset"], System.Globalization.CultureInfo.InvariantCulture));
                Assert.IsTrue(c.ObjectIds.Length > 0 && c.ObjectIds.Length <= q.Chunk);
            }
        }
        int Chunks(ContextQueryId id, int count) => (count + NswContextCore.ContextQueries[id].Chunk - 1) / NswContextCore.ContextQueries[id].Chunk;
        Assert.HasCount(Chunks(ContextQueryId.Homes, 1718 * 3), calls.Where(c => c.Layer == ContextQueryId.Homes && !c.Ids).ToList());
        Assert.HasCount(Chunks(ContextQueryId.Zones, 50 * 3), calls.Where(c => c.Layer == ContextQueryId.Zones && !c.Ids).ToList());
        Assert.AreEqual(1718 * 3, calls.Where(c => c.Layer == ContextQueryId.Homes).SelectMany(c => c.ObjectIds).Distinct().Count());
        Assert.AreEqual(379 * 2, calls.Where(c => c.Layer == ContextQueryId.Roads).SelectMany(c => c.ObjectIds).Distinct().Count());
    }

    /// What:  repeated homes in several chunks do not change the result.
    /// Why:   homes are counted more than once.
    /// ELI18: The same house received three times stays one house.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_RepeatedHomes_AreDeduplicated()
    {
        // Arrange
        Serve(new FakeNsw { Multiply = { [ContextQueryId.Homes] = 3 } });

        // Act
        var r = await Fetch(new NswContextOptions { Now = FakeNsw.Now });

        // Assert
        Assert.AreEqual(1603, r.File.Homes.Length / 2);
        Assert.AreEqual(FakeNsw.Json(FakeNsw.RecordedFile()), FakeNsw.Json(r.File));
    }

    /// What:  no more requests in flight than the limit.
    /// Why:   the public service is flooded and refuses.
    /// ELI18: The program asks only a few questions at the same time.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_Concurrency_IsRespected()
    {
        // Arrange
        var s = new FakeNsw { LatencyMs = 5 };
        var counter = new Counting(s.Handler);
        Http.SetHttpConfig(c => { c.Handler = counter; c.RetryDelayMs = 1; });

        // Act
        await Fetch(new NswContextOptions { Concurrency = 2 });

        // Assert
        Assert.AreEqual(2, counter.Peak);
    }

    private sealed class Counting(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private readonly Lock gate = new();
        private int active;
        public int Peak { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (gate) Peak = Math.Max(Peak, ++active);
            try
            {
                return await base.SendAsync(request, cancellationToken);
            }
            finally
            {
                lock (gate) active--;
            }
        }
    }

    /// What:  429, 503 and ArcGIS error bodies are retried with doubling waits.
    /// Why:   a busy service gives an incomplete map.
    /// ELI18: When the service says it is busy, the program waits and asks again.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_BusyService_IsRetriedWithBackoff()
    {
        // Arrange
        var s = Serve(new FakeNsw { Plan = { [ContextQueryId.Roads] = new([429, Fail.ArcGisError, 503]), [ContextQueryId.Homes] = new([Fail.Network]) } });
        var watch = Stopwatch.StartNew();

        // Act
        var r = await Fetch(new NswContextOptions { RetryDelayMs = 5 });

        // Assert
        Assert.IsEmpty(r.Failed);
        Assert.HasCount(379, r.File.Roads);
        Assert.AreEqual((4, 2), (IdQueries(s, ContextQueryId.Roads), IdQueries(s, ContextQueryId.Homes)));
        Assert.IsGreaterThanOrEqualTo(5 + 10 + 20 - 2, watch.ElapsedMilliseconds);
    }

    /// What:  with no connection each layer is asked twice and no more.
    /// Why:   offline users wait through all the retries.
    /// ELI18: Without a network the program gives up quickly.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_Offline_RetriesOnce()
    {
        // Arrange
        var s = Serve(new FakeNsw { Always = Every(Fail.Network) });

        // Act
        var error = await Kit.Throws<NswContextUnavailableError>(() => Fetch(new NswContextOptions { Retries = 3, RetryDelayMs = 5 }));

        // Assert
        StringAssert.Contains(error.Message, "unavailable");
        Assert.HasCount(NswContextCore.ContextQueryIds.Count * 2, s.Calls);
    }

    /// What:  a request that stalls is abandoned at its time-out and asked again.
    /// Why:   the portal stalls often and the loading would hang.
    /// ELI18: When no answer comes, the program stops waiting and asks again.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_StalledRequest_IsRetriedAfterItsTimeout()
    {
        // Arrange
        var s = Serve(new FakeNsw { Plan = { [ContextQueryId.Homes] = new([Fail.Stall, Fail.Stall]), [ContextQueryId.Roads] = new([Fail.Stall]) } });
        var watch = Stopwatch.StartNew();

        // Act
        var r = await Fetch(new NswContextOptions { TimeoutMs = 500, RetryDelayMs = 1 });

        // Assert
        Assert.IsEmpty(r.Failed);
        Assert.AreEqual(1603, r.File.Homes.Length / 2);
        Assert.AreEqual(3, IdQueries(s, ContextQueryId.Homes));
        Assert.IsGreaterThanOrEqualTo(1000 - 25, watch.ElapsedMilliseconds);
    }

    /// What:  the zoning server has a longer time-out than the portal.
    /// Why:   the slow service is always cut off.
    /// ELI18: The slow server gets more time.
    [TestMethod]
    [TestCategory("Places")]
    public void ContextQueries_Zones_HaveALongerTimeout()
    {
        // Arrange

        // Act
        double zones = NswContextCore.ContextQueries[ContextQueryId.Zones].TimeoutMs;
        double homes = NswContextCore.ContextQueries[ContextQueryId.Homes].TimeoutMs;

        // Assert
        Assert.IsGreaterThan(homes, zones);
    }

    /// What:  a layer that keeps failing is left out, reported and not credited.
    /// Why:   one broken service loses the whole map, or a source is credited for nothing.
    /// ELI18: The program keeps the parts that arrived and says which part is absent.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_OneLayerFails_KeepsTheOthers()
    {
        // Arrange
        Serve(new FakeNsw { Always = { [ContextQueryId.Zones] = 500 } });

        // Act
        var r = await Fetch(new NswContextOptions { Retries = 2, RetryDelayMs = 1 });

        // Assert
        CollectionAssert.AreEqual(new[] { ContextQueryId.Zones }, r.Failed);
        Assert.IsEmpty(r.File.Zones);
        Assert.HasCount(379, r.File.Roads);
        CollectionAssert.AreEqual(new[] { ContextSourceId.Roads, ContextSourceId.FireTrails, ContextSourceId.Homes, ContextSourceId.Places }, r.File.Sources.Select(x => x.Id).ToArray());
    }

    /// What:  a refusal is not retried.
    /// Why:   a forbidden request is repeated against a public service.
    /// ELI18: When the service says no, the program does not ask again.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_Forbidden_IsNotRetried()
    {
        // Arrange
        var s = Serve(new FakeNsw { Always = { [ContextQueryId.Homes] = 403 } });

        // Act
        var r = await Fetch(new NswContextOptions { Retries = 3, RetryDelayMs = 1 });

        // Assert
        CollectionAssert.AreEqual(new[] { ContextQueryId.Homes }, r.Failed);
        Assert.HasCount(1, s.Calls.Where(c => c.Layer == ContextQueryId.Homes).ToList());
    }

    /// What:  with only the suburbs missing, the place-name source is still credited.
    /// Why:   names are shown without their attribution.
    /// ELI18: The owner of the names is still named.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_SuburbsFail_StillCreditsPlaceNames()
    {
        // Arrange
        Serve(new FakeNsw { Always = { [ContextQueryId.Suburbs] = 500 } });

        // Act
        var r = await Fetch(new NswContextOptions { Retries = 0 });

        // Assert
        CollectionAssert.AreEqual(new[] { ContextQueryId.Suburbs }, r.Failed);
        Assert.IsTrue(r.File.Sources.Any(x => x.Id == ContextSourceId.Places));
    }

    /// What:  when every layer fails there is an error, not an empty file.
    /// Why:   an outage looks like an area with nothing in it.
    /// ELI18: If nothing arrives, the program says so.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_EveryLayerFails_Throws()
    {
        // Arrange
        Serve(new FakeNsw { Always = Every(Fail.Network) });

        // Act
        var error = await Kit.Throws<NswContextUnavailableError>(() => Fetch(new NswContextOptions { Retries = 1, RetryDelayMs = 1 }));

        // Assert
        StringAssert.Contains(error.Message, "NSW place services unavailable");
    }

    /// What:  at the deadline the layers that arrived are kept and nothing keeps running.
    /// Why:   one slow server holds the loading, or requests go on after it.
    /// ELI18: The program waits a fixed time and then uses what it has.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_Deadline_KeepsWhatArrived()
    {
        // Arrange
        var s = Serve(new FakeNsw { SlowMs = { [ContextQueryId.Zones] = 60_000 } });
        var watch = Stopwatch.StartNew();

        // Act
        var r = await Fetch(new NswContextOptions { DeadlineMs = 3000 });
        long elapsed = watch.ElapsedMilliseconds;
        int after = s.Calls.Count;
        await Task.Delay(50);

        // Assert
        Assert.IsLessThan(20_000, elapsed);
        CollectionAssert.AreEqual(new[] { ContextQueryId.Zones }, r.Failed);
        Assert.IsTrue(r.TimedOut);
        Assert.IsEmpty(r.File.Zones);
        Assert.AreEqual((379, 1603), (r.File.Roads.Length, r.File.Homes.Length / 2));
        Assert.IsFalse(r.File.Sources.Any(x => x.Id == ContextSourceId.Zones));
        Assert.HasCount(after, s.Calls);
    }

    /// What:  a slow layer without a deadline is waited for.
    /// Why:   data is cut although no limit was asked.
    /// ELI18: Without a time limit the program waits for every part.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_NoDeadline_CutsNothing()
    {
        // Arrange
        Serve(new FakeNsw { SlowMs = { [ContextQueryId.Zones] = 30 } });

        // Act
        var r = await Fetch();

        // Assert
        Assert.IsFalse(r.TimedOut);
        Assert.IsEmpty(r.Failed);
    }

    /// What:  a deadline before any layer arrived throws and says it timed out.
    /// Why:   the user is told the service is down when it is slow.
    /// ELI18: The program says that the time ran out.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_DeadlineBeforeAnything_ThrowsTimedOut()
    {
        // Arrange
        Serve(new FakeNsw { Hang = true });

        // Act
        var error = await Kit.Throws<NswContextUnavailableError>(() => Fetch(new NswContextOptions { DeadlineMs = 30 }));

        // Assert
        Assert.IsTrue(error.TimedOut);
        StringAssert.Contains(error.Message, "timed out");
    }

    /// What:  an area with no features gives an empty file.
    /// Why:   remote bush without roads is treated as an outage.
    /// ELI18: An empty area is a good answer.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_EmptyArea_IsAnEmptyFile()
    {
        // Arrange
        var handler = FakeHandler.Of(call => Reply.Text(call.Body!.Contains("returnIdsOnly") ? "{\"objectIds\":null}" : "{\"features\":[]}")());
        Http.SetHttpConfig(c => c.Handler = handler);

        // Act
        var r = await Fetch();

        // Assert
        Assert.IsEmpty(r.Failed);
        Assert.AreEqual((0, 0, 0), (r.File.Roads.Length, r.File.Homes.Length, r.File.Places.Length));
    }

    /// What:  cancelling ends the call and no request follows.
    /// Why:   requests go on for a scenario that was left.
    /// ELI18: When the user stops, the program stops asking.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_Cancelled_SendsNothingMore()
    {
        // Arrange
        var s = Serve(new FakeNsw { LatencyMs = 200 });
        using var cancel = new CancellationTokenSource();

        // Act
        var pending = Fetch(new NswContextOptions { Signal = cancel.Token });
        while (s.Calls.Count == 0) await Task.Delay(1);
        await Task.Delay(30);
        await cancel.CancelAsync();
        await Kit.Throws<OperationCanceledException>(() => pending);
        int sent = s.Calls.Count;
        await Task.Delay(300);

        // Assert
        Assert.HasCount(sent, s.Calls);
    }

    /// What:  an already cancelled call sends nothing.
    /// Why:   a cancelled loading still calls public services.
    /// ELI18: Stopped before the start means no questions at all.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_AlreadyCancelled_SendsNothing()
    {
        // Arrange
        var s = Serve();

        // Act
        await Kit.Throws<OperationCanceledException>(() => Fetch(new NswContextOptions { Signal = new CancellationToken(true) }));

        // Assert
        Assert.IsEmpty(s.Calls);
    }

    /// What:  cancelling during a retry wait ends it at once.
    /// Why:   leaving a scenario hangs for the length of the wait.
    /// ELI18: The program does not finish a long wait after you stop it.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_CancelledInBackoff_EndsAtOnce()
    {
        // Arrange
        Serve(new FakeNsw { Always = { [ContextQueryId.Roads] = 429 } });
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var watch = Stopwatch.StartNew();

        // Act
        await Kit.Throws<OperationCanceledException>(() => Fetch(new NswContextOptions { Signal = cancel.Token, RetryDelayMs = 60_000 }));

        // Assert
        Assert.IsLessThan(10_000, watch.ElapsedMilliseconds);
    }

    /// What:  progress rises to 1 with messages in plain words.
    /// Why:   the progress bar goes back or stays short of the end.
    /// ELI18: The bar only moves forward and ends full.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContextFile_Progress_RisesToOne()
    {
        // Arrange
        Serve(new FakeNsw { Multiply = { [ContextQueryId.Homes] = 3 } });
        var seen = new List<(double Fraction, string Message)>();

        // Act
        await Fetch(new NswContextOptions { OnProgress = (f, m) => seen.Add((f, m)) });

        // Assert
        Assert.IsGreaterThan(6, seen.Count);
        for (int i = 1; i < seen.Count; i++) Assert.IsGreaterThanOrEqualTo(seen[i - 1].Fraction, seen[i].Fraction);
        Assert.AreEqual((1.0, "Roads, homes and place names ready"), seen[^1]);
        Assert.IsTrue(seen.Any(p => p.Message.Contains("roads and tracks")));
        Assert.IsTrue(seen.All(p => p.Fraction <= 1));
    }

    /// What:  the layers around a scenario are in local metres about its centre.
    /// Why:   roads are drawn away from the terrain.
    /// ELI18: The map is placed around the middle of your area.
    [TestMethod]
    [TestCategory("Places")]
    public async Task FetchNswContext_Scenario_GivesLocalMetres()
    {
        // Arrange
        Serve();

        // Act
        var c = await NswContext.FetchNswContext(new NswContextRequest { Centre = FakeNsw.Centre, Extent = 1200, Now = FakeNsw.Now });

        // Assert
        Assert.AreEqual((ContextOrigin.Live, FakeNsw.Fetched), (c.Origin, c.Fetched));
        Assert.AreEqual((FakeNsw.Centre.Lat, FakeNsw.Centre.Lon), (c.ProjectionOrigin.Lat, c.ProjectionOrigin.Lon));
        Assert.AreEqual((379, 1603), (c.Roads.Length, c.Homes.Length / 2));
        var label = c.Places.Single(p => p.Name == "Blackheath");
        Assert.IsLessThan(600, Math.Sqrt(label.X * label.X + label.Y * label.Y));
        Assert.AreEqual(new LocalProjection(FakeNsw.Centre).ToLocal(new LatLon { Lat = -33.63556, Lon = 150.28484 }).X, label.X, 0.0005);
    }
}
