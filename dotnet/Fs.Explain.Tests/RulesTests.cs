// src/explain/rules.test.ts: every InsightKind fires in at least one made-up situation and not in a neutral one
// (spec §10.2). The situations are built with the test world.
using System.Text.RegularExpressions;
using Fs.Explain.Tests.Testing;

namespace Fs.Explain.Tests;

[TestClass]
public sealed partial class RulesTests
{
    static double Tan(double d) => Math.Tan(d * Math.PI / 180);

    /// <summary>Run the engine for some detector cycles (60 s apart) from sim time t0, applying each first.</summary>
    static (List<Insight> All, InsightEngine Eng) Run(TestWorld w, int cycles = 3, Action<int>? each = null, double t0 = 60)
    {
        var eng = new InsightEngine(w.Terrain, w.Derived, w.Fuel, w.Features, new InsightEngineOptions { StartTime = w.StartMs });
        var all = new List<Insight>();
        for (int c = 0; c < cycles; c++)
        {
            w.SetTime(t0 + 60 * c);
            each?.Invoke(c);
            all.AddRange(eng.Update(w.View));
        }
        return (all, eng);
    }

    static List<Insight> Cards(TestWorld w, int cycles = 3, Action<int>? each = null) => Run(w, cycles, each).All;
    static List<Insight> Of(List<Insight> all, InsightKind kind) => all.Where(i => i.Kind == kind).ToList();
    static bool Has(List<Insight> all, InsightKind kind) => all.Any(i => i.Kind == kind);
    static bool HasKey(List<Insight> all, string key) => all.Any(i => i.Key == key);
    static InsightSeverity? First(List<Insight> all, InsightKind kind) => all.FirstOrDefault(i => i.Kind == kind)?.Severity;

    /// <summary>Flat forest, mild spring morning, small quiet fire.</summary>
    static TestWorld Neutral(WorldOptions? o = null)
    {
        var w = new TestWorld(o);
        w.IgniteDisc(0, 0, 150);
        return w;
    }

    static TestWorld World(Func<double, double, double> elevation) => new(new WorldOptions { Elevation = elevation });

    /// What:  a neutral fire raises no card over 10 cycles.
    /// Why:   quiet fires are full of warnings.
    /// ELI18: A small fire on flat ground on a mild day gives no card.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_NeutralSituation_RaisesNoCard()
    {
        // Arrange
        TestWorld w = Neutral();

        // Act
        List<Insight> all = Cards(w, 10);

        // Assert
        Assert.AreEqual(0, all.Count, string.Join(", ", all.Select(i => i.Key)));
    }

    /// What:  the upslope card: info on 15°, watch on 25° with "at least" and the steep note.
    /// Why:   the speed up a slope is not said or under-stated.
    /// ELI18: A fire runs faster up a slope. The program says how much.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(15.0, InsightSeverity.Info, "×2.8", false)]
    [DataRow(25.0, InsightSeverity.Watch, "×5.7", true)]
    public void UpslopeRun_FireBelowASlope_GivesTheCard(double deg, InsightSeverity severity, string factor, bool steep)
    {
        // Arrange
        TestWorld w = World((_, y) => 600 + Tan(deg) * y);
        w.IgniteLine(-600, -500, 600, -500, 0, new Paint { Ros = 0.1 });

        // Act
        Insight up = Of(Cards(w), InsightKind.UpslopeRun)[0];

        // Assert
        Assert.AreEqual(severity, up.Severity);
        StringAssert.Contains(up.Body, $"{deg}° slope");
        StringAssert.Contains(up.Body, factor);
        Assert.AreEqual(steep, up.Body.Contains("steeper than the tested range", StringComparison.Ordinal));
        StringAssert.Matches(up.Key, new Regex(@"^upslope-run:\d+:\d+$"));
    }

    /// What:  no upslope card on flat ground.
    /// Why:   the card fires everywhere.
    /// ELI18: With no slope, there is no slope card.
    [TestMethod]
    [TestCategory("Explain")]
    public void UpslopeRun_FlatGround_GivesNoCard()
    {
        // Arrange
        var w = new TestWorld();
        w.IgniteLine(-600, -500, 600, -500, 0, new Paint { Ros = 0.1 });

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.UpslopeRun));
    }

    /// What:  the backing card states the share of the flat speed.
    /// Why:   the slowing down a slope is wrong.
    /// ELI18: A fire goes slower down a slope.
    [TestMethod]
    [TestCategory("Explain")]
    public void DownslopeBacking_FireAboveASlope_StatesTheSpeedShare()
    {
        // Arrange
        TestWorld w = World((_, y) => 600 + Tan(15) * y);
        w.SetWind(2, 90);
        w.IgniteLine(-600, 500, 600, 500, 180, new Paint { Ros = 0.005 });

        // Act
        Insight b = Of(Cards(w), InsightKind.DownslopeBacking)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, b.Severity);
        StringAssert.Contains(b.Body, "about 61 % of its flat-ground speed");
    }

    /// What:  backing into a narrow gully floor is a watch card that names the other side.
    /// Why:   the run up the other side of a gully comes as a surprise.
    /// ELI18: A fire that reaches the bottom of a gully can run up the other side.
    [TestMethod]
    [TestCategory("Explain")]
    public void DownslopeBacking_NearANarrowFloor_IsAWatch()
    {
        // Arrange
        TestWorld v = World((_, y) => 600 + Tan(20) * Math.Abs(y + 1000));
        v.SetWind(2, 90);
        foreach (int k in v.Cells((_, _, y) => Math.Abs(y + 1000) <= 15)) v.Features.NarrowValley[k] = 1;
        v.IgniteLine(-600, -950, 600, -950, 180, new Paint { Ros = 0.005, Behind = 200 });

        // Act
        Insight s = Of(Cards(v), InsightKind.DownslopeBacking)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, s.Severity);
        StringAssert.Contains(s.Body, "running up the other side");
    }

    /// What:  a strong wind down a dry slope is a watch card.
    /// Why:   the downhill push of a strong wind is missed.
    /// ELI18: A strong wind can push a fire down a hill.
    [TestMethod]
    [TestCategory("Explain")]
    public void DownslopeBacking_StrongWindDownTheSlope_IsAWatch()
    {
        // Arrange
        var d = new TestWorld(new WorldOptions { Elevation = (_, y) => 600 + Tan(15) * y, Moisture = 6 });
        d.SetWind(30 / 3.6, 0);
        d.IgniteDisc(0, 0, 200);

        // Act
        Insight s = Of(Cards(d), InsightKind.DownslopeBacking)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, s.Severity);
        Assert.AreEqual("Strong wind can push fire downhill", s.Title);
    }

    /// <summary>A 25° slope rising north with a 40 m deep gully along x = 0.</summary>
    static TestWorld GullyWorld(double windDir, float attach = 0)
    {
        TestWorld w = World((x, y) => 600 + Tan(25) * y - 45 * Math.Exp(-x * x / (2 * 50 * 50)));
        List<int> gully = w.Cells((_, x, y) => Math.Abs(x) < 1 && y >= -600 && y <= 400);
        int foot = w.Cell(0, -600);
        foreach (int k in gully)
        {
            w.Features.Drainage[k] = 1;
            w.Features.Trench[k] = 0.8f;
            w.Features.GullyAxis[k] = 0;
            w.Features.GullyBase[k] = foot;
        }
        w.SetWind(15 / 3.6, windDir);
        foreach (int k in gully) w.View.Aux.Attach[k] = attach;
        w.IgniteDisc(0, -640, 90);
        return w;
    }

    /// What:  a fire at the foot of a gully with the wind up it: watch, danger when the flames attach.
    /// Why:   the chimney run is not announced.
    /// ELI18: A gully can draw a fire up like a chimney.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(0f, InsightSeverity.Watch)]
    [DataRow(0.7f, InsightSeverity.Danger)]
    public void GullyChimney_WindUpTheGully_GivesTheCard(float attach, InsightSeverity severity)
    {
        // Arrange
        TestWorld w = GullyWorld(180, attach);

        // Act
        Insight g = Of(Cards(w), InsightKind.GullyChimney)[0];

        // Assert
        Assert.AreEqual(severity, g.Severity);
        if (attach == 0) StringAssert.Contains(g.Body, "chimney");
    }

    /// What:  no chimney card with the wind down the gully.
    /// Why:   the card fires against the wind.
    /// ELI18: With the wind down the gully, there is no chimney.
    [TestMethod]
    [TestCategory("Explain")]
    public void GullyChimney_WindDownTheGully_GivesNoCard()
    {
        // Arrange
        TestWorld w = GullyWorld(0);

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.GullyChimney));
    }

    static List<Insight> Chute(float trench, float attach)
    {
        TestWorld w = World((_, y) => 600 + Tan(30) * y);
        w.SetWind(2, 90);
        w.ForEach((k, x, _) =>
        {
            if (Math.Abs(x) > 200) return;
            w.Features.Trench[k] = trench;
            w.View.Aux.Attach[k] = attach;
        });
        w.IgniteLine(-150, -500, 150, -500, 0, new Paint { Ros = 0.2 });
        return Cards(w);
    }

    /// What:  a 30° chute with a trench: watch, danger with attached flames.
    /// Why:   an eruptive fire is not announced.
    /// ELI18: On a steep slope in a trench, a fire can suddenly race.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(0f, InsightSeverity.Watch)]
    [DataRow(0.8f, InsightSeverity.Danger)]
    public void EruptiveSlope_SteepChute_GivesTheCard(float attach, InsightSeverity severity)
    {
        // Arrange
        // Act
        Insight e = Of(Chute(1, attach), InsightKind.EruptiveSlope)[0];

        // Assert
        Assert.AreEqual(severity, e.Severity);
        if (attach == 0) StringAssert.Contains(e.Body, "Eruptive regime: model indicative only.");
    }

    /// What:  no eruptive card on an open slope with no trench.
    /// Why:   every steep slope is called eruptive.
    /// ELI18: With no trench, there is no eruptive card.
    [TestMethod]
    [TestCategory("Explain")]
    public void EruptiveSlope_OpenSlope_GivesNoCard()
    {
        // Arrange
        // Act
        List<Insight> all = Chute(0, 0);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.EruptiveSlope));
    }

    static List<Insight> Crest(double kmh)
    {
        TestWorld w = World((_, y) => 400 + 300 * Math.Exp(-y * y / (2 * 500 * 500)));
        w.SetWind(kmh / 3.6, 180);
        w.IgniteLine(-500, -140, 500, -140, 0, new Paint { Ros = 0.05 });
        return Cards(w);
    }

    /// What:  a cross-ridge wind of 20 km/h with the front near the crest.
    /// Why:   the crest warning is lost.
    /// ELI18: At the top of a ridge, the wind can throw the fire over.
    [TestMethod]
    [TestCategory("Explain")]
    public void RidgeCrest_CrossWindNearTheCrest_IsAWatch()
    {
        // Arrange
        // Act
        Insight r = Of(Crest(20), InsightKind.RidgeCrest)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, r.Severity);
        StringAssert.Contains(r.Body, "about 20 km/h on the ridge");
    }

    /// What:  no crest card in a light wind.
    /// Why:   the card fires on calm days.
    /// ELI18: A light wind gives no ridge card.
    [TestMethod]
    [TestCategory("Explain")]
    public void RidgeCrest_LightWind_GivesNoCard()
    {
        // Arrange
        // Act
        List<Insight> all = Crest(8);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.RidgeCrest));
    }

    /// What:  a separation zone ahead of the front is info, on burning cells a watch.
    /// Why:   the eddy behind a crest is not announced.
    /// ELI18: Behind a ridge the air can turn back.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(false, InsightSeverity.Info)]
    [DataRow(true, InsightSeverity.Watch)]
    public void LeeSlopeEddy_SeparationNearTheFire_GivesTheCard(bool onTheFire, InsightSeverity severity)
    {
        // Arrange
        TestWorld w = Neutral();
        w.ForEach((k, x, y) =>
        {
            bool here = onTheFire ? double.Hypot(x, y) < 160 && double.Hypot(x, y) > 80 : x > 250 && x < 450 && Math.Abs(y) < 150;
            if (here) w.View.Aux.Sep[k] = 0.7f;
        });

        // Act
        Insight a = Of(Cards(w), InsightKind.LeeSlopeEddy)[0];

        // Assert
        Assert.AreEqual(severity, a.Severity);
        Assert.AreEqual(InsightConfidence.SubGrid, a.Confidence);
        StringAssert.Contains(a.Body, "The model can't see this precisely.");
    }

    /// What:  an active lateral-spread zone is a danger card with its speed.
    /// Why:   sideways spread on a lee slope is missed.
    /// ELI18: A fire can spread sideways along a slope behind a ridge.
    [TestMethod]
    [TestCategory("Explain")]
    public void VorticityLateralSpread_ActiveZone_IsADanger()
    {
        // Arrange
        TestWorld w = Neutral();
        w.ForEach((k, x, y) =>
        {
            if (double.Hypot(x, y) >= 160) return;
            w.View.Aux.Vls[k] = 0.85f;
            w.View.Aux.VlsActive[k] = 1;
        });

        // Act
        Insight a = Of(Cards(w), InsightKind.VorticityLateralSpread)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Danger, a.Severity);
        StringAssert.Matches(a.Body, new Regex(@"about \d(\.\d)? km/h in 10–15 min surges"));
    }

    /// What:  lateral-spread ground downwind of the head is a watch pre-warning.
    /// Why:   no warning comes before the fire reaches that ground.
    /// ELI18: The program warns before the fire gets to such a slope.
    [TestMethod]
    [TestCategory("Explain")]
    public void VorticityLateralSpread_TerrainAhead_IsAPreWarning()
    {
        // Arrange
        TestWorld p = Neutral();
        p.SetWind(25 / 3.6, 270);
        p.ForEach((k, x, y) =>
        {
            if (x > 500 && x < 800 && Math.Abs(y) < 200) p.View.Aux.Vls[k] = 0.7f;
        });

        // Act
        Insight pre = Of(Cards(p), InsightKind.VorticityLateralSpread)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, pre.Severity);
        StringAssert.Contains(pre.Title, "Lee slope ahead");
    }

    static List<Insight> Saddle(double spreadTo)
    {
        TestWorld w = World((x, y) => 400 + 300 * Math.Exp(-y * y / (2 * 400 * 400)) * (0.6 + 0.4 * (x * x / 1e6) * Math.Exp(1 - x * x / 1e6)));
        w.SetWind(20 / 3.6, 180);
        foreach (int k in w.Cells((_, x, y) => Math.Abs(x) <= 30 && Math.Abs(y) <= 30)) w.Features.Saddle[k] = 1;
        w.IgniteLine(-300, -700, 300, -700, spreadTo, new Paint { Ros = 0.1 });
        return Cards(w);
    }

    /// What:  a saddle within 1 km ahead of the head with wind is a watch card.
    /// Why:   the funnel through a gap in a ridge is missed.
    /// ELI18: A low point in a ridge can pull the fire through.
    [TestMethod]
    [TestCategory("Explain")]
    public void SaddleChannelling_SaddleAhead_IsAWatch()
    {
        // Arrange
        // Act
        Insight s = Of(Saddle(0), InsightKind.SaddleChannelling)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, s.Severity);
        StringAssert.Contains(s.Body, "saddle");
    }

    /// What:  no saddle card when the fire runs away from the saddle.
    /// Why:   the card fires for a saddle behind the fire.
    /// ELI18: A saddle behind the fire gives no card.
    [TestMethod]
    [TestCategory("Explain")]
    public void SaddleChannelling_FireRunningAway_GivesNoCard()
    {
        // Arrange
        // Act
        List<Insight> all = Saddle(180);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.SaddleChannelling));
    }

    static TestWorld Valley(bool floorWind)
    {
        var w = new TestWorld(new WorldOptions { Elevation = (x, _) => 500 + 0.0003 * x * x });
        w.SetWind(5, 270);
        var (u, v) = Units.WindToUV(3, 0);
        if (floorWind)
            w.ForEach((k, x, _) =>
            {
                if (Math.Abs(x) >= 250) return;
                w.View.WindU[k] = (float)u;
                w.View.WindV[k] = (float)v;
            });
        w.IgniteDisc(600, 0, 120);
        return w;
    }

    /// What:  a valley-floor wind across the ridge-top wind near the fire.
    /// Why:   the reader expects the wrong wind in the valley.
    /// ELI18: The wind in a valley can differ from the wind on the ridge.
    [TestMethod]
    [TestCategory("Explain")]
    public void ValleyChannelling_FloorWindAcross_NamesBothWinds()
    {
        // Arrange
        TestWorld w = Valley(true);

        // Act
        Insight c = Of(Cards(w), InsightKind.ValleyChannelling)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, c.Severity);
        StringAssert.Contains(c.Body, "valley-floor wind is from the north");
        StringAssert.Contains(c.Body, "ridge-top wind is from the west");
    }

    /// What:  no valley card when the two winds agree.
    /// Why:   every valley gives a card.
    /// ELI18: With the same wind, there is no valley card.
    [TestMethod]
    [TestCategory("Explain")]
    public void ValleyChannelling_SameWind_GivesNoCard()
    {
        // Arrange
        TestWorld w = Valley(false);

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.ValleyChannelling));
    }

    static TestWorld SpeedUpRidge() => World((_, y) => 400 + 300 * Math.Exp(-y * y / (2 * 500 * 500)));

    /// What:  the fast tier computes the speed-up on a crest near the front.
    /// Why:   the faster wind on a crest is not said.
    /// ELI18: The wind is stronger on top of a ridge.
    [TestMethod]
    [TestCategory("Explain")]
    public void RidgeSpeedUp_FastTier_GivesTheShare()
    {
        // Arrange
        TestWorld w = SpeedUpRidge();
        w.SetWind(15 / 3.6, 180);
        w.IgniteLine(-500, -800, 500, -800, 0, new Paint { Ros = 0.05 });

        // Act
        Insight a = Of(Cards(w), InsightKind.RidgeSpeedUp)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, a.Severity);
        StringAssert.Matches(a.Body, new Regex(@"about \+\d+ %"));
    }

    /// What:  the standard tier reads the speed-up from the wind field.
    /// Why:   the card disagrees with the wind on the map.
    /// ELI18: With the better wind model, the program reads the wind it shows.
    [TestMethod]
    [TestCategory("Explain")]
    public void RidgeSpeedUp_StandardTier_ReadsTheField()
    {
        // Arrange
        TestWorld s = SpeedUpRidge();
        s.View.Tier = QualityTier.Standard;
        s.SetWind(15 / 3.6, 180);
        var (u, v) = Units.WindToUV(1.4 * (15 / 3.6), 180);
        s.ForEach((k, _, y) =>
        {
            if (Math.Abs(y) >= 200) return;
            s.View.WindBgU[k] = (float)u;
            s.View.WindBgV[k] = (float)v;
        });
        s.IgniteLine(-500, -800, 500, -800, 0, new Paint { Ros = 0.05 });

        // Act
        Insight b = Of(Cards(s), InsightKind.RidgeSpeedUp)[0];

        // Assert
        StringAssert.Contains(b.Body, "+40 %");
    }

    /// What:  no speed-up card on flat ground in the standard tier.
    /// Why:   flat ground gives a ridge card.
    /// ELI18: With no ridge, there is no ridge card.
    [TestMethod]
    [TestCategory("Explain")]
    public void RidgeSpeedUp_FlatGround_GivesNoCard()
    {
        // Arrange
        var flat = new TestWorld();
        flat.View.Tier = QualityTier.Standard;
        flat.IgniteDisc(0, 0, 150);

        // Act
        List<Insight> all = Cards(flat);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.RidgeSpeedUp));
    }

    // ── fire and ember cards ─────────────────────────────────────────────────────────────────────────────────────

    static SpotFire Spot(int id, double x, double y, double time, double distance) => new() { Id = id, X = x, Y = y, Time = time, Distance = distance, Travel = distance + 100 };

    /// What:  embers that can ignite 500 m or more ahead give the spotting card.
    /// Why:   the danger of new fires ahead is not said.
    /// ELI18: Flying embers can start fires far ahead.
    [TestMethod]
    [TestCategory("Explain")]
    public void Spotting_IgnitableLandingsFarAhead_IsAWatch()
    {
        // Arrange
        TestWorld w = Neutral();
        w.View.EmberStats.MaxIgnitableDistance10min = 1200;

        // Act
        Insight s = Of(Cards(w), InsightKind.Spotting)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, s.Severity);
        StringAssert.Contains(s.Body, "1.2 km ahead");
    }

    /// What:  when the fire has stopped, the card on flying embers keeps the measured distance and drops the operational estimate.
    /// Why:   the estimate would come from the last speed, or say "0 km" beside embers that land far ahead.
    /// ELI18: The estimate needs the speed of the fire. The fire has no speed now, so the card does not give the estimate.
    [TestMethod]
    [TestCategory("Explain")]
    public void Spotting_FireThatHasStopped_GivesNoOperationalEstimate()
    {
        // Arrange
        TestWorld w = Neutral();
        w.View.EmberStats.MaxIgnitableDistance10min = 1200;
        w.View.HeadOnceNothingBurns = () => (-1, 0);
        Quench(w.View);

        // Act
        Insight s = Of(Cards(w), InsightKind.Spotting)[0];

        // Assert
        Assert.AreEqual("Burning bark is being carried 1.2 km ahead. In south-east Australia most spot fires land within about 5 km. | Furthest ember that can light",
            $"{s.Body} | {string.Join(", ", s.Factors.Select(f => f.Label))}");
    }

    /// What:  stringybark in a strong wind gives the bark variant.
    /// Why:   the worst ember source is not named.
    /// ELI18: Stringy bark throws many embers.
    [TestMethod]
    [TestCategory("Explain")]
    public void Spotting_StringybarkInWind_NamesTheBark()
    {
        // Arrange
        TestWorld b = Neutral(new WorldOptions { Moisture = 6 });
        b.SetWind(35 / 3.6, 270);
        Array.Fill(b.Fuel.BarkHazard, 3.5f);

        // Act
        Insight s = Of(Cards(b), InsightKind.Spotting)[0];

        // Assert
        StringAssert.Contains(s.Body, "Stringybark");
    }

    /// What:  no stringybark card when no cell burns, also when the edge can still go on. The rule of the TypeScript shows one here.
    /// Why:   the card says that bark "is shedding burning strips" where there is no flame.
    /// ELI18: No tree burns now. The program must not say that burning bark comes from the trees.
    [TestMethod]
    [TestCategory("Explain")]
    public void Spotting_StringybarkWhereNothingBurns_GivesNoCard()
    {
        // Arrange
        int cell = Neutral().View.Aux.Front[0];
        bool shownBefore = Has(StringybarkWithNoFlame(null), InsightKind.Spotting);

        // Act
        bool shownNow = Has(StringybarkWithNoFlame(() => (cell, 0.02)), InsightKind.Spotting);

        // Assert
        Assert.AreEqual((true, false), (shownBefore, shownNow));
    }

    static List<Insight> StringybarkWithNoFlame(Func<(int Cell, double Ros)>? now)
    {
        TestWorld b = Neutral(new WorldOptions { Moisture = 6 });
        b.SetWind(35 / 3.6, 270);
        Array.Fill(b.Fuel.BarkHazard, 3.5f);
        b.View.HeadOnceNothingBurns = now;
        Quench(b.View);
        return Cards(b);
    }

    /// What:  a spot fire at 600 m is info, at 1 km or more a watch, with where it came from.
    /// Why:   a new fire behind the lines is not reported.
    /// ELI18: When an ember starts a new fire, the program says where it came from.
    [TestMethod]
    [TestCategory("Explain")]
    public void SpotFire_NewIgnitions_AreReportedWithTheirOrigin()
    {
        // Arrange
        TestWorld w = Neutral();
        SpotFire first = Spot(1, 900, 0, 100, 600);
        (first.FlightTime, first.MaxHeightAGL, first.LandingMoisture, first.EmberClass, first.SourceX, first.SourceY) = (40, 120, 7, EmberClass.Ribbon, 150, 0);

        // Act
        List<Insight> s = Of(Cards(w, 3, c =>
        {
            if (c == 1) w.View.SpotFires.Add(first);
            if (c == 2) w.View.SpotFires.Add(Spot(2, 0, 1600, 160, 1400));
        }), InsightKind.SpotFire);

        // Assert
        CollectionAssert.AreEqual(new[] { InsightSeverity.Info, InsightSeverity.Watch }, s.Select(i => i.Severity).ToArray());
        StringAssert.Contains(s[0].Body, "An ember from a burning ribbon of bark");
        StringAssert.Contains(s[0].Body, "(40 s, up to 120 m high) and landed on 7 % litter");
    }

    /// What:  no card for a spot next to the front.
    /// Why:   every short hop is a warning.
    /// ELI18: An ember that lands next to the fire is not a new danger.
    [TestMethod]
    [TestCategory("Explain")]
    public void SpotFire_NextToTheFront_GivesNoCard()
    {
        // Arrange
        TestWorld n = Neutral();

        // Act
        List<Insight> all = Cards(n, 3, c =>
        {
            if (c == 1) n.View.SpotFires.Add(Spot(1, 180, 0, 100, 40));
        });

        // Assert
        Assert.IsFalse(Has(all, InsightKind.SpotFire));
    }

    static List<Insight> ManySpots(int count)
    {
        TestWorld w = Neutral();
        for (int a = 0; a < count; a++) w.View.SpotFires.Add(Spot(a + 1, 800 + 50 * a, 300, 30 + a, 500));
        return Cards(w);
    }

    /// What:  12 spot fires close together within 30 minutes are a mass-spotting danger.
    /// Why:   an ember storm is reported as single fires.
    /// ELI18: Many new fires at once are a great danger.
    [TestMethod]
    [TestCategory("Explain")]
    public void MassSpotting_TwelveIgnitions_IsADanger()
    {
        // Arrange
        // Act
        Insight m = Of(ManySpots(12), InsightKind.MassSpotting)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Danger, m.Severity);
    }

    /// What:  6 spot fires give no mass-spotting card.
    /// Why:   a few spot fires are called a storm.
    /// ELI18: A few new fires are not a storm.
    [TestMethod]
    [TestCategory("Explain")]
    public void MassSpotting_SixIgnitions_GivesNoCard()
    {
        // Arrange
        // Act
        List<Insight> all = ManySpots(6);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.MassSpotting));
    }

    /// What:  two lines closing at 30° are a junction danger of about ×3.9.
    /// Why:   the sudden speed of merging fires is missed.
    /// ELI18: Two fires that meet can race.
    [TestMethod]
    [TestCategory("Explain")]
    public void JunctionZone_ClosingLines_IsADanger()
    {
        // Arrange
        var w = new TestWorld();
        double ax = 900 * Math.Sin(15 * Math.PI / 180), ay = 900 * Math.Cos(15 * Math.PI / 180);
        w.IgniteLine(0, -600, ax, -600 + ay, 285, new Paint { Behind = 90 });
        w.IgniteLine(0, -600, -ax, -600 + ay, 75, new Paint { Behind = 90 });

        // Act
        Insight j = Of(Cards(w), InsightKind.JunctionZone)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Danger, j.Severity);
        StringAssert.Matches(j.Body, new Regex(@"×(3\.\d|4\.\d)"));
    }

    /// What:  no junction card for parallel fronts far apart.
    /// Why:   any two fronts are a junction.
    /// ELI18: Fires far apart do not meet.
    [TestMethod]
    [TestCategory("Explain")]
    public void JunctionZone_DistantParallelFronts_GivesNoCard()
    {
        // Arrange
        var n = new TestWorld();
        n.IgniteLine(-1500, -1000, -1500, 1000, 270);
        n.IgniteLine(1500, -1000, 1500, 1000, 90);

        // Act
        List<Insight> all = Cards(n);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.JunctionZone));
    }

    /// What:  the plume card needs a large convective number on the head for 5 cycles.
    /// Why:   a passing gust is called a plume-driven fire.
    /// ELI18: A fire can make its own weather. The program waits five minutes to say it.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(4, false)]
    [DataRow(6, true)]
    public void PlumeDominated_LargeNcOnTheHead_NeedsFiveCycles(int cycles, bool shown)
    {
        // Arrange
        var w = new TestWorld();
        w.IgniteDisc(0, 0, 400);
        for (int k = 0; k < w.N; k++)
            if (w.View.Aux.Direction[k] >= 0.8) w.View.Aux.Nc[k] = 15;

        // Act
        List<Insight> p = Of(Cards(w, cycles), InsightKind.PlumeDominated);

        // Assert
        Assert.AreEqual(shown, p.Count > 0);
        if (shown) Assert.AreEqual(InsightSeverity.Watch, p[0].Severity);
    }

    /// What:  fire-made wind of 1 m/s or more on the front fires the card; a weak one does not.
    /// Why:   the fire's own wind is missed, or a small one raises a card.
    /// ELI18: A big fire pulls air towards itself.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(2.5f, 1.0, true)]
    [DataRow(1.2f, 1.0, true)]
    [DataRow(0.8f, 1.0, false)]
    [DataRow(2.5f, 0.0, false)]
    public void FireInducedWind_StrengthAndCoupling_DecideTheCard(float wind, double coupling, bool shown)
    {
        // Arrange
        TestWorld w = Neutral();
        Array.Fill(w.View.FireIndU, wind);
        w.View.Coupling = coupling;

        // Act
        List<Insight> all = Cards(w, 6);

        // Assert
        Assert.AreEqual(shown, Has(all, InsightKind.FireInducedWind));
    }

    /// What:  front cells that arrived within the last minute are not counted.
    /// Why:   a value from before the fire arrived raises the card.
    /// ELI18: A cell that just caught fire is not proof yet.
    [TestMethod]
    [TestCategory("Explain")]
    public void FireInducedWind_JustArrivedCells_AreSkipped()
    {
        // Arrange
        TestWorld w = Neutral();
        Array.Fill(w.View.FireIndU, 2.5f);
        int[] front = Enumerable.Range(0, w.N).Where(k => w.View.Fire.ArrivalTime[k] < float.PositiveInfinity).ToArray();

        // Act
        List<Insight> all = Cards(w, 6, c =>
        {
            foreach (int k in front) w.View.Fire.ArrivalTime[k] = 60 + 60 * c - 5;
        });

        // Assert
        Assert.IsFalse(Has(all, InsightKind.FireInducedWind));
    }

    /// What:  a very intense front, or flames above the canopy share, is a crown-fire danger.
    /// Why:   a fire in the tree tops is not announced.
    /// ELI18: A very strong fire can burn through the tree tops.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(12000.0, 20.0)]
    [DataRow(5000.0, 15.0)]
    public void CrownFire_IntenseFront_IsADanger(double intensity, double flame)
    {
        // Arrange
        var w = new TestWorld();
        w.IgniteDisc(0, 0, 150, new Paint { Intensity = intensity, FlameHeight = flame });

        // Act
        Insight c = Of(Cards(w), InsightKind.CrownFire)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Danger, c.Severity);
        if (intensity > 10000) StringAssert.Contains(c.Body, "12000 kW/m");
    }

    /// What:  fire in very heavy litter with tall flames is a watch with the refuge distance.
    /// Why:   the clear distance needed is not said.
    /// ELI18: Thick dead leaves make tall flames. The program says how much clear ground you need.
    [TestMethod]
    [TestCategory("Explain")]
    public void HeavyFuel_TallFlames_GivesTheRefugeDistance()
    {
        // Arrange
        var w = new TestWorld();
        Array.Fill(w.Fuel.SurfaceHazard, 3.8f);
        w.IgniteDisc(0, 0, 150, new Paint { FlameHeight = 12 });

        // Act
        Insight h = Of(Cards(w), InsightKind.HeavyFuel)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, h.Severity);
        StringAssert.Contains(h.Safety, "about 48 m");
    }

    /// What:  a head within 500 m of a 2-year-old burn.
    /// Why:   the slower ground of a recent burn is not said.
    /// ELI18: Ground that burned not long ago has less fuel.
    [TestMethod]
    [TestCategory("Explain")]
    public void RecentBurn_HeadNearAYoungBurn_SaysItsAge()
    {
        // Arrange
        TestWorld w = Neutral();
        Array.Fill(w.Fuel.TimeSinceFire, float.NaN);
        w.ForEach((k, x, y) =>
        {
            if (!(x > 400 && x < 900 && Math.Abs(y) < 300)) return;
            w.Fuel.TimeSinceFire[k] = 2;
            w.Fuel.SurfaceLoad[k] = 6;
        });

        // Act
        Insight r = Of(Cards(w), InsightKind.RecentBurn)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, r.Severity);
        StringAssert.Contains(r.Body, "It burned 2 years ago");
    }

    /// What:  a fuel break reached between two cycles gives its chance of being crossed.
    /// Why:   a breach is not reported.
    /// ELI18: The fire reached a gap in the fuel. The program says the chance that it crosses.
    [TestMethod]
    [TestCategory("Explain")]
    public void FuelBreakBreached_BreakReached_GivesTheChance()
    {
        // Arrange
        TestWorld w = Neutral();
        w.Fuel.BreakWidth = new float[w.N];
        List<int> brk = w.Cells((_, x, y) => Math.Abs(x - 300) <= 15 && Math.Abs(y) < 300);
        foreach (int k in brk) w.Fuel.BreakWidth[k] = 5;

        // Act
        Insight b = Of(Cards(w, 3, c =>
        {
            if (c != 1) return;
            foreach (int k in brk)
            {
                w.View.Fire.ArrivalTime[k] = 100;
                w.View.Fire.BurnState[k] = (byte)BurnState.Burning;
                w.View.Fire.Intensity[k] = 3000;
            }
        }), InsightKind.FuelBreakBreached)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, b.Severity);
        StringAssert.Matches(b.Body, new Regex(@"A 5 m break at 3000 kW/m has about a \d+ % chance"));
    }

    /// What:  an ember that flies over a strip without fuel is a breach.
    /// Why:   a crossed break is believed to hold.
    /// ELI18: An ember flew over the gap.
    [TestMethod]
    [TestCategory("Explain")]
    public void FuelBreakBreached_SpotAcrossTheStrip_SaysThatAnEmberFlew()
    {
        // Arrange
        TestWorld s = Neutral();
        foreach (int k in s.Cells((_, x, _) => Math.Abs(x - 500) <= 20))
        {
            s.Fuel.Type[k] = (byte)FuelType.NonFuel;
            s.View.Fire.BurnState[k] = (byte)BurnState.NonFlammable;
        }

        // Act
        Insight b = Of(Cards(s, 3, c =>
        {
            if (c != 1) return;
            s.View.SpotFires.Add(new SpotFire { Id = 1, X = 800, Y = 0, Time = 100, Distance = 650, Travel = 650, SourceX = 150, SourceY = 0 });
        }), InsightKind.FuelBreakBreached)[0];

        // Assert
        StringAssert.Contains(b.Body, "An ember flew across");
    }

    /// What:  a burning item that rolled below the front in the last 10 minutes.
    /// Why:   fire starting below from rolling material is missed.
    /// ELI18: Burning logs can roll downhill and start a fire below.
    [TestMethod]
    [TestCategory("Explain")]
    public void RollingDebris_ItemStoppedBelowTheFront_IsAWatch()
    {
        // Arrange
        TestWorld w = World((_, y) => 600 + Tan(28) * y);
        w.IgniteDisc(0, 400, 150);
        w.View.Aux.Debris = [new DebrisPath { Path = [0, 300, 0, 200, 0, 50], T = 30 }];

        // Act
        Insight d = Of(Cards(w), InsightKind.RollingDebris)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, d.Severity);
        StringAssert.Contains(d.Body, "rolling down this 28° slope");
    }

    // ── weather and diurnal cards ────────────────────────────────────────────────────────────────────────────────

    static void Swing(TestWorld w, double minutes)
    {
        double tc = w.StartMs + minutes * 60e3;
        foreach (WeatherHour h in w.View.Series.Hours)
        {
            if (h.Time < tc) continue;
            h.WindDir10 = 225;
            h.WindSpeed10 = 40 / 3.6;
        }
    }

    static TestWorld Windy() => Neutral(new WorldOptions { WindSpeed = 30 / 3.6, WindDir = 315 });

    /// What:  a wind change in 45 minutes gives the wind-change card and the dead-man zone with its layer.
    /// Why:   the most dangerous event of a fire day is not announced.
    /// ELI18: Before the wind turns, the program warns and shows the dangerous area.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_SwingAhead_GivesTheCardTheZoneAndTheLayer()
    {
        // Arrange
        TestWorld w = Windy();
        Swing(w, 45);

        // Act
        var (all, eng) = Run(w);

        // Assert
        Insight c = Of(all, InsightKind.WindChange)[0];
        Assert.AreEqual(InsightSeverity.Danger, c.Severity);
        Assert.AreEqual("wind-change:domain", c.Key);
        StringAssert.Matches(c.Body, new Regex(@"When the wind swings to the south-west at about .*, this \d\.\d km flank becomes the front"));
        Assert.AreEqual(InsightSeverity.Danger, First(all, InsightKind.DeadManZone));
        Assert.IsTrue(eng.Layers()["dmz"].Max() > 0.5);
    }

    /// What:  with no change in the series, neither card appears.
    /// Why:   a steady wind raises change warnings.
    /// ELI18: A steady wind gives no change card.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_SteadyWind_GivesNoCard()
    {
        // Arrange
        TestWorld n = Windy();

        // Act
        List<Insight> all = Cards(n);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.WindChange) || Has(all, InsightKind.DeadManZone));
    }

    /// What:  a user's direction change that has started replaces a later forecast swing; one that starts after it does not.
    /// Why:   a warning is given for a wind change that will not happen, or lost for one that will.
    /// ELI18: When you turn the wind, the old forecast after that time does not count.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(10, false)]
    [DataRow(90, true)]
    public void WindChange_UserOverride_ReplacesOnlyLaterForecastChanges(int overrideMin, bool kept)
    {
        // Arrange
        TestWorld w = Windy();
        Swing(w, 45);
        w.View.WindOverrideFromMs = w.StartMs + overrideMin * 60e3;

        // Act
        var (all, eng) = Run(w);

        // Assert
        Assert.AreEqual(kept, Has(all, InsightKind.WindChange));
        Assert.AreEqual(kept, Has(all, InsightKind.DeadManZone));
        Assert.AreEqual(kept, eng.Layers().ContainsKey("dmz"));
    }

    const double Min = 60e3;

    static SimWindChange Change(string id, double time, double toDir, double kmh, double fromDir = 315) =>
        new() { Id = id, Time = time, FromDir = fromDir, ToDir = toDir, PreSpeed = 30 / 3.6, PostSpeed = kmh / 3.6 };

    /// <summary>A fire in a 315° wind of 30 km/h; the user's change starts inMin minutes after the start.</summary>
    static TestWorld Own(double toDir, double kmh, double inMin = 30, string id = "w1")
    {
        TestWorld w = Windy();
        double time = w.StartMs + inMin * Min;
        w.View.WindOverrideFromMs = time;
        w.View.WindUserChanges = [Change(id, time, toDir, kmh)];
        return w;
    }

    [GeneratedRegex(@"^You set the wind to swing from the north-west to the south-west, starting at about \d+:\d\d [ap]m \(in about 2\d min\)\. It takes 15 minutes to turn\. When it has, this \d\.\d km flank")]
    private static partial Regex OwnBody();

    /// What:  the user's change gives its own watch cards, with their keys and words, and a zone layer.
    /// Why:   the user's own change gives no warning.
    /// ELI18: Your wind change has its own card and its own danger area.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_OfTheUser_HasItsOwnCardsAndLayer()
    {
        // Arrange
        TestWorld w = Own(225, 30);

        // Act
        var (all, eng) = Run(w);

        // Assert
        Insight c = Of(all, InsightKind.WindChange).Single();
        Assert.AreEqual($"Watch wind-change:user:w1 Your wind change: this flank becomes the head", $"{c.Severity} {c.Key} {c.Title}");
        StringAssert.Matches(c.Body, OwnBody());
        CollectionAssert.Contains(c.Factors.Select(f => f.Label).ToArray(), "Exposed flank");
        Insight d = Of(all, InsightKind.DeadManZone).Single();
        Assert.AreEqual("Watch dead-man-zone:user:w1", $"{d.Severity} {d.Key}");
        StringAssert.Contains(d.Body, "The change you set, to the south-west, starts in about");
        StringAssert.Contains(d.Body, "the slow turn means the first minutes reach less than this");
        Assert.IsTrue(eng.Layers()["dmz"].Max() > 0.5);
    }

    /// What:  the user's change needs a turn of 45° and 15 km/h, as a forecast change does.
    /// Why:   a small change raises the card.
    /// ELI18: Only a large turn with enough wind counts.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(270.0, 20.0, true)]
    [DataRow(271.0, 20.0, false)]
    [DataRow(225.0, 15.1, true)]
    [DataRow(225.0, 14.9, false)]
    public void WindChange_OfTheUser_NeedsTheForecastThresholds(double toDir, double kmh, bool counts)
    {
        // Arrange
        TestWorld w = Own(toDir, kmh);

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.AreEqual(counts, Has(all, InsightKind.WindChange));
        if (!counts) Assert.IsFalse(Has(all, InsightKind.DeadManZone));
    }

    /// What:  a forecast swing before the user's change keeps its own danger card beside the user's watch card.
    /// Why:   the user's change hides a real earlier change.
    /// ELI18: A wind change that comes before yours is still said.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_ForecastSwingBeforeTheUsers_KeepsBoth()
    {
        // Arrange
        TestWorld w = Own(225, 30, 90);
        Swing(w, 45);

        // Act
        List<Insight> wc = Of(Cards(w), InsightKind.WindChange);

        // Assert
        CollectionAssert.AreEqual(new[] { "wind-change:domain Danger", "wind-change:user:w1 Watch" }, wc.Select(i => $"{i.Key} {i.Severity}").Order(StringComparer.Ordinal).ToArray());
    }

    /// What:  a forecast swing after the user's change is replaced by it.
    /// Why:   two cards for one future.
    /// ELI18: Your change replaces the later forecast.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_ForecastSwingAfterTheUsers_IsReplaced()
    {
        // Arrange
        TestWorld early = Own(225, 30, 10);
        Swing(early, 45);

        // Act
        List<Insight> wc = Of(Cards(early), InsightKind.WindChange);

        // Assert
        CollectionAssert.AreEqual(new[] { "wind-change:user:w1" }, wc.Select(i => i.Key).ToArray());
    }

    /// What:  a change that is starting has its card but no zone.
    /// Why:   a zone is drawn for a turn that is already happening.
    /// ELI18: A change that starts now has no future area.
    [TestMethod]
    [TestCategory("Explain")]
    public void DeadManZone_ChangeStartingNow_IsNotMade()
    {
        // Arrange
        TestWorld w = Own(225, 30, 1);

        // Act
        var (all, eng) = Run(w, 1);

        // Assert
        Assert.AreEqual(1, Of(all, InsightKind.WindChange).Count);
        Assert.AreEqual(0, Of(all, InsightKind.DeadManZone).Count);
        Assert.IsFalse(eng.Layers().ContainsKey("dmz"));
    }

    /// What:  the zone layer goes when the change starts.
    /// Why:   an old zone stays on the map.
    /// ELI18: When the wind starts to turn, the area goes away.
    [TestMethod]
    [TestCategory("Explain")]
    public void DeadManZone_AtTheStartOfTheChange_LosesItsLayer()
    {
        // Arrange
        TestWorld w = Own(225, 30, 3);
        var (all, eng) = Run(w, 2);
        bool before = eng.Layers().ContainsKey("dmz");

        // Act
        w.SetTime(180);
        eng.Update(w.View);

        // Assert
        Assert.AreEqual(1, Of(all, InsightKind.DeadManZone).Count);
        Assert.IsTrue(before);
        Assert.IsFalse(eng.Layers().ContainsKey("dmz"));
    }

    static TestWorld TwoChanges()
    {
        TestWorld w = Own(225, 30, 30, "a");
        w.View.WindUserChanges = [.. w.View.WindUserChanges!, Change("b", w.StartMs + 50 * Min, 315, 30, 225)];
        return w;
    }

    /// What:  each change has its own card, and the zone is for the first one ahead.
    /// Why:   a second change is hidden.
    /// ELI18: Two changes give two cards. The area is for the next one.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_TwoOfTheUser_GivesTwoCardsAndOneZone()
    {
        // Arrange
        TestWorld w = TwoChanges();

        // Act
        List<Insight> all = Cards(w);

        // Assert
        CollectionAssert.AreEqual(new[] { "wind-change:user:a", "wind-change:user:b" }, Of(all, InsightKind.WindChange).Select(i => i.Key).Order(StringComparer.Ordinal).ToArray());
        CollectionAssert.AreEqual(new[] { "dead-man-zone:user:a" }, Of(all, InsightKind.DeadManZone).Select(i => i.Key).ToArray());
    }

    /// What:  once the first change has started, the zone is for the second.
    /// Why:   the zone stays on a change that is over.
    /// ELI18: After the first turn, the area is for the second turn.
    [TestMethod]
    [TestCategory("Explain")]
    public void DeadManZone_FirstChangeStarted_IsForTheSecond()
    {
        // Arrange
        TestWorld w = TwoChanges();

        // Act
        List<Insight> late = Run(w, 2, t0: 31 * 60).All;

        // Assert
        CollectionAssert.AreEqual(new[] { "dead-man-zone:user:b" }, Of(late, InsightKind.DeadManZone).Select(i => i.Key).ToArray());
    }

    /// What:  with no change of the user's, the forecast cards are as before.
    /// Why:   the user-change feature alters forecast cards.
    /// ELI18: With no change of yours, the forecast speaks alone.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_NoUserChange_KeepsTheForecastCards()
    {
        // Arrange
        TestWorld w = Windy();
        Swing(w, 45);

        // Act
        List<Insight> all = Cards(w);

        // Assert
        CollectionAssert.AreEqual(new[] { "wind-change:domain Danger" }, Of(all, InsightKind.WindChange).Select(i => $"{i.Key} {i.Severity}").ToArray());
        CollectionAssert.AreEqual(new[] { "dead-man-zone:domain Danger" }, Of(all, InsightKind.DeadManZone).Select(i => $"{i.Key} {i.Severity}").ToArray());
    }

    /// What:  the card comes an hour or more before the change, with the exposed flank within 20 %, on that flank.
    /// Why:   the warning comes too late or points at the wrong side (V12).
    /// ELI18: The program warns early and shows which side of the fire is in danger.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindChange_TwoAndAHalfHoursAhead_WarnsEarlyWithTheFlank()
    {
        // Arrange
        const double r0 = 1000;
        var w = new TestWorld(new WorldOptions { WindSpeed = 30 / 3.6, WindDir = 315 });
        w.IgniteDisc(0, 0, r0);
        Swing(w, 150);

        // Act
        Insight c = Of(Cards(w, 2), InsightKind.WindChange)[0];

        // Assert
        Assert.IsTrue(c.Time <= 150 * 60 - 3600);
        double length = double.Parse(Regex.Replace(c.Factors.First(f => f.Label == "Exposed flank").Value, "[^0-9.]", ""), System.Globalization.CultureInfo.InvariantCulture) * 1000;
        Assert.IsTrue(Math.Abs(length - Math.PI / 2 * r0) / (Math.PI / 2 * r0) < 0.2, $"{length}");
        Assert.IsTrue(c.X > 0 && c.Y > 0);
    }

    static List<Insight> Pyro(double cHaines, double t, double rh, double kmh, UpperAirSource source)
    {
        TestWorld w = Neutral(new WorldOptions { Temperature = t, Rh = rh, WindSpeed = kmh / 3.6, DroughtFactor = 10 });
        w.View.AtmosDiag.UpperAirSource = source;
        w.View.AtmosDiag.CHaines = cHaines;
        return Of(Cards(w), InsightKind.PyroconvectionRisk);
    }

    /// What:  the fire-cloud risk: danger or watch by C-Haines and FFDI.
    /// Why:   the risk of a fire-made thunderstorm is missed.
    /// ELI18: With unstable air and a hot day, a fire can make a storm.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(11.0, 38.0, 10.0, 45.0, InsightSeverity.Danger)]
    [DataRow(9.0, 30.0, 25.0, 25.0, InsightSeverity.Watch)]
    public void PyroconvectionRisk_UnstableHotDay_GivesTheSeverity(double ch, double t, double rh, double kmh, InsightSeverity severity)
    {
        // Arrange
        // Act
        List<Insight> p = Pyro(ch, t, rh, kmh, UpperAirSource.Model);

        // Assert
        Assert.AreEqual(severity, p[0].Severity);
    }

    /// What:  no fire-cloud card from made-up upper air.
    /// Why:   made-up data raises a storm warning.
    /// ELI18: With no real air data, there is no storm card.
    [TestMethod]
    [TestCategory("Explain")]
    public void PyroconvectionRisk_SyntheticUpperAir_GivesNoCard()
    {
        // Arrange
        // Act
        List<Insight> p = Pyro(11, 38, 10, 45, UpperAirSource.Synthetic);

        // Assert
        Assert.AreEqual(0, p.Count);
    }

    static TestWorld Sunlit() => World((_, y) => 600 - Tan(15) * y);

    /// What:  a sunlit slope with wind up it by day near the fire.
    /// Why:   the daytime up-slope wind is not said.
    /// ELI18: A sunny slope pulls the air up.
    [TestMethod]
    [TestCategory("Explain")]
    public void AnabaticWind_SunlitSlope_GivesTheSpeed()
    {
        // Arrange
        TestWorld w = Sunlit();
        w.SetWind(0.5, 90);
        var (u, v) = Units.WindToUV(2.0, 0);
        Array.Fill(w.View.WindU, (float)(u + w.View.WindBgU[0]));
        Array.Fill(w.View.WindV, (float)(v + w.View.WindBgV[0]));
        Array.Fill(w.View.SurfaceHeatFlux, 300f);
        w.IgniteDisc(0, 0, 150);

        // Act
        Insight a = Of(Cards(w), InsightKind.AnabaticWind)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, a.Severity);
        StringAssert.Contains(a.Body, "about 7 km/h");
    }

    /// What:  no up-slope wind card with no thermal wind.
    /// Why:   every sunny slope gives a card.
    /// ELI18: With no wind up the slope, there is no card.
    [TestMethod]
    [TestCategory("Explain")]
    public void AnabaticWind_NoThermalWind_GivesNoCard()
    {
        // Arrange
        TestWorld n = Sunlit();
        n.IgniteDisc(0, 0, 150);

        // Act
        List<Insight> all = Cards(n);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.AnabaticWind));
    }

    static double Utc(int hour) => new DateTimeOffset(2025, 10, 15, hour, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    /// What:  cool air draining at night on a slope near the fire.
    /// Why:   the night wind down the slope is missed.
    /// ELI18: At night, cold air runs down the hills.
    [TestMethod]
    [TestCategory("Explain")]
    public void KatabaticWind_NightOnASlope_SaysThatCoolAirDrains()
    {
        // Arrange
        var w = new TestWorld(new WorldOptions { Elevation = (_, y) => 600 + Tan(10) * y, StartMs = Utc(12) });
        w.SetWind(1.5, 0);
        w.View.Night.Gate = 0.9;
        w.IgniteDisc(0, 0, 150);

        // Act
        Insight k = Of(Cards(w), InsightKind.KatabaticWind)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, k.Severity);
        StringAssert.Contains(k.Body, "Cool air now drains down the slope");
    }

    /// What:  a wind that was up the slope and is down it near sunset is a flip (S17).
    /// Why:   the evening reversal surprises crews below.
    /// ELI18: In the evening the wind on a slope can turn right round.
    [TestMethod]
    [TestCategory("Explain")]
    public void KatabaticWind_EveningReversal_SaysThatItTurned()
    {
        // Arrange
        var s = new TestWorld(new WorldOptions { Elevation = (_, y) => 600 + Tan(10) * y, StartMs = Utc(6) });
        s.SetWind(2, 180);
        s.IgniteDisc(0, 0, 150);

        // Act
        List<Insight> f = Of(Cards(s, 125, c =>
        {
            if (c == 110) s.SetWind(2, 0);
        }), InsightKind.KatabaticWind);

        // Assert
        Assert.IsTrue(f.Any(i => i.Body.Contains("has turned about 180°", StringComparison.Ordinal)));
    }

    static List<Insight> Belt(double dTheta)
    {
        var w = new TestWorld(new WorldOptions { Elevation = (_, y) => 400 + 0.2 * Math.Max(0, y + 2000), StartMs = Utc(14) });
        w.View.Night.DTheta = dTheta;
        w.View.Night.HInv = 150;
        w.IgniteDisc(0, -1250, 150);
        return Cards(w);
    }

    /// What:  burning cells in the warm belt at night over a cold pool.
    /// Why:   the fire that stays active at night is missed.
    /// ELI18: Half-way up a valley, the night stays warm and dry.
    [TestMethod]
    [TestCategory("Explain")]
    public void ThermalBelt_NightOverAColdPool_IsInfo()
    {
        // Arrange
        // Act
        Insight t = Of(Belt(4), InsightKind.ThermalBelt)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, t.Severity);
        StringAssert.Contains(t.Body, "stays warmer and drier all night");
    }

    /// What:  no belt card without a cold pool.
    /// Why:   every night slope gives a card.
    /// ELI18: With no cold air below, there is no warm belt.
    [TestMethod]
    [TestCategory("Explain")]
    public void ThermalBelt_NoColdPool_GivesNoCard()
    {
        // Arrange
        // Act
        List<Insight> all = Belt(1);

        // Assert
        Assert.IsFalse(Has(all, InsightKind.ThermalBelt));
    }

    /// What:  the ridge variant at night in wind.
    /// Why:   the active fire on a ridge at night is missed.
    /// ELI18: A ridge stays windy at night.
    [TestMethod]
    [TestCategory("Explain")]
    public void ThermalBelt_WindyRidgeAtNight_SaysThatRidgesDoNotSleep()
    {
        // Arrange
        var r = new TestWorld(new WorldOptions { Elevation = (_, y) => 400 + 400 * Math.Exp(-y * y / (2 * 600 * 600)), StartMs = Utc(14) });
        r.View.Night.DTheta = 4;
        r.SetWind(20 / 3.6, 270);
        r.IgniteDisc(0, 0, 150);

        // Act
        List<Insight> t = Of(Cards(r), InsightKind.ThermalBelt);

        // Assert
        Assert.IsTrue(t.Any(i => i.Title == "Ridges don't sleep"));
    }

    /// What:  an inversion about to break is a watch, with the note of wet ground.
    /// Why:   the sudden morning change is not announced.
    /// ELI18: The cold air is about to mix. The fire can change fast.
    [TestMethod]
    [TestCategory("Explain")]
    public void InversionBreak_AboutToBreakOnWetGround_IsAWatch()
    {
        // Arrange
        TestWorld w = Neutral();
        double now = w.StartMs + 60e3;
        (w.View.Night.DTheta, w.View.Night.TSunrise, w.View.Night.TBreak, w.View.Night.DThetaAtSunrise) = (4, now - 3 * 3.6e6, now + 30 * 60e3, 5);
        foreach (WeatherHour h in w.View.Series.Hours) h.Precipitation = h.Time > now - 12 * 3.6e6 && h.Time <= now ? 0.5 : 0;

        // Act
        Insight a = Of(Cards(w), InsightKind.InversionBreak)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, a.Severity);
        StringAssert.Contains(a.Body, "about to break");
        StringAssert.Contains(a.Body, "later than usual");
    }

    /// What:  the break itself raises the card.
    /// Why:   the moment of the break passes in silence.
    /// ELI18: When the cold air breaks, the program says it.
    [TestMethod]
    [TestCategory("Explain")]
    public void InversionBreak_WhenItBreaks_GivesACard()
    {
        // Arrange
        TestWorld b = Neutral();
        (b.View.Night.DTheta, b.View.Night.TSunrise, b.View.Night.TBreak) = (4, b.StartMs - 3 * 3.6e6, b.StartMs + 30 * 60e3);

        // Act
        List<Insight> all = Cards(b, 6, c =>
        {
            if (c >= 1) b.View.Night.DTheta = 0.5;
        });

        // Assert
        Assert.IsTrue(Has(all, InsightKind.InversionBreak));
    }

    /// What:  smoke trapped in a valley at night is info.
    /// Why:   thick smoke at night is not explained.
    /// ELI18: At night, smoke can stay in the valley.
    [TestMethod]
    [TestCategory("Explain")]
    public void InversionBreak_NightWithAColdPool_SaysThatSmokeIsTrapped()
    {
        // Arrange
        var s = new TestWorld(new WorldOptions { StartMs = Utc(14) });
        s.IgniteDisc(0, 0, 150);
        (s.View.Night.DTheta, s.View.Night.HInv) = (4, 150);

        // Act
        Insight sm = Of(Cards(s), InsightKind.InversionBreak)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, sm.Severity);
        Assert.AreEqual("Smoke trapped in the valley", sm.Title);
    }

    [GeneratedRegex(@"north(-west|-east)?-facing slope faces the sun; its litter is about 3\.5 points drier")]
    private static partial Regex SunlitSlope();

    /// What:  a fire crossing onto a drier sunny slope.
    /// Why:   the faster ground on the sunny side is not said.
    /// ELI18: The sunny side of a hill is drier.
    [TestMethod]
    [TestCategory("Explain")]
    public void AspectDryFuel_FireCrossingToTheSunnySlope_IsInfo()
    {
        // Arrange
        TestWorld w = World((_, y) => 400 + 300 * Math.Exp(-y * y / (2 * 600 * 600)));
        w.ForEach((k, _, _) =>
        {
            double a = w.Terrain.AspectDeg[k];
            w.View.Moisture[k] = a < 60 || a > 300 ? 6 : 9.5f;
        });
        w.IgniteLine(-600, 450, 600, 450, 0, new Paint { Ros = 0.05 });

        // Act
        Insight d = Of(Cards(w), InsightKind.AspectDryFuel)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Info, d.Severity);
        StringAssert.Matches(d.Body, SunlitSlope());
    }

    /// What:  wind, slope and sun all with the head in the afternoon (S38).
    /// Why:   the worst alignment is not said.
    /// ELI18: When wind, slope and sun push the same way, take care.
    [TestMethod]
    [TestCategory("Explain")]
    public void AspectDryFuel_ForcesAligned_IsAWatch()
    {
        // Arrange
        var s = new TestWorld(new WorldOptions { Elevation = (_, y) => 600 - Tan(20) * y, StartMs = Utc(4) });
        s.SetWind(25 / 3.6, 0);
        s.IgniteLine(-600, 400, 600, 400, 180, new Paint { Ros = 0.1 });
        s.ForEach((k, _, y) => s.View.Moisture[k] = y < 400 ? 6 : 9);

        // Act
        List<Insight> f = Of(Cards(s), InsightKind.AspectDryFuel);

        // Assert
        Assert.IsTrue(f.Any(i => i.Title == "Forces aligned" && i.Severity == InsightSeverity.Watch));
    }

    static List<Insight> MoistGully(double kbdi, float availability)
    {
        TestWorld w = Neutral(new WorldOptions { Kbdi = kbdi });
        w.ForEach((k, x, _) =>
        {
            if (!(x > 250 && x < 400)) return;
            w.Fuel.Type[k] = (byte)FuelType.WetForest;
            w.Features.Drainage[k] = 1;
            w.View.Moisture[k] = 16;
            w.View.Availability[k] = availability;
        });
        return Of(Cards(w), InsightKind.MoistGully);
    }

    /// What:  a wet gully near the fire is info.
    /// Why:   the natural barrier of a wet gully is not said.
    /// ELI18: A wet gully can slow the fire.
    [TestMethod]
    [TestCategory("Explain")]
    public void MoistGully_WetGullyNearTheFire_IsInfo()
    {
        // Arrange
        // Act
        List<Insight> m = MoistGully(50, 0.3f);

        // Assert
        Assert.AreEqual(InsightSeverity.Info, m[0].Severity);
        StringAssert.Contains(m[0].Body, "16 %");
    }

    /// What:  in a drought, a gully that has dried out is a watch.
    /// Why:   a gully is trusted as a barrier when it will burn.
    /// ELI18: In a long dry time, wet gullies can burn.
    [TestMethod]
    [TestCategory("Explain")]
    public void MoistGully_InADrought_IsAWatch()
    {
        // Arrange
        // Act
        List<Insight> d = MoistGully(170, 0.95f);

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, d[0].Severity);
        Assert.AreEqual("The gullies have dried out", d[0].Title);
    }

    /// What:  a high drought factor gives one card per local day.
    /// Why:   the daily card repeats every cycle.
    /// ELI18: The dry-season card comes once a day.
    [TestMethod]
    [TestCategory("Explain")]
    public void HighDrought_SameDay_IsShownOnce()
    {
        // Arrange
        TestWorld w = Neutral(new WorldOptions { DroughtFactor = 9.5, Kbdi = 120 });

        // Act
        List<Insight> h = Of(Cards(w, 5), InsightKind.HighDrought);

        // Assert
        Assert.AreEqual(1, h.Count);
        Assert.AreEqual(InsightSeverity.Watch, h[0].Severity);
        StringAssert.Contains(h[0].Body, "Drought factor 9.5");
    }

    /// What:  a head half as fast as the day's maximum with wetter litter after sunset.
    /// Why:   the night opportunity is not said.
    /// ELI18: At night the fire slows down.
    [TestMethod]
    [TestCategory("Explain")]
    public void NightSlowdown_SlowerAndWetterAfterSunset_IsInfo()
    {
        // Arrange
        TestWorld w = Neutral();

        // Act
        List<Insight> all = Cards(w, 5, c =>
        {
            SimStateView v = w.View;
            if (c == 0)
            {
                v.SunElevation = 20;
                Array.Fill(v.Fire.Ros, 0.2f);
                v.Night.TSunrise = w.StartMs - 5 * 3.6e6;
            }
            else
            {
                v.SunElevation = -5;
                Array.Fill(v.Fire.Ros, 0.05f);
                Array.Fill(v.Moisture, c == 1 ? 10f : 14f);
            }
        });

        // Assert
        Insight n = Of(all, InsightKind.NightSlowdown)[0];
        Assert.AreEqual(InsightSeverity.Info, n.Severity);
        StringAssert.Contains(n.Body, "litter 14 %");
    }

    /// <summary>A day with a head fire of 0.2 m/s, then a wetter night in which no cell burns and the rule says <paramref name="now"/>.</summary>
    static List<Insight> BurntOutAtNight(Func<(int Cell, double Ros)>? now)
    {
        TestWorld w = Neutral();
        w.View.HeadOnceNothingBurns = now;
        return Cards(w, 5, c =>
        {
            SimStateView v = w.View;
            v.SunElevation = c == 0 ? 20 : -5;
            if (c == 0) v.Night.TSunrise = w.StartMs - 5 * 3.6e6;
            Array.Fill(v.Fire.Ros, c == 0 ? 0.2f : 0.05f);
            if (c == 0) return;
            Array.Fill(v.Moisture, c == 1 ? 10f : 14f);
            Quench(v);
        });
    }

    static void Quench(SimStateView v)
    {
        byte[] bs = v.Fire.BurnState;
        for (int k = 0; k < bs.Length; k++)
            if (bs[k] == (byte)BurnState.Burning) bs[k] = (byte)BurnState.BurntOut;
    }

    /// What:  no night card when nothing burns and the edge cannot go on. The rule of the TypeScript shows one here.
    /// Why:   the card gives a spread rate, and says that the fire will pick up again, for a fire that is out.
    /// ELI18: The fire has stopped. The program must not say that it spreads more slowly.
    [TestMethod]
    [TestCategory("Explain")]
    public void NightSlowdown_FireThatHasStopped_GivesNoCard()
    {
        // Arrange
        bool shownBefore = Has(BurntOutAtNight(null), InsightKind.NightSlowdown);

        // Act
        bool shownNow = Has(BurntOutAtNight(() => (-1, 0)), InsightKind.NightSlowdown);

        // Assert
        Assert.AreEqual((true, false), (shownBefore, shownNow));
    }

    /// What:  a fire between two cells, with none burning, has the night card with the speed at which it goes on.
    /// Why:   a slow fire at night would be taken for a fire that is out.
    /// ELI18: The fire is very slow but it still moves. The program must say so, with the correct speed.
    [TestMethod]
    [TestCategory("Explain")]
    public void NightSlowdown_CreepingFireWithNoBurningCell_GivesItsSpeedNow()
    {
        // Arrange
        int cell = Neutral().View.Aux.Front[0];

        // Act
        Insight n = Of(BurntOutAtNight(() => (cell, 0.02)), InsightKind.NightSlowdown)[0];

        // Assert
        StringAssert.Contains(n.Body, "about 10 % of today's fastest rate");
    }

    /// What:  while a cell burns, the speed is that of the head fire, whatever the rule for a stopped fire says.
    /// Why:   the speed of a fire that moves would be too low, which is the unsafe error.
    /// ELI18: The fire burns. The rule for a stopped fire must not change its speed.
    [TestMethod]
    [TestCategory("Explain")]
    public void HeadRos_FireWithABurningCell_DoesNotAskForTheSpeedOfAStoppedFire()
    {
        // Arrange
        SimStateView v = Neutral().View;
        double before = Context.StandaloneContext(v).HeadRos;
        v.HeadOnceNothingBurns = () => (-1, 0);

        // Act
        double after = Context.StandaloneContext(v).HeadRos;

        // Assert
        Assert.IsTrue(after > 0 && after == before, $"{before} then {after}");
    }

    /// What:  the afternoon-peak card near the hour of the driest litter, once.
    /// Why:   the worst hour of the day is not announced.
    /// ELI18: The program says when the day is at its worst.
    [TestMethod]
    [TestCategory("Explain")]
    public void AfternoonPeak_NearTheDriestHour_IsShownOnce()
    {
        // Arrange
        TestWorld w = Neutral(new WorldOptions { StartMs = new DateTimeOffset(2025, 10, 15, 3, 55, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() });
        foreach (WeatherHour h in w.View.Series.Hours)
        {
            double l = ((h.Time / 3.6e6 + 150.3 / 15) % 24 + 24) % 24;
            h.Temperature = 20 + 10 * Math.Cos((l - 14) / 24 * 2 * Math.PI);
            h.RelativeHumidity = 50 - 20 * Math.Cos((l - 14) / 24 * 2 * Math.PI);
        }

        // Act
        List<Insight> a = Of(Cards(w, 5), InsightKind.AfternoonPeak);

        // Assert
        Assert.AreEqual(1, a.Count);
        StringAssert.Contains(a[0].Body, "Litter is driest and the air hottest");
    }

    /// What:  hot, dry and windy gives the watch variant (S13).
    /// Why:   an extreme afternoon looks like any other.
    /// ELI18: A very hot, dry, windy day has a stronger card.
    [TestMethod]
    [TestCategory("Explain")]
    public void AfternoonPeak_HotDryWindy_IsAWatch()
    {
        // Arrange
        TestWorld s = Neutral(new WorldOptions { Temperature = 36, Rh = 12, WindSpeed = 40 / 3.6, WindDir = 300 });

        // Act
        Insight b = Of(Cards(s), InsightKind.AfternoonPeak)[0];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, b.Severity);
        Assert.AreEqual("Hot, dry and windy", b.Title);
    }

    // ── general notes ────────────────────────────────────────────────────────────────────────────────────────────

    /// What:  the steep note when 10 % or more of the front is on slopes over 20°.
    /// Why:   results beyond the tested range are not flagged.
    /// ELI18: On very steep ground, the program says that it is less sure.
    [TestMethod]
    [TestCategory("Explain")]
    public void General_SteepFront_GivesTheSteepNote()
    {
        // Arrange
        TestWorld w = World((_, y) => 600 + Tan(25) * y);
        w.IgniteDisc(0, 0, 200);

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.IsTrue(HasKey(all, "general:steep:domain"));
    }

    /// What:  the note when more than 5 % of burning embers leave the map.
    /// Why:   fires outside the map are not said.
    /// ELI18: Embers can fly past the edge of the map.
    [TestMethod]
    [TestCategory("Explain")]
    public void General_EmbersLeavingTheMap_SaysHowFar()
    {
        // Arrange
        TestWorld w = Neutral();
        w.View.EmberStats.BeyondEdgeHistogram[2] = 10;
        w.View.EmberStats.Landings10min = 50;

        // Act
        Insight? g = Cards(w).FirstOrDefault(i => i.Key == "general:embers-exit:domain");

        // Assert
        StringAssert.Contains(g!.Body, "up to about 3 km");
    }

    /// What:  the wind-driven note.
    /// Why:   the kind of fire is not said.
    /// ELI18: A strong wind drives this fire.
    [TestMethod]
    [TestCategory("Explain")]
    public void General_StrongWind_SaysThatTheFireIsWindDriven()
    {
        // Arrange
        TestWorld w = Neutral(new WorldOptions { WindSpeed = 25 / 3.6 });

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.IsTrue(HasKey(all, "general:wind-driven:domain"));
    }

    /// What:  the light-wind note after 10 minutes.
    /// Why:   the note comes at once or never.
    /// ELI18: After ten minutes of light wind, the program says it.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(9, false)]
    [DataRow(11, true)]
    public void General_LightWind_NeedsTenMinutes(int cycles, bool shown)
    {
        // Arrange
        TestWorld w = Neutral(new WorldOptions { WindSpeed = 3 / 3.6 });

        // Act
        List<Insight> all = Cards(w, cycles);

        // Assert
        Assert.AreEqual(shown, HasKey(all, "general:light-wind:domain"));
    }

    /// What:  the narrow-gully note on a steep burning drainage cell.
    /// Why:   ground that the model cannot resolve is not flagged.
    /// ELI18: A narrow steep gully is too small for the model.
    [TestMethod]
    [TestCategory("Explain")]
    public void General_BurningNarrowGully_IsSubGrid()
    {
        // Arrange
        TestWorld w = World((x, y) => 600 + Tan(10) * y + 120 * (1 - Math.Exp(-x * x / (2 * 60 * 60))));
        List<int> axis = w.Cells((_, x, y) => Math.Abs(x) <= 1 && Math.Abs(y) < 600);
        foreach (int k in axis)
        {
            w.Features.Drainage[k] = 1;
            w.Features.GullyAxis[k] = 0;
            w.Terrain.SlopeDeg[k] = 30;
        }
        w.IgniteDisc(0, 0, 100);

        // Act
        Insight? g = Cards(w).FirstOrDefault(i => i.Key == "general:narrow-gully:domain");

        // Assert
        Assert.AreEqual(InsightConfidence.SubGrid, g!.Confidence);
    }

    /// <summary>Asymmetric E–W ridge: gentle south (windward) side, steep north (lee) side; wind from the south.</summary>
    static TestWorld LeeRidge(bool wave)
    {
        TestWorld w = World((_, y) => 400 + 350 * Math.Exp(-y * y / (2 * Math.Pow(y < 0 ? 900 : 350, 2))));
        w.SetWind(12 / 3.6, 180);
        if (wave)
        {
            w.View.AtmosDiag.FrH = 0.9;
            w.View.AtmosDiag.UpperAirSource = UpperAirSource.Model;
        }
        w.IgniteDisc(0, -1500, 120);
        return w;
    }

    /// What:  the mountain-wave note with a Froude number near 1 and steeper lee slopes.
    /// Why:   gusts on lee slopes are not said.
    /// ELI18: Wind over a ridge can fall fast on the far side.
    [TestMethod]
    [TestCategory("Explain")]
    public void General_CrossRidgeWindNearFroudeOne_WarnsOfGusts()
    {
        // Arrange
        TestWorld w = LeeRidge(true);

        // Act
        Insight? g = Cards(w).FirstOrDefault(i => i.Key == "general:mountain-wave:domain");

        // Assert
        Assert.AreEqual("Strong gusts possible on lee slopes", g!.Title);
    }

    /// What:  no mountain-wave note without upper-air data.
    /// Why:   the note comes from no data.
    /// ELI18: With no air data, there is no wave note.
    [TestMethod]
    [TestCategory("Explain")]
    public void General_NoFroudeNumber_GivesNoWaveNote()
    {
        // Arrange
        TestWorld n = LeeRidge(false);

        // Act
        List<Insight> all = Cards(n);

        // Assert
        Assert.IsFalse(HasKey(all, "general:mountain-wave:domain"));
    }

    /// What:  the foehn note: a strong westerly aloft at a place east of the range.
    /// Why:   the hot dry mountain wind is not said.
    /// ELI18: A strong west wind high up can come down hot and dry.
    [TestMethod]
    [TestCategory("Explain")]
    public void General_StrongWesterlyAloftInTheLee_WarnsOfFoehn()
    {
        // Arrange
        TestWorld w = Neutral();
        w.View.Weather.PressureLevels =
        [
            new PressureLevelData { HPa = 850, Height = 1500, Temperature = 20, RelativeHumidity = 20, WindSpeed = 20, WindDir = 290 },
            new PressureLevelData { HPa = 700, Height = 3100, Temperature = 6, RelativeHumidity = 20, WindSpeed = 25, WindDir = 285 },
        ];

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.IsTrue(HasKey(all, "general:foehn:domain"));
    }

    // ── the registry ─────────────────────────────────────────────────────────────────────────────────────────────

    public static IEnumerable<object[]> Kinds() => Registry.InsightKinds.Select(k => new object[] { k });

    static readonly InsightKind[] P1 = [InsightKind.VorticityLateralSpread, InsightKind.RidgeSpeedUp, InsightKind.DeadManZone, InsightKind.FireInducedWind, InsightKind.RollingDebris];

    /// What:  every kind has a rule with its spec priority and a positive cool-down and persistence.
    /// Why:   a kind with no rule is never shown.
    /// ELI18: Each type of card has its own rule.
    [TestMethod]
    [TestCategory("Explain")]
    [DynamicData(nameof(Kinds))]
    public void Registry_EveryKind_HasItsRule(InsightKind kind)
    {
        // Arrange
        // Act
        var r = Registry.InsightRules[kind];

        // Assert
        Assert.AreEqual(kind, r.Kind);
        Assert.IsTrue(r.Cooldown > 0 && r.Persistence >= 1);
        Assert.AreEqual(P1.Contains(kind) ? "P1" : "P0", r.Priority);
    }

    /// What:  the number of kinds, and the persistence and cool-down that differ from the default.
    /// Why:   a changed timing makes a card come at once or repeat.
    /// ELI18: Some cards wait longer. The numbers come from the specification.
    [TestMethod]
    [TestCategory("Explain")]
    public void Registry_Timings_FollowTheSpec()
    {
        // Arrange
        var rules = Registry.InsightRules;

        // Act
        double[] timings =
        [
            Registry.InsightKinds.Count, rules[InsightKind.PlumeDominated].Persistence, rules[InsightKind.FireInducedWind].Persistence,
            rules[InsightKind.SpotFire].Cooldown, rules[InsightKind.UpslopeRun].Persistence, rules[InsightKind.UpslopeRun].Cooldown,
        ];

        // Assert
        CollectionAssert.AreEqual(new double[] { 34, 5, 5, 600, 2, 900 }, timings);
    }

    /// What:  a shown card carries the doctrine line, a key and factors.
    /// Why:   a card reaches the screen without its safety line.
    /// ELI18: Each card has its safety sentence.
    [TestMethod]
    [TestCategory("Explain")]
    public void Update_ShownCards_CarryTheDoctrineLineAndAKey()
    {
        // Arrange
        TestWorld w = World((_, y) => 600 + Tan(25) * y);
        w.IgniteLine(-600, -500, 600, -500, 0, new Paint { Ros = 0.1 });

        // Act
        List<Insight> all = Cards(w);

        // Assert
        Assert.IsTrue(all.Count > 0 && all.All(i => i.Safety!.EndsWith(Text.Doctrine, StringComparison.Ordinal) && !string.IsNullOrEmpty(i.Key) && i.Factors.Length > 0));
    }
}
