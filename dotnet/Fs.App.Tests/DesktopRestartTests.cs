// "Continue on this device": the plan and the whole step. Carried over from src/ui/desktopRestart.test.ts. The session here is a
// stand-in: what a real session forgets and counts again is checked with the session's own tests.
namespace Fs.App.Tests;

internal static class Marks
{
    public static ScenarioData Scenario(Ignition[]? ignitions = null, ScenarioEdit[]? edits = null, double? maxStepS = 0) => new()
    {
        Id = "s", Name = "s", Origin = default!, Extent = 3000, Terrain = null!, Fuel = null!, Weather = null!, StartTime = 0, Duration = 7200,
        Ignitions = ignitions ?? [], Edits = edits ?? [], Options = Options(maxStepS),
    };

    private static SimOptions Options(double? maxStepS)
    {
        var o = SimOptions.Default();
        o.MaxStepS = maxStepS;
        return o;
    }

    public static Ignition Fire(string id, double time = 0) =>
        new() { Id = id, Kind = IgnitionKind.Point, Points = [(0, 0)], Time = time, Radius = 40, Origin = IgnitionOrigin.Observed };

    public static FuelEdit Fuel(string id) => new() { Id = id, Shape = null! };

    public static WindDirectionEdit Turn(string id, double time) => new() { Id = id, Dir = 180, Time = time, MadeAt = 0 };

    public static WindEdit Wind(string id, double time, double speed = 8) => new() { Id = id, X = 0, Y = 0, Radius = 300, Speed = speed, Dir = 200, Time = time };

    public static RestartState State(ScenarioData sc) => new()
    {
        Ignitions = sc.Ignitions,
        Edits = [.. sc.Edits.Select(e => (e, 0.0))],
        Coupling = sc.Options.Coupling,
        Embers = sc.Options.Embers,
        MountainPhenomena = sc.Options.MountainPhenomena,
        TimeStep = sc.Options.SnapshotInterval,
        SolverStep = sc.Options.MaxStepS ?? 0,
    };

    public static string Say(RestartStep step) => step switch
    {
        RestartStep.SetOption o => $"option {o.Key}",
        RestartStep.Ignite i => $"ignite {i.Ignition.Id}",
        RestartStep.Edit e => FormattableString.Invariant($"edit {e.ScenarioEdit.Id} {e.Time}"),
        _ => "?",
    };
}

internal sealed class FakeSession : IRestartSession
{
    private readonly List<Action> _changed = [];
    private readonly SwitchableController _proxy;

    public FakeSession(SwitchableController proxy, ScenarioData? scenario = null)
    {
        _proxy = proxy;
        Scenario = scenario ?? Marks.Scenario();
        RestartState = Marks.State(Scenario);
        proxy.OnError(message => Set(RestartState with { Error = message }));
    }

    public ScenarioData Scenario { get; }
    public RestartState RestartState { get; private set; }
    public int Restarts { get; private set; }

    public void Set(RestartState next)
    {
        var changed = next.Error != RestartState.Error;
        RestartState = next;
        if (!changed) return;
        foreach (var cb in _changed.ToArray()) cb();
    }

    public void Ignite(Ignition i)
    {
        RestartState = RestartState with { Ignitions = [.. RestartState.Ignitions, i] };
        _proxy.Ignite(i);
    }

    public void Edit(ScenarioEdit e, double time)
    {
        RestartState = RestartState with { Edits = [.. RestartState.Edits, (e, time)] };
        _proxy.Edit(e, time);
    }

    public void Restart()
    {
        Restarts++;
        _proxy.Pause();
        Set(RestartState with { Error = null });
    }

    public Action OnErrorChanged(Action cb)
    {
        _changed.Add(cb);
        return () => _changed.Remove(cb);
    }
}

[TestClass]
public sealed class DesktopRestartPlanTests
{
    private static RestartPlan Plan(ScenarioData sc, RestartState? state = null, params (string Id, int N)[] order) =>
        DesktopRestart.PlanRestart(new RestartInput { Scenario = sc, State = state ?? Marks.State(sc), Order = order.ToDictionary(o => o.Id, o => o.N) });

    /// <summary>
    /// What:  a run with nothing marked restarts as the scenario itself, with nothing sent after it.
    /// Why:   the new run would not be the same as the first one.
    /// ELI18: With no change, the app starts the same scenario again.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void PlanRestart_NothingChanged_IsTheScenarioAlone()
    {
        // Arrange
        var sc = Marks.Scenario();
        // Act
        var plan = Plan(sc);
        // Assert
        Assert.AreSame(sc, plan.Scenario);
        Assert.IsEmpty(plan.Steps);
    }

    /// <summary>
    /// What:  only the options that differ from the scenario are sent, in a fixed order.
    /// Why:   a change the person made would be lost on this device.
    /// ELI18: The app sends again the settings that you changed.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void PlanRestart_ChangedOptions_SendsThoseOnly()
    {
        // Arrange
        var sc = Marks.Scenario();
        var state = Marks.State(sc) with { Coupling = 0.5, MountainPhenomena = false, TimeStep = 120, SolverStep = 6 };
        // Act
        var steps = Plan(sc, state).Steps;
        // Assert
        Assert.AreSequenceEqual(
            [
                new RestartStep.SetOption(SimOptionKey.Coupling, 0.5), new RestartStep.SetOption(SimOptionKey.MountainPhenomena, false),
                new RestartStep.SetOption(SimOptionKey.SnapshotInterval, 120.0), new RestartStep.SetOption(SimOptionKey.MaxStepS, 6.0),
            ],
            steps);
    }

    /// <summary>
    /// What:  the step limit of the scenario is not sent again, and going back to automatic is sent.
    /// Why:   the engine of this device would run with another step than the person sees.
    /// ELI18: The app sends the step limit only when it is different.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(6.0, 0)]
    [DataRow(0.0, 1)]
    public void PlanRestart_ScenarioWithAStepLimit_SendsItOnlyWhenChanged(double step, int sent)
    {
        // Arrange
        var sc = Marks.Scenario(maxStepS: 6);
        // Act
        var steps = Plan(sc, Marks.State(sc) with { SolverStep = step }).Steps;
        // Assert
        Assert.HasCount(sent, steps);
    }

    /// <summary>
    /// What:  the person's marks come back in the order of the calls, each with its own time.
    /// Why:   two marks at the same time could be applied in the other order and give another fire.
    /// ELI18: The app sends your fires and changes again in the order you made them.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("a,f,b,w", "ignite a|edit f 600|ignite b|edit w 1800")]
    [DataRow("f,w,b,a", "edit f 600|edit w 1800|ignite b|ignite a")]
    public void PlanRestart_Marks_FollowTheCallNumbers(string calls, string expected)
    {
        // Arrange
        var sc = Marks.Scenario();
        var state = Marks.State(sc) with
        {
            Ignitions = [Marks.Fire("a", 600), Marks.Fire("b", 600)],
            Edits = [(Marks.Fuel("f"), 600), (Marks.Turn("w", 1800), 1800)],
        };
        var order = calls.Split(',').Select((id, n) => (id, n)).ToArray();
        // Act
        var steps = Plan(sc, state, order).Steps;
        // Assert
        Assert.AreEqual(expected, string.Join('|', steps.Select(Marks.Say)));
    }

    /// <summary>
    /// What:  marks with no call number go last, ignitions first, in list order.
    /// Why:   such a mark would be lost or would break the order of the others.
    /// ELI18: A mark with no number goes to the end.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void PlanRestart_MarksWithoutANumber_GoLast()
    {
        // Arrange
        var sc = Marks.Scenario();
        var state = Marks.State(sc) with { Ignitions = [Marks.Fire("a"), Marks.Fire("b")], Edits = [(Marks.Fuel("f"), 0), (Marks.Fuel("g"), 0)] };
        // Act
        var steps = Plan(sc, state, ("g", 0)).Steps;
        // Assert
        Assert.AreEqual("edit g 0|ignite a|ignite b|edit f 0", string.Join('|', steps.Select(Marks.Say)));
    }

    /// <summary>
    /// What:  the scenario's own marks come back with the scenario; a removed one does not come back.
    /// Why:   a fire the person removed would burn again, or a fire would be lit twice.
    /// ELI18: What you removed stays removed.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void PlanRestart_RemovedOwnMarks_AreLeftOut()
    {
        // Arrange
        var own = Marks.Fire("own");
        var ownEdit = Marks.Wind("belt", 0);
        var sc = Marks.Scenario([own, Marks.Fire("gone")], [ownEdit, Marks.Wind("goneWind", 900)]);
        var mine = Marks.Fire("mine", 120);
        var state = Marks.State(sc) with { Ignitions = [own, mine], Edits = [(ownEdit, 0)] };
        // Act
        var plan = Plan(sc, state, ("mine", 0));
        // Assert
        Assert.AreSequenceEqual([own], plan.Scenario.Ignitions);
        Assert.AreSequenceEqual<ScenarioEdit>([ownEdit], plan.Scenario.Edits);
        Assert.AreSequenceEqual<RestartStep>([new RestartStep.Ignite(mine)], plan.Steps);
        Assert.IsTrue(sc.Ignitions.Length == 2 && sc.Edits.Length == 2);
    }

    /// <summary>
    /// What:  a scenario edit sent again keeps the first one in the scenario and re-applies the new one from its time.
    /// Why:   the change the person made would be lost.
    /// ELI18: A change that you made again is sent again.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void PlanRestart_OwnEditSentAgain_AppliesTheNewOne()
    {
        // Arrange
        var sc = Marks.Scenario(edits: [Marks.Wind("belt", 0)]);
        var again = Marks.Wind("belt", 1200, 3);
        var state = Marks.State(sc) with { Edits = [(again, 1200)] };
        // Act
        var plan = Plan(sc, state, ("belt", 4));
        // Assert
        Assert.AreSame(sc, plan.Scenario);
        Assert.AreSequenceEqual<RestartStep>([new RestartStep.Edit(again, 1200)], plan.Steps);
    }

    /// <summary>
    /// What:  the steps are sent to an engine in the order given.
    /// Why:   the engine would get the marks in another order.
    /// ELI18: The app sends the steps one after the other.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ApplyPlan_Steps_ReachTheEngineInOrder()
    {
        // Arrange
        var engine = new FakeController();
        // Act
        DesktopRestart.ApplyPlan(engine, [new RestartStep.SetOption(SimOptionKey.Coupling, 0.0), new RestartStep.Ignite(Marks.Fire("a")), new RestartStep.Edit(Marks.Fuel("f"), 5)]);
        // Assert
        Assert.AreSequenceEqual(["setOption Coupling", "ignite a", "edit f 5"], engine.Calls);
    }
}

[TestClass]
public sealed class DesktopContinueTests
{
    private sealed class Run
    {
        public FakeController Desktop { get; } = new();
        public SwitchableController Proxy { get; }
        public FakeSession Session { get; }
        public List<string> Said { get; } = [];
        public int Started { get; private set; }

        public Run(FakeController? standby = null, ScenarioData? scenario = null)
        {
            Proxy = new SwitchableController(Desktop, standby);
            Session = new FakeSession(Proxy, scenario);
        }

        public void Cut() => Desktop.Emit("The desktop connection closed.");

        public Task Continue(Func<ISimController> make, int timeoutMs = DesktopRestart.START_TIMEOUT_MS) => DesktopRestart.ContinueOnDevice(new ContinueDeps
        {
            Session = Session,
            Proxy = Proxy,
            MakeController = make,
            Announce = Said.Add,
            Started = () => Started++,
            TimeoutMs = timeoutMs,
        });
    }

    private static FakeController Failing() => new() { Start = () => Task.FromException<Insight[]>(new InvalidOperationException("init failed")) };

    /// <summary>
    /// What:  a cut link moves nothing by itself.
    /// Why:   the run would restart without the person's choice.
    /// ELI18: When the desktop is gone, the app waits for your tap.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void Cut_Link_DoesNotSwitchByItself()
    {
        // Arrange
        var run = new Run();
        // Act
        run.Cut();
        // Assert
        Assert.AreSame(run.Desktop, run.Proxy.Inner);
        Assert.AreEqual("The desktop connection closed.", run.Session.RestartState.Error);
    }

    /// <summary>
    /// What:  the tap starts the same scenario on a new engine, sends the options then the marks, drops the desktop and says so.
    /// Why:   the run on this device would differ from the one the person saw.
    /// ELI18: "Continue on this device" starts your scenario again with your fires and changes.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task ContinueOnDevice_Tap_RestartsOnANewEngineWithTheMarks()
    {
        // Arrange
        var run = new Run();
        run.Session.Ignite(Marks.Fire("fire-a"));
        run.Session.Edit(Marks.Fuel("brush-1"), 0);
        run.Session.Ignite(Marks.Fire("fire-b"));
        run.Session.Edit(Marks.Turn("turn-1", 1800), 1800);
        run.Session.Set(run.Session.RestartState with { TimeStep = 120, SolverStep = 6 });
        run.Cut();
        var local = new FakeController();
        // Act
        await run.Continue(() => local);
        // Assert
        Assert.AreSame(local, run.Proxy.Inner);
        Assert.AreEqual(1, run.Desktop.Disposed);
        Assert.AreEqual(1, run.Session.Restarts);
        Assert.AreSequenceEqual([DesktopWords.RESTARTED_HERE], run.Said);
        Assert.AreSequenceEqual(["init", "setOption SnapshotInterval", "setOption MaxStepS", "ignite fire-a", "edit brush-1 0", "ignite fire-b", "edit turn-1 1800"], local.Calls);
        Assert.IsNull(run.Session.RestartState.Error);
    }

    /// <summary>
    /// What:  after the switch the session hears the new engine through the same listeners.
    /// Why:   an error of this device would not be shown.
    /// ELI18: The screen listens to the new engine.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task ContinueOnDevice_Switched_ListenersHearTheNewEngine()
    {
        // Arrange
        var run = new Run();
        run.Cut();
        var local = new FakeController();
        await run.Continue(() => local);
        // Act
        local.Emit("a problem of this device");
        // Assert
        Assert.AreEqual("a problem of this device", run.Session.RestartState.Error);
    }

    /// <summary>
    /// What:  a second restart keeps the order of all the marks.
    /// Why:   marks made after the first restart would move to the front.
    /// ELI18: A second restart keeps your order.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task ContinueOnDevice_SecondTime_KeepsTheOrder()
    {
        // Arrange
        var run = new Run();
        run.Session.Ignite(Marks.Fire("one"));
        await run.Continue(() => new FakeController());
        run.Session.Edit(Marks.Fuel("two"), 0);
        run.Session.Ignite(Marks.Fire("three"));
        var second = new FakeController();
        // Act
        await run.Continue(() => second);
        // Assert
        Assert.AreSequenceEqual(["ignite one", "edit two 0", "ignite three"], second.Calls.Where(c => c.StartsWith("ignite", StringComparison.Ordinal) || c.StartsWith("edit", StringComparison.Ordinal)));
    }

    /// <summary>
    /// What:  an engine that cannot be made, or cannot start, leaves the desktop run as it was.
    /// Why:   the run would be lost and the person could not try again.
    /// ELI18: If this device cannot start, nothing changes and you can tap again.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ContinueOnDevice_StartFails_LeavesTheRunAsItWas(bool made)
    {
        // Arrange
        var run = new Run();
        run.Cut();
        var bad = Failing();
        // Act
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => run.Continue(() => made ? bad : throw new InvalidOperationException("no engine")));
        // Assert
        Assert.AreSame(run.Desktop, run.Proxy.Inner);
        Assert.IsTrue(run.Desktop.Disposed == 0 && run.Started == 0 && run.Said.Count == 0 && run.Session.Restarts == 0);
        Assert.AreEqual(made ? 1 : 0, bad.Disposed);
        Assert.AreEqual("The desktop connection closed.", run.Session.RestartState.Error);
    }

    /// <summary>
    /// What:  the standby is used first; if it fails, the second tap makes a new engine.
    /// Why:   a broken spare engine would be asked again for ever.
    /// ELI18: The app tries the spare engine one time only.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task ContinueOnDevice_StandbyFails_TheNextTapMakesAFreshOne()
    {
        // Arrange
        var standby = Failing();
        var run = new Run(standby);
        run.Cut();
        var made = 0;
        ISimController Make()
        {
            made++;
            return new FakeController();
        }

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => run.Continue(Make));
        var askedFirst = made;
        // Act
        await run.Continue(Make);
        // Assert
        Assert.IsTrue(askedFirst == 0 && made == 1 && standby.Disposed == 1 && run.Desktop.Disposed == 1);
        Assert.IsNull(run.Proxy.Standby);
    }

    /// <summary>
    /// What:  a standby that failed while idle is not asked at all.
    /// Why:   the person would wait for an engine that cannot answer.
    /// ELI18: The app does not use a spare engine that is broken.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task ContinueOnDevice_StandbyFailedWhileIdle_IsNotAsked()
    {
        // Arrange
        var standby = new FakeController();
        var run = new Run(standby);
        run.Cut();
        standby.Emit("simulation worker failed");
        var fresh = new FakeController();
        // Act
        await run.Continue(() => fresh);
        // Assert
        Assert.IsEmpty(standby.Calls);
        Assert.AreEqual(1, standby.Disposed);
        Assert.AreSame(fresh, run.Proxy.Inner);
    }

    /// <summary>
    /// What:  what the new engine says while it starts is heard once it is the run's engine.
    /// Why:   the first picture or message of the new run would be lost.
    /// ELI18: The app keeps the first messages of the new engine.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task ContinueOnDevice_SaidWhileStarting_IsHeardAfterTheSwitch()
    {
        // Arrange
        var next = new FakeController();
        next.Start = () =>
        {
            next.Emit("said while starting");
            return Task.FromResult(Array.Empty<Insight>());
        };
        var run = new Run();
        run.Cut();
        // Act
        await run.Continue(() => next);
        // Assert
        Assert.AreEqual("said while starting", run.Session.RestartState.Error);
    }

    /// <summary>
    /// What:  an engine that never answers is given up and thrown away.
    /// Why:   the button would stay busy for ever.
    /// ELI18: If this device does not answer, the app stops waiting.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task ContinueOnDevice_SilentEngine_IsGivenUp()
    {
        // Arrange
        var run = new Run();
        run.Cut();
        var silent = new FakeController { Start = () => new TaskCompletionSource<Insight[]>().Task };
        // Act
        var thrown = await Assert.ThrowsExactlyAsync<TimeoutException>(() => run.Continue(() => silent, 5));
        // Assert
        Assert.AreEqual("This device did not answer in time.", thrown.Message);
        Assert.AreEqual(1, silent.Disposed);
        Assert.AreSame(run.Desktop, run.Proxy.Inner);
        Assert.IsGreaterThan(30_000, DesktopRestart.START_TIMEOUT_MS);
    }
}
