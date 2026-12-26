// Where the desktop engine shows itself to the rest of the app: the host object (the Engine row, the choice and the link) and
// the run that computes on the desktop. One per application instance. From src/ui/desktopSlot.ts.
namespace Fs.App;

public sealed record DesktopSlotState(DesktopHost? Host = null, DesktopRun? Run = null);

public sealed class DesktopSlot
{
    public Store<DesktopSlotState> State { get; } = new(new DesktopSlotState());

    public DesktopSlotState Get() => State.Get();

    /// <summary>Calls cb when a desktop host is there (at once when it already is). Returns the stop action.</summary>
    public Action Watch(Action<DesktopHost> cb)
    {
        if (Get().Host is { } now)
        {
            cb(now);
            return () => { };
        }

        return State.Subscribe((s, _) =>
        {
            if (s.Host is { } host) cb(host);
        }, s => s.Host);
    }
}
