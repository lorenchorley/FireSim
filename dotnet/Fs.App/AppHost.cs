// What a screen can ask of the shell (the callbacks src/ui/app.ts hands to each screen). Screens take it as a
// cascading value, so a lane fills its screen without editing FireSimApp.
namespace Fs.App;

public interface IAppHost
{
    AppParams Params { get; }
    Services Services { get; }
    /// <summary>The scenario of the current run; null on Setup.</summary>
    ScenarioData? Scenario { get; }
    /// <summary>The demo site the run was asked for: the map looks for its aerial photo first. Null for another place.</summary>
    string? DemoSiteId => null;

    void OpenSettings();
    void OpenDatasets(string? datasetId = null);
    void OpenModelCard();
    void OpenDebugStats();
    /// <summary>"Read the safety notice again": Back and Escape close it.</summary>
    Task ShowNotice(bool review);
    Task BuildAndRun(ScenarioRequest request, GeoFix? gps = null);
    void ShowSetup();
    /// <summary>"Show on map" of the Data sets screen.</summary>
    void ShowLayer(ShowLayerTarget target);
    /// <summary>Say to screen readers.</summary>
    void Announce(string message);
}

/// <summary>An OverlayKind word and/or a LayerState key of src/render/layers.ts.</summary>
public sealed record ShowLayerTarget(string? Overlay = null, string? SceneKey = null);

/// <summary>What the shell needs from the simulation screen.</summary>
public interface ISimScreen
{
    /// <summary>One step back inside the screen (close a menu or panel); false when there was nothing to close.</summary>
    bool Back();
    /// <summary>A full screen covers the map: stop drawing, keep the run going.</summary>
    Task SetCovered(bool covered);
    Task ShowLayer(ShowLayerTarget target);
}

/// <summary>A full-screen screen shown over the stage.</summary>
public interface IOverlayScreen
{
    /// <summary>One step back inside the screen (a detail page to its list); false closes the screen.</summary>
    bool Back() => false;
}
