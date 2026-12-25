// The compact history store on small synthetic snapshots. From src/ui/snapshotStore.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class SnapshotStoreTests
{
    private const int N = 100;
    private const double MB = 1048576;
    private static readonly GridSpec Grid = new() { Nx = 10, Ny = 10, CellSize = 30, X0 = 0, Y0 = 0, Origin = new LatLon { Lat = 0, Lon = 0 } };

    private static float[] Filled(float value)
    {
        var a = new float[N];
        Array.Fill(a, value);
        return a;
    }

    /// <summary>A fire whose cell k arrives at 30·k (k under 40, the rest never) and burns for a while; cell 99 cannot burn.</summary>
    private static FireField FireAt(double t, double burn)
    {
        var arrival = Filled(float.PositiveInfinity);
        var state = new byte[N];
        for (var k = 0; k < 40; k++)
        {
            double a = 30 * k;
            if (a > t) continue;
            arrival[k] = (float)a;
            state[k] = (byte)(t - a < burn ? BurnState.Burning : BurnState.BurntOut);
        }

        state[99] = (byte)BurnState.NonFlammable;
        return new FireField
        {
            Grid = Grid, ArrivalTime = arrival, BurnState = state, Ros = Filled(0.5f), Intensity = Filled(900), FlameHeight = Filled(2), SpreadDir = Filled(45), Driver = new byte[N], Phase = new byte[N],
        };
    }

    internal static SimSnapshot Snap(double time, int spots = 0, int bigBytes = 0, double burn = 120, float? moisture = null)
    {
        var none = Array.Empty<float>();
        return new SimSnapshot
        {
            Time = time,
            Fire = FireAt(time, burn),
            Moisture = Filled(moisture ?? (float)time),
            Atmosphere = bigBytes == 0 ? null : new AtmosphereView
            {
                Grid = Grid, Nz = 1, Levels = new float[bigBytes / 4], TerrainHeight = none, SurfaceU = none, SurfaceV = none, U = none, V = none, W = none, ThetaAnomaly = none, Smoke = none,
            },
            Embers = new EmberParticles { Count = 1, Data = [(float)time, (float)time, (float)time, (float)time] },
            SpotFires = Enumerable.Range(0, spots).Select(i => new SpotFire { Id = i + 1, X = i, Y = i, Time = i * 10, Distance = 1, Travel = 1 }).ToArray(),
            Stats = Make.Stats(time, time / 100),
            Insights = [],
            Layers = new OrderedDictionary<string, float[]> { ["vls"] = Filled((float)time) },
        };
    }

    private static SnapshotStore Store(double step = 60, double maxBytes = 1e9) => new(new SnapshotStoreOptions { MinInterval = step, MaxBytes = maxBytes });

    internal static SnapshotStore History(double upTo, double step = 60, int bigBytes = 0, double burn = 120, float? moisture = null, SnapshotStore? store = null)
    {
        store ??= Store(step);
        for (double t = 0; t <= upTo; t += step) store.Push(Snap(t, bigBytes: bigBytes, burn: burn, moisture: moisture));
        return store;
    }

    private static float[] Arrival(SnapshotStore st, double t) => [.. st.At(t)!.Fire.ArrivalTime];

    /// What:  a light frame for every step and a full picture every 300 s.
    /// Why:   the scrubber would lose steps, or the store would grow without limit.
    /// ELI18: The store keeps a small note for each step and a full picture now and then.
    [TestMethod]
    [TestCategory("History")]
    public void Push_EveryStep_KeepsAFrameAndAKeyframePer300Seconds()
    {
        // Arrange
        var st = History(900);
        var keysBefore = st.KeyframeTimes();
        // Act
        st.Push(Snap(960));
        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 300, 600 }, keysBefore);
        CollectionAssert.AreEqual(new double[] { 0, 300, 600, 900 }, st.KeyframeTimes());
        Assert.AreEqual((0d, 960d), st.Range());
        CollectionAssert.AreEqual(st.Times(), st.All().Select(f => f.Time).ToArray());
        Assert.AreEqual(1.8, st.All()[3].Stats.BurntAreaHa);
        Assert.AreEqual(60, st.Spacing);
    }

    /// What:  keyframes are as far apart as a display step larger than 300 s.
    /// Why:   a long step would store more keyframes than frames.
    /// ELI18: With long steps, each step is a full picture.
    [TestMethod]
    [TestCategory("History")]
    public void Push_StepLongerThanKeyInterval_SpacesKeyframesByTheStep()
    {
        // Arrange
        var store = Store(600);
        // Act
        var st = History(3000, 600, store: store);
        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 600, 1200, 1800, 2400 }, st.KeyframeTimes());
    }

    /// What:  a snapshot at or before existing ones removes the later history.
    /// Why:   the old run would mix with the re-run.
    /// ELI18: A new picture from the past deletes the later ones.
    [TestMethod]
    [TestCategory("History")]
    public void Push_AtAnEarlierTime_DropsTheLaterHistory()
    {
        // Arrange
        var st = History(1200);
        // Act
        st.Push(Snap(600));
        // Assert
        Assert.AreEqual(600, st.Times()[^1]);
        Assert.AreEqual(600, st.Latest()!.Time);
        CollectionAssert.AreEqual(new double[] { 0, 300 }, st.KeyframeTimes());
    }

    /// What:  truncating from the start empties the store.
    /// Why:   pictures of a dropped run would stay in memory.
    /// ELI18: Delete all gives an empty store.
    [TestMethod]
    [TestCategory("History")]
    public void TruncateFrom_Zero_EmptiesTheStore()
    {
        // Arrange
        var st = History(300);
        // Act
        st.TruncateFrom(0);
        // Assert
        Assert.AreEqual(0, st.Size);
        Assert.IsNull(st.Latest());
        Assert.IsNull(st.At(10));
        Assert.AreEqual(0, st.TotalBytes);
    }

    /// What:  the sizes of the newest picture and of the keyframes are reported.
    /// Why:   the debug statistics would show wrong memory numbers.
    /// ELI18: The store says how big its pictures are.
    [TestMethod]
    [TestCategory("History")]
    public void Bytes_WithBigPictures_ReportNewestAndKeyframes()
    {
        // Arrange
        var st = History(900, bigBytes: 40_000);
        // Act
        var newest = st.NewestBytes;
        var keys = st.KeyframeBytes;
        // Assert
        Assert.IsTrue(st.KeyframeCount >= 2);
        Assert.IsGreaterThan(40_000, newest);
        Assert.IsGreaterThan(st.KeyframeCount * 40_000d, keys);
        Assert.IsLessThan(st.TotalBytes, newest + keys);
    }

    /// What:  at or after the newest time the real newest snapshot comes back; before the first, the first.
    /// Why:   the live view would show a rebuilt copy, or nothing.
    /// ELI18: The ends of the timeline give the first and the last picture.
    [TestMethod]
    [TestCategory("History")]
    public void At_OutsideTheHistory_GivesTheEnds()
    {
        // Arrange
        var st = History(600);
        var head = st.Latest()!;
        // Act
        var atHead = st.At(600);
        var after = st.At(9999);
        var before = st.At(-50)!;
        // Assert
        Assert.AreEqual(600, head.Time);
        Assert.AreSame(head, atHead);
        Assert.AreSame(head, after);
        Assert.AreEqual(0, before.Time);
        Assert.AreEqual(0, st.AtOrBefore(-50)!.Time);
    }

    /// What:  an earlier time gives the exact fire and the other fields from the stored frames.
    /// Why:   the replay would show a fire that never was.
    /// ELI18: The store can rebuild the fire at any past time.
    [TestMethod]
    [TestCategory("History")]
    public void At_EarlierTime_ComposesAnExactPicture()
    {
        // Arrange
        var st = History(900);
        var head = st.Latest()!;
        // Act
        var s = st.At(437)!;
        // Assert
        Assert.AreEqual(437, s.Time);
        for (var k = 0; k < 40; k++)
        {
            double a = 30 * k;
            var want = a > 437 ? BurnState.Unburnt : 437 - a < 120 ? BurnState.Burning : BurnState.BurntOut;
            Assert.AreEqual(a <= 437 ? (float)a : float.PositiveInfinity, s.Fire.ArrivalTime[k], $"arrival {k}");
            Assert.AreEqual((byte)want, s.Fire.BurnState[k], $"state {k}");
        }

        Assert.AreEqual((byte)BurnState.NonFlammable, s.Fire.BurnState[99]);
        Assert.AreEqual((byte)BurnState.Unburnt, s.Fire.BurnState[60]);
        Assert.AreSame(head.Fire.Ros, s.Fire.Ros);
        Assert.AreSame(head.Fire.Intensity, s.Fire.Intensity);
        Assert.AreSame(head.Fire.Driver, s.Fire.Driver);
        Assert.AreSame(head.Fire.Grid, s.Fire.Grid);
        Assert.AreEqual(420, s.Stats.Time);
        Assert.AreEqual(300, s.Moisture[0]);
        Assert.AreEqual(300, s.Layers!["vls"][0]);
        Assert.AreEqual(420, s.Embers.Data[0]);
        Assert.IsEmpty(s.Insights);
    }

    /// What:  the same picture object comes back within a quantum, unless an exact time is asked for.
    /// Why:   every frame would rebuild and redraw the same picture.
    /// ELI18: Times close together give the same picture.
    [TestMethod]
    [TestCategory("History")]
    public void AtOrBefore_WithinAQuantum_ReturnsTheSameObject()
    {
        // Arrange
        var st = History(900);
        // Act
        var a = st.AtOrBefore(431)!;
        var onTheStep = st.AtOrBefore(420);
        var same = st.AtOrBefore(449.9);
        var b = st.AtOrBefore(450)!;
        // Assert
        Assert.AreEqual(30.0, SnapshotStore.MaxQuantumS);
        Assert.AreEqual(420, a.Time);
        Assert.AreSame(a, onTheStep);
        Assert.AreSame(a, same);
        Assert.AreNotSame(a, b);
        Assert.AreEqual(450, b.Time);
    }

    /// What:  an exact time is cached for that time only.
    /// Why:   "Why here?" would read a picture of another moment.
    /// ELI18: An exact time gives an exact picture.
    [TestMethod]
    [TestCategory("History")]
    public void At_ExactTime_IsCachedForThatTimeOnly()
    {
        // Arrange
        var st = History(900);
        // Act
        var e = st.At(431)!;
        var again = st.At(431);
        var other = st.At(432);
        // Assert
        Assert.AreEqual(431, e.Time);
        Assert.AreSame(e, again);
        Assert.AreNotSame(e, other);
    }

    /// What:  a shorter display step shortens the quantum.
    /// Why:   fine steps would be shown as coarse ones.
    /// ELI18: Short steps give finer pictures.
    [TestMethod]
    [TestCategory("History")]
    public void SetStep_Shorter_ShortensTheQuantum()
    {
        // Arrange
        var st = History(900);
        // Act
        st.SetStep(10);
        // Assert
        Assert.AreEqual(430, st.AtOrBefore(437)!.Time);
        Assert.AreEqual(10, st.DisplayStep);
    }

    /// What:  a composed picture stays valid across new steps but not across a truncation.
    /// Why:   a cut history would still be shown from the cache.
    /// ELI18: New steps keep old pictures. A cut removes them.
    [TestMethod]
    [TestCategory("History")]
    public void AtOrBefore_AfterTruncation_ComposesAgain()
    {
        // Arrange
        var st = History(900);
        var a = st.AtOrBefore(437)!;
        st.Push(Snap(960));
        st.Push(Snap(1020));
        var kept = st.AtOrBefore(437);
        // Act
        st.TruncateAfter(800);
        // Assert
        Assert.AreSame(a, kept);
        Assert.AreNotSame(a, st.AtOrBefore(437));
    }

    /// What:  composed fire arrays rotate between two buffers.
    /// Why:   each scrub step would allocate new arrays.
    /// ELI18: The store uses two work areas in turn.
    [TestMethod]
    [TestCategory("History")]
    public void At_ThreeTimes_ReusesTwoBuffers()
    {
        // Arrange
        var st = History(900);
        // Act
        var a = st.At(100)!;
        var b = st.At(200)!;
        var b5 = b.Fire.ArrivalTime[5];
        var b7 = b.Fire.ArrivalTime[7];
        var c = st.At(300)!;
        // Assert
        Assert.AreNotSame(a.Fire.ArrivalTime, b.Fire.ArrivalTime);
        Assert.AreSame(a.Fire.ArrivalTime, c.Fire.ArrivalTime);
        Assert.AreEqual(150, b5);
        Assert.AreEqual(float.PositiveInfinity, b7);
        Assert.AreEqual(300, c.Fire.ArrivalTime[10]);
        Assert.AreEqual(float.PositiveInfinity, st.At(200)!.Fire.ArrivalTime[7]);
    }

    /// What:  burn-out between two steps is placed at the middle of the interval.
    /// Why:   cells would stay alight or go out at the wrong time in replays.
    /// ELI18: A cell goes out half way between two pictures.
    [TestMethod]
    [TestCategory("History")]
    [DataRow(60, BurnState.Unburnt)]
    [DataRow(120, BurnState.Burning)]
    [DataRow(240, BurnState.Burning)]
    [DataRow(269, BurnState.Burning)]
    [DataRow(271, BurnState.BurntOut)]
    [DataRow(300, BurnState.BurntOut)]
    [DataRow(420, BurnState.BurntOut)]
    public void At_CellThatBurntOutBetweenSteps_UsesTheMidpoint(int time, BurnState expected)
    {
        // Arrange
        var st = History(600, burn: 200);
        // Act
        var state = st.At(time)!.Fire.BurnState[3];
        // Assert
        Assert.AreEqual((byte)expected, state);
    }

    /// What:  after a truncation the kept past is still exact, then the new run is used.
    /// Why:   a rewind would change what the user already saw.
    /// ELI18: A rewind does not change the past before it.
    [TestMethod]
    [TestCategory("History")]
    public void TruncateAfter_ThenNewRun_KeepsTheExactPast()
    {
        // Arrange
        var st = History(900);
        var before = Arrival(st, 500);
        // Act
        st.TruncateAfter(600);
        var end = st.Range()!.Value.End;
        var at10 = st.Latest()!.Fire.ArrivalTime[10];
        var at21 = st.Latest()!.Fire.ArrivalTime[21];
        var afterCut = Arrival(st, 500);
        var next = Snap(660);
        next.Fire.ArrivalTime[50] = 630;
        next.Fire.BurnState[50] = (byte)BurnState.Burning;
        st.Push(next);
        // Assert
        Assert.AreEqual(600, end);
        Assert.AreEqual(300, at10);
        Assert.AreEqual(float.PositiveInfinity, at21);
        CollectionAssert.AreEqual(before, afterCut);
        Assert.AreEqual(630, st.At(640)!.Fire.ArrivalTime[50]);
        Assert.AreEqual(float.PositiveInfinity, st.At(500)!.Fire.ArrivalTime[50]);
        CollectionAssert.AreEqual(before, Arrival(st, 500));
    }

    /// What:  after a rewind the re-run's moisture shows at once, not a keyframe of the old run.
    /// Why:   the replay would show data of a run that was dropped.
    /// ELI18: After a new run, the new values show at once.
    [TestMethod]
    [TestCategory("History")]
    public void At_AfterARewind_ShowsTheNewRunAtOnce()
    {
        // Arrange
        var st = History(1200, moisture: 1);
        var oldKeys = st.KeyframeTimes();
        // Act
        st.TruncateAfter(700);
        for (double t = 720; t <= 1020; t += 60) st.Push(Snap(t, moisture: 2));
        var newKeys = st.KeyframeTimes();
        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 300, 600, 900 }, oldKeys);
        CollectionAssert.AreEqual(new double[] { 0, 300, 600, 720 }, newKeys);
        Assert.AreEqual(2, st.At(780)!.Moisture[0]);
        Assert.AreEqual(2, st.At(1000)!.Moisture[0]);
        Assert.AreEqual(1, st.At(650)!.Moisture[0]);
        Assert.AreEqual(1, st.At(300)!.Moisture[0]);
        for (double t = 1080; t <= 1500; t += 60) st.Push(Snap(t, moisture: 2));
        CollectionAssert.AreEqual(new double[] { 0, 300, 600, 720, 1020, 1320 }, st.KeyframeTimes());
    }

    /// What:  each step keeps its own count of spot fires from one log, also after the runs diverge.
    /// Why:   the replay would show spot fires that had not happened.
    /// ELI18: Each moment shows only its own spot fires.
    [TestMethod]
    [TestCategory("History")]
    public void At_SpotFires_FollowTheirOwnStepAfterADivergence()
    {
        // Arrange
        var st = Store();
        for (var i = 0; i <= 6; i++) st.Push(Snap(i * 60, spots: Math.Max(0, i - 1)));
        var none = st.At(60)!.SpotFires.Length;
        var two = st.At(180)!.SpotFires.Select(s => s.Id).ToArray();
        var four = st.At(359)!.SpotFires.Length;
        var five = st.Latest()!.SpotFires.Length;
        st.TruncateFrom(300);
        var other = Snap(300, spots: 4);
        other.SpotFires[2] = new SpotFire { Id = 99, X = 2, Y = 2, Time = 20, Distance = 1, Travel = 1 };
        // Act
        st.Push(other);
        // Assert
        Assert.AreEqual(0, none);
        CollectionAssert.AreEqual(new[] { 1, 2 }, two);
        Assert.AreEqual(4, four);
        Assert.AreEqual(5, five);
        CollectionAssert.AreEqual(new[] { 1, 2, 99, 4 }, st.Latest()!.SpotFires.Select(s => s.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, st.At(200)!.SpotFires.Select(s => s.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, st.At(299)!.SpotFires.Select(s => s.Id).ToArray());
    }

    /// What:  six hours at a 10 s step stay inside the budget, with old history thinned first.
    /// Why:   a long run would fill the phone's memory.
    /// ELI18: The store stays under its limit and keeps recent times fine.
    [TestMethod]
    [TestCategory("History")]
    public void Push_SixHoursAtTenSeconds_StaysInsideTheBudget()
    {
        // Arrange
        const double budget = 40 * MB;
        var st = Store(10, budget);
        var template = Snap(0, bigBytes: (int)(3 * MB));
        double peak = 0;
        // Act
        for (double t = 0; t <= 6 * 3600; t += 10)
        {
            var next = template.Copy();
            next.Time = t;
            next.Stats = Make.Stats(t, t / 100);
            st.Push(next);
            peak = Math.Max(peak, st.TotalBytes);
        }

        // Assert
        Assert.IsTrue(peak <= budget);
        Assert.IsTrue(st.TotalBytes <= budget);
        Assert.IsTrue(st.KeyframeCount >= 3 && st.KeyframeCount < 40);
        var keys = st.KeyframeTimes();
        Assert.AreEqual(0, keys[0]);
        var gaps = keys.Zip(keys.Skip(1), (a, b) => b - a).ToArray();
        Assert.IsTrue(gaps[^1] <= gaps[0]);
        Assert.IsTrue(gaps.TakeLast(3).Max() <= 1800);
        Assert.AreEqual(6 * 3600, st.Latest()!.Time);
        var times = st.Times();
        Assert.AreEqual(0, times[0]);
        Assert.AreEqual(10, times[^1] - times[^2]);
        Assert.IsGreaterThan(1000, times.Length);
        foreach (var t in new double[] { 0, 1, 5000, 12345, 21599 })
        {
            var s = st.At(t)!;
            Assert.AreEqual(t, s.Time);
            Assert.HasCount(N, s.Fire.ArrivalTime);
        }
    }

    /// What:  the thinning counter counts only real thinning.
    /// Why:   the run events would report memory trouble that did not happen.
    /// ELI18: The store says if it had to drop old pictures.
    [TestMethod]
    [TestCategory("History")]
    public void ThinnedCount_OnlyWhenTheBudgetIsReached_Rises()
    {
        // Arrange
        var sparse = Store();
        foreach (var t in new double[] { 0, 188, 376 }) sparse.Push(Snap(t));
        var tight = Store(10, 40 * MB);
        for (double t = 0; t <= 6 * 3600; t += 10) tight.Push(Snap(t, bigBytes: (int)(3 * MB)));
        // Act
        var thinned = tight.ThinnedCount;
        tight.Clear();
        // Assert
        Assert.AreEqual(188, sparse.Spacing);
        Assert.AreEqual(0, sparse.ThinnedCount);
        Assert.IsGreaterThan(0, thinned);
        Assert.AreEqual(0, tight.ThinnedCount);
    }

    /// What:  the first keyframe and the newest snapshot are never dropped.
    /// Why:   a small budget would leave the start or the live view empty.
    /// ELI18: The first and the last picture always stay.
    [TestMethod]
    [TestCategory("History")]
    public void Push_BudgetSmallerThanOnePicture_KeepsFirstAndNewest()
    {
        // Arrange
        var st = Store(60, 1000);
        // Act
        for (double t = 0; t <= 3600; t += 60) st.Push(Snap(t, bigBytes: 100_000));
        // Assert
        Assert.AreEqual(0, st.KeyframeTimes()[0]);
        Assert.AreEqual(3600, st.Latest()!.Time);
        Assert.AreEqual(1234, st.At(1234)!.Time);
        Assert.AreEqual(0, st.Times()[0]);
    }

    /// What:  a detached picture of an earlier time leaves the pictures given before as they were.
    /// Why:   a replay would change the fire of the picture on the screen behind its back.
    /// ELI18: The replay draws on its own paper. The picture on the screen does not change.
    [TestMethod]
    [TestCategory("History")]
    public void Detached_EarlierTimes_LeavesThePictureOnScreenAsItWas()
    {
        // Arrange
        var st = History(900);
        var shown = st.At(437)!;
        var before = shown.Fire.ArrivalTime.ToArray();
        // Act
        var a = st.Detached(100)!;
        var b = st.Detached(700)!;
        var c = st.Detached(200)!;
        // Assert
        CollectionAssert.AreEqual(before, shown.Fire.ArrivalTime.ToArray());
        Assert.AreSame(shown, st.At(437));
        CollectionAssert.AreEqual(new[] { 100d, 700, 200 }, new[] { a.Time, b.Time, c.Time });
        Assert.AreEqual(float.PositiveInfinity, a.Fire.ArrivalTime[20]);
    }
}
