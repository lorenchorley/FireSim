// The pace tracker driven by a fake clock and a small model of the engine: a worker that computes at a given speed while
// it is below its look-ahead target, and the real clock rule that holds the view at the newest result. Every frame is
// 50 ms of wall time. From src/ui/paceModel.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class PaceModelTests
{
    private const double FrameMs = 50;
    private const double Duration = 6 * 3600;

    private sealed class Rig(double speed = 60, double capacity = 200, double lead = 0, bool playing = true)
    {
        public readonly PaceTracker Tracker = new();
        public double Now = 100_000, View = 3600, Head = 3600 + lead, Speed = speed, Capacity = capacity;
        public bool Playing = playing, Seeking, Hidden, SpinUp, Reviewing;
        public string Tier = "standard";
        public double Reruns;
        /// <summary>null: the tracker counts the busy time itself.</summary>
        public double? Duty;
        /// <summary>The engine's own capacity reading; without it, the true capacity.</summary>
        public double? Reported;
        public bool HasReported;
        public PaceInfo? Info;
        /// <summary>Every distinct level seen, in order (null = nothing published).</summary>
        public readonly List<PaceLevel?> Levels = [];
        public PaceFrame? Last;

        public PaceLevel? Level => Info?.Level;

        public void Report(double? value) => (Reported, HasReported) = (value, true);

        public void Tick()
        {
            var dt = FrameMs / 1000;
            Now += FrameMs;
            var target = SimSession.RunTarget(View, Speed, Duration, 60);
            var busy = Playing && Head < target - 1e-6;
            if (busy) Head = Math.Min(target, Head + Capacity * dt);
            if (Playing && !Seeking) View = SimSession.AdvanceClock(View, Head, Speed, dt, Duration);
            Last = new PaceFrame
            {
                NowMs = Now, Playing = Playing, Seeking = Seeking, Hidden = Hidden, ViewTime = View, HeadTime = Head, Duration = Duration,
                Speed = Speed, SpinUp = SpinUp, Reviewing = Reviewing, Tier = Tier, Reruns = Reruns, Capacity = HasReported ? Reported : Capacity,
                Duty = Duty, Computing = busy,
            };
            Info = Tracker.Frame(Last);
            if (Levels.Count == 0 || Levels[^1] != Level) Levels.Add(Level);
        }

        public void Run(double seconds)
        {
            var n = (int)Math.Floor(seconds * 1000 / FrameMs + 0.5);
            for (var i = 0; i < n; i++) Tick();
        }

        /// <summary>Run until the level is the one asked (or the limit passes); returns the wall seconds it took.</summary>
        public double Until(PaceLevel? level, double limitS)
        {
            var t0 = Now;
            while (Now - t0 < limitS * 1000 && Level != level) Tick();
            return (Now - t0) / 1000;
        }

        /// <summary>The lead is used up and the worker produces nothing: the clock is held at the newest result.</summary>
        public void Stall(double seconds)
        {
            var was = Capacity;
            View = Head;
            Capacity = 0.0001;
            Run(seconds);
            Capacity = was;
        }
    }

    /// <summary>A run that has just entered waiting against a worker that is too slow.</summary>
    private static Rig Waiting(double speed = 60, double capacity = 38)
    {
        var r = new Rig(speed, capacity);
        r.Until(PaceLevel.Waiting, 120);
        return r;
    }

    private static Rig Lagging(double speed = 600) => Waiting(speed, 40);

    private static IEnumerable<double?> Numbers(PaceInfo p) => [p.Wanted, p.Achieved, p.WaitingShare, p.Capacity, p.Duty, p.AheadS, p.BufferS, p.SinceMs];

    /// What:  the tracker stays silent during the first seconds of play.
    /// Why:   without the wait, every Play would flash a "slow" signal.
    /// ELI18: The tracker says nothing for the first 15 seconds of play.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_FirstSecondsOfPlay_PublishesNothing()
    {
        // Arrange
        var r = new Rig(60, 200);
        // Act
        r.Run(PaceModel.GraceS - 1);
        // Assert
        Assert.IsNull(r.Info);
    }

    /// What:  a fast worker gives level ok with the speed asked for and no waiting.
    /// Why:   a phone that keeps up would be told it is slow.
    /// ELI18: A fast computer gives the level "ok".
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_WorkerMuchFasterThanPlayback_StaysOk()
    {
        // Arrange
        var r = new Rig(60, 200);
        // Act
        r.Run(PaceModel.GraceS + 119);
        // Assert
        Assert.AreEqual(PaceLevel.Ok, r.Level);
        Assert.IsFalse(r.Levels.Any(l => l is PaceLevel.Behind or PaceLevel.Waiting));
        Assert.AreEqual(60, r.Info!.Wanted);
        Assert.AreEqual(0, r.Info.WaitingShare);
        Assert.IsTrue(r.Info.Achieved > 59 && r.Info.Achieved <= 60.01);
        Assert.IsGreaterThan(1000, r.Info.AheadS);
        Assert.AreEqual(r.Info.AheadS / 60, r.Info.BufferS, 1e-6);
    }

    /// What:  the achieved speed appears only after about 10 s of play.
    /// Why:   a speed read from a few frames would be noise shown to the user.
    /// ELI18: The achieved speed shows after about 10 seconds.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_UnderTenSecondsOfPlay_HasNoAchievedSpeed()
    {
        // Arrange
        var r = new Rig();
        r.Run(PaceModel.GraceS + 5);
        var early = r.Info!.Achieved;
        // Act
        r.Run(6);
        // Assert
        Assert.IsNull(early);
        Assert.IsNotNull(r.Info!.Achieved);
    }

    /// What:  a worker that computes exactly at the speed asked for is not called slow.
    /// Why:   a run that keeps up would show the warning button.
    /// ELI18: A computer that is just fast enough stays "ok".
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_WorkerJustKeepsUp_StaysOk()
    {
        // Arrange
        var r = new Rig(60, 60, 1800);
        // Act
        r.Run(90);
        // Assert
        Assert.AreEqual(PaceLevel.Ok, r.Level);
        Assert.IsFalse(r.Levels.Any(l => l is PaceLevel.Behind or PaceLevel.Waiting));
    }

    /// What:  a slow but mostly idle worker is not behind.
    /// Why:   a worker with nothing left to compute would be reported as lagging.
    /// ELI18: A computer that rests most of the time is not late.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_SlowButIdleWorker_StaysOk()
    {
        // Arrange
        var r = new Rig(60, 50, 1800) { Duty = 0.3 };
        r.Report(50);
        // Act
        r.Run(60);
        // Assert
        Assert.AreEqual(PaceLevel.Ok, r.Level);
        Assert.AreEqual(50, r.Info!.Capacity);
        Assert.IsFalse(r.Levels.Any(l => l is PaceLevel.Behind or PaceLevel.Waiting));
    }

    /// What:  a drop in capacity gives behind while a buffer is still left.
    /// Why:   the early warning would disappear: the user would only learn of it when playback stalls.
    /// ELI18: When the computer becomes slow, the level first becomes "behind".
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_CapacityDrops_GivesBehindFirst()
    {
        // Arrange
        var r = new Rig(60, 200, 1800);
        r.Run(40);
        r.Capacity = 38;
        // Act
        var seconds = r.Until(PaceLevel.Behind, 60);
        // Assert
        Assert.IsLessThan(15, seconds);
        Assert.AreEqual(38, r.Info!.Capacity);
        Assert.IsTrue(r.Info.Duty >= 0.9);
        Assert.AreEqual(0, r.Info.WaitingShare);
        Assert.IsGreaterThan(900, r.Info.AheadS);
    }

    /// What:  once the buffer is used up, behind becomes waiting and the clock moves at the worker's pace.
    /// Why:   a stalled playback would still read as merely behind.
    /// ELI18: When there is nothing left to show, the level becomes "waiting".
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_BufferUsedUp_GivesWaiting()
    {
        // Arrange
        var r = new Rig(60, 200, 1800);
        r.Run(40);
        r.Capacity = 38;
        r.Until(PaceLevel.Behind, 60);
        // Act
        r.Until(PaceLevel.Waiting, 200);
        r.Run(15);
        // Assert
        CollectionAssert.AreEqual(new PaceLevel?[] { null, PaceLevel.Ok, PaceLevel.Behind, PaceLevel.Waiting }, r.Levels);
        Assert.IsGreaterThan(PaceModel.WaitingEnterShare, r.Info!.WaitingShare);
        Assert.IsLessThan(60, r.Info.AheadS);
        Assert.IsTrue(r.Info.Achieved > 30 && r.Info.Achieved < 45);
    }

    /// What:  a worker too slow from the start gives waiting soon after the wait, never before it.
    /// Why:   the signal would come before the run had a chance to settle, or never.
    /// ELI18: A very slow computer gives "waiting" after about 20 seconds.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_FarTooSlowFromTheStart_GivesWaitingAfterTheGrace()
    {
        // Arrange
        var r = new Rig(600, 40);
        // Act
        var t = r.Until(PaceLevel.Waiting, 120);
        // Assert
        Assert.IsTrue(t > PaceModel.GraceS && t < PaceModel.GraceS + PaceModel.WaitingEnterHoldS + 4);
        Assert.IsGreaterThan(0.5, r.Info!.WaitingShare);
        Assert.AreEqual(600, r.Info.Wanted);
        Assert.AreEqual(40, r.Info.Capacity);
    }

    /// What:  short holds that are under 15 % of the time never give waiting.
    /// Why:   normal hiccups would raise the warning.
    /// ELI18: Short pauses do not give "waiting".
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_HeldATenthOfTheTime_NeverGivesWaiting()
    {
        // Arrange
        var r = new Rig(60, 200, 1800);
        r.Run(PaceModel.GraceS + 2);
        // Act
        for (var i = 0; i < 8; i++)
        {
            r.Run(9);
            r.Stall(1);
        }

        // Assert
        Assert.IsTrue(r.Info!.WaitingShare > 0.05 && r.Info.WaitingShare < PaceModel.WaitingEnterShare);
        CollectionAssert.DoesNotContain(r.Levels, PaceLevel.Waiting);
    }

    /// What:  the clock stopped at the end of the run is not waiting.
    /// Why:   every finished run would end with a "slow" warning.
    /// ELI18: The end of the run is not a slow computer.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_AtTheEndOfTheRun_IsNotWaiting()
    {
        // Arrange
        var r = new Rig(60, 5000) { View = Duration - 1200, Head = Duration - 1200 };
        // Act
        r.Run(20 + 25);
        // Assert
        Assert.AreEqual(Duration, r.View);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
        Assert.AreEqual(0, r.Info!.WaitingShare);
    }

    /// What:  without a duty from the engine the tracker counts the busy time itself; a reported duty wins.
    /// Why:   engines that report no duty could never be judged.
    /// ELI18: The tracker measures the busy time when the engine does not.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_NoDutyReported_CountsItItself()
    {
        // Arrange
        var r = Waiting();
        var own = r.Info!.Duty;
        r.Duty = 0.5;
        // Act
        r.Run(1);
        // Assert
        Assert.IsTrue(own > 0.9);
        Assert.AreEqual(0.5, r.Info!.Duty);
    }

    /// What:  without a capacity the tracker never says behind but still says waiting.
    /// Why:   a guess about the capacity would be shown as a measurement.
    /// ELI18: With no speed value from the engine, only "waiting" is possible.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_NoCapacity_SaysWaitingButNeverBehind()
    {
        // Arrange
        var r = new Rig(600, 40);
        r.Report(null);
        // Act
        r.Until(PaceLevel.Waiting, 120);
        // Assert
        Assert.AreEqual(PaceLevel.Waiting, r.Level);
        CollectionAssert.DoesNotContain(r.Levels, PaceLevel.Behind);
        Assert.IsNull(r.Info!.Capacity);
    }

    /// What:  waiting stays during a recovery shorter than 20 s.
    /// Why:   the signal would flicker.
    /// ELI18: A short good period does not remove the warning.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_RecoveryUnderTwentySeconds_KeepsWaiting()
    {
        // Arrange
        var r = Waiting();
        r.Capacity = 400;
        // Act
        r.Run(10 + PaceModel.WaitingLeaveHoldS - 5);
        // Assert
        Assert.AreEqual(PaceLevel.Waiting, r.Level);
        Assert.IsLessThan(PaceModel.WaitingLeaveShare, r.Info!.WaitingShare);
    }

    /// What:  waiting leaves once the share stays low for 20 s.
    /// Why:   the warning would stay for the rest of the run.
    /// ELI18: A long good period removes the warning.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_RecoveryOverTwentySeconds_ReturnsToOk()
    {
        // Arrange
        var r = Waiting();
        r.Capacity = 400;
        // Act
        r.Run(10 + PaceModel.WaitingLeaveHoldS + 3);
        // Assert
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  a relapse during the recovery starts the 20 s again.
    /// Why:   a run that still stalls would be called fine.
    /// ELI18: A new pause starts the count again.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_RelapseDuringRecovery_StartsTheCountAgain()
    {
        // Arrange
        var r = Waiting();
        r.Capacity = 400;
        r.Run(10 + 15);
        r.Stall(2);
        // Act
        r.Run(10 + 15);
        var afterRelapse = r.Level;
        r.Run(10);
        // Assert
        Assert.AreEqual(PaceLevel.Waiting, afterRelapse);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  behind leaves only at 97 % of the speed asked for, held 10 s.
    /// Why:   the signal would flicker around 90 %.
    /// ELI18: The computer must be clearly fast again to remove "behind".
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_BehindAndCapacityRecovers_LeavesOnlyAtNinetySevenPercentAfterTenSeconds()
    {
        // Arrange
        var r = new Rig(60, 38, 1800);
        r.Until(PaceLevel.Behind, 60);
        // Act
        r.Capacity = 56;
        r.Run(30);
        var between = r.Level;
        r.Capacity = 60;
        r.Run(PaceModel.BehindLeaveHoldS - 2);
        var early = r.Level;
        r.Run(4);
        // Assert
        Assert.AreEqual(PaceLevel.Behind, between);
        Assert.AreEqual(PaceLevel.Behind, early);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  behind also leaves after the worker is idle for 10 s.
    /// Why:   an idle worker would keep the warning for ever.
    /// ELI18: A computer that rests is not late.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_BehindAndWorkerIdle_ReturnsToOk()
    {
        // Arrange
        var r = new Rig(60, 38, 1800);
        r.Until(PaceLevel.Behind, 60);
        r.Duty = 0.5;
        r.Run(PaceModel.BehindLeaveHoldS - 2);
        var early = r.Level;
        // Act
        r.Run(4);
        // Assert
        Assert.AreEqual(PaceLevel.Behind, early);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  a dip shorter than 10 s does not give behind.
    /// Why:   every small slowdown would raise the signal.
    /// ELI18: A very short slow moment is ignored.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_ShortDip_NeverGivesBehind()
    {
        // Arrange
        var r = new Rig(60, 200, 1800);
        r.Run(30);
        // Act
        r.Capacity = 38;
        r.Run(7);
        r.Capacity = 200;
        r.Run(40);
        // Assert
        Assert.AreEqual(PaceLevel.Ok, r.Level);
        CollectionAssert.DoesNotContain(r.Levels, PaceLevel.Behind);
    }

    /// What:  a change of speed while waiting drops the signal and the new speed is judged after the wait.
    /// Why:   numbers about the old speed would be shown for the new one.
    /// ELI18: A new playback speed starts a new measure.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_SpeedLoweredWhileWaiting_IsJudgedAfresh()
    {
        // Arrange
        var r = Waiting();
        r.Speed = 30;
        r.Run(1);
        var dropped = r.Info;
        // Act
        r.Run(PaceModel.GraceS + 25);
        // Assert
        Assert.IsNull(dropped);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
        Assert.AreEqual(30, r.Info!.Wanted);
    }

    /// What:  leaving waiting lands on behind while the engine still reads slow and busy.
    /// Why:   the signal would vanish although the simulation is still late.
    /// ELI18: After "waiting" the level can be "behind".
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_WaitingEndsButEngineStillSlow_LandsOnBehind()
    {
        // Arrange
        var r = new Rig(60, 400) { Duty = 0.97 };
        r.Report(38);
        r.Stall(1);
        r.Capacity = 0.0001;
        r.View = r.Head;
        r.Until(PaceLevel.Waiting, 120);
        // Act
        r.Capacity = 400;
        r.Run(10 + PaceModel.WaitingLeaveHoldS + 3);
        // Assert
        Assert.AreEqual(PaceLevel.Behind, r.Level);
    }

    /// What:  the time of the last level change is kept while the level holds.
    /// Why:   the run events would give wrong durations.
    /// ELI18: The tracker remembers when the level changed.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_LevelHolds_KeepsTheTimeOfTheLastChange()
    {
        // Arrange
        var r = Waiting();
        var at = r.Info!.SinceMs;
        // Act
        r.Run(5);
        // Assert
        Assert.IsTrue(at <= r.Now - 5000 && at > r.Now - 8000);
        Assert.AreEqual(at, r.Info!.SinceMs);
    }

    /// What:  shares and speeds come from a trailing window of about 10 s.
    /// Why:   one old stall would weigh on the signal for ever.
    /// ELI18: Old pauses are forgotten after about 10 seconds.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_OldStall_LeavesTheWindow()
    {
        // Arrange
        var r = new Rig(60, 200, 1800);
        r.Run(30);
        r.Stall(3);
        var after = r.Info!.WaitingShare;
        // Act
        r.Run(12);
        // Assert
        Assert.IsGreaterThan(0.2, after);
        Assert.AreEqual(0, r.Info!.WaitingShare);
    }

    /// What:  nothing is published while a jump computes, and the wait starts when it ends.
    /// Why:   a long jump would be reported as a slow playback.
    /// ELI18: A jump in time is not measured.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_Seeking_PublishesNothingAndWaitsAfterwards()
    {
        // Arrange
        var r = Lagging();
        r.Seeking = true;
        r.Run(61);
        var during = r.Info;
        r.Seeking = false;
        var t0 = r.Now;
        // Act
        r.Run(PaceModel.GraceS - 1);
        var early = r.Info;
        r.Until(PaceLevel.Waiting, 120);
        // Assert
        Assert.IsNull(during);
        Assert.IsNull(early);
        Assert.IsGreaterThan(PaceModel.GraceS + PaceModel.WaitingEnterHoldS, (r.Now - t0) / 1000);
    }

    /// What:  nothing is published while paused, and the wait restarts at Play.
    /// Why:   a paused run would keep a stale warning.
    /// ELI18: Pause stops the measure.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_Paused_PublishesNothingAndWaitsAfterPlay()
    {
        // Arrange
        var r = Lagging();
        r.Playing = false;
        r.Run(122);
        var paused = r.Info;
        r.Playing = true;
        // Act
        r.Run(PaceModel.GraceS - 1);
        var early = r.Info;
        r.Until(PaceLevel.Waiting, 60);
        // Assert
        Assert.IsNull(paused);
        Assert.IsNull(early);
        Assert.AreEqual(PaceLevel.Waiting, r.Level);
    }

    /// What:  after the app was hidden the wait is 5 s, not 15.
    /// Why:   going to the background would hide the signal for too long, or judge frozen frames.
    /// ELI18: After the app returns, the tracker waits 5 seconds.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_AfterHidden_WaitsFiveSeconds()
    {
        // Arrange
        var r = Lagging();
        r.Hidden = true;
        r.Run(3);
        var hidden = r.Info;
        r.Hidden = false;
        r.Run(PaceModel.HiddenGraceS - 1);
        var early = r.Info;
        // Act
        r.Run(2);
        // Assert
        Assert.IsNull(hidden);
        Assert.IsNull(early);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  a gap between frames drops the window and waits 5 s.
    /// Why:   a suspended page would count as a huge stall.
    /// ELI18: A frozen screen is not a slow computer.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_GapInTheFrames_DropsTheWindow()
    {
        // Arrange
        var r = Lagging();
        r.Now += PaceModel.GapMs + 1000;
        r.Run(1);
        var after = r.Info;
        // Act
        r.Run(PaceModel.HiddenGraceS + 1);
        // Assert
        Assert.IsNull(after);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  nothing is judged during the spin-up or before there are results; the wait starts with the first results.
    /// Why:   every build of a 3-D run would start with a warning.
    /// ELI18: The warm-up of the engine is not measured.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_SpinUp_StartsTheWaitWithTheFirstResults()
    {
        // Arrange
        var r = new Rig(600, 40) { SpinUp = true };
        r.Run(60);
        var spinning = r.Info;
        r.SpinUp = false;
        r.View = 0;
        r.Head = 0;
        r.Capacity = 0;
        r.Run(2);
        var noResults = r.Info;
        r.Head = 600;
        r.Capacity = 40;
        // Act
        r.Run(PaceModel.GraceS - 1);
        var early = r.Info;
        r.Run(2);
        // Assert
        Assert.IsNull(spinning);
        Assert.IsNull(noResults);
        Assert.IsNull(early);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  a tier switch drops everything and waits 15 s.
    /// Why:   the re-spin of the engine would be read as lag.
    /// ELI18: A change of engine level starts a new measure.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_TierSwitch_DropsEverything()
    {
        // Arrange
        var r = Lagging();
        r.Tier = "fast";
        r.Run(1);
        var after = r.Info;
        // Act
        r.Run(PaceModel.GraceS - 2);
        var early = r.Info;
        r.Until(PaceLevel.Waiting, 60);
        // Assert
        Assert.IsNull(after);
        Assert.IsNull(early);
        Assert.AreEqual(PaceLevel.Waiting, r.Level);
    }

    /// What:  a re-run from an earlier time drops the window.
    /// Why:   an edit would be judged with the numbers of the old run.
    /// ELI18: A new run starts a new measure.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_Rerun_DropsTheWindow()
    {
        // Arrange
        var r = Lagging();
        r.Reruns += 1;
        // Act
        r.Run(1);
        // Assert
        Assert.IsNull(r.Info);
    }

    /// What:  nothing is judged while history is replayed.
    /// Why:   a replay, not limited by the worker, would be judged.
    /// ELI18: Looking at the past is not measured.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_Reviewing_PublishesNothing()
    {
        // Arrange
        var r = Lagging();
        r.Reviewing = true;
        r.Run(30);
        var during = r.Info;
        r.Reviewing = false;
        // Act
        r.Run(PaceModel.GraceS - 1);
        // Assert
        Assert.IsNull(during);
        Assert.IsNull(r.Info);
    }

    /// What:  the newest result moving backward drops the window.
    /// Why:   a rewind would count as negative progress.
    /// ELI18: A rewind starts a new measure.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_HeadMovesBack_DropsTheWindow()
    {
        // Arrange
        var r = Lagging();
        r.Head -= 900;
        r.View = Math.Min(r.View, r.Head);
        r.Run(0.1);
        var after = r.Info;
        // Act
        r.Run(PaceModel.GraceS - 1);
        // Assert
        Assert.IsNull(after);
        Assert.IsNull(r.Info);
    }

    /// What:  a step back of under a second is jitter.
    /// Why:   rounding noise would reset the tracker all the time.
    /// ELI18: A very small step back is ignored.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_HeadMovesBackUnderASecond_IsIgnored()
    {
        // Arrange
        var r = new Rig(60, 200, 1800);
        r.Run(PaceModel.GraceS + 3);
        r.Head -= 0.5;
        // Act
        r.Run(0.1);
        // Assert
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  a change of speed in the middle of a window drops it.
    /// Why:   old numbers about another speed would stay.
    /// ELI18: A new speed removes the old numbers.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_SpeedChangedMidWindow_DropsTheWindow()
    {
        // Arrange
        var r = Lagging(600);
        r.Speed = 60;
        r.Run(0.1);
        var after = r.Info;
        // Act
        r.Run(PaceModel.GraceS - 1);
        // Assert
        Assert.IsNull(after);
        Assert.IsNull(r.Info);
    }

    /// What:  "as fast as possible" never has a pace.
    /// Why:   Max speed would always read as too slow.
    /// ELI18: The Max speed is not measured.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_MaxSpeed_NeverPublishes()
    {
        // Arrange
        var r = new Rig(double.PositiveInfinity, 40);
        // Act
        r.Run(120);
        // Assert
        Assert.IsNull(r.Info);
        CollectionAssert.AreEqual(new PaceLevel?[] { null }, r.Levels);
    }

    /// What:  excluding an edit drops the window and starts the 15 s wait.
    /// Why:   an edit re-run would raise the signal.
    /// ELI18: An edit starts a new measure.
    [TestMethod]
    [TestCategory("Pace")]
    public void Exclude_Edit_DropsTheWindowAndWaits()
    {
        // Arrange
        var r = Lagging();
        // Act
        r.Tracker.Exclude(PaceExclusion.Edit, r.Now);
        var dropped = r.Tracker.Info;
        r.Run(PaceModel.GraceS - 1);
        var early = r.Info;
        r.Run(2);
        // Assert
        Assert.IsNull(dropped);
        Assert.IsNull(early);
        Assert.AreEqual(PaceLevel.Ok, r.Level);
    }

    /// What:  the tracker does not write to the frame it is given.
    /// Why:   the session could see its own numbers changed by the observer.
    /// ELI18: The tracker only reads.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_AnyFrame_DoesNotChangeIt()
    {
        // Arrange
        var frame = new PaceFrame { NowMs = 1000, Playing = true, ViewTime = 100, HeadTime = 200, Duration = Duration, Speed = 60, Tier = "standard", Reruns = 0, Capacity = 38, Duty = 0.97, Computing = true };
        object?[] Fields() => typeof(PaceFrame).GetProperties().Select(p => p.GetValue(frame)).ToArray();
        var before = Fields();
        // Act
        new PaceTracker().Frame(frame);
        // Assert
        CollectionAssert.AreEqual(before, Fields());
    }

    /// What:  the same object comes back until there is something new to say.
    /// Why:   the whole screen would redraw on every frame.
    /// ELI18: The result changes only when there is news.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_NothingNew_ReturnsTheSameObject()
    {
        // Arrange
        var r = new Rig(60, 200, 1800);
        r.Run(30);
        var first = r.Info;
        // Act
        r.Tick();
        var next = r.Info;
        r.Run(1.2);
        // Assert
        Assert.AreSame(first, next);
        Assert.AreNotSame(first, r.Info);
    }

    /// What:  no published number is NaN or infinite, whatever the engine reports.
    /// Why:   the sheet would print "NaN" to the user.
    /// ELI18: Bad numbers from the engine never reach the screen.
    [TestMethod]
    [TestCategory("Pace")]
    public void Frame_BadEngineNumbers_PublishesOnlyFiniteNumbers()
    {
        // Arrange
        var r = new Rig(60, 38);
        double?[] bad = [double.NaN, double.PositiveInfinity, -5, 0, 1e300, null];
        var seen = new List<double?>();
        // Act
        for (var i = 0; i < 400; i++)
        {
            r.Report(bad[i % bad.Length]);
            r.Duty = i % 3 == 0 ? bad[(i + 1) % bad.Length] : null;
            r.Tick();
            if (r.Info is not null) seen.AddRange(Numbers(r.Info));
        }

        r.Report(38);
        r.Duty = null;
        r.Run(60);
        // Assert
        seen.AddRange(Numbers(r.Info!));
        Assert.IsTrue(seen.All(v => v is null || double.IsFinite(v.Value)));
    }

    /// What:  the debug hook publishes its level whatever the frames say, and gives control back.
    /// Why:   the browser specs of the signal would test nothing.
    /// ELI18: A test can force a level and then release it.
    [TestMethod]
    [TestCategory("Pace")]
    public void Force_Level_WinsOverFramesUntilReleased()
    {
        // Arrange
        var r = new Rig(60, 200, 1800, playing: false);
        // Act
        var forced = r.Tracker.Force(PaceLevel.Waiting, 123);
        r.Run(5);
        var held = r.Level;
        r.Tracker.Force(PaceLevel.Behind, 5);
        r.Run(1);
        var behind = r.Level;
        r.Tracker.Force(null);
        r.Run(1);
        // Assert
        Assert.AreEqual(123, forced!.SinceMs);
        Assert.AreEqual(PaceLevel.Waiting, held);
        Assert.AreEqual(PaceLevel.Behind, behind);
        Assert.IsNull(r.Info);
    }

    /// What:  every forced level is a complete reading with finite numbers.
    /// Why:   the debug hook would show a half-empty sheet.
    /// ELI18: Each forced level has all its numbers.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(PaceLevel.Ok)]
    [DataRow(PaceLevel.Behind)]
    [DataRow(PaceLevel.Waiting)]
    public void ForcedPace_AnyLevel_IsACompleteReading(PaceLevel level)
    {
        // Arrange
        const double now = 0;
        // Act
        var p = PaceModel.ForcedPace(level, now);
        // Assert
        Assert.AreEqual(level, p.Level);
        Assert.IsTrue(Numbers(p).All(v => v is not null && double.IsFinite(v.Value)));
    }

    /// What:  the forced level is read from the address only in a dev build or with ?debug, and only if it is a level.
    /// Why:   a link could fake a warning for a normal user.
    /// ELI18: Only the debug mode can force a level.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow("?paceLevel=waiting", false, null)]
    [DataRow("?mock=1&paceLevel=waiting", false, null)]
    [DataRow("?debug=1&paceLevel=waiting", false, PaceLevel.Waiting)]
    [DataRow("?debug&paceLevel=behind", false, PaceLevel.Behind)]
    [DataRow("?mock=1&paceLevel=ok", true, PaceLevel.Ok)]
    [DataRow("?paceLevel=waiting", true, PaceLevel.Waiting)]
    [DataRow("?debug=1&paceLevel=slow", false, null)]
    [DataRow("?debug=1", false, null)]
    [DataRow("", true, null)]
    public void DebugPaceLevel_Address_GivesTheAllowedLevel(string search, bool dev, PaceLevel? expected)
    {
        // Arrange
        var address = search;
        // Act
        var level = PaceModel.DebugPaceLevel(address, dev);
        // Assert
        Assert.AreEqual(expected, level);
    }

    /// What:  the signal is announced on entering waiting only, at most once every two minutes.
    /// Why:   a screen reader would repeat the warning without end.
    /// ELI18: The spoken warning is rare.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(PaceLevel.Ok, PaceLevel.Waiting, null, 0, true)]
    [DataRow(PaceLevel.Behind, PaceLevel.Waiting, null, 0, true)]
    [DataRow(null, PaceLevel.Waiting, null, 0, true)]
    [DataRow(PaceLevel.Waiting, PaceLevel.Waiting, null, 0, false)]
    [DataRow(PaceLevel.Ok, PaceLevel.Behind, null, 0, false)]
    [DataRow(PaceLevel.Waiting, PaceLevel.Ok, null, 0, false)]
    [DataRow(PaceLevel.Waiting, null, null, 0, false)]
    [DataRow(PaceLevel.Ok, PaceLevel.Waiting, 0.0, 60_000, false)]
    [DataRow(PaceLevel.Ok, PaceLevel.Waiting, 0.0, 119_999, false)]
    [DataRow(PaceLevel.Ok, PaceLevel.Waiting, 0.0, 120_000, true)]
    [DataRow(PaceLevel.Ok, PaceLevel.Waiting, 300_000.0, 419_999, false)]
    public void ShouldAnnounce_LevelChange_AnnouncesRarely(PaceLevel? prev, PaceLevel? next, double? lastMs, int nowMs, bool expected)
    {
        // Arrange
        double now = nowMs;
        // Act
        var announce = PaceModel.ShouldAnnounce(prev, next, lastMs, now);
        // Assert
        Assert.AreEqual(expected, announce);
    }
}
