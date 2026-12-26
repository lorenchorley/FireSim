// "Continue on this device": what a restart on this device's engine is made of, and the step itself. It is never automatic,
// and it starts the same scenario again from its beginning. From src/ui/desktopRestart.ts.
namespace Fs.App;

public abstract record RestartStep
{
    public sealed record SetOption(SimOptionKey Key, SimOptionValue Value) : RestartStep;
    public sealed record Ignite(Ignition Ignition) : RestartStep;
    public sealed record Edit(ScenarioEdit ScenarioEdit, double Time) : RestartStep;
}

/// <summary>What a restart reads of the session: the person's marks, the options and steps in force, and the error shown.</summary>
public sealed record RestartState
{
    public IReadOnlyList<Ignition> Ignitions { get; init; } = [];
    public IReadOnlyList<(ScenarioEdit Edit, double Time)> Edits { get; init; } = [];
    public double Coupling { get; init; }
    public bool Embers { get; init; }
    public bool MountainPhenomena { get; init; }
    /// <summary>The display step (s).</summary>
    public double TimeStep { get; init; }
    /// <summary>The solver step limit (s); 0 is automatic.</summary>
    public double SolverStep { get; init; }
    public string? Error { get; init; }
}

/// <summary>What "Continue on this device" needs of the simulation session.</summary>
public interface IRestartSession
{
    ScenarioData Scenario { get; }
    RestartState RestartState { get; }
    /// <summary>Drop what the engine computed (pictures, cards, the error): back at time 0, paused, the person's marks kept.</summary>
    void Restart();
    /// <summary>Calls cb when the error shown changes. Returns the stop action.</summary>
    Action OnErrorChanged(Action cb);
}

public sealed record RestartInput
{
    public required ScenarioData Scenario { get; init; }
    public required RestartState State { get; init; }
    /// <summary>Id to call number: the order the marks were sent in.</summary>
    public required IReadOnlyDictionary<string, int> Order { get; init; }
}

/// <summary>Scenario: what the new engine is initialised with. Steps: what is sent right behind it, in this order.</summary>
public sealed record RestartPlan(ScenarioData Scenario, IReadOnlyList<RestartStep> Steps);

public sealed record ContinueDeps
{
    public required IRestartSession Session { get; init; }
    /// <summary>The run's controller, as Take handed it out.</summary>
    public required SwitchableController Proxy { get; init; }
    /// <summary>A fresh engine of this device, for when the standby is gone or failed. May throw.</summary>
    public required Func<ISimController> MakeController { get; init; }
    public required Action<string> Announce { get; init; }
    /// <summary>The new engine has started, just before the run is switched to it.</summary>
    public Action? Started { get; init; }
    /// <summary>How long the new engine may take to answer (ms).</summary>
    public int TimeoutMs { get; init; } = DesktopRestart.START_TIMEOUT_MS;
}

public static class DesktopRestart
{
    /// <summary>A start that does not answer in this long has failed.</summary>
    public const int START_TIMEOUT_MS = 90_000;

    /// <summary>A mark that has no call number (it should not happen) goes after the numbered ones, ignitions first, in list order.</summary>
    private const long UNNUMBERED = 1_000_000_000;

    public static RestartPlan PlanRestart(RestartInput i)
    {
        var sc = i.Scenario;
        var s = i.State;
        var ownIgnitions = new HashSet<Ignition>(sc.Ignitions, ReferenceEqualityComparer.Instance);
        var ownEdits = new HashSet<ScenarioEdit>(sc.Edits, ReferenceEqualityComparer.Instance);
        var ignitionIds = s.Ignitions.Select(x => x.Id).ToHashSet();
        var editIds = s.Edits.Select(x => x.Edit.Id).ToHashSet();
        Ignition[] ignitions = [.. sc.Ignitions.Where(x => ignitionIds.Contains(x.Id))];
        ScenarioEdit[] edits = [.. sc.Edits.Where(x => editIds.Contains(x.Id))];
        var scenario = sc;
        if (ignitions.Length != sc.Ignitions.Length || edits.Length != sc.Edits.Length)
        {
            scenario = sc.Copy();
            scenario.Ignitions = ignitions;
            scenario.Edits = edits;
        }

        var steps = new List<RestartStep>();
        void Option(SimOptionKey key, double value, double was)
        {
            if (value != was) steps.Add(new RestartStep.SetOption(key, value));
        }
        void Flag(SimOptionKey key, bool value, bool was)
        {
            if (value != was) steps.Add(new RestartStep.SetOption(key, value));
        }
        Option(SimOptionKey.Coupling, s.Coupling, sc.Options.Coupling);
        Flag(SimOptionKey.Embers, s.Embers, sc.Options.Embers);
        Flag(SimOptionKey.MountainPhenomena, s.MountainPhenomena, sc.Options.MountainPhenomena);
        Option(SimOptionKey.SnapshotInterval, s.TimeStep, sc.Options.SnapshotInterval);
        Option(SimOptionKey.MaxStepS, s.SolverStep, sc.Options.MaxStepS ?? 0);

        var marks = new List<(long N, RestartStep Step)>();
        for (var k = 0; k < s.Ignitions.Count; k++)
        {
            var ignition = s.Ignitions[k];
            if (!ownIgnitions.Contains(ignition))
                marks.Add((i.Order.TryGetValue(ignition.Id, out var n) ? n : UNNUMBERED + k, new RestartStep.Ignite(ignition)));
        }

        for (var k = 0; k < s.Edits.Count; k++)
        {
            var (edit, time) = s.Edits[k];
            if (!ownEdits.Contains(edit))
                marks.Add((i.Order.TryGetValue(edit.Id, out var n) ? n : 2 * UNNUMBERED + k, new RestartStep.Edit(edit, time)));
        }

        steps.AddRange(marks.OrderBy(m => m.N).Select(m => m.Step)); // stable, as the sort it ports
        return new RestartPlan(scenario, steps);
    }

    /// <summary>Send the steps to an engine, in order.</summary>
    public static void ApplyPlan(ISimController c, IReadOnlyList<RestartStep> steps)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case RestartStep.SetOption o: c.SetOption(o.Key, o.Value); break;
                case RestartStep.Ignite i: c.Ignite(i.Ignition); break;
                case RestartStep.Edit e: c.Edit(e.ScenarioEdit, e.Time); break;
            }
        }
    }

    /// <summary>
    /// Start the run over on this device's engine, all or nothing. The new engine is started on the side; only when it has answered
    /// is the run switched. If it fails, nothing was changed: it is thrown away and the call fails.
    /// </summary>
    public static async Task ContinueOnDevice(ContinueDeps d)
    {
        var next = d.Proxy.TakeStandby() ?? d.MakeController();
        var plan = PlanRestart(new RestartInput { Scenario = d.Session.Scenario, State = d.Session.RestartState, Order = d.Proxy.Order });
        d.Proxy.Stage(next);
        using (var answered = new CancellationTokenSource())
        {
            try
            {
                var init = next.Init(plan.Scenario);
                var late = Task.Delay(d.TimeoutMs, answered.Token);
                if (await Task.WhenAny(init, late) != init) throw new TimeoutException("This device did not answer in time.");
                await init;
            }
            catch (Exception)
            {
                d.Proxy.Abandon();
                throw;
            }
            finally
            {
                answered.Cancel();
            }
        }

        d.Started?.Invoke();
        d.Session.Restart(); // its pause goes to the old engine
        d.Proxy.Commit();
        ApplyPlan(d.Proxy, plan.Steps);
        d.Announce(DesktopWords.RESTARTED_HERE);
    }
}
