// The figures of validity-card.json, each worked out again from the file that it comes from (docs/validity/dotnet-wording.md).
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Solver.Fire.Models;

namespace Fs.App.Tests;

[TestClass]
public sealed class ValidityFiguresTests
{
    private const string Annaburroo = "studies/simulation-validity/annaburroo/";

    private static double Num(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    private static JsonElement Json(string path) => JsonDocument.Parse(Repo.Read(path)).RootElement;

    private static Dictionary<string, string>[] Csv(string name)
    {
        var lines = Repo.Read(Annaburroo + name).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#').ToArray();
        var head = lines[0].Split(',');
        return [.. lines.Skip(1).Select(l => head.Zip(l.Split(',')).ToDictionary(p => p.First, p => p.Second))];
    }

    /// <summary>Typical error and lean (percent) of speeds against measured ones, as METHOD.md, section 8.</summary>
    private static (double Error, double Lean) Against(IEnumerable<(double Said, double Measured)> pairs)
    {
        var p = pairs.ToArray();
        return (100 * p.Average(x => Math.Abs(x.Said - x.Measured) / x.Measured), 100 * (p.Sum(x => x.Said) - p.Sum(x => x.Measured)) / p.Sum(x => x.Measured));
    }

    /// <summary>The speed (m/s) of the C# grass formula for a fire of the study; own: with the state of the grass that the app chooses.</summary>
    private static double Formula(Dictionary<string, string> f, bool own = false)
    {
        var state = own ? Grass.GrassStateFromLoad(Num(f["load_kgm2"]) * 10) : f["state"] == "natural" ? GrassState.Natural : GrassState.Grazed;
        return Grass.GrassRos(Num(f["wind10_ms"]) * 3.6, Num(f["moisture_pct"]), Num(f["curing_pct"]), state, 1) / 3600;
    }

    private static int Percent(string text, string pattern) => int.Parse(Regex.Match(text, pattern).Groups[1].Value, CultureInfo.InvariantCulture);
    private static string Gap(string words) => ValidityCard.Data.KnownGaps.Single(g => g.Contains(words));

    /// <summary>
    /// What:  the sentence on grass fires against the C# formula and the 120 fires of the study.
    /// Why:   the card would quote the error of the TypeScript for a formula that nobody compared in C#.
    /// ELI18: We work out the speed of 120 real fires. The error must be the one on the card.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void Fires_GrassFormulaInCSharp_HasTheErrorOnTheCard()
    {
        // Arrange
        var text = ValidityCard.Data.Fires.Single();
        var fires = Csv("fires.csv");

        // Act
        var mean = Against(fires.Select(f => (Formula(f), Num(f["ros_ms"]))));
        var full = Against(fires.Select(f => (Formula(f), Num(f["rss_ms"]))));

        // Assert
        Assert.AreEqual(
            (Percent(text, @"of (\d+) measured fires"), Percent(text, @"typical error (\d+) %"), 0, -Percent(text, @"about (\d+) % too slow")),
            (fires.Length, (int)Math.Round(mean.Error), (int)Math.Round(mean.Lean / 5) * 5, (int)Math.Round(full.Lean)),
            $"{mean} {full}");
    }

    /// <summary>
    /// What:  "about 25 % too low" for the state of the grass that the app chooses, with the C# formula.
    /// Why:   the choice of the state could change in C# and the card would keep an old fault.
    /// ELI18: The app takes light grass for eaten grass. The card must say how wrong that is.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void KnownGaps_LightGrass_HasTheLeanOfTheCSharpFormula()
    {
        // Arrange
        var said = Percent(Gap("light grass"), @"about (\d+) % too low");

        // Act
        var lean = Against(Csv("fires.csv").Select(f => (Formula(f, own: true), Num(f["ros_ms"])))).Lean;

        // Assert
        Assert.AreEqual(-said, (int)Math.Round(lean));
    }

    /// <summary>
    /// What:  "about 28 %" is the middle share of the measured speed in the whole runs of the study.
    /// Why:   the first fault on the card would have a figure that no run gave.
    /// ELI18: The simulated fires were too slow. The card must say how slow.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void KnownGaps_FirstMinutes_HasTheMiddleShareOfTheRuns()
    {
        // Arrange
        var said = Percent(Gap("first minutes"), @"about (\d+) % of the speed");

        // Act
        var shares = Csv("level2.csv").Select(r => Num(r["main_ms"]) / Num(r["whole_fire_ms"])).Order().ToArray();

        // Assert
        Assert.AreEqual(said, (int)Math.Round(50 * (shares[59] + shares[60])));
    }

    /// <summary>
    /// What:  "up to 20 minutes" is the time to 90 % of the full speed with the constant of the C# engine.
    /// Why:   the slow start could be corrected in the engine and the card would still admit it.
    /// ELI18: A new fire here is slow at first. The card must give the time that the program uses.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void KnownGaps_FirstMinutes_HasTheTimeOfTheEngine()
    {
        // Arrange
        var said = Percent(Gap("first minutes"), @"up to (\d+) minutes");

        // Act
        var minutes = Math.Log(10) / new Fs.Solver.Fire.Spread.SpreadParams().Build.AlphaPerMin;

        // Assert
        Assert.AreEqual(said, (int)Math.Round(minutes));
    }

    /// <summary>
    /// What:  "1.1 to 14 times" is the range of the burnt area with bare rock as the only wall, at the starts below cliffs.
    /// Why:   the card would make the effect of the cliff rule look smaller or larger than it was.
    /// ELI18: We changed the rule for cliffs. The card must say how much more burnt.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void KnownGaps_Cliffs_HasTheRangeOfTheStudy()
    {
        // Arrange
        var m = Regex.Match(Gap("cliff"), @"([\d.]+) to ([\d.]+) times");

        // Act
        var ratios = Json("studies/cliff-effect/results/groups.json").GetProperty("rows").EnumerateArray()
            .Where(r => r.GetProperty("embers").GetBoolean())
            .Select(r => r.GetProperty("C").GetProperty("areaHa").GetDouble() / r.GetProperty("A").GetProperty("areaHa").GetDouble()).ToArray();

        // Assert
        Assert.AreEqual((Num(m.Groups[1].Value), Num(m.Groups[2].Value)), (Math.Round(ratios.Min(), 1), Math.Round(ratios.Max())));
    }

    private static readonly Lazy<JsonElement> Run = new(() => Json("Fs.Solver.Tests/Validity/last-run.json"));

    /// <summary>The outcomes of the tests of the last run that a pattern names.</summary>
    private static string[] Outcomes(string pattern) =>
        [.. Run.Value.GetProperty("tests").EnumerateObject().Where(t => Regex.IsMatch(t.Name, pattern)).Select(t => t.Value.GetString()!)];

    /// <summary>
    /// What:  the number of comparisons of the Standard and High tiers with Fast, and the least and most difference in area, as the C# engine gave them.
    /// Why:   the sentence on the settings would hold typed figures.
    /// ELI18: We compare the settings again from the results. The card must agree.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void Tiers_RangeOnTheCard_IsThatOfTheRun()
    {
        // Arrange
        var card = ValidityCard.Data.Tiers;

        // Act
        var far = Run.Value.GetProperty("measures").EnumerateObject().Where(m => m.Name.StartsWith("tiers "))
            .Select(m => (int)Math.Round(100 * Math.Abs(m.Value.GetProperty("ratio").EnumerateArray().Last().GetDouble() - 1))).ToArray();

        // Assert
        Assert.AreEqual(card, new CardTiers(far.Length, far.Min(), far.Max()));
    }

    /// <summary>
    /// What:  the day and the commit on the card are those of the recorded run.
    /// Why:   the card would name a program that nobody checked.
    /// ELI18: The card says what we tested and when. The list of results must say the same.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void Run_DayAndCommit_AreThoseOfTheRecordedRun()
    {
        // Arrange
        var recorded = new CardRun(Run.Value.GetProperty("ranAt").GetString()!, Run.Value.GetProperty("commit").GetString()!);

        // Act
        var card = ValidityCard.Data.Run;

        // Assert
        Assert.AreEqual(recorded, card);
    }

    /// <summary>
    /// What:  how many checks of a kind were run and passed, against the outcomes of the recorded run. The one known miss (seed 601, a step of 2 s) is
    ///        a test that passes because it holds the miss: it counts as a finding.
    /// Why:   the card would claim a check that failed or that nobody ran.
    /// ELI18: We count the tests that passed. The card must have the same number.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow("properties", @"^PropertyTests\.|^ConvergenceTests\.Advance_(Shorter|Finer)", 1)]
    [DataRow("scenarios", @"^(Slope|Coupling|Spread|Mountain|Spotting|Thermal|System)Tests\.", 0)]
    [DataRow("goldens", @"^FixedScenarioTests\.Run_", 0)]
    public void Data_CountOfAKind_IsThatOfTheRecordedRun(string part, string tests, int findings)
    {
        // Arrange
        var card = Json("Fs.App/validity-card.json").GetProperty(part);

        // Act
        var outcomes = Outcomes(tests);

        // Assert
        Assert.AreEqual((outcomes.Length, outcomes.Count(o => o == "Passed") - findings), (card.GetProperty("total").GetInt32(), card.GetProperty("hold").GetInt32()));
    }

    /// <summary>
    /// What:  the number of random stress cases, without the four that are in both sets, and that no case had a fault.
    /// Why:   the card says that nothing went wrong in them.
    /// ELI18: We count the strange fires that we ran. None may go wrong.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void Fuzz_CasesOnTheCard_AreThoseOfTheRunWithoutAFault()
    {
        // Arrange
        var sets = Run.Value.GetProperty("measures").EnumerateObject().Where(m => m.Name.StartsWith("F-fuzz-")).Select(m => m.Value).ToArray();

        // Act
        var seeds = sets.SelectMany(m => Enumerable.Range(m.GetProperty("from").GetInt32(), m.GetProperty("cases").GetInt32())).Distinct().Count();

        // Assert
        Assert.AreEqual((ValidityCard.Data.Fuzz!.Cases, 0), (seeds, sets.Sum(m => m.GetProperty("failing").GetArrayLength())));
    }

    /// <summary>
    /// What:  the claims and the grid study are those of the card of the TypeScript, from which they are copied.
    /// Why:   the C# card would show a figure that no count and no study gave.
    /// ELI18: These numbers come from another file. The card must copy them without a mistake.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow("release")]
    [DataRow("claims")]
    [DataRow("convergence")]
    public void Data_CopiedPart_IsThatOfTheEarlierCard(string part)
    {
        // Arrange
        var recorded = Json("src/sim/validation/card.json").GetProperty(part);

        // Act
        var ours = Json("Fs.App/validity-card.json").GetProperty(part);

        // Assert
        Assert.IsTrue(JsonElement.DeepEquals(recorded, ours), $"{recorded}\n{ours}");
    }

    /// <summary>
    /// What:  the claims checked, partly checked, not checked and known gaps make the total.
    /// Why:   a status could be left out without a trace.
    /// ELI18: The parts must make the whole.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void Data_EmbeddedCard_CountsEveryClaimOnce()
    {
        // Arrange
        var c = ValidityCard.Data.Claims;

        // Act
        var sum = c.Checked + c.Partly + c.Unchecked + c.KnownGap;

        // Assert
        Assert.AreEqual(c.Total, sum);
    }

    /// <summary>
    /// What:  the number of recorded runs that both versions repeat is the number of runs that WholeRunTests compares.
    /// Why:   the card would claim more runs than the tests compare.
    /// ELI18: The card counts the runs that are the same. The tests must have that many.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void SameFire_RunsOnTheCard_AreThoseOfWholeRunTests()
    {
        // Arrange
        var tests = Repo.Read("Fs.Solver.Tests/Sim/WholeRunTests.cs");

        // Act
        var runs = Regex.Matches(tests, "DataRow\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value).Distinct().Count();

        // Assert
        Assert.AreEqual(ValidityCard.Data.SameFire!.Runs, runs);
    }
}
