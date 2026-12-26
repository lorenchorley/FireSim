// src/explain/text.test.ts: every card and variant renders complete, plain text with its doctrine line; the spec's
// badges, layers, notes and wording; the formatting helpers.
using System.Text.RegularExpressions;

namespace Fs.Explain.Tests;

[TestClass]
public sealed partial class TextTests
{
    /// <summary>Representative values for every template field.</summary>
    static Values V()
    {
        var v = new Values
        {
            ["theta"] = 25, ["ros"] = 0.08, ["subgrid"] = 0.4, ["wall"] = 22, ["windDown"] = 9, ["moisture"] = 6, ["axial"] = 27, ["baseDist"] = 120, ["attach"] = 0.6, ["A"] = 0.7, ["G"] = 1.8,
            ["uRidge"] = 7, ["dist"] = 800, ["sep"] = 0.7, ["slope"] = 26, ["vls"] = 0.8, ["rl"] = 2.1, ["floorDir"] = 20, ["floorSpeed"] = 3, ["ridgeDir"] = 300, ["diff"] = 80, ["relief"] = 400,
            ["speedUp"] = 0.4, ["uCrest"] = 9, ["S"] = 2400, ["d"] = 1300, ["u10"] = 9, ["bark"] = 3.5, ["travel"] = 850, ["flightTime"] = 70, ["height"] = 400,
            ["src"] = "a burning ribbon of bark on the ridge", ["count"] = 14, ["factor"] = 3.9, ["alpha"] = 30, ["gap"] = 220, ["fromDir"] = 315, ["toDir"] = 225, ["shift"] = 90,
            ["postSpeed"] = 12, ["clock"] = "4:00 pm", ["inS"] = 2400, ["flankM"] = 1800, ["areaHa"] = 35, ["nc"] = 14, ["lengthM"] = 300, ["cHaines"] = 11.2, ["ffdi"] = 64,
            ["plumeAboveLcl"] = 900, ["fw"] = 3, ["share"] = 0.4, ["upslope"] = 1.6, ["qh"] = 320, ["downslope"] = 1.2, ["turn"] = 120, ["floorMoisture"] = 14, ["hav"] = 90, ["dTheta"] = 5.2,
            ["wet"] = 1, ["aspect"] = 350, ["opposite"] = 11, ["dM"] = 3, ["wind"] = 8, ["kbdi"] = 170, ["fa"] = 0.9, ["frontMoisture"] = 7, ["flameHeight"] = 12, ["years"] = 2, ["pct"] = 35,
            ["extreme"] = 1, ["intensity"] = 12000, ["df"] = 9.5, ["ratio"] = 0.3, ["rise"] = 5, ["belt"] = 1, ["ma"] = 4, ["dir"] = 300, ["t"] = 38, ["rh"] = 12, ["fbi"] = 60, ["width"] = 12, ["p"] = 0.4,
            ["drop"] = 60, ["dKm"] = 12, ["gridM"] = 200, ["frH"] = 0.9, ["cross"] = 0.5, ["synthetic"] = 1, ["dirAloft"] = 300, ["uAloft"] = 20,
        };
        return v;
    }

    static CardText Render(InsightKind kind, Values? changes = null, InsightSeverity severity = InsightSeverity.Info, bool merge = true)
    {
        Values values = merge ? V() : new Values();
        foreach (var (k, v) in changes ?? []) values[k] = v;
        return Text.CardTexts[kind](new Candidate { Key = "k", X = 0, Y = 0, Score = 1, Severity = severity, Values = values });
    }

    static readonly Dictionary<InsightKind, string[]> Variants = new()
    {
        [InsightKind.DownslopeBacking] = ["", "S43", "S10"],
        [InsightKind.GullyChimney] = ["wind", "anabatic"],
        [InsightKind.VorticityLateralSpread] = ["", "pre"],
        [InsightKind.Spotting] = ["", "bark"],
        [InsightKind.WindChange] = ["", "noflank", "own", "ownnoflank"],
        [InsightKind.DeadManZone] = ["", "own"],
        [InsightKind.PyroconvectionRisk] = ["ch", "plume", "synthetic"],
        [InsightKind.KatabaticWind] = ["", "S17"],
        [InsightKind.ThermalBelt] = ["", "ridge"],
        [InsightKind.InversionBreak] = ["", "now", "smoke"],
        [InsightKind.AspectDryFuel] = ["", "S38"],
        [InsightKind.MoistGully] = ["", "drought"],
        [InsightKind.AfternoonPeak] = ["", "S13"],
        [InsightKind.FuelBreakBreached] = ["", "spot"],
        [InsightKind.General] = Text.GeneralSubs,
    };

    public static IEnumerable<object[]> Cases() =>
        Registry.InsightKinds.SelectMany(k => Variants.GetValueOrDefault(k, [""]).Select(v => new object[] { k, v }));

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z(""])")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex("you are safe|you're safe|you will be safe", RegexOptions.IgnoreCase)]
    private static partial Regex Safe();

    [GeneratedRegex(@"NaN|undefined|null|\[object|\?")]
    private static partial Regex Leak();

    static readonly HashSet<string> Layers = ["slope", "spread", "sun", "moisture", "fuel", "history", "intensity", "wind", "plume", "temperature", "smoke", "embers", "trench", "attach", "vls", "dmz", "debris"];

    /// What:  each card template, in each variant, gives a complete card.
    /// Why:   a card with a missing safety line, a "NaN" or an unknown layer reaches a firefighter.
    /// ELI18: Each card has a title, two to four sentences, one safety line and a source. No card says that you are safe.
    [TestMethod]
    [TestCategory("Explain")]
    [DynamicData(nameof(Cases))]
    public void CardTexts_EveryKindAndVariant_IsComplete(InsightKind kind, string variant)
    {
        // Arrange
        var changes = new Values { ["variant"] = variant, ["sub"] = variant };
        if (variant.EndsWith("noflank", StringComparison.Ordinal)) changes["flankM"] = 0;
        if (variant.StartsWith("own", StringComparison.Ordinal)) changes["user"] = 1;

        // Act
        CardText t = Render(kind, changes);

        // Assert
        var wrong = new List<string>();
        if (t.Title.Length is <= 3 or > 60) wrong.Add("title length");
        int sentences = SentenceEnd().Split(t.Body).Length;
        int notes = t.Body.Contains(Text.SubgridNote, StringComparison.Ordinal) ? 1 : 0;
        if (sentences < 2 || sentences > 4 + notes) wrong.Add($"{sentences} sentences");
        if (!t.Safety.EndsWith(Text.Doctrine, StringComparison.Ordinal)) wrong.Add("doctrine line");
        else if (t.Safety.Split(Text.Doctrine)[0].Trim().Length <= 10) wrong.Add("safety line");
        foreach (string s in new[] { t.Title, t.Body, t.Safety })
            if (Safe().IsMatch(s) || Leak().IsMatch(s)) wrong.Add("text: " + s);
        if (t.Source.Length <= 3) wrong.Add("source");
        if (t.ShowLayers.Length == 0 || t.ShowLayers.Any(l => !Layers.Contains(l))) wrong.Add("layers");
        if (t.Factors.Length == 0 || t.Factors.Any(f => f.Label.Length == 0 || Leak().IsMatch(f.Value))) wrong.Add("factors");
        Assert.AreEqual(0, wrong.Count, string.Join("; ", wrong));
    }

    /// What:  the confidence badge and the "Show me" layers of the table of spec §10.2.
    /// Why:   a card shows the wrong map layer or claims more certainty than it has.
    /// ELI18: Each card says how sure it is and which map to look at.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(InsightKind.UpslopeRun, InsightConfidence.Physics, "slope,spread")]
    [DataRow(InsightKind.GullyChimney, InsightConfidence.RuleOfThumb, "slope,trench")]
    [DataRow(InsightKind.EruptiveSlope, InsightConfidence.ModelEstimate, "slope,attach")]
    [DataRow(InsightKind.LeeSlopeEddy, InsightConfidence.SubGrid, "wind")]
    [DataRow(InsightKind.VorticityLateralSpread, InsightConfidence.SubGrid, "vls,wind")]
    [DataRow(InsightKind.WindChange, InsightConfidence.RuleOfThumb, "wind,dmz")]
    [DataRow(InsightKind.PlumeDominated, InsightConfidence.Physics, "plume")]
    [DataRow(InsightKind.InversionBreak, InsightConfidence.Physics, "temperature,smoke")]
    [DataRow(InsightKind.RecentBurn, InsightConfidence.Physics, "fuel,history")]
    [DataRow(InsightKind.CrownFire, InsightConfidence.RuleOfThumb, "intensity")]
    [DataRow(InsightKind.RollingDebris, InsightConfidence.RuleOfThumb, "debris")]
    public void CardTexts_SpecTable_HasItsBadgeAndLayers(InsightKind kind, InsightConfidence confidence, string layers)
    {
        // Arrange
        // Act
        CardText t = Render(kind, new Values { ["variant"] = "", ["sub"] = "" });

        // Assert
        Assert.AreEqual($"{confidence} {layers}", $"{t.Confidence} {string.Join(",", t.ShowLayers)}");
    }

    /// What:  the badge of the general notes.
    /// Why:   a sub-grid note claims the certainty of physics.
    /// ELI18: The general notes say how sure they are.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow("narrow-gully", InsightConfidence.SubGrid)]
    [DataRow("steep", InsightConfidence.ModelEstimate)]
    [DataRow("wind-driven", InsightConfidence.Physics)]
    public void CardTexts_GeneralNotes_HaveTheirBadge(string sub, InsightConfidence confidence)
    {
        // Arrange
        // Act
        CardText t = Render(InsightKind.General, new Values { ["variant"] = sub, ["sub"] = sub });

        // Assert
        Assert.AreEqual(confidence, t.Confidence);
    }

    static string Body(double theta, double subgrid) =>
        Render(InsightKind.UpslopeRun, new Values { ["theta"] = theta, ["ros"] = 0.1, ["subgrid"] = subgrid }, merge: false).Body;

    /// What:  the steep note appears above 20° and the sub-grid note above 30 %, with "about" or "at least".
    /// Why:   the card gives a number as tested when the slope is past the tested range.
    /// ELI18: A very steep slope adds a warning. A small feature that the model cannot see adds another.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(25.0, 0.0, "(steeper than the tested range, so it could be faster)", true)]
    [DataRow(20.0, 0.0, "(steeper than the tested range, so it could be faster)", false)]
    [DataRow(15.0, 0.31, "The model can't see this precisely.", true)]
    [DataRow(15.0, 0.3, "The model can't see this precisely.", false)]
    [DataRow(15.0, 0.0, "about ×2.8 faster", true)]
    [DataRow(25.0, 0.0, "at least ×5.7 faster", true)]
    public void CardTexts_UpslopeRunThresholds_AddTheNotes(double theta, double subgrid, string text, bool present)
    {
        // Arrange
        // Act
        string body = Body(theta, subgrid);

        // Assert
        Assert.AreEqual(present, body.Contains(text, StringComparison.Ordinal), body);
    }

    static CardText Own(InsightKind kind, Values changes)
    {
        changes["user"] = 1;
        return Render(kind, changes, InsightSeverity.Watch);
    }

    /// What:  the turn time of the user's wind change is the same in the explanations and in the scenario.
    /// Why:   the card says 15 minutes while the wind takes another time to turn.
    /// ELI18: Two parts of the program use the same number. This test keeps them equal.
    [TestMethod]
    [TestCategory("Explain")]
    public void Params_WindChangeTurnTime_EqualsTheScenarios()
    {
        // Arrange
        // Act
        double turn = Params.WindChange.TurnS;

        // Assert
        Assert.AreEqual(Fs.Solver.Scenario.WindDirection.WindTurnS, turn);
    }

    /// What:  the wind-change card of a change that the user made.
    /// Why:   the card presents the user's own setting as a forecast, or loses the turn time.
    /// ELI18: The card says that you set the change, when it starts and how long it takes.
    [TestMethod]
    [TestCategory("Explain")]
    public void CardTexts_WindChangeOfTheUser_SaysThatItIsTheirs()
    {
        // Arrange
        var changes = new Values { ["fromDir"] = 315, ["toDir"] = 225, ["clock"] = "2:40 pm", ["inS"] = 600, ["flankM"] = 1200, ["postSpeed"] = 25 / 3.6 };

        // Act
        CardText c = Own(InsightKind.WindChange, changes);

        // Assert
        Assert.AreEqual("Your wind change: this flank becomes the head", c.Title);
        Assert.AreEqual("You set the wind to swing from the north-west to the south-west, starting at about 2:40 pm (in about 10 min). It takes 15 minutes to turn. " +
            "When it has, this 1.2 km flank becomes the front and runs at full speed almost at once. A wide front moves fast and is hard to stop.", c.Body);
        CollectionAssert.AreEqual(new[] { "New wind", "Wind shift", "Change time", "Exposed flank" }, c.Factors.Select(f => f.Label).ToArray());
        CollectionAssert.AreEqual(new[] { "wind", "dmz" }, c.ShowLayers);
    }

    /// What:  the same card with no exposed flank and a change that has started.
    /// Why:   the card promises a delay that is over, or names a flank that is not there.
    /// ELI18: With no flank, the card says the new wind speed.
    [TestMethod]
    [TestCategory("Explain")]
    public void CardTexts_WindChangeOfTheUserWithoutFlank_SaysTheSpeed()
    {
        // Arrange
        var changes = new Values { ["fromDir"] = 315, ["toDir"] = 225, ["clock"] = "2:40 pm", ["inS"] = 0, ["flankM"] = 0, ["postSpeed"] = 25 / 3.6 };

        // Act
        CardText c = Own(InsightKind.WindChange, changes);

        // Assert
        Assert.AreEqual("You set the wind to swing from the north-west to the south-west, starting at about 2:40 pm. It takes 15 minutes to turn, and the wind will then be about 25 km/h. " +
            "When it has turned, the long side of the fire facing the new wind becomes the front and runs at full speed almost at once.", c.Body);
    }

    /// What:  the dead-man zone card of a change that the user made.
    /// Why:   the card does not say that the zone assumes the wind has already turned.
    /// ELI18: The card tells where the fire can go after your change.
    [TestMethod]
    [TestCategory("Explain")]
    public void CardTexts_DeadManZoneOfTheUser_SaysWhatTheZoneAssumes()
    {
        // Arrange
        var changes = new Values { ["toDir"] = 225, ["inS"] = 600, ["areaHa"] = 40 };

        // Act
        CardText z = Own(InsightKind.DeadManZone, changes);

        // Assert
        Assert.AreEqual("Dead-man zone for your wind change", z.Title);
        Assert.AreEqual("If the wind had already turned, fire could reach anywhere in the shaded zone within 5 minutes. " +
            "The change you set, to the south-west, starts in about 10 min and takes 15 minutes to turn. The zone covers about 40 ha. " +
            "The model leaves out the fire's own winds, which could make it bigger, and the slow turn means the first minutes reach less than this.", z.Body);
    }

    /// What:  the sentences that the spec writes into the cards.
    /// Why:   a safety figure changes without anyone seeing it.
    /// ELI18: Some cards must keep their exact words.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(InsightKind.JunctionZone, "body", "about ×3.9 faster by geometry alone")]
    [DataRow(InsightKind.RecentBurn, "body", "It burned 2 years ago; litter is about 35 % of its long-unburnt amount")]
    [DataRow(InsightKind.HeavyFuel, "safety", "clear ground ≥ 4 × flame height (about 48 m)")]
    [DataRow(InsightKind.SpotFire, "body", "An ember from a burning ribbon of bark on the ridge flew 850 m (70 s, up to 400 m high) and landed on 6 % litter. It has started a new fire about 800 m from the main front.")]
    [DataRow(InsightKind.FuelBreakBreached, "body", "A 12 m break at 12000 kW/m has about a 40 % chance of being crossed (Wilson).")]
    [DataRow(InsightKind.HighDrought, "body", "Drought factor 9.5: nearly all fine fuel is available")]
    public void CardTexts_SpecWording_IsKept(InsightKind kind, string part, string text)
    {
        // Arrange
        var changes = new Values();
        if (kind == InsightKind.JunctionZone) changes["factor"] = 1 / Math.Sin(15 * Math.PI / 180);

        // Act
        CardText t = Render(kind, changes, InsightSeverity.Danger);

        // Assert
        StringAssert.Contains(part == "body" ? t.Body : t.Safety, text);
    }

    /// What:  the downslope card states the Kataburn share of the flat speed.
    /// Why:   the card states a wrong backing speed.
    /// ELI18: A fire that goes down a slope is slower than on flat ground.
    [TestMethod]
    [TestCategory("Explain")]
    public void CardTexts_DownslopeBacking_StatesTheShareOfTheFlatSpeed()
    {
        // Arrange
        var changes = new Values { ["theta"] = -20, ["ros"] = 0.02 };

        // Act
        CardText t = Render(InsightKind.DownslopeBacking, changes, InsightSeverity.Danger);

        // Assert
        StringAssert.Contains(t.Body, "about 72 m/h, about 57 % of its flat-ground speed");
    }

    /// What:  the slope factor and the Kataburn factor.
    /// Why:   the multipliers of the slope cards are wrong.
    /// ELI18: Each 10 degrees doubles the speed up a slope, to a limit of 16.
    [TestMethod]
    [TestCategory("Explain")]
    public void SlopeFactors_SpecValues_AreCapped()
    {
        // Arrange
        // Act
        double[] factors = [Text.SlopeFactorText(20), Text.SlopeFactorText(50), Text.SlopeFactorText(-10)];

        // Assert
        Assert.AreEqual(4, factors[0], 1e-12);
        Assert.AreEqual(16, factors[1]);
        Assert.AreEqual(1, factors[2]);
        Assert.AreEqual(0.5714, Text.Kataburn(-20), 5e-5);
        Assert.IsTrue(Text.Kataburn(-60) > 0.5);
    }

    /// What:  multipliers, kilometres, rates and durations as text.
    /// Why:   numbers on the cards lose their unit or their rounding.
    /// ELI18: The program writes numbers in a short, plain form.
    [TestMethod]
    [TestCategory("Explain")]
    public void FormattingHelpers_Values_AreWrittenPlainly()
    {
        // Arrange
        // Act
        string[] texts = [Text.Times(3.94), Text.Times(12.4), Text.Km(1840), Text.Km(23400), Text.Rate(0.05), Text.Rate(0.7), Text.Duration(45 * 60), Text.Duration(130 * 60)];

        // Assert
        CollectionAssert.AreEqual(new[] { "×3.9", "×12", "1.8", "23", "about 180 m/h", "about 2.5 km/h", "about 45 min", "about 2 h 10 min" }, texts);
    }

    /// What:  compass words and wind names, also for an unknown direction.
    /// Why:   a card says a wrong direction or "NaN".
    /// ELI18: A direction in degrees becomes a word.
    [TestMethod]
    [TestCategory("Explain")]
    public void DirectionWords_Azimuths_AreNamed()
    {
        // Arrange
        // Act
        string[] words = [Text.CompassWord(0), Text.CompassWord(224), Text.CompassWord(359), Text.CompassWord(double.NaN), Text.WindName(315), Text.WindName(double.NaN)];

        // Assert
        CollectionAssert.AreEqual(new[] { "north", "south-west", "north", "", "north-westerly", "variable" }, words);
    }

    /// What:  the clock of the New South Wales time zone, with daylight saving.
    /// Why:   every time on a card is one hour wrong for half of the year.
    /// ELI18: The program writes the local time of Sydney.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(2025, 12, 20, 5, 0, "4:00 pm")]
    [DataRow(2025, 6, 20, 5, 30, "3:30 pm")]
    public void Clock_SummerAndWinter_FollowsDaylightSaving(int year, int month, int day, int hour, int minute, string expected)
    {
        // Arrange
        double ms = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // Act
        string clock = Text.Clock(ms);

        // Assert
        Assert.AreEqual(expected, clock);
    }

    /// What:  the clock of an unknown time.
    /// Why:   a card shows a date of 1970 or stops the program.
    /// ELI18: An unknown time is said to be unknown.
    [TestMethod]
    [TestCategory("Explain")]
    public void Clock_NotANumber_SaysThatTheTimeIsUnknown()
    {
        // Arrange
        // Act
        string clock = Text.Clock(double.NaN);

        // Assert
        Assert.AreEqual("an unknown time", clock);
    }
}
