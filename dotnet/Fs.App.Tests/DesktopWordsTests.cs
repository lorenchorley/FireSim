// The words of the desktop engine are pinned. Carried over from src/ui/desktopWords.test.ts.
using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
[DoNotParallelize] // one test changes the word for the device
public sealed partial class DesktopWordsTests
{
    private static readonly string[] Hints =
        [DesktopWords.ENGINE_HINT.Device, DesktopWords.ENGINE_HINT.DesktopLink, DesktopWords.ENGINE_HINT.DesktopCode, DesktopWords.ENGINE_HINT.DesktopAddress, DesktopWords.ENGINE_HINT.Connecting];

    private static readonly string[] Problems =
        [DesktopWords.ENGINE_PROBLEM.NeedsCode, DesktopWords.ENGINE_PROBLEM.Refused, DesktopWords.ENGINE_PROBLEM.RateLimited, DesktopWords.ENGINE_PROBLEM.Unreachable,
         DesktopWords.ENGINE_PROBLEM.NoLink, DesktopWords.ENGINE_PROBLEM.NeedsAddress, DesktopWords.ENGINE_PROBLEM.NoAnswer, DesktopWords.ENGINE_PROBLEM.NotAllowed, DesktopWords.ENGINE_PROBLEM.NoSession];

    private static readonly string[] All =
    [
        DesktopWords.ADDRESS_LABEL, DesktopWords.ADDRESS_PLACEHOLDER, DesktopWords.ENGINE_DESKTOP, DesktopWords.ENGINE_ANOTHER_COMPUTER, .. DesktopWords.ADDRESS_PROBLEM.Values,
        DesktopWords.VersionProblem(2, 3), DesktopWords.VersionProblem(null, null), DesktopWords.CLOSED_LINK_HELP, DesktopWords.CONTINUE_HERE, DesktopWords.CONTINUE_BUSY,
        DesktopWords.CONTINUE_FAILED, DesktopWords.RESTARTED_HERE, DesktopWords.ENGINE_LABEL, DesktopWords.ENGINE_THIS_DEVICE, DesktopWords.CODE_LABEL, DesktopWords.CODE_PLACEHOLDER,
        DesktopWords.RUNNING_ON_DESKTOP, DesktopWords.CLOSED_LINK, .. Hints, .. Problems,
    ];

    [GeneratedRegex("--[a-z][a-z-]*|\\b[a-z]+://", RegexOptions.IgnoreCase)]
    private static partial Regex Literal();

    [GeneratedRegex("\\b(websocket|socket|protocol|handshake|origin|payload|JSON|TLS|http|CORS|probe)\\b", RegexOptions.IgnoreCase)]
    private static partial Regex Jargon();

    /// <summary>
    /// What:  the labels of the engine choice and of a closed link.
    /// Why:   a word could change on screen without anyone seeing it.
    /// ELI18: The buttons and messages say what we expect.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopWords.ENGINE_LABEL, "Engine")]
    [DataRow(DesktopWords.ENGINE_THIS_DEVICE, "This device")]
    [DataRow(DesktopWords.CODE_LABEL, "Desktop code")]
    [DataRow(DesktopWords.RUNNING_ON_DESKTOP, "Running on the desktop")]
    [DataRow(DesktopWords.CLOSED_LINK, "The desktop connection closed.")]
    [DataRow(DesktopWords.CONTINUE_HERE, "Continue on this device")]
    [DataRow(DesktopWords.RESTARTED_HERE, "Running on this device again, from the start.")]
    [DataRow(DesktopWords.ENGINE_DESKTOP, "Desktop")]
    [DataRow(DesktopWords.ENGINE_ANOTHER_COMPUTER, "Desktop (another computer)")]
    [DataRow(DesktopWords.ADDRESS_LABEL, "Desktop address")]
    [DataRow(DesktopWords.ADDRESS_PLACEHOLDER, "192.168.1.20")]
    [DataRow(DesktopWords.CONTINUE_BUSY, "Starting on this device…")]
    public void Labels_OnScreen_ArePinned(string shown, string expected)
    {
        // Arrange
        // Act
        // Assert
        Assert.AreEqual(expected, shown);
    }

    /// <summary>
    /// What:  the words of a failed continue and the help for a closed link, on a phone and on a computer.
    /// Why:   a person with a mouse would be told to tap, or the words of a phone would change unseen.
    /// ELI18: A phone says "Tap". A computer says "Click". The rest of the sentence is the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("phone", "Tap")]
    [DataRow("computer", "Click")]
    public void ClosedLinkWords_OnADevice_NameTheAction(string noun, string action)
    {
        // Arrange
        var before = ThisDevice.Noun;
        ThisDevice.Noun = noun;
        try
        {
            // Act
            var said = (DesktopWords.CONTINUE_FAILED, DesktopWords.CLOSED_LINK_HELP);

            // Assert
            Assert.AreEqual(($"This device could not start the run. {action} to try again.",
                $"{action} “Continue on this device” to run this scenario again here, from the start, with the fires and changes you marked. If this device cannot run the finer grid of this run, the button offers the standard detail instead. Until then the view keeps what the desktop had computed. Or open the menu (top left) and start a new scenario."), said);
        }
        finally
        {
            ThisDevice.Noun = before;
        }
    }

    /// <summary>
    /// What:  the sentences under the chips and next to the boxes.
    /// Why:   a sentence could change without anyone seeing it.
    /// ELI18: The messages say what we expect.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopWords.ENGINE_HINT.Device, "The simulation runs on this device.")]
    [DataRow(DesktopWords.ENGINE_HINT.DesktopLink, "The simulation runs on the desktop computer. The code came with the link you opened.")]
    [DataRow(DesktopWords.ENGINE_HINT.DesktopCode, "The simulation runs on the desktop computer. Type the code the desktop shows.")]
    [DataRow(DesktopWords.ENGINE_HINT.DesktopAddress, "The simulation runs on another computer on this network. Type the address and the code the desktop shows. The link is not encrypted: use a network you trust.")]
    [DataRow(DesktopWords.ENGINE_HINT.Connecting, "Connecting to the desktop…")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.NeedsCode, "Type the code the desktop shows, then build again.")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.Refused, "The desktop did not accept that code. Check the code it shows and type it again. After several wrong tries it waits about a minute.")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.Unreachable, "Could not reach the desktop. Check that it is still running, then try again.")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.RateLimited, "The desktop is waiting before it takes another code. Try again in about a minute.")]
    public void Hints_AndProblems_ArePinned(string shown, string expected)
    {
        // Arrange
        // Act
        // Assert
        Assert.AreEqual(expected, shown);
    }

    /// <summary>
    /// What:  no dash, no jargon and no empty value in any of the words.
    /// Why:   a technical word would reach a person who has never met it.
    /// ELI18: The messages use plain words.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void Words_All_ArePlain()
    {
        // Arrange
        // What the person types or reads on the desktop (a flag, the start of an address) is not jargon of ours.
        // Act
        var bad = All.Where(t => t.Contains('—') || t.Contains('–') || Jargon().IsMatch(Literal().Replace(t, "")) || Regex.IsMatch(t, "undefined|NaN|null")).ToList();
        // Assert
        Assert.IsEmpty(bad);
    }

    /// <summary>
    /// What:  every sentence ends with a full stop or an ellipsis.
    /// Why:   a sentence cut short would look like a broken message.
    /// ELI18: Each message is a full sentence.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void Sentences_All_EndWithAStop()
    {
        // Arrange
        string[] sentences = [.. Hints, .. Problems, .. DesktopWords.ADDRESS_PROBLEM.Values, DesktopWords.VersionProblem(2, 3), DesktopWords.CLOSED_LINK];
        // Act
        var cut = sentences.Where(t => !t.EndsWith('.') && !t.EndsWith('…')).ToList();
        // Assert
        Assert.IsEmpty(cut);
    }

    /// <summary>
    /// What:  the help for a closed link starts with the action, in the words of the button, and the button fits.
    /// Why:   the help would name a button that does not exist.
    /// ELI18: The help tells you to tap the button that you see.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ClosedLinkHelp_Start_NamesTheButton()
    {
        // Arrange
        // Act
        var starts = DesktopWords.CLOSED_LINK_HELP.StartsWith($"Tap “{DesktopWords.CONTINUE_HERE}”", StringComparison.Ordinal);
        // Assert
        Assert.IsTrue(starts && DesktopWords.CONTINUE_HERE.Length < 26 && DesktopWords.CONTINUE_BUSY.Length < 26);
    }

    /// <summary>
    /// What:  the wait sentence does not say the code was wrong.
    /// Why:   a person with a right code would type it again and again.
    /// ELI18: When the desktop waits, the app does not say that your code is wrong.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void RateLimited_Words_DoNotBlameTheCode()
    {
        // Arrange
        var words = DesktopWords.ENGINE_PROBLEM.RateLimited;
        // Act
        var blames = Regex.IsMatch(words, "wrong|did not accept|invalid|error|failed", RegexOptions.IgnoreCase);
        // Assert
        Assert.IsTrue(!blames && words.Contains("about a minute", StringComparison.Ordinal));
    }

    /// <summary>
    /// What:  each mistake in an address has its own sentence.
    /// Why:   two problems could share a sentence, or one could have none.
    /// ELI18: Each mistake in an address has its own message.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void AddressProblem_Sentences_AreOneForEachProblem()
    {
        // Arrange
        var problems = Enum.GetValues<AddressProblem>();
        // Act
        var sentences = problems.Select(p => DesktopWords.ADDRESS_PROBLEM[p]).Distinct().Count();
        // Assert
        Assert.AreEqual(problems.Length, sentences);
    }

    /// <summary>
    /// What:  the words for no answer, not allowed and no session name the flags of the host.
    /// Why:   the person would not know how to start the desktop.
    /// ELI18: The message says which option the desktop needs.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.NoAnswer, "No desktop answered at that address.")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.NoAnswer, "--lan")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.NoAnswer, "--allow-app")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.NotAllowed, "--allow-app")]
    [DataRow(DesktopWords.ENGINE_PROBLEM.NoSession, "--max-sessions")]
    public void EngineProblem_Words_NameWhatToDo(string words, string part)
    {
        // Arrange
        // Act
        // Assert
        Assert.Contains(part, words);
    }

    /// <summary>
    /// What:  a version mismatch gives the two numbers only when it has both.
    /// Why:   the message would show a half number.
    /// ELI18: The app says both versions, or none.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(2, 3, "This app and the desktop do not speak the same version of the link (this app speaks version 2, the desktop version 3). Update the app or the desktop host.")]
    [DataRow(null, null, "This app and the desktop do not speak the same version of the link. Update the app or the desktop host.")]
    [DataRow(2, null, "This app and the desktop do not speak the same version of the link. Update the app or the desktop host.")]
    public void VersionProblem_Numbers_AreSaidInPairs(int? page, int? host, string expected)
    {
        // Arrange
        // Act
        var words = DesktopWords.VersionProblem(page, host);
        // Assert
        Assert.AreEqual(expected, words);
    }

    /// <summary>
    /// What:  a computer name is one short line.
    /// Why:   a long or odd name would break the chip on a phone.
    /// ELI18: The app makes the computer name short and clean.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("Studio PC", "Studio PC")]
    [DataRow("  Studio\n\tPC\u0007 ", "Studio PC")]
    [DataRow("", "this computer")]
    [DataRow("\n\u0000", "this computer")]
    [DataRow("<img src=x onerror=alert(1)>", "<img src=x onerror=alert(1)>")]
    public void CleanName_Name_IsOneCleanLine(string name, string expected)
    {
        // Arrange
        // Act
        var clean = DesktopWords.CleanName(name);
        // Assert
        Assert.AreEqual(expected, clean);
    }

    /// <summary>
    /// What:  a long name is cut at 40 characters with an ellipsis.
    /// Why:   the name would push the other chips off the screen.
    /// ELI18: A very long name is cut.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void CleanName_LongName_IsCutWithAnEllipsis()
    {
        // Arrange
        var name = new string('a', 100);
        // Act
        var clean = DesktopWords.CleanName(name);
        // Assert
        Assert.IsTrue(clean.Length == 40 && clean.EndsWith('…'));
    }

    /// <summary>
    /// What:  the second chip says "Desktop" before the welcome, and the name and cores after it.
    /// Why:   the chip would name a computer the app has not met, or hide the one it met.
    /// ELI18: The button shows the name of the desktop when the app knows it.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(null, 0, false, "Desktop")]
    [DataRow(null, 0, true, "Desktop (another computer)")]
    [DataRow("Studio PC", 8, true, "Desktop (Studio PC, 8 cores)")]
    [DataRow("Laptop", 1, false, "Desktop (Laptop, 1 core)")]
    public void DesktopChoiceLabel_Host_IsNamedAfterItsWelcome(string? name, int cores, bool typed, string expected)
    {
        // Arrange
        var host = name is null ? null : new HostName(name, cores);
        // Act
        var label = DesktopWords.DesktopChoiceLabel(host, typed);
        // Assert
        Assert.AreEqual(expected, label);
    }

    /// <summary>
    /// What:  the statistics row names the computer and its link, or says that the run moved.
    /// Why:   the person could not tell where a run computes.
    /// ELI18: The statistics say which computer does the work.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(4.2, false, false, "Desktop Studio PC, 8 cores, Node v22.11.0, link 4.2 ms")]
    [DataRow(17.4, false, false, "Desktop Studio PC, 8 cores, Node v22.11.0, link 17 ms")]
    [DataRow(null, false, false, "Desktop Studio PC, 8 cores, Node v22.11.0, link not measured yet")]
    [DataRow(double.NaN, false, false, "Desktop Studio PC, 8 cores, Node v22.11.0, link not measured yet")]
    [DataRow(4.2, true, false, "Desktop Studio PC, 8 cores, Node v22.11.0 (the connection closed)")]
    [DataRow(4.2, true, true, "This device (the run was started again here, from the start, after the desktop connection closed)")]
    public void EngineWhereText_Run_SaysWhereItComputes(double? rttMs, bool closed, bool restarted, string expected)
    {
        // Arrange
        // Act
        var text = DesktopWords.EngineWhereText("Studio PC", 8, "v22.11.0", rttMs, closed, restarted);
        // Assert
        Assert.AreEqual(expected, text);
    }

    /// <summary>
    /// What:  the statistics row of a run on the C# host names .NET, without the word "Node".
    /// Why:   the row would say that the computer runs a program that it does not have.
    /// ELI18: The desktop program uses .NET. The statistics say so.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void EngineWhereText_HostInDotNet_NamesDotNetOnly()
    {
        // Arrange
        const string runtime = ".NET 11.0.1";
        // Act
        var text = DesktopWords.EngineWhereText("Studio PC", 8, runtime, 4.2, false);
        // Assert
        Assert.AreEqual("Desktop Studio PC, 8 cores, .NET 11.0.1, link 4.2 ms", text);
    }
}
