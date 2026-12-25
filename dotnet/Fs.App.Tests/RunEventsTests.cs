// What fills the recent-events ring during a run: slow-run episodes from the pace levels, the engine's events, the
// background and foreground pair, the first thinning of the history. From src/ui/runEvents.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class RunEventsTests
{
    private const string Why = "the 3-D air flow is the heaviest part";
    private const string Said = " Likely reason: " + Why + ".";

    private double _now = 1_000_000;

    private EventLog Log() => new(40, () => _now);

    private static PaceInfo Pace(PaceLevel level, double? achieved = 40, double? capacity = 38) => new()
    {
        Level = level, Wanted = 60, Achieved = achieved, WaitingShare = 0, Capacity = capacity, Duty = 0.95, AheadS = 0, BufferS = 0, SinceMs = 0,
    };

    private static string[] Texts(EventLog log) => [.. log.List().Select(e => e.Text)];

    private static PerfEvent Event(int seq, PerfEventKind kind, double simS, double wallMs, string text) => new() { Seq = seq, Kind = kind, SimS = simS, WallMs = wallMs, Text = text };

    private static SimSnapshot With(params PerfEvent[] events)
    {
        var snap = SnapshotStoreTests.Snap(0).Copy();
        snap.Engine = new EngineInfo
        {
            Tier = QualityTier.Standard, TierRequested = default, TierCause = default, TierReason = "", Atmosphere = null!, Fire = null!, Embers = null!, Cadence = null!, Run = null!, Models = null!,
            Perf = new EnginePerfInfo { Modules = [], History = [], Events = events, Speed = null!, Step = null!, Duty = null!, Quality = null!, Reruns = null! },
        };
        return snap;
    }

    /// <summary>A watched run whose state and history the test moves.</summary>
    private sealed class Watched
    {
        public readonly Store<SessionState> State = new(new SessionState { Options = new WhatIfOptions(1, true, true) });
        public (int Thinned, double Spacing) History = (0, 60);
        public readonly RunWatch Watch;

        public Watched(EventLog log, Func<Action<IReadOnlyList<PerfEvent>>, Action>? onEngineEvents = null) =>
            Watch = RunEvents.WatchRun(State, () => History, log, onEngineEvents);
    }

    /// What:  a span of time is written in seconds, minutes and hours, never below zero.
    /// Why:   the events would show raw milliseconds or a negative time.
    /// ELI18: The log writes a time in words.
    [TestMethod]
    [TestCategory("History")]
    public void Waited_SpansOfTime_AreWrittenInWords()
    {
        // Arrange
        double[] spans = [0, 4_400, 59_600, 130_000, 3_660_000, -5000];
        // Act
        var words = spans.Select(RunEvents.Waited).ToArray();
        // Assert
        CollectionAssert.AreEqual(new[] { "0 s", "4 s", "1 min 0 s", "2 min 10 s", "1 h 1 min", "0 s" }, words);
    }

    /// What:  no event while the pace is ok or unknown.
    /// Why:   the log would fill with empty news.
    /// ELI18: A normal run writes nothing.
    [TestMethod]
    [TestCategory("History")]
    public void Observe_PaceOkOrUnknown_SaysNothing()
    {
        // Arrange
        var log = Log();
        var watch = new PaceWatch(log);
        // Act
        watch.Observe(null, 0);
        watch.Observe(Pace(PaceLevel.Ok), 60);
        // Assert
        Assert.IsEmpty(log.List());
    }

    /// What:  behind, waiting and back give one event per change, with the duration and the slowest ratio.
    /// Why:   the statistics screen would not tell how long and how slow the run was.
    /// ELI18: Each change of speed writes one line.
    [TestMethod]
    [TestCategory("History")]
    public void Observe_BehindThenWaitingThenBack_WritesOneEventPerChange()
    {
        // Arrange
        var log = Log();
        var watch = new PaceWatch(log);
        // Act
        watch.Observe(Pace(PaceLevel.Behind, 54, 50), 600);
        watch.Observe(Pace(PaceLevel.Behind, 50, 48), 660);
        _now += 20_000;
        watch.Observe(Pace(PaceLevel.Waiting, 24, 44), 700);
        watch.Observe(Pace(PaceLevel.Waiting, 30, 44), 720);
        _now += 100_000;
        watch.Observe(Pace(PaceLevel.Ok, 60, 90), 900);
        watch.Observe(Pace(PaceLevel.Ok), 960);
        // Assert
        CollectionAssert.AreEqual(new (EventKind, double?, string)[]
        {
            (EventKind.Slow, 600, "The simulation is falling behind: computing about 50×, asked for 60×."),
            (EventKind.Slow, 700, "Playback is now waiting for the simulation."),
            (EventKind.Slow, 900, "Back at the speed asked for after 2 min 0 s. Slowest: about 40 % of the speed asked for."),
        }, log.List().Select(e => (e.Kind, e.RunS, e.Text)).ToArray());
    }

    /// What:  a pause that ends a slow spell is not called "back at speed".
    /// Why:   the log would say that a slow run recovered when the person only paused it.
    /// ELI18: A pause ends the slow time. The words say so.
    [TestMethod]
    [TestCategory("History")]
    public void Observe_PauseEndsAWaitingSpell_SaysThatThePlaybackStopped()
    {
        // Arrange
        var log = Log();
        var watch = new PaceWatch(log);
        watch.Observe(Pace(PaceLevel.Waiting, 20, 30), 100);
        _now += 8000;
        // Act
        watch.Observe(null, 130);
        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Playback is waiting for the simulation: computing about 30×, asked for 60×.",
            "The slow spell ended after 8 s (playback was paused, jumped or changed speed). Slowest: about 33 % of the speed asked for.",
        }, Texts(log));
    }

    /// What:  a second episode starts afresh, and unknown speeds are not printed as numbers.
    /// Why:   the slowest ratio of one episode would show on the next one.
    /// ELI18: Each slow time counts alone.
    [TestMethod]
    [TestCategory("History")]
    public void Observe_SecondEpisodeWithUnknownSpeeds_StartsAfresh()
    {
        // Arrange
        var log = Log();
        var watch = new PaceWatch(log);
        watch.Observe(Pace(PaceLevel.Behind, 6, 6), 0);
        watch.Observe(Pace(PaceLevel.Ok), 10);
        // Act
        watch.Observe(Pace(PaceLevel.Behind, null, null), 20);
        watch.Observe(Pace(PaceLevel.Ok), 30);
        // Assert
        var texts = Texts(log);
        StringAssert.Contains(texts[1], "Slowest: about 10 % ");
        Assert.AreEqual("The simulation is falling behind: computing slower, asked for 60×.", texts[2]);
        Assert.DoesNotContain("Slowest", texts[3]);
    }

    /// What:  the likely reason is written once per episode, with the first event.
    /// Why:   each line would repeat the reason.
    /// ELI18: The log says why one time.
    [TestMethod]
    [TestCategory("History")]
    public void Observe_ReasonKnownFromTheStart_IsSaidOnce()
    {
        // Arrange
        var log = Log();
        var watch = new PaceWatch(log);
        // Act
        watch.Observe(Pace(PaceLevel.Behind, 54, 50), 600, Why);
        watch.Observe(Pace(PaceLevel.Behind, 50, 48), 660, Why);
        _now += 20_000;
        watch.Observe(Pace(PaceLevel.Waiting, 24, 44), 700, Why);
        _now += 100_000;
        watch.Observe(Pace(PaceLevel.Ok, 60, 90), 900);
        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "The simulation is falling behind: computing about 50×, asked for 60×." + Said,
            "Playback is now waiting for the simulation.",
            "Back at the speed asked for after 2 min 0 s. Slowest: about 40 % of the speed asked for.",
        }, Texts(log));
    }

    /// What:  a reason found after the start goes on the next event of the episode.
    /// Why:   the reason would be lost when the engine numbers come late.
    /// ELI18: A late reason goes on the next line.
    [TestMethod]
    [TestCategory("History")]
    public void Observe_ReasonFoundAfterTheStart_GoesOnTheNextEvent()
    {
        // Arrange
        var log = Log();
        var watch = new PaceWatch(log);
        watch.Observe(Pace(PaceLevel.Behind), 0);
        // Act
        watch.Observe(Pace(PaceLevel.Behind), 10, Why);
        _now += 5_000;
        watch.Observe(Pace(PaceLevel.Waiting), 20, Why);
        watch.Observe(Pace(PaceLevel.Ok), 30);
        // Assert
        var texts = Texts(log);
        Assert.HasCount(3, texts);
        Assert.DoesNotContain("Likely reason", texts[0]);
        Assert.AreEqual("Playback is now waiting for the simulation." + Said, texts[1]);
        Assert.DoesNotContain("Likely reason", texts[2]);
    }

    /// What:  an episode that finds its reason at its end says it there, and the next one does not keep it.
    /// Why:   an old reason would be given for a new slow time.
    /// ELI18: The reason of one slow time is not used for the next.
    [TestMethod]
    [TestCategory("History")]
    public void Observe_ReasonOfOneEpisode_IsNotCarriedToTheNext()
    {
        // Arrange
        var log = Log();
        var watch = new PaceWatch(log);
        watch.Observe(Pace(PaceLevel.Behind), 40);
        watch.Observe(Pace(PaceLevel.Behind), 50, "a big fire takes longer to compute");
        watch.Observe(null, 60);
        // Act
        watch.Observe(Pace(PaceLevel.Behind), 70);
        watch.Observe(Pace(PaceLevel.Ok), 80);
        // Assert
        var texts = Texts(log);
        StringAssert.Matches(texts[1], new System.Text.RegularExpressions.Regex(@"^The slow spell ended after .* Likely reason: a big fire takes longer to compute\.$"));
        CollectionAssert.AreEqual(new[] { false, false }, texts.Skip(2).Select(t => t.Contains("Likely reason")).ToArray());
    }

    /// What:  the watch starts the log with the run and records each engine event once.
    /// Why:   the same event would fill the log with each picture.
    /// ELI18: The log writes each engine message one time.
    [TestMethod]
    [TestCategory("History")]
    public void WatchRun_EngineEventsOfSnapshots_AreRecordedOnceEach()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        var tier = Event(1, PerfEventKind.Tier, 0, 5_000, "Detailed 3-D air chosen: about 41 ms per air step.");
        var slow = Event(2, PerfEventKind.LongSteps, 600, 9_000, "3 steps took over 250 ms.");
        // Act
        run.State.Set(s => s with { Snapshot = With(tier) });
        run.State.Set(s => s with { Snapshot = With(tier, slow) });
        run.State.Set(s => s with { Snapshot = With() });
        run.State.Set(s => s with { Snapshot = With(tier) });
        // Assert
        CollectionAssert.AreEqual(new (EventKind, double?, double, string)[]
        {
            (EventKind.Run, 0, 1_000_000, "Run started."),
            (EventKind.Tier, 0, 5_000, tier.Text),
            (EventKind.LongSteps, 600, 9_000, slow.Text),
        }, log.List().Select(e => (e.Kind, e.RunS, e.WallMs, e.Text)).ToArray());
    }

    /// What:  events of a new engine instance, whose numbers start again, are recorded too.
    /// Why:   the events of the new engine would be taken for old ones.
    /// ELI18: A new engine counts from one again. We keep its messages.
    [TestMethod]
    [TestCategory("History")]
    public void WatchRun_EventsOfANewEngine_AreRecorded()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        var first = Event(1, PerfEventKind.Tier, 0, 5_000, "Detailed 3-D air chosen: about 41 ms per air step.");
        var again = Event(1, PerfEventKind.Tier, 0, 90_000, "Fast surface-wind model chosen.");
        // Act
        run.State.Set(s => s with { Snapshot = With(first) });
        run.State.Set(s => s with { Snapshot = With(again) });
        run.State.Set(s => s with { Snapshot = With(first, again) });
        // Assert
        CollectionAssert.AreEqual(new[] { "Run started.", first.Text, again.Text }, Texts(log));
    }

    /// What:  a session that hands over the events of each snapshot has them recorded, and stop unhooks it.
    /// Why:   the event of a snapshot that was never on the screen would be lost.
    /// ELI18: The log hears each message, also of a picture that you did not see.
    [TestMethod]
    [TestCategory("History")]
    public void WatchRun_SessionHandsOverEvents_RecordsThemAndStopUnhooks()
    {
        // Arrange
        var log = Log();
        var sinks = new List<Action<IReadOnlyList<PerfEvent>>>();
        var run = new Watched(log, sink =>
        {
            sinks.Add(sink);
            return () => sinks.Remove(sink);
        });
        var rewind = Event(3, PerfEventKind.Rewind, 1200, 7_000, "Went back to 20:00.");
        // Act
        sinks[0]([rewind]);
        sinks[0]([rewind]);
        run.Watch.Stop();
        // Assert
        CollectionAssert.AreEqual(new[] { "Run started.", rewind.Text }, Texts(log));
        Assert.IsEmpty(sinks);
    }

    /// What:  a snapshot with no engine info adds nothing.
    /// Why:   the demo engine would make the screen fail.
    /// ELI18: A picture with no engine data writes no line.
    [TestMethod]
    [TestCategory("History")]
    public void WatchRun_SnapshotWithoutEngineInfo_AddsNothing()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        // Act
        run.State.Set(s => s with { Snapshot = SnapshotStoreTests.Snap(60) });
        // Assert
        Assert.HasCount(1, log.List());
    }

    /// What:  a pace change of the session is recorded with the time of the run.
    /// Why:   the statistics screen would show no slow spell.
    /// ELI18: A slow run writes a line with its time.
    [TestMethod]
    [TestCategory("History")]
    public void WatchRun_PaceEpisodeOfTheSession_IsRecorded()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        // Act
        run.State.Set(s => s with { Pace = Pace(PaceLevel.Waiting), ViewTime = 300 });
        _now += 10_000;
        run.State.Set(s => s with { Pace = Pace(PaceLevel.Ok), ViewTime = 420 });
        // Assert
        CollectionAssert.AreEqual(new[] { EventKind.Run, EventKind.Slow, EventKind.Slow }, log.List().Select(e => e.Kind).ToArray());
        Assert.AreEqual(420, log.List()[2].RunS);
    }

    /// What:  a store that did not thin its history adds no "history is full" line.
    /// Why:   the log would report a full memory when the pictures are only far apart.
    /// ELI18: Far pictures do not mean a full memory.
    [TestMethod]
    [TestCategory("History")]
    public void WatchRun_PicturesFarApartWithoutThinning_SaysNothing()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        run.History = (0, 94);
        // Act
        run.State.Set(s => s with { Snapshot = With(), ViewTime = 15 });
        run.State.Set(s => s with { Snapshot = With(), ViewTime = 30 });
        // Assert
        Assert.IsEmpty(log.List().Where(e => e.Kind == EventKind.History));
    }

    /// What:  the first thinning of the history is noted once, with the new spacing.
    /// Why:   the person would not know why old pictures are far apart.
    /// ELI18: When the memory is full, the log says so one time.
    [TestMethod]
    [TestCategory("History")]
    public void WatchRun_HistoryThinnedTwice_NotesTheFirstOnce()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        run.State.Set(s => s with { Snapshot = With() });
        // Act
        run.History = (1, 130);
        run.State.Set(s => s with { Snapshot = With(), ViewTime = 1800 });
        run.History = (2, 300);
        run.State.Set(s => s with { Snapshot = With() });
        // Assert
        CollectionAssert.AreEqual(new[] { "The history memory is full: older pictures are now about 130 s apart." }, log.List().Where(e => e.Kind == EventKind.History).Select(e => e.Text).ToArray());
    }

    /// What:  going to the background and coming back are recorded, with how long it was away.
    /// Why:   a slow spell of a hidden phone would look like a fault of the engine.
    /// ELI18: The log says when you left the app and when you came back.
    [TestMethod]
    [TestCategory("History")]
    public void Visibility_HiddenThenShown_RecordsTheTimeAway()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        // Act
        run.Watch.Visibility(true);
        _now += 125_000;
        run.Watch.Visibility(false);
        // Assert
        CollectionAssert.AreEqual(new[] { "Run started.", "The app went to the background.", "The app came back after 2 min 5 s in the background." }, Texts(log));
    }

    /// What:  after stop, the watch records nothing more.
    /// Why:   an old run would write into the log of the new run.
    /// ELI18: A stopped watch is silent.
    [TestMethod]
    [TestCategory("History")]
    public void Stop_WatchedRun_RecordsNothingMore()
    {
        // Arrange
        var log = Log();
        var run = new Watched(log);
        run.Watch.Stop();
        // Act
        run.Watch.Visibility(true);
        run.State.Set(s => s with { Pace = Pace(PaceLevel.Waiting) });
        // Assert
        CollectionAssert.AreEqual(new[] { "Run started." }, Texts(log));
    }
}
