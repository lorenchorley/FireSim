// The timeline contract of SimSession: jumps, fast-forward, scrubbing, steps and speeds. From src/ui/session.timeline.test.ts
// (the cases with the real engine need the engine port and are not here).
namespace Fs.App.Tests;

[TestClass]
public class SessionTimelineTests
{
    private readonly ManualFrames _frames = new();
    private readonly FakeView _view = new();

    private async Task<(FakeEngine E, SimSession S)> Start(double duration = 7200, FakeEngine? engine = null)
    {
        var e = engine ?? new FakeEngine();
        e.Duration = duration;
        var s = new SimSession(Make.Scenario(duration), e, _view, _frames, new SimSessionOptions { MaxBytes = 1e9 });
        await s.Start();
        return (e, s);
    }

    private static SessionState St(SimSession s) => s.State.Get();

    /// <summary>
    /// What:  the screen is left while the engine starts.
    /// Why:   the engine's "disposed" error would leave the screen's first render and end the whole circuit.
    /// ELI18: The user goes away before the engine is ready. Nothing fails.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Start_ScreenLeftWhileTheEngineStarts_EndsWithNoError()
    {
        // Arrange
        var engine = new FakeEngine { Starting = new TaskCompletionSource<Insight[]>() };
        var s = new SimSession(Make.Scenario(7200), engine, _view, _frames, new SimSessionOptions { MaxBytes = 1e9 });
        var starting = s.Start();

        // Act
        s.Dispose();
        engine.Starting.SetException(new InvalidOperationException("disposed"));
        var forecast = await starting;

        // Assert
        Assert.IsEmpty(forecast);
    }

    /// <summary>
    /// What:  a jump inside the computed range.
    /// Why:   the timeline would start the engine again for a time that is already computed, or show the step before it.
    /// ELI18: Computed time is shown at once. The engine does not run.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_InsideTheComputedRange_ShowsThatExactTimeWithoutRunningTheEngine()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(1800);

        // Act
        s.Seek(437);

        // Assert
        Assert.AreEqual(437, St(s).ViewTime);
        Assert.AreEqual(437, St(s).Snapshot!.Time);
        Assert.AreEqual(420, St(s).Snapshot!.Stats.Time);
        Assert.IsTrue(St(s).Reviewing);
        Assert.IsNull(St(s).SeekTarget);
        Assert.IsEmpty(e.Runs());
    }

    /// <summary>
    /// What:  a jump to the newest result.
    /// Why:   the screen would keep saying that the user looks at the past.
    /// ELI18: At the newest result you are not reviewing.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_ToTheNewestResult_IsNotReviewing()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(1800);
        s.Seek(100);

        // Act
        s.Seek(1800);

        // Assert
        Assert.IsFalse(St(s).Reviewing);
        Assert.AreEqual(1800, St(s).Snapshot!.Time);
    }

    /// <summary>
    /// What:  times outside the scenario and values that are not numbers.
    /// Why:   the clock could leave the scenario or become NaN.
    /// ELI18: A jump stays between the start and the end.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(-50.0, 0.0)]
    [DataRow(double.NaN, 100.0)]
    [DataRow(double.PositiveInfinity, 100.0)]
    public async Task Seek_OutsideTheScenario_ClampsOrIgnores(double asked, double shown)
    {
        // Arrange
        var (e, s) = await Start(3600);
        e.History(600);
        s.Seek(100);

        // Act
        s.Seek(asked);

        // Assert
        Assert.AreEqual(shown, St(s).ViewTime);
        Assert.IsNull(St(s).SeekTarget);
    }

    /// <summary>
    /// What:  whether playback goes on after a jump.
    /// Why:   a jump would stop a running playback, or start one the user did not ask for.
    /// ELI18: A jump keeps the play state, and the caller can change it.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(true, null, true)]
    [DataRow(false, null, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, true)]
    public async Task Seek_InsideTheRange_KeepsOrSetsThePlayState(bool playing, bool? resume, bool expected)
    {
        // Arrange
        var (e, s) = await Start();
        e.History(1800);
        if (playing) s.Play();

        // Act
        s.Seek(900, resume);

        // Assert
        Assert.AreEqual(expected, St(s).Playing);
        Assert.AreEqual(900, St(s).ViewTime);
    }

    /// <summary>
    /// What:  a step back and a step forward.
    /// Why:   the step buttons would move to a wrong time.
    /// ELI18: A step moves the clock by that many seconds. Past the computed range the engine runs.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task StepBy_BackThenPastTheRange_MovesThenFastForwards()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(1800);
        s.Seek(1000);
        s.StepBy(-60);
        Assert.AreEqual(940, St(s).ViewTime);

        // Act
        s.StepBy(3600);

        // Assert
        Assert.AreEqual(4540, St(s).SeekTarget);
        CollectionAssert.AreEqual(new[] { 4540.0 }, e.Runs());
    }

    /// <summary>
    /// What:  a fast-forward from start to landing.
    /// Why:   the view could go backwards, pass the target or never land.
    /// ELI18: The engine runs to the target. The picture follows each result and stops at the target.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_BeyondTheRange_FollowsEachResultAndStopsAtTheTarget()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        var seen = new List<double>();
        s.State.Subscribe((x, _) => seen.Add(x.ViewTime), x => x.ViewTime);

        // Act
        s.Seek(1800);
        e.ProduceAll();

        // Assert
        Assert.IsNull(St(s).SeekTarget);
        Assert.AreEqual(1800, St(s).ViewTime);
        Assert.AreEqual(1800, St(s).Snapshot!.Time);
        Assert.IsFalse(St(s).Playing);
        CollectionAssert.AreEqual(seen.Order().ToList(), seen);
        CollectionAssert.AreEqual(new[] { 1800.0 }, e.Runs());
    }

    /// <summary>
    /// What:  the progress number of a fast-forward.
    /// Why:   the progress bar would show a wrong part of the way.
    /// ELI18: Progress is the part of the way from the start time to the target.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_WhileResultsArrive_ReportsThePartOfTheWayDone()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Seek(600);
        s.Seek(1800);
        Assert.AreEqual(0, St(s).SeekProgress);

        // Act
        e.Produce();
        e.Produce();
        e.Produce();

        // Assert
        Assert.AreEqual(180.0 / 1200, St(s).SeekProgress, 1e-6);
    }

    /// <summary>
    /// What:  a target between two results, with an engine that goes past it.
    /// Why:   the clock would stop at the engine's mark, not at the time asked for.
    /// ELI18: The picture stops at the exact time that you asked for.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_ToATimeBetweenResults_StopsExactlyThere()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);

        // Act
        s.Seek(1237);
        e.ProduceAll();

        // Assert
        Assert.AreEqual(1240, St(s).HeadTime);
        Assert.AreEqual(1237, St(s).ViewTime);
        Assert.AreEqual(1237, St(s).Snapshot!.Time);
    }

    /// <summary>
    /// What:  playback after landing.
    /// Why:   a jump made while playing would leave the run paused.
    /// ELI18: If it played before the jump, it plays after the jump.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(true, false, true)]
    [DataRow(false, false, false)]
    [DataRow(false, true, true)]
    public async Task Seek_FastForwardLands_PlaysOnWhenItPlayedOrPlayWasPressed(bool playing, bool pressPlay, bool expected)
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.SetSpeed(120);
        if (playing) s.Play();
        s.Seek(1500);
        Assert.IsFalse(St(s).Playing);

        // Act
        if (pressPlay) s.Play();
        e.ProduceAll();

        // Assert
        Assert.AreEqual(expected, St(s).Playing);
        Assert.AreEqual(1500, St(s).ViewTime);
    }

    /// <summary>
    /// What:  a second jump during a fast-forward.
    /// Why:   the first target would still be the one that lands.
    /// ELI18: A new jump replaces the old one.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_DuringAFastForward_TakesTheNewTarget()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Seek(1800);
        e.Produce();

        // Act
        s.Seek(3000);

        // Assert
        Assert.AreEqual(3000, St(s).SeekTarget);
        Assert.AreEqual(0, St(s).SeekProgress);
        CollectionAssert.AreEqual(new[] { 1800.0, 3000.0 }, e.Runs());
    }

    /// <summary>
    /// What:  the three ways to stop a fast-forward.
    /// Why:   the engine would keep running after the user stopped it, or the view would jump away.
    /// ELI18: Stop keeps the picture where it is and stops the engine.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow("pause")]
    [DataRow("toggle")]
    [DataRow("cancel")]
    public async Task Pause_DuringAFastForward_StaysWhereTheViewIs(string how)
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Seek(3000);
        e.Produce();
        e.Produce();

        // Act
        if (how == "pause") s.Pause();
        else if (how == "toggle") s.Toggle();
        else s.CancelSeek();

        // Assert
        Assert.IsNull(St(s).SeekTarget);
        Assert.IsFalse(St(s).Playing);
        Assert.AreEqual(720, St(s).ViewTime);
        Assert.IsFalse(e.Running);
    }

    /// <summary>
    /// What:  an ignition during a fast-forward.
    /// Why:   the fire mark would be made at a time the user does not see.
    /// ELI18: A change stops the jump and happens at the time on the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Ignite_DuringAFastForward_CancelsItAndAppliesAtTheViewTime()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Seek(3000);
        e.Produce();
        e.Produce();

        // Act
        var mark = s.Ignite(Make.Mark("x"));

        // Assert
        Assert.IsNull(St(s).SeekTarget);
        Assert.AreEqual(720, mark.Time);
    }

    /// <summary>
    /// What:  when the screen is told about new cards during a fast-forward.
    /// Why:   a card of the future would be shown, or a card would be announced twice.
    /// ELI18: A card appears only when the clock reaches it, one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public async Task Seek_AcrossCardTimes_RevealsEachCardOnceInOrder()
    {
        // Arrange
        var (e, s) = await Start();
        e.InsightsAt[660] = [Make.Card("a", 610)];
        e.InsightsAt[900] = [Make.Card("b", 850), Make.Card("c", 890, InsightSeverity.Danger)];
        e.InsightsAt[1200] = [Make.Card("d", 1150)];
        e.InsightsAt[1510] = [Make.Card("late", 1508)];
        e.History(600);
        var revealed = new List<string>();
        s.Reveal += i => revealed.Add(i.Id);

        // Act
        s.Seek(1505);
        e.ProduceAll();
        s.Seek(200);
        s.Seek(1509);

        // Assert
        CollectionAssert.AreEqual(new[] { "a", "b", "c", "d", "late" }, revealed);
    }

    /// <summary>
    /// What:  a card after the clock.
    /// Why:   the list would give away what happens next.
    /// ELI18: The list has no card from after the time on the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public async Task VisibleInsights_ForACardAfterTheClock_LeavesItOut()
    {
        // Arrange
        var (e, s) = await Start();
        e.InsightsAt[660] = [Make.Card("late", 650)];
        e.History(660);
        s.Seek(600);

        // Act
        var visible = s.VisibleInsights();

        // Assert
        Assert.IsEmpty(visible);
        Assert.HasCount(1, St(s).Insights);
    }

    private static Insight Keyed(string id, double time, InsightSeverity severity)
    {
        var card = Make.Card(id, time, severity);
        card.Key = "heavy-fuel:12";
        return card;
    }

    /// <summary>
    /// What:  a card and its more severe repeat that arrive in one picture.
    /// Why:   a fast engine puts more than one minute in a picture, and the more severe warning was lost.
    /// ELI18: One picture brings a mild card and then a severe card. The list keeps the two cards.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public async Task Snapshot_WithACardAndItsMoreSevereRepeat_KeepsBothCards()
    {
        // Arrange
        var (e, s) = await Start();
        e.InsightsAt[360] = [Keyed("mild", 240, InsightSeverity.Info), Keyed("severe", 300, InsightSeverity.Watch)];

        // Act
        e.History(360);

        // Assert
        CollectionAssert.AreEqual(new[] { "mild", "severe" }, St(s).Insights.Select(i => i.Id).ToArray());
    }

    /// <summary>
    /// What:  the announcement of a Danger card that arrives in one picture with its milder first report.
    /// Why:   the vibration and the pause for danger start from this announcement: without it the danger passes in silence.
    /// ELI18: The clock comes to a danger card. The screen is told about it, also when a mild card came with it.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public async Task Seek_PastACardAndItsDangerRepeatInOnePicture_RevealsTheDangerCard()
    {
        // Arrange
        var (e, s) = await Start();
        e.InsightsAt[360] = [Keyed("mild", 240, InsightSeverity.Watch), Keyed("danger", 300, InsightSeverity.Danger)];
        e.History(600);
        s.Seek(200);
        var revealed = new List<string>();
        s.Reveal += i => revealed.Add(i.Id);

        // Act
        s.Seek(400);

        // Assert
        CollectionAssert.Contains(revealed, "danger");
    }

    /// <summary>
    /// What:  a card and its repeat of the same severity that arrive in one picture.
    /// Why:   the same warning would be in the list twice.
    /// ELI18: The same card comes two times with the same severity. The list keeps one card.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public async Task Snapshot_WithACardAndItsRepeatOfTheSameSeverity_KeepsOneCard()
    {
        // Arrange
        var (e, s) = await Start();
        e.InsightsAt[360] = [Keyed("first", 240, InsightSeverity.Watch), Keyed("again", 300, InsightSeverity.Watch)];

        // Act
        e.History(360);

        // Assert
        CollectionAssert.AreEqual(new[] { "first" }, St(s).Insights.Select(i => i.Id).ToArray());
    }

    /// <summary>
    /// What:  a pause made by the reveal of a Danger card when the jump lands.
    /// Why:   the landing would start playback again and hide the warning.
    /// ELI18: A Danger card that pauses keeps the run paused.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public async Task Seek_WhenARevealListenerPauses_StaysPaused()
    {
        // Arrange
        var (e, s) = await Start();
        e.InsightsAt[660] = [Make.Card("d", 650, InsightSeverity.Danger)];
        e.History(600);
        s.Reveal += i => s.Pause();

        // Act
        s.Seek(700, true);
        e.ProduceAll();

        // Assert
        Assert.IsFalse(St(s).Playing);
        Assert.IsNull(St(s).SeekTarget);
    }

    /// <summary>
    /// What:  an engine rewind during a fast-forward.
    /// Why:   the jump would be lost or would land on stale results.
    /// ELI18: The engine can go back a little. The jump still arrives.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_WhenTheEngineRewinds_GoesOnToTheTarget()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Seek(2400);
        e.Produce();
        e.Produce();
        e.Produce();

        // Act
        e.EmitRewound(660);
        e.ProduceAll();

        // Assert
        Assert.AreEqual(2400, St(s).ViewTime);
        Assert.IsNull(St(s).SeekTarget);
    }

    /// <summary>
    /// What:  an engine that stops before the target.
    /// Why:   the screen would wait for ever.
    /// ELI18: If the engine stops early, the jump ends at the newest result.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_WhenTheEngineGoesIdleShort_EndsAtTheNewestResult()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Seek(3000);
        e.Produce();
        e.Produce();

        // Act
        e.EmitStatus(e.Time, false, 0);

        // Assert
        Assert.IsNull(St(s).SeekTarget);
        Assert.AreEqual(720, St(s).ViewTime);
        Assert.IsFalse(St(s).Playing);
    }

    /// <summary>
    /// What:  an engine error.
    /// Why:   the clock would keep running with nothing to show.
    /// ELI18: An error stops the jump and the playback, and is kept for the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Errors")]
    public async Task OnError_WhilePlaying_StopsAndKeepsTheMessage()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Play();

        // Act
        e.EmitError("boom");

        // Assert
        Assert.AreEqual("boom", St(s).Error);
        Assert.IsFalse(St(s).Playing);
    }

    /// <summary>
    /// What:  status reports of earlier runs during a fast-forward.
    /// Why:   an old "not running" would end a jump that has just started.
    /// ELI18: Only reports of the run to this target count.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task OnStatus_FromEarlierRuns_DoesNotEndTheJump()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        e.DeferRunStatus = true;
        s.Seek(1800);

        // Act
        e.EmitStatus(600, true, 0, 2400);
        e.EmitStatus(600, false, 0, 2400);
        e.EmitStatus(600, false, 0, 1800);

        // Assert
        Assert.AreEqual(1800, St(s).SeekTarget);
    }

    /// <summary>
    /// What:  a jump to the very end with resume.
    /// Why:   the screen would not say that the period is over, or would try to play past it.
    /// ELI18: At the end it says "ended" one time and does not play.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Seek_ToTheEndWithResume_AnnouncesTheEndAndDoesNotPlay()
    {
        // Arrange
        var (e, s) = await Start(1800);
        e.History(600);
        var ended = 0;
        s.Ended += () => ended++;

        // Act
        s.Seek(1800, true);
        e.ProduceAll();
        s.Play();

        // Assert
        Assert.AreEqual(1, ended);
        Assert.AreEqual(1800, St(s).ViewTime);
        Assert.IsFalse(St(s).Playing);
    }

    /// <summary>
    /// What:  a drag on the timeline that began while playing.
    /// Why:   dragging would start the engine, or playback would not come back.
    /// ELI18: A drag shows computed pictures only. After the drag it plays again.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task EndScrub_AfterADragThatBeganWhilePlaying_PlaysAgainWithoutRunsDuringTheDrag()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(1800);
        s.Play();
        var runs = e.Runs().Count;
        s.BeginScrub();
        s.Scrub(500);
        s.Scrub(99999);
        Assert.AreEqual(1800, St(s).ViewTime);
        Assert.AreEqual(runs, e.Runs().Count);

        // Act
        s.EndScrub(731);

        // Assert
        Assert.AreEqual(731, St(s).ViewTime);
        Assert.IsTrue(St(s).Playing);
    }

    /// <summary>
    /// What:  a drag that began while paused.
    /// Why:   a drag would start playback by itself.
    /// ELI18: A paused run stays paused after a drag.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task EndScrub_AfterADragThatBeganPaused_StaysPaused()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(1800);
        s.BeginScrub();
        s.Scrub(900);

        // Act
        s.EndScrub(900);

        // Assert
        Assert.IsFalse(St(s).Playing);
        Assert.AreEqual(900, St(s).ViewTime);
    }

    /// <summary>
    /// What:  the speeds that are accepted.
    /// Why:   a zero or negative speed would freeze or reverse the clock.
    /// ELI18: A speed must be more than zero. "As fast as possible" is allowed.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(0.5, 0.5)]
    [DataRow(double.PositiveInfinity, double.PositiveInfinity)]
    [DataRow(0.0, 60.0)]
    [DataRow(-3.0, 60.0)]
    [DataRow(double.NaN, 60.0)]
    public async Task SetSpeed_AnyValue_KeepsOnlyPositiveOnes(double asked, double kept)
    {
        // Arrange
        var (_, s) = await Start();

        // Act
        s.SetSpeed(asked);

        // Assert
        Assert.AreEqual(kept, St(s).Speed);
    }

    /// <summary>
    /// What:  the clock while playing.
    /// Why:   playback would run at a wrong speed.
    /// ELI18: The clock moves by the speed times the real time.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Play_AsFramesPass_MovesTheClockBySpeedTimesWallTime()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(3000);
        s.SetSpeed(30);
        s.Play();

        // Act
        for (var i = 0; i < 4; i++) _frames.Frame(250);

        // Assert
        Assert.AreEqual(30, St(s).ViewTime, 1e-9);
    }

    /// <summary>
    /// What:  playback that is faster than the engine.
    /// Why:   the clock would show times that are not computed, or playback would stop.
    /// ELI18: The clock waits for the engine. It does not stop.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Play_AtTheNewestResult_WaitsAndStaysPlaying()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.SetSpeed(3600);
        s.Play();

        // Act
        for (var i = 0; i < 30; i++) _frames.Frame(250);

        // Assert
        Assert.AreEqual(600, St(s).ViewTime);
        Assert.IsTrue(St(s).Playing);
    }

    /// <summary>
    /// What:  playback that reaches the end of the scenario.
    /// Why:   the run would go past the end or never say that it is over.
    /// ELI18: At the end it stops and says "ended".
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Play_ToTheEnd_StopsAndAnnouncesTheEnd()
    {
        // Arrange
        var (e, s) = await Start(600);
        e.History(600);
        var ended = 0;
        s.Ended += () => ended++;
        s.Seek(500);
        s.SetSpeed(600);
        s.Play();

        // Act
        for (var i = 0; i < 10; i++) _frames.Frame(250);

        // Assert
        Assert.AreEqual(600, St(s).ViewTime);
        Assert.IsFalse(St(s).Playing);
        Assert.AreEqual(1, ended);
    }

    /// <summary>
    /// What:  how often the map gets a new picture while playing.
    /// Why:   the map would be updated at every frame, which costs too much.
    /// ELI18: While it plays, the map gets about six pictures each second.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public async Task Play_AtSpeed60_SendsPicturesOnTenSecondMarks()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(3000);
        s.SetSpeed(60);
        s.Play();
        _view.Updates.Clear();

        // Act
        for (var i = 0; i < 40; i++) _frames.Frame(16);

        // Assert
        Assert.IsGreaterThan(2, _view.Updates.Count);
        Assert.IsLessThan(8, _view.Updates.Count);
        Assert.IsTrue(_view.Updates.All(t => t % 10 == 0));
    }

    /// <summary>
    /// What:  the steps follow the settings.
    /// Why:   a change in the settings would not reach the running simulation.
    /// ELI18: The run uses the steps of the settings, now and after each change.
    /// </summary>
    [TestMethod]
    [TestCategory("Settings")]
    public async Task BindStepSettings_AsTheSettingsChange_KeepsTheSessionEqual()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        var store = new SettingsStore(new Prefs(new MemoryPreferenceStore()));
        store.Set(x => x with { TimeStep = 30 });
        var off = SessionSettings.BindStepSettings(s, store);
        Assert.AreEqual(30, St(s).TimeStep);

        // Act
        store.Set(x => x with { TimeStep = 10 });
        store.Set(x => x with { SolverStep = 2 });
        off();
        store.Set(x => x with { TimeStep = 120 });

        // Assert
        Assert.AreEqual(10, St(s).TimeStep);
        Assert.AreEqual(2, St(s).SolverStep);
        CollectionAssert.AreEqual(new[] { "setOption", "rewind" }, e.Names().TakeLast(2).ToList());
    }

    /// <summary>
    /// What:  a change of the display step.
    /// Why:   it would compute the run again, although only later pictures change.
    /// ELI18: The engine is told the new step. Nothing is computed again.
    /// </summary>
    [TestMethod]
    [TestCategory("Settings")]
    public async Task SetTimeStep_WithAValue_TellsTheEngineWithoutARewind()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);

        // Act
        s.SetTimeStep(10);
        s.SetTimeStep(0);

        // Assert
        Assert.AreEqual(10, St(s).TimeStep);
        Assert.AreEqual(10, s.Snapshots.DisplayStep);
        CollectionAssert.DoesNotContain(e.Names(), "rewind");
    }

    /// <summary>
    /// What:  a change of the solver step.
    /// Why:   the old results would stay, although they belong to the old step.
    /// ELI18: The run is computed again from the time on the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Settings")]
    public async Task SetSolverStep_FromThePast_RewindsAndDropsLaterResults()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(1800);
        s.Seek(900);
        e.Calls.Clear();

        // Act
        s.SetSolverStep(2);

        // Assert
        CollectionAssert.AreEqual(new[] { "setOption", "rewind" }, e.Names());
        Assert.AreEqual(900, St(s).HeadTime);
        Assert.AreEqual(900, s.Snapshots.Range()!.Value.End);
    }
}
