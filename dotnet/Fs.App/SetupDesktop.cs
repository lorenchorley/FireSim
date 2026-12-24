// Where the desktop engine joins the Setup screen (src/ui/desktopSlot.ts and desktopDetailChoice.ts, lane U6). A shell that
// serves a desktop host registers one; every other page has none and nothing is added.
using Microsoft.AspNetCore.Components;

namespace Fs.App;

public interface ISetupDesktop
{
    /// <summary>The finer level a run built now would have: the one chosen, and only while the engine chosen is the desktop.</summary>
    DesktopDetailLevel? ChosenDetail { get; }

    /// <summary>Why the chosen level cannot be built for this area, or null.</summary>
    string? ChosenDetailRefusal(double extentKm);

    ScenarioRequest ApplyDetail(ScenarioRequest request, DesktopDetailLevel level);

    /// <summary>Before a build: false keeps the person on Setup (the link said why).</summary>
    Task<bool> BeforeBuild(string? demoSiteId);

    /// <summary>The Engine row of the Run card; <paramref name="build"/> presses Build.</summary>
    RenderFragment EngineRow(Func<Task> build, Func<string?> demoSiteId);

    /// <summary>Calls <paramref name="changed"/> when the choice changes. Returns the function that stops it.</summary>
    Action Subscribe(Action changed);
}
