// The sentences of the slow-run sheet: each scenario, the rounding, the reasons logic, the voice rules, no NaN.
// From src/ui/paceSheetModel.test.ts (the desktop wording is in paceSheetModel.desktop.test.ts, not carried here).
using System.Text.RegularExpressions;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class PaceSheetModelTests
{
    private const double SixHours = 6 * 3600;

    private static PaceInfo Pace(PaceLevel level = PaceLevel.Waiting, double wanted = 60, double? achieved = 38, double waitingShare = 0.4, double? capacity = 38, double aheadS = 60, double bufferS = 1) =>
        new() { Level = level, Wanted = wanted, Achieved = achieved, WaitingShare = waitingShare, Capacity = capacity, Duty = 0.97, AheadS = aheadS, BufferS = bufferS, SinceMs = 0 };

    private static readonly Dictionary<PerfModuleId, double> Plan = new()
    {
        [PerfModuleId.Air] = 0.52, [PerfModuleId.Fire] = 0.15, [PerfModuleId.Coupling] = 0.06, [PerfModuleId.Embers] = 0.12, [PerfModuleId.Moisture] = 0.05,
        [PerfModuleId.Detectors] = 0.04, [PerfModuleId.Picture] = 0.03, [PerfModuleId.Checkpoints] = 0.02, [PerfModuleId.Other] = 0.01,
    };

    private static Dictionary<PerfModuleId, double> Shares(double air = 0, double fire = 0, double coupling = 0, double embers = 0, double other = 0) =>
        new() { [PerfModuleId.Air] = air, [PerfModuleId.Fire] = fire, [PerfModuleId.Coupling] = coupling, [PerfModuleId.Embers] = embers, [PerfModuleId.Other] = other };

    private static PerfModuleShare[] Modules(Dictionary<PerfModuleId, double> shares, bool last10 = true) =>
        Enum.GetValues<PerfModuleId>().Select(id => new PerfModuleShare
        {
            Id = id, Ms = 5, Share = last10 ? 0.2 : shares.GetValueOrDefault(id), Share10 = last10 ? shares.GetValueOrDefault(id) : null,
        }).ToArray();

    private static EnginePerfInfo Perf(PerfModuleShare[]? modules = null, double?[]? history = null) => new()
    {
        Speed = new PerfSpeed { S10 = 38, S60 = 40, Mean = 45, Best10 = 60, Worst10 = 30 },
        History = history ?? [],
        Step = new PerfStep { NowS = 10, MinS = 3, MeanS = 8, MaxS = 12, MedianMs = 40, P95Ms = 60, MaxMs = 90, Over100 = 0, Over250 = 0 },
        Duty = new PerfDuty { S10 = 0.97, S60 = 0.9 },
        Modules = modules ?? [],
        Quality = new PerfStepQuality(),
        Reruns = new PerfReruns { Rewinds = 0, RecomputedS = 0, TierSwitches = 0, Restores = 0 },
        Events = [],
    };

    private static PaceSheetEngine Engine(Dictionary<PerfModuleId, double>? shares = null, QualityTier tier = QualityTier.Standard, double?[]? history = null) =>
        new(tier, false, Perf(Modules(shares ?? Plan), history));

    private static PaceSheetView Sheet(PaceInfo? pace, PaceSheetEngine? engine, double remainingS = SixHours) =>
        PaceSheetModel.PaceSheet(new PaceSheetInput(pace, engine, remainingS));

    private static PaceSheetView Sheet() => Sheet(Pace(), Engine());

    private static IReadOnlyList<string> Reasons(Dictionary<PerfModuleId, double>? shares = null, QualityTier tier = QualityTier.Standard, double?[]? history = null, PaceInfo? pace = null) =>
        Sheet(pace ?? Pace(), Engine(shares, tier, history)).Reasons;

    private static IEnumerable<string> Strings(PaceSheetView v)
    {
        List<string> all = [v.Title, v.Lead, v.Result.Question, v.Result.Answer, .. v.Reasons, v.Link, v.Footnote];
        if (v.Time is { } t) all.AddRange([t.Title, .. t.Rows.SelectMany(r => new[] { r.Label, r.Text })]);
        if (v.Actions is { } a)
        {
            all.Add(a.Pausing);
            if (a.PlayAt is { } play) all.Add(play.Label);
            if (a.Fast is { } fast) all.AddRange([fast.Label, fast.Note]);
        }

        if (v.End is not null) all.Add(v.End);
        return all;
    }

    private static List<PaceSheetInput> Scenarios()
    {
        var list = new List<PaceSheetInput>();
        foreach (var level in new[] { PaceLevel.Behind, PaceLevel.Waiting, PaceLevel.Ok })
        foreach (var wanted in new double[] { 0.25, 1, 30, 60, 90, 600, 3600, 86400 })
        foreach (var capacity in new double?[] { null, 0.2, 38, 90, 5000 })
        foreach (var tier in new[] { QualityTier.Fast, QualityTier.Standard, QualityTier.High })
        {
            var pace = Pace(level, wanted, capacity * 0.9, level == PaceLevel.Waiting ? 0.37 : 0, capacity, level == PaceLevel.Behind ? 400 : 3);
            list.Add(new PaceSheetInput(pace, Engine(Plan, tier, [55, 56, 54, 55]), SixHours));
        }

        list.Add(new PaceSheetInput(null, null, 0));
        return list;
    }

    /// What:  the name of the signal button and its spoken announcement.
    /// Why:   a screen reader and the browser specs would lose the agreed words.
    /// ELI18: The button and the voice use fixed sentences.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceWords_Constants_AreTheAgreedSentences()
    {
        // Arrange
        var label = PaceModel.PACE_BUTTON_LABEL;
        // Act
        var announcement = PaceModel.PACE_ANNOUNCEMENT;
        // Assert
        Assert.AreEqual("Simulation is running slower than your playback speed. Show details.", label);
        Assert.AreEqual("Simulation is running slower than your playback speed.", announcement);
    }

    /// What:  the waiting sheet says what was asked, what is computed and how often playback waits.
    /// Why:   the user would not learn why playback stops and goes.
    /// ELI18: The sheet tells how slow the phone is.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_Waiting_SaysAskedComputedAndShare()
    {
        // Arrange
        var pace = Pace();
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        Assert.AreEqual(PaceLevel.Waiting, v.State);
        Assert.AreEqual("Running slower than playback", v.Title);
        Assert.AreEqual("You asked for 60× (1 minute of fire every second). This phone is computing about 38× right now, so playback waits for the simulation about 4 seconds in every 10.", v.Lead);
    }

    /// What:  "does it change the result?" is answered with a plain no.
    /// Why:   the user would believe that a slow phone gives another fire.
    /// ELI18: A slow run gives the same fire.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_Waiting_SaysTheResultDoesNotChange()
    {
        // Arrange
        var pace = Pace();
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        Assert.AreEqual("Does it change the result?", v.Result.Question);
        Assert.AreEqual("No. The same choices give the same fire at any speed. It only takes longer to appear.", v.Result.Answer);
    }

    /// What:  speeds and shares are rounded to values people read.
    /// Why:   the sheet would show long decimals or a wrong form.
    /// ELI18: The numbers on the sheet are short and simple.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(60, 37.6, 0.4, "about 38×")]
    [DataRow(3600, 1234.0, 0.4, "about 1200×")]
    [DataRow(1, 0.26, 0.4, "about 0.25×")]
    [DataRow(60, 38.0, 0.1, "about 1 second in every 10")]
    [DataRow(60, 38.0, 0.96, "waits for the simulation almost all the time.")]
    [DataRow(60, 38.0, 0.03, "waits for the simulation now and then.")]
    public void PaceSheet_OddNumbers_RoundsTheLead(int wanted, double capacity, double share, string expected)
    {
        // Arrange
        var pace = Pace(wanted: wanted, capacity: capacity, waitingShare: share);
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        StringAssert.Contains(v.Lead, expected);
    }

    /// What:  a playback speed is said as fire time.
    /// Why:   "600×" alone says nothing to most users.
    /// ELI18: The sheet says how much fire one second shows.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(1.0, "real time")]
    [DataRow(0.5, "1 second of fire takes about 2 seconds")]
    [DataRow(30.0, "30 seconds of fire every second")]
    [DataRow(60.0, "1 minute of fire every second")]
    [DataRow(90.0, "1.5 minutes of fire every second")]
    [DataRow(600.0, "10 minutes of fire every second")]
    [DataRow(3600.0, "1 hour of fire every second")]
    [DataRow(7200.0, "2 hours of fire every second")]
    [DataRow(0.0, "")]
    public void FireEvery_Speed_SaysFireTime(double speed, string expected)
    {
        // Arrange
        var asked = speed;
        // Act
        var words = PaceSheetModel.FireEvery(asked);
        // Assert
        Assert.AreEqual(expected, words);
    }

    /// What:  an unknown computing speed is left out of the sentence.
    /// Why:   the sheet would invent a number.
    /// ELI18: No number is shown when it is not known.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_UnknownCapacity_LeavesItOut()
    {
        // Arrange
        var pace = Pace(capacity: null);
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        Assert.AreEqual("You asked for 60× (1 minute of fire every second). Playback waits for the simulation about 4 seconds in every 10.", v.Lead);
    }

    /// What:  the behind sheet says the computed and asked speeds and the fire time already ahead.
    /// Why:   the early warning would not say how long playback can still run.
    /// ELI18: The sheet says how much is ready in advance.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_Behind_SaysTheLead()
    {
        // Arrange
        var pace = Pace(PaceLevel.Behind, waitingShare: 0, aheadS: 60);
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        Assert.AreEqual(PaceLevel.Behind, v.State);
        Assert.AreEqual("Computing about 38×; you asked for 60×. About 1 minute of fire is already computed; after that, playback will wait.", v.Lead);
    }

    /// What:  the lead is said in whole seconds, minutes or hours.
    /// Why:   the user would read raw seconds.
    /// ELI18: The ready time is written in words.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(20, "About 20 seconds of fire is already computed")]
    [DataRow(300, "About 5 minutes of fire is already computed")]
    [DataRow(1800, "About 30 minutes of fire is already computed")]
    [DataRow(7200, "About 2 hours of fire is already computed")]
    [DataRow(3, "Computing about 38×; you asked for 60×. Playback is about to wait for the simulation.")]
    public void PaceSheet_BehindWithALead_SaysItInWords(int aheadS, string expected)
    {
        // Arrange
        var pace = Pace(PaceLevel.Behind, aheadS: aheadS);
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        StringAssert.Contains(v.Lead, expected);
    }

    /// What:  once the engine keeps up again the sheet has no actions, reasons or end time.
    /// Why:   an open sheet would go on advising a slower speed.
    /// ELI18: When all is fine, the sheet only says so.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(false)]
    [DataRow(true)]
    public void PaceSheet_KeepingUp_OffersNothing(bool noReading)
    {
        // Arrange
        var pace = noReading ? null : Pace(PaceLevel.Ok, capacity: 90, waitingShare: 0);
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        Assert.AreEqual(PaceLevel.Ok, v.State);
        Assert.AreEqual("Keeping up with playback", v.Title);
        Assert.IsNull(v.Actions);
        Assert.IsEmpty(v.Reasons);
        Assert.IsNull(v.End);
        Assert.AreEqual(noReading ? "The simulation is keeping up now." : "The simulation is keeping up now. You asked for 60×; this phone is computing about 90× right now.", v.Lead);
    }

    /// What:  a reading with no usable asked speed is treated as no reading.
    /// Why:   the sheet would print "NaN×".
    /// ELI18: A broken number is ignored.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void PaceSheet_BadWantedSpeed_IsKeepingUp(double wanted)
    {
        // Arrange
        var pace = Pace(wanted: wanted);
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        Assert.AreEqual(PaceLevel.Ok, v.State);
    }

    /// What:  the engine modules are grouped in four rows that add up to 100 %.
    /// Why:   the time table would not add up, or hide the coupling.
    /// ELI18: The sheet shows where the time goes in four lines.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_Modules_GroupsIntoFourRows()
    {
        // Arrange
        var engine = Engine();
        // Act
        var v = Sheet(Pace(), engine);
        // Assert
        Assert.AreEqual("Where the time goes (last 10 s)", v.Time!.Value.Title);
        CollectionAssert.AreEqual(new[] { "3-D air flow 52 %", "Fire spread and its wind 21 %", "Embers 12 %", "Everything else 15 %" }, v.Time.Value.Rows.Select(r => $"{r.Label} {r.Text}").ToArray());
        Assert.AreEqual(100, v.Time.Value.Rows.Sum(r => r.Percent));
    }

    /// What:  the fast tier calls its air row "Surface wind".
    /// Why:   the user would think the fast model computes 3-D air.
    /// ELI18: The fast model has no 3-D air.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_FastTier_NamesTheAirRowSurfaceWind()
    {
        // Arrange
        var engine = Engine(tier: QualityTier.Fast);
        // Act
        var v = Sheet(Pace(), engine);
        // Assert
        Assert.AreEqual("Surface wind", v.Time!.Value.Rows[0].Label);
    }

    /// What:  with an empty last-10-s window the whole run is read, and the title says so.
    /// Why:   the table would vanish or lie about its period.
    /// ELI18: With no new numbers, the sheet uses the whole run.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_NoRecentShares_ReadsTheWholeRun()
    {
        // Arrange
        var engine = new PaceSheetEngine(QualityTier.Standard, false, Perf(Modules(Plan, last10: false)));
        // Act
        var v = Sheet(Pace(), engine);
        // Assert
        Assert.AreEqual("Where the time goes (this run so far)", v.Time!.Value.Title);
        Assert.AreEqual("52 %", v.Time.Value.Rows[0].Text);
    }

    /// What:  the time table is left out when nothing was measured.
    /// Why:   a table of zeros would be shown as a measurement.
    /// ELI18: No numbers, no table.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_NothingMeasured_HasNoTimeTable()
    {
        // Arrange
        PerfModuleShare[] All(double? share) => Enum.GetValues<PerfModuleId>().Select(id => new PerfModuleShare { Id = id, Ms = 5, Share = share, Share10 = share }).ToArray();
        PaceSheetEngine?[] engines =
        [
            null,
            new(QualityTier.Standard),
            new(QualityTier.Standard, false, Perf()),
            new(QualityTier.Standard, false, Perf(All(null))),
            new(QualityTier.Standard, false, Perf(All(0))),
        ];
        // Act
        var views = engines.Select(e => Sheet(Pace(), e)).ToList();
        // Assert
        Assert.IsTrue(views.All(v => v.Time is null));
    }

    /// What:  the whole percentages always add up to 100.
    /// Why:   the rows would add to 99 or 101.
    /// ELI18: The parts always make 100.
    [TestMethod]
    [TestCategory("Pace")]
    public void Percents_AnyShares_AddUpToAHundred()
    {
        // Arrange
        double seed = 7;
        double Next() => (seed = seed * 16807 % 2147483647) / 2147483647;
        // Act
        var thirds = PaceSheetModel.Percents([1.0 / 3, 1.0 / 3, 1.0 / 3]);
        var halves = PaceSheetModel.Percents([0.5, 0.25, 0.125, 0.125]);
        var zeros = PaceSheetModel.Percents([0, 0, 0]);
        var bad = PaceSheetModel.Percents([double.NaN, -1, 2]);
        var sums = Enumerable.Range(0, 200).Select(_ => PaceSheetModel.Percents([Next(), Next(), Next(), Next()]).Sum()).ToList();
        // Assert
        CollectionAssert.AreEqual(new[] { 34, 33, 33 }, thirds);
        CollectionAssert.AreEqual(new[] { 50, 25, 13, 12 }, halves);
        CollectionAssert.AreEqual(new[] { 0, 0, 0 }, zeros);
        CollectionAssert.AreEqual(new[] { 0, 0, 100 }, bad);
        Assert.IsTrue(sums.All(s => s == 100));
    }

    /// What:  null and non-finite shares are ignored.
    /// Why:   one bad number would spoil the whole table.
    /// ELI18: A missing number counts as nothing.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_BadShares_AreIgnored()
    {
        // Arrange
        var modules = Modules(Shares(air: 0.5, fire: 0.5));
        modules[3] = new PerfModuleShare { Id = PerfModuleId.Embers, Ms = null, Share = null, Share10 = double.NaN };
        // Act
        var v = Sheet(Pace(), new PaceSheetEngine(QualityTier.Standard, false, Perf(modules)));
        // Assert
        CollectionAssert.AreEqual(new[] { 50, 50, 0, 0 }, v.Time!.Value.Rows.Select(r => r.Percent).ToArray());
    }

    /// What:  the air flow is named as the heaviest part above 40 % in a 3-D tier.
    /// Why:   the user would not learn that the fast model helps.
    /// ELI18: The sheet says that 3-D air is the slow part.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(QualityTier.Standard)]
    [DataRow(QualityTier.High)]
    public void PaceSheet_AirOverFortyPercent_NamesTheAirFlow(QualityTier tier)
    {
        // Arrange
        var shares = Plan;
        // Act
        var reasons = Reasons(shares, tier);
        // Assert
        CollectionAssert.AreEqual(new[] { "The 3-D air flow is the heaviest part. The fast model skips it and is usually about three times faster, with less detail." }, reasons.ToArray());
    }

    /// What:  the air is not blamed at 40 % or under, or in the fast tier.
    /// Why:   the sheet would advise a switch that changes nothing.
    /// ELI18: The sheet only blames the air when it is the problem.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_AirLowOrFastTier_DoesNotBlameTheAir()
    {
        // Arrange
        var low = Shares(air: 0.4, fire: 0.6);
        // Act
        var atForty = Reasons(low);
        var fast = Reasons(tier: QualityTier.Fast);
        // Assert
        CollectionAssert.AreEqual(new[] { "A big fire takes longer to compute; this eases as it burns out." }, atForty.ToArray());
        Assert.IsEmpty(fast);
    }

    /// What:  over 40 % but not the biggest, the air takes "a big share".
    /// Why:   the sheet would call the air the heaviest when the fire is.
    /// ELI18: The words change when the air is second.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_AirNotBiggest_SaysABigShare()
    {
        // Arrange
        var shares = Shares(air: 0.45, fire: 0.5, embers: 0.05);
        // Act
        var reasons = Reasons(shares);
        // Assert
        Assert.AreEqual("The 3-D air flow takes a big share of the time. The fast model skips it and is usually about three times faster, with less detail.", reasons[0]);
        Assert.AreEqual("A big fire takes longer to compute; this eases as it burns out.", reasons[1]);
    }

    /// What:  embers are a reason only over 25 % of the busy time.
    /// Why:   embers would be blamed on every run.
    /// ELI18: Many embers make the run slow.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_EmbersOverAQuarter_NamesTheEmbers()
    {
        // Arrange
        var many = Shares(air: 0.2, fire: 0.2, embers: 0.26, other: 0.34);
        var quarter = Shares(air: 0.2, fire: 0.2, embers: 0.25, other: 0.35);
        // Act
        var over = Reasons(many);
        var at = Reasons(quarter);
        // Assert
        CollectionAssert.AreEqual(new[] { "Many embers are in the air, and each one takes time to follow. This eases when fewer are flying." }, over.ToArray());
        Assert.IsEmpty(at);
    }

    /// What:  a speed under 75 % of the earlier median says the phone may be slower than before.
    /// Why:   a hot phone would get no explanation.
    /// ELI18: The sheet says when the phone became slower.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(38, 1)]
    [DataRow(42, 0)]
    [DataRow(41, 1)]
    public void PaceSheet_SlowerThanEarlier_SaysSo(int capacity, int count)
    {
        // Arrange
        double?[] history = [55, 56, 54, 55, 50, 45, 40, 38];
        // Act
        var reasons = Reasons(Shares(other: 1), history: history, pace: Pace(capacity: capacity));
        // Assert
        Assert.HasCount(count, reasons);
        if (count == 1) Assert.AreEqual("Slower than before (about 55× earlier in this run). The phone may be warm or in battery saver.", reasons[0]);
    }

    /// What:  "slower than earlier" needs four measured samples and a known speed now.
    /// Why:   two samples of noise would blame the phone.
    /// ELI18: The sheet needs enough numbers before it compares.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_TooFewSamples_DoesNotCompare()
    {
        // Arrange
        double?[] four = [55, 56, 54, 55];
        // Act
        var three = Reasons(Shares(other: 1), history: [55, 56, 54]);
        var gaps = Reasons(Shares(other: 1), history: [null, 55, null, 56, 54, 55]);
        var unknown = Reasons(Shares(other: 1), history: four, pace: Pace(capacity: null));
        // Assert
        Assert.IsEmpty(three);
        Assert.HasCount(1, gaps);
        Assert.IsEmpty(unknown);
        Assert.AreEqual(25, PaceSheetModel.EarlierSpeed([null, 10, 20, 30, 40, 1000]));
        Assert.IsNull(PaceSheetModel.EarlierSpeed(null));
    }

    /// What:  the reasons come in a fixed order, and there are none when none applies.
    /// Why:   the most useful reason would not come first.
    /// ELI18: The reasons are listed in order.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_SeveralReasons_KeepsTheOrder()
    {
        // Arrange
        var all = Shares(air: 0.45, fire: 0.1, coupling: 0.31, embers: 0.14);
        // Act
        var three = Reasons(all, history: [55, 55, 55, 55]);
        var none = Reasons(Shares(air: 0.3, fire: 0.3, embers: 0.1, other: 0.3));
        // Assert
        Assert.HasCount(3, three);
        StringAssert.StartsWith(three[0], "The 3-D air flow");
        StringAssert.StartsWith(three[1], "Slower than before");
        StringAssert.StartsWith(three[2], "A big fire");
        Assert.IsEmpty(none);
    }

    /// What:  the short leading reason for each kind of the first reason of the sheet.
    /// Why:   the run events would give another cause than the sheet.
    /// ELI18: The log uses a few words for the main cause.
    [TestMethod]
    [TestCategory("Pace")]
    public void LeadingReason_EachKind_HasItsPhrase()
    {
        // Arrange
        string? Lead(Dictionary<PerfModuleId, double>? shares = null, double?[]? history = null) => PaceSheetModel.LeadingReason(Pace(), Engine(shares, history: history));
        // Act
        var air = Lead();
        var share = Lead(Shares(air: 0.45, fire: 0.5, embers: 0.05));
        var fire = Lead(Shares(air: 0.2, fire: 0.25, coupling: 0.2, other: 0.35));
        var embers = Lead(Shares(air: 0.2, fire: 0.2, embers: 0.26, other: 0.34));
        var slower = Lead(Shares(other: 1), [55, 56, 54, 55, 50, 45, 40, 38]);
        // Assert
        Assert.AreEqual("the 3-D air flow is the heaviest part", air);
        Assert.AreEqual("the 3-D air flow takes a big share of the time", share);
        Assert.AreEqual("a big fire takes longer to compute", fire);
        Assert.AreEqual("many embers are in the air", embers);
        Assert.AreEqual("slower than before (about 55× earlier in this run)", slower);
    }

    /// What:  there is no leading reason when playback keeps up, the engine is unknown or nothing applies.
    /// Why:   the log would give a cause for a run that is not slow.
    /// ELI18: No problem, no cause.
    [TestMethod]
    [TestCategory("Pace")]
    public void LeadingReason_NothingToSay_IsNull()
    {
        // Arrange
        var engine = Engine();
        // Act
        string?[] reasons =
        [
            PaceSheetModel.LeadingReason(Pace(PaceLevel.Ok), engine),
            PaceSheetModel.LeadingReason(null, engine),
            PaceSheetModel.LeadingReason(Pace(wanted: double.NaN), engine),
            PaceSheetModel.LeadingReason(Pace(), null),
            PaceSheetModel.LeadingReason(Pace(), new PaceSheetEngine(QualityTier.Standard)),
            PaceSheetModel.LeadingReason(Pace(), Engine(tier: QualityTier.Fast)),
            PaceSheetModel.LeadingReason(Pace(), Engine(Shares(air: 0.3, fire: 0.3, embers: 0.1, other: 0.3))),
        ];
        // Assert
        Assert.IsTrue(reasons.All(r => r is null));
    }

    /// What:  "Play at N" offers the nearest preset at or below what the phone achieves, under the asked speed.
    /// Why:   the button would offer a speed that is still too fast.
    /// ELI18: The button gives a speed the phone can do.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(60, 38.5, 38.0, 30.0)]
    [DataRow(3600, 700.0, 650.0, 600.0)]
    [DataRow(600, 1800.0, 1900.0, 300.0)]
    [DataRow(60, 10.0, 38.0, 10.0)]
    [DataRow(60, 29.99, 38.0, 10.0)]
    [DataRow(60, null, 38.0, 30.0)]
    [DataRow(60, 38.0, null, 30.0)]
    [DataRow(60, 59.0, 12.0, 10.0)]
    [DataRow(60, 60.0, 60.0, 30.0)]
    [DataRow(45, 44.0, 44.0, 30.0)]
    [DataRow(60, null, null, null)]
    [DataRow(1, 0.1, 0.1, null)]
    [DataRow(60, double.NaN, 0.0, null)]
    public void PlayAtSpeed_Reading_OffersAPresetBelow(int wanted, double? achieved, double? capacity, double? expected)
    {
        // Arrange
        double asked = wanted;
        // Act
        var speed = PaceSheetModel.PlayAtSpeed(asked, achieved, capacity);
        // Assert
        Assert.AreEqual(expected, speed);
    }

    /// What:  the fast model is offered only for a real engine that is not already fast.
    /// Why:   the sheet would offer a switch that does nothing.
    /// ELI18: The fast model is offered only when it can help.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_FastAction_OnlyForASlowerRealTier()
    {
        // Arrange
        var high = new PaceSheetEngine(QualityTier.High, false, Perf());
        // Act
        var standard = Sheet().Actions!;
        var fromHigh = Sheet(Pace(), high).Actions!;
        var fast = Sheet(Pace(), new PaceSheetEngine(QualityTier.Fast, false, Perf())).Actions!;
        var mock = Sheet(Pace(), new PaceSheetEngine(QualityTier.Standard, true)).Actions!;
        var unknown = Sheet(Pace(), null).Actions!;
        // Assert
        Assert.AreEqual(("Use the fast model from here", PaceSheetModel.FAST_NOTE), standard.Fast);
        Assert.IsNotNull(fromHigh.Fast);
        Assert.IsNull(fast.Fast);
        Assert.IsNull(mock.Fast);
        Assert.IsNull(unknown.Fast);
        Assert.AreEqual((30d, "Play at 30×"), standard.PlayAt);
        Assert.AreEqual("Pausing stops the simulation too. Playing slower is what lets it keep up.", standard.Pausing);
    }

    /// What:  the words about the fast model say that the engine goes back to its last checkpoint.
    /// Why:   the user would think that only the pictures from now on change.
    /// ELI18: The fast model computes the last half hour again.
    [TestMethod]
    [TestCategory("Pace")]
    public void FastWords_Constants_SayTheCheckpoint()
    {
        // Arrange
        var note = PaceSheetModel.FAST_NOTE;
        // Act
        var spoken = PaceSheetModel.FAST_ANNOUNCEMENT;
        // Assert
        Assert.AreEqual(1800.0, Fs.Solver.Sim.SimParams.CheckpointIntervalS);
        StringAssert.Contains(note, "last checkpoint");
        StringAssert.Contains(note, "half an hour");
        StringAssert.Contains(spoken, "last checkpoint");
        Assert.IsFalse(note.Contains("from this moment on") || spoken.Contains("from this moment on"));
    }

    /// What:  the end of the run compares the time at this pace with the time at the asked speed.
    /// Why:   the user could not decide whether to wait.
    /// ELI18: The sheet says how long the rest takes.
    [TestMethod]
    [TestCategory("Pace")]
    [DataRow(60.0, 38.0, 38.0, "At this pace the end of the run is about 9 minutes away (6 at your speed).")]
    [DataRow(60.0, 3.5, 38.0, "At this pace the end of the run is about 1.5 hours away (6 minutes at your speed).")]
    [DataRow(1.5, 0.5, 38.0, "At this pace the end of the run is about 12 hours away (4 at your speed).")]
    [DataRow(60.0, null, 38.0, "At this pace the end of the run is about 9 minutes away (6 at your speed).")]
    public void PaceSheet_LongRunLeft_SaysWhenItEnds(double wanted, double? capacity, double achieved, string expected)
    {
        // Arrange
        var pace = Pace(wanted: wanted, capacity: capacity, achieved: achieved);
        // Act
        var v = Sheet(pace, Engine());
        // Assert
        Assert.AreEqual(expected, v.End);
    }

    /// What:  no end time when it is under a minute, both times are the same, or nothing is known.
    /// Why:   the sheet would show a useless or invented time.
    /// ELI18: The sheet says nothing when there is nothing to say.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_NothingWorthSaying_HasNoEnd()
    {
        // Arrange
        var engine = Engine();
        // Act
        string?[] ends =
        [
            Sheet(Pace(), engine, 30).End,
            Sheet(Pace(), engine, 600).End,
            Sheet(Pace(capacity: 59.9), engine).End,
            Sheet(Pace(capacity: 90), engine).End,
            Sheet(Pace(capacity: null, achieved: null), engine).End,
            Sheet(Pace(), engine, double.NaN).End,
            Sheet(Pace(PaceLevel.Ok), engine).End,
        ];
        // Assert
        Assert.IsTrue(ends.All(e => e is null));
    }

    /// What:  every sentence follows the voice rules: no dashes or exclamation marks, sentence case.
    /// Why:   the sheet would drift from the voice of the app.
    /// ELI18: All sentences have the same simple style.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_AllScenarios_FollowsTheVoiceRules()
    {
        // Arrange
        var scenarios = Scenarios();
        // Act
        var texts = scenarios.SelectMany(s => Strings(PaceSheetModel.PaceSheet(s))).Distinct().ToList();
        // Assert
        foreach (var text in texts)
        {
            Assert.IsFalse(Regex.IsMatch(text, "[—–!]|  |^ | $"), text);
            Assert.IsTrue(Regex.IsMatch(text, "^[A-Z0-9]"), text);
            foreach (var sentence in Regex.Split(text, @"(?<=[.?]) "))
                Assert.IsFalse(Regex.IsMatch(Regex.Replace(sentence, @"^\S+ ?", ""), "(^| )[A-Z][a-z]"), text);
        }
    }

    /// What:  no sentence prints NaN, Infinity or null, whatever the numbers are.
    /// Why:   a broken engine reading would reach the screen.
    /// ELI18: Bad numbers never show.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_OddNumbers_NeverPrintsThem()
    {
        // Arrange
        var inputs = Scenarios();
        foreach (var x in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 0, 1e-12, 1e12 })
        {
            inputs.Add(new PaceSheetInput(Pace(capacity: x, achieved: x, waitingShare: x, aheadS: x, bufferS: x), Engine(), x));
            inputs.Add(new PaceSheetInput(Pace(PaceLevel.Behind, capacity: x, aheadS: x), Engine(), x));
        }

        // Act
        var texts = inputs.SelectMany(s => Strings(PaceSheetModel.PaceSheet(s))).ToList();
        // Assert
        Assert.IsFalse(texts.Any(t => Regex.IsMatch(t, @"NaN|Infinity|∞|\bundefined\b|\bnull\b")));
    }

    /// What:  every measured speed is said with "about".
    /// Why:   an estimate would read as an exact value.
    /// ELI18: The phone speed is always an estimate.
    [TestMethod]
    [TestCategory("Pace")]
    public void PaceSheet_MeasuredSpeed_SaysAbout()
    {
        // Arrange
        var measured = Scenarios().Where(s => s.Pace?.Capacity is not null && s.Pace.Level != PaceLevel.Ok).ToList();
        // Act
        var leads = measured.Select(s => PaceSheetModel.PaceSheet(s)).ToList();
        // Assert
        Assert.IsTrue(leads.All(v => Regex.IsMatch(v.Lead, v.State == PaceLevel.Behind ? @"^Computing about \d" : @"computing about \d")));
    }
}
