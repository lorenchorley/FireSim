// The simulation session as "Continue on this device" reads it (IRestartSession). From the calls of
// src/ui/desktopRestart.ts to src/ui/session.ts.
namespace Fs.App;

public sealed class DesktopSessionRestart(SimSession session) : IRestartSession
{
    public ScenarioData Scenario => session.Scenario;

    public RestartState RestartState
    {
        get
        {
            var s = session.State.Get();
            return new RestartState
            {
                Ignitions = s.Ignitions,
                Edits = [.. s.Edits.Select(e => (e.Edit, e.Time))],
                Coupling = s.Options.Coupling,
                Embers = s.Options.Embers,
                MountainPhenomena = s.Options.MountainPhenomena,
                TimeStep = s.TimeStep,
                SolverStep = s.SolverStep,
                Error = s.Error,
            };
        }
    }

    public void Restart() => session.Restart();

    public Action OnErrorChanged(Action cb) => session.State.Subscribe((_, _) => cb(), s => s.Error);
}
