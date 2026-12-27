// "Cliffs from photos" is a part that only the desktop application has (docs/plans/dotnet/CONTRACT.md section 7). The screens
// here do not know it: a shell that has it registers this, and the simulation screen shows what it names.
namespace Fs.App.Contracts;

public interface ICliffFeature
{
    /// <summary>
    /// The component to show. Parameters: Scenario (ScenarioData), View (Fs.Map.SceneView), Open (bool), OnClose
    /// (EventCallback), OnPicking (EventCallback&lt;bool&gt;: true while a tap on the map belongs to the component).
    /// </summary>
    Type Panel { get; }
}
