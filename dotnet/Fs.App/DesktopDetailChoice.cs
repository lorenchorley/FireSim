// The Desktop detail choice: what the person chose for this run of the app, which finer level (if any) a run built now would
// have, and the request with that level applied. From src/ui/desktopDetailChoice.ts.
namespace Fs.App;

/// <summary>The choice on Setup: the standard detail (nothing changes) or one of the desktop's finer levels.</summary>
public enum DetailChoice { Standard, Finer, Finest }

/// <summary>Level is what the row shows; Touched goes up when the engine choice changes, so the area card redraws its cells.</summary>
public sealed record DetailState(DetailChoice Level = DetailChoice.Standard, int Touched = 0);

/// <summary>One per application instance.</summary>
public sealed class DesktopDetailChoice(DesktopSlot slot, Contracts.IOwnFinerGrids? own = null)
{
    /// <summary>This program's own engine runs the finer grids: no desktop has to be chosen.</summary>
    public bool Own => own is not null;

    public Store<DetailState> State { get; } = new(new DetailState());

    /// <summary>
    /// Set by the Setup row while it is on screen: the sentence that refuses the chosen level for an area (km), or null. Setup's
    /// validation asks it, so Build is refused next to the other things that are wrong with the form.
    /// </summary>
    public Func<double, string?>? Gate { get; set; }

    /// <summary>The level a scenario's (or a request's) options were made with: null for the standard detail.</summary>
    public static DesktopDetailLevel? LevelOf(SimOptions? options) =>
        options?.DesktopDetail is DesktopDetailLevel d && d is DesktopDetailLevel.Finer or DesktopDetailLevel.Finest ? d : null;

    public static DesktopDetailLevel? Level(DetailChoice c) =>
        c == DetailChoice.Finer ? DesktopDetailLevel.Finer : c == DetailChoice.Finest ? DesktopDetailLevel.Finest : null;

    /// <summary>The finer level a run built now would have: the one chosen, and only while the engine chosen is the desktop or this program runs it itself.</summary>
    public DesktopDetailLevel? ChosenDetail() =>
        Own || slot.Get().Host?.State.Get().Engine == EngineChoice.Desktop ? Level(State.Get().Level) : null;

    /// <summary>A new request with the level applied: its cell, its ember cap and the record of it. Null gives the request back as it is.</summary>
    public static ScenarioRequest ApplyDetail(ScenarioRequest req, DesktopDetailLevel? level)
    {
        if (level is not DesktopDetailLevel l) return req;
        var options = req.Options?.Copy() ?? SimOptions.Default(); // a request with no options is built on the defaults
        options.FireCellSize = DesktopDetail.LevelCellM(l);
        options.MaxEmbers = DesktopDetail.LevelEmbers(l);
        options.DesktopDetail = l;
        return req with { Options = options };
    }

    /// <summary>Why the chosen level cannot be built for this area on this device, or null.</summary>
    public string? ChosenDetailRefusal(double extentKm) => ChosenDetail() is not null && Gate is { } refusal ? refusal(extentKm) : null;
}
