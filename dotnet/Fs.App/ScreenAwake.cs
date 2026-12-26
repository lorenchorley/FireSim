// Keeps the screen lit while the run on screen moves: it plays, computes or jumps ahead. No TypeScript behind it.
using Fs.App.Contracts;

namespace Fs.App;

public sealed class ScreenAwake : IDisposable
{
    private readonly IScreenAwake? _screen;
    private readonly Action _stop = () => { };
    private bool _on;

    /// <param name="screen">Null on a device that leaves its screen to the system: nothing is done.</param>
    public ScreenAwake(Store<SessionState> run, IScreenAwake? screen)
    {
        _screen = screen;
        if (screen is null) return;
        _stop = run.Subscribe((s, _) => Show(Moving(s)), s => s.Playing, s => s.Computing, s => s.SeekTarget);
        Show(Moving(run.Get()));
    }

    private static bool Moving(SessionState s) => s.Playing || s.Computing || s.SeekTarget is not null;

    private void Show(bool on)
    {
        if (on == _on) return;
        _on = on;
        _screen!.Set(on);
    }

    public void Dispose()
    {
        _stop();
        if (_screen is not null) Show(false);
    }
}
