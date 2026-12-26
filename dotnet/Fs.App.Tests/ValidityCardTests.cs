// From src/ui/validityCard.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class ValidityCardTests
{
    /// <summary>Made-up figures: none of them is a result.</summary>
    private static CardData Base() => new(
        "0.10.0",
        new CardRun("2026-11-08T09:30:00.000Z", "v24.0.0", "linux x64"),
        new CardClaims(56, 14, 28, 2, 12),
        new CardProperties(14, 13, 1),
        new CardGoldens(6, 6, ["fast", "standard"]),
        new CardFuzz(44, 3),
        new CardEngines(true, 6, 6, 19, "Chromium 143.0", 0),
        [new CardConvergence("Katoomba", true, [30, 10], 4, 10, 82), new CardConvergence("Katoomba", false, [30, 10], 4, -52, 67)],
        new CardTiers(8, 2, 60),
        [],
        [],
        ["Not validated against recorded fires.", "Another gap."]);

    private static CardData Pending() => Base() with { Release = null, Run = null, Properties = null, Goldens = null, Fuzz = null, Engines = null };

    private static string Plain(string? s) => (s ?? "").Replace('\u00a0', ' ');

    private static Dictionary<string, CardFact> Facts(CardBlock[] blocks) =>
        blocks.OfType<CardFacts>().SelectMany(b => b.Facts).ToDictionary(f => f.Id, f => f with { Value = Plain(f.Value), Note = Plain(f.Note) });

    private static string[] Bullets(CardBlock[] blocks, string title) =>
        blocks.OfType<CardBullets>().Where(b => b.Title == title).SelectMany(b => b.Bullets).Select(b => Plain(b.Text)).ToArray();

    private static string[] Texts(CardBlock[] blocks) => blocks.OfType<CardText>().Select(t => Plain(t.Text)).ToArray();

    private static IEnumerable<string> Strings(CardBlock block) => block switch
    {
        CardFacts f => f.Facts.SelectMany(x => new[] { x.Key, x.Value, x.Note ?? "-" }).Append(f.Title ?? "-"),
        CardBullets b => b.Bullets.Select(x => x.Text).Append(b.Title ?? "-"),
        CardText t => [t.Text],
        _ => [],
    };

    /// <summary>
    /// What:  the value of each of the five facts against the data.
    /// Why:   the card could show a figure that no run gave.
    /// ELI18: The numbers on the card must be the numbers of the test.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_RecordedRun_ShowsTheFiguresOfTheData()
    {
        // Arrange
        var data = Base();

        // Act
        var facts = Facts(ValidityCard.ValidityBlocks(data));

        // Assert
        Assert.AreEqual(
            "val-properties=13 of 14 hold|val-golden=6 of 6 recorded|val-stress=44 run|val-engines=Identical|val-claims=56",
            string.Join('|', facts.Select(p => $"{p.Key}={p.Value.Value}")));
    }

    /// <summary>
    /// What:  the note under the claims says how many are checked, partly checked, not checked and known gaps.
    /// Why:   the total alone would look like that many proofs.
    /// ELI18: The card must say how many claims nobody tested.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_Claims_SayHowManyAreNotChecked()
    {
        // Arrange
        var data = Base();

        // Act
        var note = Facts(ValidityCard.ValidityBlocks(data))["val-claims"].Note!;

        // Assert
        StringAssert.Contains(note, "14 checked, 28 partly, 2 not checked, 12 known gaps");
    }

    /// <summary>
    /// What:  the title of the facts holds the date of the run.
    /// Why:   a person could not tell an old run from a new one.
    /// ELI18: The card must say when we made the test.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_RecordedRun_NamesItsDay()
    {
        // Arrange
        var data = Base();

        // Act
        var title = ValidityCard.ValidityBlocks(data).OfType<CardFacts>().First().Title;

        // Assert
        Assert.AreEqual("Checked with the earlier version (the run of 2026-11-08)", title);
    }

    /// <summary>
    /// What:  before the run of a release, one line names what is not recorded and only the claims have a figure.
    /// Why:   the card would show zeros, or the figures of another release, as results.
    /// ELI18: We did not make the test yet. The card must say that, and give no number.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_NoRun_SaysWhatIsNotRecorded()
    {
        // Arrange
        var data = Pending();

        // Act
        var blocks = ValidityCard.ValidityBlocks(data);

        // Assert
        Assert.AreEqual(
            "Not recorded yet for this release: the properties that must hold, the fixed scenarios and the random stress cases; the same scenarios in a browser.|val-claims",
            $"{Texts(blocks)[1]}|{string.Join(' ', Facts(blocks).Keys)}");
    }

    /// <summary>
    /// What:  each line of the grid study: cells, more or less area, blocks burnt in both.
    /// Why:   "52 % more" and "52 % less" differ by one sign, and nobody would see it.
    /// ELI18: The card must say if smaller squares burn more or less.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_FinerCells_SayMoreOrLessArea()
    {
        // Arrange
        var data = Base();

        // Act
        var grid = Bullets(ValidityCard.ValidityBlocks(data), "How far a finer grid changes the answer");

        // Assert
        Assert.AreEqual(
            "Katoomba, 4 hours, with embers: 10 m cells burn 10 % more area than 30 m cells, and 82 % of the 60 m blocks that either run burnt are burnt in both.\n" +
            "Katoomba, 4 hours, without embers: 10 m cells burn 52 % less area than 30 m cells, and 67 % of the 60 m blocks that either run burnt are burnt in both.",
            string.Join('\n', grid.Take(2)));
    }

    /// <summary>
    /// What:  every known gap of the data is on the card.
    /// Why:   the app would hide what it does not know.
    /// ELI18: The card must say all that we do not know.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void KnownFaults_KnownGaps_AreAllListed()
    {
        // Arrange
        var data = Base();

        // Act
        var gaps = Bullets([ValidityCard.KnownFaults(data)], "Not known, or known to be wrong");

        // Assert
        CollectionAssert.AreEqual(data.KnownGaps, gaps);
    }

    /// <summary>
    /// What:  the last line of the card when nothing was compared with a measured fire.
    /// Why:   a list of passed checks would read as "validated".
    /// ELI18: The card must say that we did not compare with a real fire.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_NoMeasuredFire_EndsWithThatWarning()
    {
        // Arrange
        var data = Base();

        // Act
        var end = Texts(ValidityCard.ValidityBlocks(data))[^1];

        // Assert
        StringAssert.EndsWith(end, "None of it compares it with a recorded fire.");
    }

    /// <summary>
    /// What:  a comparison with measured fires has its own block, and the last line changes with it.
    /// Why:   the card would show a comparison and deny it four lines later.
    /// ELI18: Now we compared some fires. The last line must agree with that.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_MeasuredFires_NamesThemAndKeepsTheLimit()
    {
        // Arrange
        var data = Base() with { Fires = ["A result on grass fires."] };

        // Act
        var blocks = ValidityCard.ValidityBlocks(data);

        // Assert
        var end = Texts(blocks)[^1];
        Assert.AreEqual("A result on grass fires.|True",
            $"{string.Join('|', Bullets(blocks, "Compared with measured fires"))}|{end.StartsWith("Apart from what is named") && end.EndsWith("No recorded bushfire has been compared.")}");
    }

    /// <summary>
    /// What:  a measurement of the simulation itself has its own block.
    /// Why:   the measurement would be made and never shown.
    /// ELI18: We measured something. The card must say what we found.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_Study_IsShown()
    {
        // Arrange
        var data = Base() with { Studies = ["A result on cliffs."] };

        // Act
        var said = Bullets(ValidityCard.ValidityBlocks(data), "What other measurements found");

        // Assert
        CollectionAssert.AreEqual(data.Studies, said);
    }

    /// <summary>
    /// What:  the notes with a count of one.
    /// Why:   "1 cases" looks careless on a card about care.
    /// ELI18: One case, two cases. The words must be right.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_CountOfOne_UsesTheSingular()
    {
        // Arrange
        var data = Base() with { Goldens = new CardGoldens(1, 1, ["fast"]), Fuzz = new CardFuzz(1, 1) };

        // Act
        var f = Facts(ValidityCard.ValidityBlocks(data));

        // Assert
        StringAssert.Matches($"{f["val-properties"].Note} | {f["val-golden"].Note} | {f["val-stress"].Note}",
            new(@"; 1 case came out .* and is kept as a known finding.*\| 1 scenario \(flat.*in the Fast tier\).*\|.*in 1 case the Head fire speed stayed .*This version no longer shows it then\."));
    }

    /// <summary>
    /// What:  the fact on the browser when some scenarios differ, by a little or by too little to show.
    /// Why:   a difference between two computers would be hidden behind the word "identical".
    /// ELI18: If the browser gives another result, the card must say it.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow(4, 0.12, "4 of 6 identical", "4 gave the same result at every mark, the others are not identical", "agree within 0.12 %)")]
    [DataRow(5, 0.0, "5 of 6 identical", "the others are not identical", "show no difference above 0.01 %)")]
    public void ValidityBlocks_EnginesDiffer_SaysHowFar(int identical, double percent, string value, string words, string far)
    {
        // Arrange
        var data = Base() with { Engines = new CardEngines(false, identical, 6, 19, "Chromium 143.0", percent) };

        // Act
        var e = Facts(ValidityCard.ValidityBlocks(data))["val-engines"];

        // Assert
        Assert.IsTrue(e.Value == value && e.Note!.Contains(words) && e.Note.Contains(far), $"{e.Value}. {e.Note}");
    }

    /// <summary>
    /// What:  a run without any finding does not speak of one.
    /// Why:   the card would admit a problem that is solved.
    /// ELI18: No problem was found. The card must not speak of a problem.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_NoFinding_SpeaksOfNone()
    {
        // Arrange
        var data = Base() with { Properties = new CardProperties(14, 14, 0), Fuzz = new CardFuzz(44, 0) };

        // Act
        var f = Facts(ValidityCard.ValidityBlocks(data));

        // Assert
        var notes = f["val-properties"].Note! + f["val-stress"].Note;
        Assert.IsFalse(notes.Contains("finding") || notes.Contains("Head fire"), notes);
    }

    /// <summary>
    /// What:  no string of the card is empty or broken, and "validated" only comes after "not".
    /// Why:   the card could claim that the simulation is validated, or show a broken figure.
    /// ELI18: The card must never say that the program is proven right.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow("recorded")]
    [DataRow("pending")]
    [DataRow("this tree")]
    public void ValidityBlocks_AnyData_NeverCallsTheSimulationValidated(string which)
    {
        // Arrange
        var data = which == "recorded" ? Base() : which == "pending" ? Pending() : ValidityCard.Data;
        var broken = new System.Text.RegularExpressions.Regex("undefined|NaN|\\bnull\\b|\u2014|(?<!not )\\bvalidated\\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // Act
        var bad = ValidityCard.ValidityBlocks(data).Append(ValidityCard.KnownFaults(data)).SelectMany(Strings).Where(s => string.IsNullOrWhiteSpace(s) || broken.IsMatch(s)).ToArray();

        // Assert
        Assert.AreEqual("", string.Join('\n', bad));
    }

    /// <summary>
    /// What:  the first line of the checks says that the earlier version was tested, and in how many recorded runs this version gave the same fire.
    /// Why:   the figures would read as tests of this version, and nobody ran those.
    /// ELI18: We tested the old program. The card must say that.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_ChecksOfTheEarlierVersion_AreCalledThat()
    {
        // Arrange
        var data = Base() with { SameFire = new CardSameFire(3, 2, ["Here", "There"]) };

        // Act
        var first = Texts(ValidityCard.ValidityBlocks(data))[0];

        // Assert
        Assert.AreEqual(
            "The checks below were run with the earlier version of this app (0.10.0). This version is a new program for the same model, and the checks were not run again with it. " +
            "In 3 recorded runs at Here and There, the longest of 2 hours, both versions gave exactly the same fire.", first);
    }

    /// <summary>
    /// What:  the sentence on the Fast, Standard and High settings holds the figures of the data.
    /// Why:   the sentence could keep the range of an older study.
    /// ELI18: The settings give different fires. The card must say by how much.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void ValidityBlocks_Tiers_SayTheRangeOfTheData()
    {
        // Arrange
        var data = Base();

        // Act
        var said = Texts(ValidityCard.ValidityBlocks(data)).Single(t => t.StartsWith("The Fast"));

        // Assert
        StringAssert.Contains(said, "In 8 test runs with Standard or High on two real places, the burnt area at the end differed from the one with Fast by 2 % to 60 %");
    }

    /// <summary>
    /// What:  in "How sure are we?" the known faults come right after the warning on steep slopes.
    /// Why:   a reader who stops early would see passed checks and none of the faults.
    /// ELI18: The card must first say what is wrong.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_SureSection_ShowsTheKnownFaultsFirst()
    {
        // Arrange
        var card = ModelInfo.DescribeModel(new ModelCardInput { Settings = new Settings() });

        // Act
        var blocks = card.Sections.Single(s => s.Id == "sure").Blocks;

        // Assert
        var faults = Array.FindIndex(blocks, b => b is CardBullets { Title: "Not known, or known to be wrong" });
        Assert.IsTrue(faults > 0 && blocks[faults - 1] is CardText t && t.Text.StartsWith("On slopes steeper") && faults < Array.FindIndex(blocks, b => b is CardFacts), $"place {faults}");
    }
}
