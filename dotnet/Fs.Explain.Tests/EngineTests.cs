// src/explain/engine.test.ts: the card state machine (spec §10.1) with scripted rules on the test world: cadence,
// persistence, hysteresis, cool-down, escalation, ranking and cap, de-duplication, checkpoint and restore.
using Fs.Explain.Rules;
using Fs.Explain.Tests.Testing;

namespace Fs.Explain.Tests;

[TestClass]
public sealed class EngineTests
{
    sealed class Stub
    {
        public int Cycle;
        public InsightRule Rule = null!;
    }

    static Stub StubRule(InsightKind kind, Func<int, List<Candidate>> script, double persistence = 2, double cooldown = 900, double dedupRadiusM = 0)
    {
        var s = new Stub();
        s.Rule = new InsightRule
        {
            Kind = kind,
            Priority = "P0",
            Persistence = persistence,
            Cooldown = cooldown,
            DedupRadiusM = dedupRadiusM,
            Detector = _ => script(s.Cycle),
            Render = c => new CardText { Title = $"{kind} {c.Severity}", Body = "Stub. Stub.", Safety = "Stub.", Factors = [], Source = "test", Confidence = InsightConfidence.Physics, ShowLayers = [] },
        };
        return s;
    }

    static Candidate C(string key, double score, InsightSeverity severity = InsightSeverity.Info, double x = 0, double y = 0) =>
        new() { Key = key, X = x, Y = y, Score = score, Severity = severity, Values = new Values() };

    static List<Insight[]> Drive(InsightEngine eng, TestWorld w, Stub[] rules, int cycles, int from = 0)
    {
        var result = new List<Insight[]>();
        for (int c = from; c < from + cycles; c++)
        {
            foreach (Stub r in rules) r.Cycle = c;
            w.SetTime(60 + 60 * c);
            result.Add(eng.Update(w.View));
        }
        return result;
    }

    static TestWorld World()
    {
        var w = new TestWorld();
        w.IgniteDisc(0, 0, 150);
        return w;
    }

    static InsightEngine EngineWith(TestWorld w, params Stub[] rules) =>
        new(w.Terrain, w.Derived, w.Fuel, w.Features, new InsightEngineOptions { StartTime = w.StartMs, Rules = rules.Select(r => r.Rule).ToArray() });

    static InsightEngine FullEngine(TestWorld w) => new(w.Terrain, w.Derived, w.Fuel, w.Features, new InsightEngineOptions { StartTime = w.StartMs });

    static string Lines(IEnumerable<Insight[]> cycles) =>
        string.Join("\n", cycles.Select(l => string.Join(" | ", l.Select(i => $"{i.Id} {i.Severity} {i.Title} {i.Body} {i.Time} {i.X} {i.Y}"))));

    /// What:  detectors run each 60 s of simulated time; a call in between gives nothing.
    /// Why:   persistence counts calls, not time, and cards come at once.
    /// ELI18: The program looks once per minute.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_BetweenTwoCycles_ReturnsNothing()
    {
        // Arrange
        TestWorld w = World();
        Stub r = StubRule(InsightKind.UpslopeRun, _ => [C("upslope-run:1:1", 1.5)], persistence: 1);
        InsightEngine eng = EngineWith(w, r);
        var counts = new List<int>();

        // Act
        foreach (double t in new[] { 60.0, 90, 119 })
        {
            w.SetTime(t);
            counts.Add(eng.Update(w.View).Length);
        }

        // Assert
        CollectionAssert.AreEqual(new[] { 1, 0, 0 }, counts);
    }

    /// What:  a card needs 2 cycles of score 1 or more; one blip never shows; a shown card is not repeated.
    /// Why:   noise raises cards.
    /// ELI18: A danger must last two minutes before the program says it, and it says it once.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_DefaultPersistence_ShowsOnceAfterTwoCycles()
    {
        // Arrange
        TestWorld w = World();
        Stub r = StubRule(InsightKind.UpslopeRun, c => c == 0 || c >= 2 ? [C("upslope-run:1:1", 1.2)] : []);

        // Act
        List<Insight[]> result = Drive(EngineWith(w, r), w, [r], 5);

        // Assert
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 1, 0 }, result.Select(l => l.Length).ToArray());
        Assert.AreEqual("upslope-run:1:1", result[3][0].Key);
        Assert.AreEqual(60 + 3 * 60, result[3][0].Time);
    }

    /// What:  a rule's own persistence and a candidate's override.
    /// Why:   slow signals are shown too early.
    /// ELI18: Some dangers must last longer before the program says them.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_RuleAndCandidatePersistence_AreUsed()
    {
        // Arrange
        TestWorld w = World();
        Stub r = StubRule(InsightKind.PlumeDominated, _ => [C("plume-dominated:1:1", 1)], persistence: 5);
        Stub o = StubRule(InsightKind.General, _ =>
        {
            Candidate c = C("general:light-wind:domain", 1);
            c.Persistence = 3;
            return [c];
        });

        // Act
        List<Insight[]> result = Drive(EngineWith(w, r, o), w, [r, o], 6);

        // Assert
        int First(string key) => result.FindIndex(l => l.Any(i => i.Key == key));
        Assert.AreEqual(4, First("plume-dominated:1:1"));
        Assert.AreEqual(2, First("general:light-wind:domain"));
    }

    /// What:  a card stays on while the score is 0.8 or more, then waits 15 minutes before it can return.
    /// Why:   a card flickers on and off.
    /// ELI18: After a card goes off, the program waits before it says it again.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_HysteresisAndCooldown_DelayTheSecondShow()
    {
        // Arrange
        TestWorld w = World();
        static double Score(int c) => c <= 1 ? 1.3 : c <= 4 ? 0.85 : c == 5 ? 0.5 : 1.3;
        Stub r = StubRule(InsightKind.RidgeCrest, c => [C("ridge-crest:3:4", Score(c), InsightSeverity.Watch)]);

        // Act
        List<Insight[]> result = Drive(EngineWith(w, r), w, [r], 24);

        // Assert
        CollectionAssert.AreEqual(new[] { 1, 21 }, result.Select((l, c) => l.Length > 0 ? c : -1).Where(c => c >= 0).ToArray());
        Assert.AreEqual(900.0, Params.Engine.CooldownS);
        Assert.AreEqual(0.8, Params.Engine.Hysteresis);
    }

    /// What:  a more severe candidate is shown at once, also during the cool-down.
    /// Why:   a danger is silent because a weaker card was shown before.
    /// ELI18: A worse danger is said at once.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_Escalation_BypassesPersistenceAndCooldown()
    {
        // Arrange
        TestWorld w = World();
        static InsightSeverity? Sev(int c) => c <= 2 ? InsightSeverity.Info : c == 3 ? null : c == 4 ? InsightSeverity.Watch : InsightSeverity.Danger;
        Stub r = StubRule(InsightKind.GullyChimney, c => Sev(c) is { } s ? [C("gully-chimney:2:2", 1.1, s)] : []);

        // Act
        List<Insight[]> result = Drive(EngineWith(w, r), w, [r], 7);

        // Assert
        Assert.AreEqual(",Info,,,Watch,Danger,", string.Join(",", result.Select(l => string.Join("+", l.Select(i => i.Severity)))));
    }

    /// What:  a shown card that becomes less severe is not shown again.
    /// Why:   every change of severity raises a new card.
    /// ELI18: A danger that gets smaller is not said again.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_Deescalation_DoesNotShowAgain()
    {
        // Arrange
        TestWorld w = World();
        Stub r = StubRule(InsightKind.CrownFire, c => [C("crown-fire:1:1", 1.5, c < 3 ? InsightSeverity.Danger : InsightSeverity.Watch)]);

        // Act
        List<Insight[]> result = Drive(EngineWith(w, r), w, [r], 6);

        // Assert
        Assert.AreEqual(1, result.Sum(l => l.Length));
        Assert.AreEqual(InsightSeverity.Danger, result[1][0].Severity);
    }

    /// What:  at most 3 new cards per cycle: danger, watch, info; then score; then distance to the head.
    /// Why:   the most urgent card waits behind a minor one.
    /// ELI18: The worst dangers come first, three at a time.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_MoreThanThreeReady_RanksAndCapsThem()
    {
        // Arrange
        TestWorld w = World();
        Candidate[] cands =
        [
            C("upslope-run:9:9", 1.9, InsightSeverity.Info, 100, 0),
            C("ridge-crest:1:1", 1.2, InsightSeverity.Watch, 2000, 0),
            C("ridge-crest:1:2", 1.2, InsightSeverity.Watch, 500, 0),
            C("crown-fire:1:1", 1.0, InsightSeverity.Danger, 3000, 0),
            C("heavy-fuel:5:5", 1.5, InsightSeverity.Watch, 100, 0),
        ];
        Stub Rule(InsightKind kind, string name) => StubRule(kind, _ => cands.Where(c => c.Key.StartsWith(name, StringComparison.Ordinal)).ToList(), persistence: 1);
        Stub[] rules = [Rule(InsightKind.UpslopeRun, "upslope-run"), Rule(InsightKind.RidgeCrest, "ridge-crest"), Rule(InsightKind.CrownFire, "crown-fire"), Rule(InsightKind.HeavyFuel, "heavy-fuel")];

        // Act
        List<Insight[]> result = Drive(EngineWith(w, rules), w, rules, 3);

        // Assert
        CollectionAssert.AreEqual(new[] { "crown-fire:1:1", "heavy-fuel:5:5", "ridge-crest:1:2" }, result[0].Select(i => i.Key).ToArray());
        CollectionAssert.AreEqual(new[] { "ridge-crest:1:1", "upslope-run:9:9" }, result[1].Select(i => i.Key).ToArray());
        Assert.AreEqual(0, result[2].Length);
        Assert.AreEqual(3, Params.Engine.MaxNewPerCycle);
    }

    /// What:  a new key of the same kind near an active one stays silent unless it is more severe.
    /// Why:   a moving fire head raises the same card in every tile.
    /// ELI18: The program does not repeat a card for a place nearby.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_NewKeyNearAnActiveOne_IsSilentUnlessMoreSevere()
    {
        // Arrange
        TestWorld w = World();
        Stub r = StubRule(InsightKind.UpslopeRun, c =>
        {
            var l = new List<Candidate> { C("upslope-run:1:1", 1.2) };
            if (c >= 2) l.Add(C("upslope-run:2:1", 1.2, InsightSeverity.Info, 600, 0));
            if (c >= 4) l.Add(C("upslope-run:3:1", 1.2, InsightSeverity.Watch, 800, 0));
            return l;
        }, persistence: 1, dedupRadiusM: 1000);

        // Act
        List<Insight[]> result = Drive(EngineWith(w, r), w, [r], 6);

        // Assert
        CollectionAssert.AreEqual(new[] { "upslope-run:1:1", "upslope-run:3:1" }, result.SelectMany(l => l).Select(i => i.Key).ToArray());
    }

    /// What:  of two near keys of one kind in one cycle, only the higher ranked one shows.
    /// Why:   two copies of a card take two of the three places.
    /// ELI18: Two cards for places near each other become one.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_TwoNearKeysInOneCycle_ShowsTheHigherRanked()
    {
        // Arrange
        TestWorld w = World();
        Stub r = StubRule(InsightKind.UpslopeRun, _ => [C("upslope-run:1:1", 1.2), C("upslope-run:2:1", 1.5, InsightSeverity.Info, 500, 0), C("upslope-run:6:1", 1.1, InsightSeverity.Info, 2500, 0)],
            persistence: 1, dedupRadiusM: 1000);

        // Act
        List<Insight[]> result = Drive(EngineWith(w, r), w, [r], 3);

        // Assert
        CollectionAssert.AreEqual(new[] { "upslope-run:2:1", "upslope-run:6:1" }, result.SelectMany(l => l).Select(i => i.Key).ToArray());
    }

    static List<Candidate> Script(int c)
    {
        var l = new List<Candidate>();
        if (c % 7 < 4) l.Add(C("upslope-run:1:1", 1.2, c > 8 ? InsightSeverity.Watch : InsightSeverity.Info));
        if (c >= 3) l.Add(C("ridge-crest:2:2", c % 5 == 0 ? 0.7 : 1.1, InsightSeverity.Watch, 400, 0));
        if (c % 3 == 0) l.Add(C("spot-fire:4:4", 1.5, InsightSeverity.Info, 900, 0));
        return l;
    }

    static Stub[] ScriptRules()
    {
        Stub Rule(InsightKind kind, string name, double persistence) => StubRule(kind, c => Script(c).Where(x => x.Key.StartsWith(name, StringComparison.Ordinal)).ToList(), persistence, cooldown: 240);
        return [Rule(InsightKind.UpslopeRun, "upslope-run", 2), Rule(InsightKind.RidgeCrest, "ridge-crest", 2), Rule(InsightKind.SpotFire, "spot-fire", 1)];
    }

    /// What:  a restored engine says the same as the uninterrupted run, in a new engine and after a rewind.
    /// Why:   rewinding the simulation changes the cards.
    /// ELI18: After a jump back in time, the program says the same things again.
    [TestMethod]
    [TestCategory("Explain")]
    public void Restore_ScriptedRules_ReproducesTheUninterruptedRun()
    {
        // Arrange
        TestWorld w = World();
        Stub[] ra = ScriptRules(), rb = ScriptRules(), rc = ScriptRules();
        List<Insight[]> full = Drive(EngineWith(w, ra), w, ra, 30);
        InsightEngine b = EngineWith(w, rb);
        Drive(b, w, rb, 12);
        object checkpoint = b.Checkpoint();
        InsightEngine c = EngineWith(w, rc);

        // Act
        c.Restore(checkpoint);
        string fresh = Lines(Drive(c, w, rc, 18, 12));
        Drive(b, w, rb, 18, 12);
        b.Restore(checkpoint);
        string rewound = Lines(Drive(b, w, rb, 18, 12));

        // Assert
        Assert.IsTrue(full.Sum(l => l.Length) > 5);
        Assert.AreEqual(Lines(full.Skip(12)), fresh);
        Assert.AreEqual(Lines(full.Skip(12)), rewound);
    }

    static TestWorld Ridge() => new(new WorldOptions
    {
        Elevation = (x, y) => 600 + 250 * Math.Exp(-(x * x) / (2 * 600 * 600)) + Math.Tan(8 * Math.PI / 180) * y,
        Temperature = 33,
        Rh = 15,
        Moisture = 6,
        DroughtFactor = 10,
        Kbdi = 160,
    });

    static List<Insight[]> RunRidge(InsightEngine eng, TestWorld w, int from, int to)
    {
        var result = new List<Insight[]>();
        for (int c = from; c < to; c++)
        {
            w.SetWind((25 + c) / 3.6, 250 + 2 * c);
            w.IgniteDisc(-900 + 15 * c, -300, 200 + 25 * c, new Paint { Ros = 0.1 + 0.01 * c, Intensity = 3000 + 400 * c, FlameHeight = 3 + 0.3 * c });
            w.SetTime(4 * 3600 + 60 * c);
            result.Add(eng.Update(w.View));
        }
        return result;
    }

    /// What:  the whole detector registry is the same after a restore (spec §12.5).
    /// Why:   a detector keeps state outside the checkpoint.
    /// ELI18: All the real rules give the same cards after a jump back in time.
    [TestMethod]
    [TestCategory("Explain")]
    public void Restore_AllRules_ReproducesTheUninterruptedRun()
    {
        // Arrange
        TestWorld wa = Ridge(), wb = Ridge(), wc = Ridge();
        List<Insight[]> full = RunRidge(FullEngine(wa), wa, 0, 30);
        InsightEngine b = FullEngine(wb);
        RunRidge(b, wb, 0, 12);
        InsightEngine c = FullEngine(wc);

        // Act
        c.Restore(b.Checkpoint());
        List<Insight[]> tail = RunRidge(c, wc, 12, 30);

        // Assert
        Assert.IsTrue(full.Sum(l => l.Length) > 3);
        Assert.AreEqual(Lines(full.Skip(12)), Lines(tail));
    }

    static TestWorld UserChange()
    {
        var w = new TestWorld(new WorldOptions { WindSpeed = 30 / 3.6, WindDir = 315 });
        w.IgniteDisc(0, 0, 150);
        double time = w.StartMs + 30 * 60e3;
        w.View.WindOverrideFromMs = time;
        w.View.WindUserChanges = [new SimWindChange { Id = "w1", Time = time, FromDir = 315, ToDir = 225, PreSpeed = 30 / 3.6, PostSpeed = 30 / 3.6 }];
        return w;
    }

    static List<Insight[]> RunPlain(InsightEngine eng, TestWorld w, int from, int to)
    {
        var result = new List<Insight[]>();
        for (int c = from; c < to; c++)
        {
            w.SetTime(60 + 60 * c);
            result.Add(eng.Update(w.View));
        }
        return result;
    }

    /// What:  the cards of the user's wind change come once and are the same after a restore.
    /// Why:   a restore raises the user's card again or loses the zone.
    /// ELI18: Your wind change gives its card one time, also after a jump back.
    [TestMethod]
    [TestCategory("Explain")]
    public void Restore_UserWindChange_ReproducesTheCardsAndTheZone()
    {
        // Arrange
        TestWorld wa = UserChange(), wb = UserChange(), wc = UserChange();
        InsightEngine a = FullEngine(wa), b = FullEngine(wb), c = FullEngine(wc);
        List<Insight[]> full = RunPlain(a, wa, 0, 12);
        RunPlain(b, wb, 0, 5);

        // Act
        c.Restore(b.Checkpoint());
        List<Insight[]> tail = RunPlain(c, wc, 5, 12);

        // Assert
        string[] keys = full.SelectMany(l => l).Select(i => i.Key!).ToArray();
        Assert.AreEqual(1, keys.Count(k => k == "wind-change:user:w1"));
        CollectionAssert.Contains(keys, "dead-man-zone:user:w1");
        Assert.AreEqual(Lines(full.Skip(5)), Lines(tail));
        CollectionAssert.AreEqual(a.Layers().GetValueOrDefault("dmz"), c.Layers().GetValueOrDefault("dmz"));
    }

    /// What:  an unknown checkpoint is refused.
    /// Why:   a wrong object silently empties the card state.
    /// ELI18: The program refuses a saved state that it does not know.
    [TestMethod]
    [TestCategory("Explain")]
    public void Restore_UnknownCheckpoint_Throws()
    {
        // Arrange
        InsightEngine eng = EngineWith(World());

        // Act
        Action restore = () => eng.Restore(new EngineCheckpoint { V = 99, States = [], Mem = Context.FreshMemory(), StartMs = 0 });

        // Assert
        Assert.ThrowsExactly<InvalidOperationException>(restore);
    }

    /// What:  a card carries id, kind, severity, sim time, place, key and the rule's text.
    /// Why:   the screen cannot place or update a card.
    /// ELI18: Each card says what, when and where.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_ShownCard_CarriesItsFields()
    {
        // Arrange
        TestWorld w = World();
        Stub r = StubRule(InsightKind.SaddleChannelling, _ => [C("saddle-channelling:3:7", 1.4, InsightSeverity.Watch, 1200, -300)], persistence: 1);

        // Act
        Insight i = Drive(EngineWith(w, r), w, [r], 1)[0][0];

        // Assert
        Assert.AreEqual(
            "saddle-channelling:3:7@60 SaddleChannelling Watch 60 1200 -300 saddle-channelling:3:7 SaddleChannelling Watch",
            $"{i.Id} {i.Kind} {i.Severity} {i.Time} {i.X} {i.Y} {i.Key} {i.Title}");
    }
}
