// One refresh at a time: the map is asked over the circuit, and a change that comes meanwhile asks once more after it.
namespace Fs.App.Screens.Sim;

public sealed class Refresher(Func<Task> refresh) : IDisposable
{
    private bool _running;
    private bool _again;
    private bool _disposed;

    public bool Disposed => _disposed;

    public async Task Run()
    {
        if (_running)
        {
            _again = true;
            return;
        }

        _running = true;
        try
        {
            do
            {
                _again = false;
                if (_disposed) return;
                await refresh();
            }
            while (_again);
        }
        catch (Microsoft.JSInterop.JSDisconnectedException)
        {
            // The page is gone.
        }
        finally
        {
            _running = false;
        }
    }

    public void Dispose() => _disposed = true;
}
