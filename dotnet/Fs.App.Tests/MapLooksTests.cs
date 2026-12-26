// The switches of the graphical looks (Fs.Map/MapLooks.cs).
using System.Text.RegularExpressions;
using Fs.Map;

namespace Fs.App.Tests;

[TestClass]
public sealed partial class MapLooksTests
{
    [GeneratedRegex(@"\{ id: '(\w+)', name: '([^']+)', built: (true|false)(?:, style: '(\w+)')? \}")]
    private static partial Regex Entry { get; }

    private static string RepositoryRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "dotnet", "FireSim.slnx"))) return d.FullName;
        throw new DirectoryNotFoundException("The repository was not found above the tests.");
    }

    /// <summary>
    /// What:  the list of looks in C# is the list of the map's script.
    /// Why:   a switch in Settings could do nothing, or have the name of another look.
    /// ELI18: Two files hold the same list. This test compares them, so that they stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void All_ComparedWithTheMapScript_IsTheSameList()
    {
        // Arrange
        var script = File.ReadAllText(Path.Combine(RepositoryRoot(), "dotnet", "Fs.Map", "bridge", "looks", "looks.ts"));

        // Act
        var there = Entry.Matches(script).Select(m => (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value == "true", m.Groups[4].Success ? m.Groups[4].Value : null)).ToArray();

        // Assert
        CollectionAssert.AreEqual(MapLooks.All.Select(l => (l.Id, l.Name, l.Built, l.Style)).ToArray(), there);
    }

    /// <summary>
    /// What:  a saved list keeps only looks that the application can draw.
    /// Why:   an old preference could switch on something that does not exist.
    /// ELI18: The saved list can hold wrong names. The program keeps only the names that it knows.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Clean_AListWithUnknownAndDoubleNames_KeepsTheBuiltOnesOnce()
    {
        // Arrange
        string?[] saved = ["g9", "g1", "g4", "g4", null, "no such look"];

        // Act
        var ids = MapLooks.Clean(saved);

        // Assert
        CollectionAssert.AreEqual(new[] { "g4", "g9" }, ids);
    }

    /// <summary>
    /// What:  switching one look off leaves the others on.
    /// Why:   one press in Settings could switch off everything.
    /// ELI18: Two looks are on. A person switches one off. The other one stays on.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void With_OneLookSwitchedOff_KeepsTheOther()
    {
        // Arrange
        string[] on = ["g4", "g9"];

        // Act
        var ids = MapLooks.With(on, "g4", false);

        // Assert
        CollectionAssert.AreEqual(new[] { "g9" }, ids);
    }

    /// <summary>
    /// What:  the choice comes back from the saved preferences.
    /// Why:   the person would have to choose the looks again after each start.
    /// ELI18: The person chooses a look and closes the program. The next start must know the choice.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Preference_SavedAndReadAgain_IsTheSameChoice()
    {
        // Arrange
        var store = new MemoryPreferenceStore();
        new Prefs(store).SetPref(MapLooks.PreferenceKey, MapLooks.Clean(["g9"]));

        // Act
        var read = MapLooks.Clean(new Prefs(store).GetPref(MapLooks.PreferenceKey, Array.Empty<string>()));

        // Assert
        CollectionAssert.AreEqual(new[] { "g9" }, read);
    }
}
