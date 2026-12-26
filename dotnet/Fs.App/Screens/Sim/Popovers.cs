// The top bar's popovers (createPopoverGroup of transportKit.ts): one open at a time, closed by an outside tap, Escape or
// Back, never by anything the simulation does.
namespace Fs.App.Screens.Sim;

public sealed record PopoverState(string? Open = null);

public sealed class Popovers(Func<string, Task> focus)
{
    public Store<PopoverState> State { get; } = new(new PopoverState());

    public string? OpenId => State.Get().Open;

    /// <summary>The button that opens a popover: it gets the focus back on close.</summary>
    private static string Button(string id) => id switch
    {
        "menu" => ".tb-menu",
        "time" => "[data-testid=\"time-btn\"]",
        "speed" => "[data-testid=\"speed\"]",
        "pace" => "[data-testid=\"pace-btn\"]",
        _ => "[data-testid=\"wind-detail\"]",
    };

    public void Toggle(string id)
    {
        if (OpenId == id) CloseAll();
        else State.Set(s => s with { Open = id });
    }

    /// <summary>Close whatever is open; the focus goes back to its button unless it already left.</summary>
    public void CloseAll(bool returnFocus = true)
    {
        var was = OpenId;
        State.Set(s => s with { Open = null });
        if (was is not null && returnFocus) _ = focus(Button(was));
    }
}
