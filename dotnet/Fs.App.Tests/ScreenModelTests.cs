// The plain C# view models behind the foundation screens.
using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
public sealed class ScreenModelTests
{
    /// <summary>
    /// What:  the address parameters of the app are read.
    /// Why:   the tests and demos would silently run without the demo engine.
    /// ELI18: The program reads the options at the end of the web address.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("http://x/", "3d")]
    [DataRow("http://x/?mock=1&theme=light", "2d")]
    [DataRow("http://x/?mock=1&scene=3d", "3d")]
    [DataRow("http://x/?scene=2d", "2d")]
    public void Parse_Url_ChoosesTheMap(string url, string map)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var parsed = AppParams.Parse(url);

        // Assert
        Assert.AreEqual(map, parsed.MapKind);
    }

    /// <summary>
    /// What:  a progress event marks earlier steps done and its own step active.
    /// Why:   the build screen would show no progress through its steps.
    /// ELI18: The list shows which work is complete and which work runs now.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Progress_Step_MarksEarlierStepsDone()
    {
        // Arrange
        var model = new BuildingModel("t", "s");

        // Act
        model.Progress(new BuildProgress("vegetation", 0.5, "Mapping vegetation…", []));

        // Assert
        CollectionAssert.AreEqual(new[] { BuildStepState.Done, BuildStepState.Done, BuildStepState.Active }, model.States.Take(3).ToArray());
    }

    /// <summary>
    /// What:  the compass rose answers the arrow and page keys in steps of 5 and 45 degrees.
    /// Why:   the wind direction could not be set without a pointer.
    /// ELI18: The arrow keys turn the dial a small step. The page keys turn it a large step.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(0.0, "ArrowLeft", 355.0)]
    [DataRow(315.0, "ArrowRight", 320.0)]
    [DataRow(350.0, "PageUp", 35.0)]
    public void Key_ArrowOrPage_TurnsTheDial(double from, string key, double expected)
    {
        // Arrange and nothing else: the inputs are the row.

        // Act
        var next = CompassDial.Key(from, key);

        // Assert
        Assert.AreEqual(expected, next);
    }

    /// <summary>
    /// What:  the icon list of C# has the names of src/ui/icons.ts.
    /// Why:   an icon added or renamed in TypeScript would draw nothing in the .NET screens.
    /// ELI18: The two programs must have the same icon names.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Icons_Names_AreThoseOfTheTypeScript()
    {
        // Arrange
        var source = Repo.Read("src/ui/icons.ts");
        var block = Regex.Match(source, @"const ICONS\b[^=]*=\s*\{(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value;
        var expected = Regex.Matches(block, @"^  '?([a-z0-9-]+)'?:", RegexOptions.Multiline).Select(m => m.Groups[1].Value).Order().ToArray();

        // Act
        var actual = Icons.ICONS.Keys.Order().ToArray();

        // Assert
        CollectionAssert.AreEqual(expected, actual);
    }
}
