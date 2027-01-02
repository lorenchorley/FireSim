using System.Text.RegularExpressions;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
[DoNotParallelize] // one test changes the word for the device, which the whole program reads
public sealed partial class ThisDeviceTests
{
    /// <summary>A word that is true of fingers only.</summary>
    [GeneratedRegex(@"\b([Tt]aps?|[Tt]apping|[Ff]ingers?|[Pp]inch|[Ss]wipe|[Tt]ouch (and|the)|([Aa]ny|a) touch)\b")]
    private static partial Regex Hand();

    /// <summary>The places where such a word is right: a choice for the device, a comment, a class of the style sheets, the id "tap", a variable of that name.</summary>
    [GeneratedRegex(@"ThisDevice\.Say\(""(?:[^""\\]|\\.)*"", ""(?:[^""\\]|\\.)*""\)|ThisDevice\.Tap(Title)?\b|@\*[\s\S]*?\*@|(?<![:\w""/])//.*|class=""[^""]*""|""tap""|\btap(?=\.[A-Z]|\) =>)")]
    private static partial Regex Allowed();

    /// <summary>
    /// What:  no text of the screens has "this phone" typed in: it takes the word from ThisDevice.
    /// Why:   the Windows program would call the computer a phone, and no other test runs with that word.
    /// ELI18: The same screens run on a phone and on a computer. The text must use the correct word on each.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Texts_ThisPhone_IsNeverTypedIn()
    {
        // Arrange
        var files = Directory.EnumerateFiles(Repo.Folder("dotnet/Fs.App"), "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]") && Path.GetFileName(f) != "ThisDevice.cs");

        // Act
        var typed = files.SelectMany(f => File.ReadLines(f).Where(l => Regex.IsMatch(l, @"^(?!\s*(//|@\*|\*)).*[Tt]his phone\b")).Select(l => $"{Path.GetFileName(f)}: {l.Trim()}")).ToList();

        // Assert
        Assert.IsEmpty(typed, string.Join('\n', typed));
    }

    /// <summary>
    /// What:  no text of the screens has "tap", "finger", "pinch" or "touch" typed in outside a choice for the device.
    /// Why:   the Windows program would tell a person with a mouse to tap, and no browser test runs as a computer.
    /// ELI18: A computer has a mouse. The text must say "click" there, not "tap".
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Texts_WordsOfTheFingers_AreOnlyInAChoiceForTheDevice()
    {
        // Arrange: the Performance section is on a phone only
        var files = new[] { "dotnet/Fs.App", "dotnet/Fs.Cliffs.App" }.SelectMany(d => Directory.EnumerateFiles(Repo.Folder(d), "*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]") && Path.GetFileName(f) is not ("ThisDevice.cs" or "PhonePictureSection.razor"));

        // Act
        var typed = files.SelectMany(f => Allowed().Replace(File.ReadAllText(f), "").Split('\n').Where(l => Hand().IsMatch(l))
            .Select(l => $"{Path.GetFileName(f)}: {Hand().Match(l).Value} in {l.Trim()}")).ToList();

        // Assert
        Assert.IsEmpty(typed, string.Join('\n', typed));
    }

    /// <summary>
    /// What:  on a computer the words of Help, of the desktop link, of the clipboard, of a map link and of the paused streaks speak of the mouse.
    /// Why:   a text made once, or a choice written the wrong way round, would keep the words of a phone in the Windows program.
    /// ELI18: The test says "this is a computer". Then no text tells you to tap.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Texts_OnAComputer_SpeakOfTheMouse()
    {
        // Arrange
        var before = ThisDevice.Noun;
        ThisDevice.Noun = "computer";
        try
        {
            // Act
            string[] texts =
            [
                .. HelpContent.HELP_STEPS.Select(s => s.Text),
                .. HelpContent.GLOSSARY.SelectMany(g => new[] { g.Short ?? "", g.Body }.Concat(g.Items?.Select(i => i.Text) ?? [])),
                DesktopWords.CONTINUE_FAILED, DesktopWords.CLOSED_LINK_HELP, Location.BLOCKED.Message, LocationMessages.NoCoordinates, WindDetail.PausedLine,
            ];

            // Assert
            // A literal that lost its "$" would show the name of the choice in place of the word.
            var typed = texts.Where(t => Hand().IsMatch(t) || t.Contains("ThisDevice", StringComparison.Ordinal)).ToList();
            Assert.IsEmpty(typed, string.Join('\n', typed));
        }
        finally
        {
            ThisDevice.Noun = before;
        }
    }

    /// <summary>
    /// What:  the way back that Help names: the Escape key on a computer, the Back button on a phone.
    /// Why:   the Windows program has no Back button, and a person would look for one.
    /// ELI18: Help tells you how to close a panel. On a computer, you press the Escape key.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("computer", "the Escape key closes")]
    [DataRow("phone", "the Back button closes")]
    public void HelpSteps_TheWayBack_NamesWhatTheDeviceHas(string noun, string words)
    {
        // Arrange
        var before = ThisDevice.Noun;
        ThisDevice.Noun = noun;
        try
        {
            // Act
            var found = HelpContent.HELP_STEPS.Count(s => s.Text.StartsWith(words, StringComparison.Ordinal));

            // Assert
            Assert.AreEqual(1, found);
        }
        finally
        {
            ThisDevice.Noun = before;
        }
    }
}
