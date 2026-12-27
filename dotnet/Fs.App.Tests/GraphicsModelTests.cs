// Settings, Graphics: the qualities, one press, the measurement and the saved value (Fs.App/GraphicsModel.cs).
using System.Text.Json.Nodes;
using Fs.Map;

namespace Fs.App.Tests;

[TestClass]
public sealed class GraphicsModelTests
{
    /// <summary>A small list in which everything is built, so that the tests do not depend on what is finished today.</summary>
    private static readonly MapLook[] List =
    [
        new("a", "A", true, LookGroup.Fire, LookControl.Style, LookFrom.Balanced, "", "flames"),
        new("b", "B", true, LookGroup.Fire, LookControl.Style, LookFrom.Light, "", "flames"),
        new("c", "C", true, LookGroup.Embers, LookControl.Switch, LookFrom.Balanced, ""),
        new("d", "D", true, LookGroup.Land, LookControl.Switch, LookFrom.Everything, ""),
        new("e", "E", true, LookGroup.Camera, LookControl.Switch, LookFrom.OnlyByHand, ""),
        new("f", "F", true, LookGroup.Sky, LookControl.Small, LookFrom.Light, ""),
        new("g", "G", true, LookGroup.Sky, LookControl.Small, LookFrom.Light, ""),
        new("h", "H", true, LookGroup.Camera, LookControl.View, LookFrom.Light, ""),
        new("i", "I", false, LookGroup.Smoke, LookControl.Switch, LookFrom.Light, ""),
    ];

    /// <summary>The same with parts: p of a, q of a and s, r of s, which only "Everything" has.</summary>
    private static readonly MapLook[] WithParts =
    [
        .. List,
        new("s", "S", true, LookGroup.Smoke, LookControl.Style, LookFrom.Balanced, "", "smoke"),
        new("p", "P", true, LookGroup.Fire, LookControl.Part, LookFrom.Balanced, "", Needs: ["a"]),
        new("q", "Q", true, LookGroup.Fire, LookControl.Part, LookFrom.Balanced, "", Needs: ["a", "s"]),
        new("r", "R", true, LookGroup.Smoke, LookControl.Part, LookFrom.Everything, "", Needs: ["s"]),
    ];

    private static GraphicsNow Now(GraphicsChoice c) => GraphicsModel.Resolve(c, null, null, List);
    private static GraphicsChoice Chosen(GraphicsQuality q) => new() { Quality = q };

    /// <summary>
    /// What:  the looks that each quality switches on.
    /// Why:   a quality could switch on a look that is not built, is only for hand use, or is another way to look at the map.
    /// ELI18: Each quality has a list of looks. The test compares the list with the correct one.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(GraphicsQuality.Everything, "a c d f g")]
    [DataRow(GraphicsQuality.Balanced, "a c f g")]
    [DataRow(GraphicsQuality.Light, "b f g")]
    [DataRow(GraphicsQuality.Plain, "")]
    public void LooksOf_Quality_GivesItsBuiltLooks(GraphicsQuality quality, string expected)
    {
        // Arrange
        var wanted = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // Act
        var looks = GraphicsModel.LooksOf(quality, List);

        // Assert
        CollectionAssert.AreEqual(wanted, looks);
    }

    /// <summary>
    /// What:  one switch that differs makes the quality "My own".
    /// Why:   Settings would show "Balanced" while the map draws something else.
    /// ELI18: A person changes one switch. The choice is now the person's own.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Switch_OneLookOff_BecomesMyOwn()
    {
        // Arrange
        var choice = Chosen(GraphicsQuality.Balanced);

        // Act
        var next = Now(GraphicsModel.Switch(choice, Now(choice), "c", false, List));

        // Assert
        Assert.AreEqual((GraphicsQuality.Own, "a f g", 1), (next.Quality, string.Join(' ', next.Looks), next.Detail));
    }

    /// <summary>
    /// What:  taking the last difference back gives the quality again.
    /// Why:   a person who tried one switch would stay on "My own" and miss the looks of a later version.
    /// ELI18: The person changes a switch and changes it back. The first quality holds again.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Switch_TheLookOnAgain_IsTheQualityAgain()
    {
        // Arrange
        var choice = GraphicsModel.Switch(Chosen(GraphicsQuality.Balanced), Now(Chosen(GraphicsQuality.Balanced)), "c", false, List);

        // Act
        var next = GraphicsModel.Switch(choice, Now(choice), "c", true, List);

        // Assert
        Assert.AreEqual(GraphicsQuality.Balanced, next.Quality);
    }

    /// <summary>
    /// What:  one switch turns all small extras off.
    /// Why:   some of them would stay on with no switch to turn them off.
    /// ELI18: One switch belongs to all small looks. When it is off, none of them is drawn.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Switch_SmallExtrasOff_SwitchesAllOfThemOff()
    {
        // Arrange
        var choice = Chosen(GraphicsQuality.Balanced);

        // Act
        var next = Now(GraphicsModel.Switch(choice, Now(choice), GraphicsModel.SMALL, false, List));

        // Assert
        CollectionAssert.AreEqual(new[] { "a", "c" }, next.Looks);
    }

    /// <summary>
    /// What:  "My own" saves the small extras as one word.
    /// Why:   a small look of a later version would stay off although the switch is on.
    /// ELI18: The saved list says "small" and not each name. New small looks then belong to it too.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Switch_WithSmallExtrasOn_SavesThemAsOneWord()
    {
        // Arrange
        var choice = Chosen(GraphicsQuality.Balanced);

        // Act
        var next = GraphicsModel.Switch(choice, Now(choice), "c", false, List);

        // Assert
        CollectionAssert.AreEqual(new[] { "a", GraphicsModel.SMALL }, next.Looks!.ToArray());
    }

    /// <summary>
    /// What:  another style of flames takes the place of the first.
    /// Why:   two kinds of flames would be drawn in the same place.
    /// ELI18: There is one fire. It has one style of flames at a time.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("b", "b c f g")]
    [DataRow(null, "c f g")]
    public void Style_AnotherOne_ReplacesTheFirst(string? style, string expected)
    {
        // Arrange
        var choice = Chosen(GraphicsQuality.Balanced);

        // Act
        var next = Now(GraphicsModel.Style(choice, Now(choice), "flames", style, List));

        // Assert
        Assert.AreEqual(expected, string.Join(' ', next.Looks));
    }

    /// <summary>
    /// What:  the start value from the measured time of a picture with all looks, and from the fire that was on the map.
    /// Why:   a slow computer, or one that was measured with a small fire, would start with every look and be slow in a large fire.
    /// ELI18: A computer that is fast with a large fire starts with everything. All others start in the middle.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(null, null, GraphicsQuality.Balanced)]
    [DataRow(25.0, 5.0, GraphicsQuality.Everything)]
    [DataRow(25.1, 5.0, GraphicsQuality.Balanced)]
    [DataRow(10.0, 4.9, GraphicsQuality.Balanced)]
    [DataRow(10.0, null, GraphicsQuality.Balanced)]
    public void Start_MeasuredTimeAndFire_GivesTheQuality(double? everythingMs, double? fireKm, GraphicsQuality expected)
    {
        // Arrange
        var measured = everythingMs is null ? null : new LookMeasurement { EverythingMs = everythingMs, FireKm = fireKm };

        // Act
        var start = GraphicsModel.Start(measured);

        // Assert
        Assert.AreEqual(expected, start);
    }

    /// <summary>
    /// What:  the line in Settings says what the fire of a measurement lacked.
    /// Why:   the person would measure again and again with the same small fire and not know why nothing changes.
    /// ELI18: The fire was too small to choose from. The program says how large it was and how large it must be.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(5.0, null)]
    [DataRow(4.99, "the fire was too small, about 4.9 km of burning edge. It takes 5 km")]
    [DataRow(0.04, "the fire was too small, less than 0.1 km of burning edge. It takes 5 km")]
    [DataRow(0.0, "no fire was burning on the map. It takes 5 km")]
    [DataRow(null, "it is not known how much fire was on the map. It takes 5 km")]
    public void FireMissing_FireOfTheMeasurement_SaysWhatWasMissing(double? fireKm, string? expected)
    {
        // Arrange
        var measured = new LookMeasurement { FireKm = fireKm };

        // Act
        var missing = measured.FireMissing();

        // Assert
        Assert.AreEqual(expected, missing);
    }

    /// <summary>
    /// What:  the burning edge is the edge of the fire, but no more than its burning cells side by side.
    /// Why:   a large fire that is nearly out would count as a large fire, and it has hardly a flame to draw.
    /// ELI18: The edge of a fire can be long and already cold. Only the part that burns counts.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(3.0, 10_000, 3.0)]
    [DataRow(30.0, 10, 0.1)]
    [DataRow(30.0, 0, 0.0)]
    public void BurningKm_EdgeAndBurningCells_IsTheShorter(double edgeKm, int burningCells, double expected)
    {
        // Arrange
        var snapshot = Make.Snapshot(0);
        snapshot.Fire.Grid = snapshot.Fire.Grid.Copy();
        snapshot.Fire.Grid.CellSize = 10;
        (snapshot.Stats.PerimeterKm, snapshot.Stats.BurningCells) = (edgeKm, burningCells);

        // Act
        var km = LookMeasurement.BurningKm(snapshot);

        // Assert
        Assert.AreEqual(expected, km, 1e-9);
    }

    /// <summary>
    /// What:  the older list of looks still holds while nothing was chosen in Graphics.
    /// Why:   a person who had switched all looks off would find them on after an update.
    /// ELI18: An older version saved a list. The new version still uses it.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("", "")]
    [DataRow("d", "d")]
    public void Resolve_OnlyTheOlderListSaved_IsMyOwnWithThatList(string saved, string expected)
    {
        // Arrange
        var older = saved.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // Act
        var now = GraphicsModel.Resolve(new GraphicsChoice(), null, older, List);

        // Assert
        Assert.AreEqual((GraphicsQuality.Own, expected), (now.Quality, string.Join(' ', now.Looks)));
    }

    /// <summary>
    /// What:  "Light" is offered only when it draws something that "Plain" does not.
    /// Why:   two choices would give the same picture.
    /// ELI18: Two buttons that do the same thing confuse people. One of them is left out.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Offered_NoLightLookBuilt_LeavesLightOut()
    {
        // Arrange
        MapLook[] heavyOnly = [List[0], List[3]];

        // Act
        var offered = GraphicsModel.Offered(new GraphicsChoice(), GraphicsQuality.Balanced, heavyOnly);

        // Assert
        CollectionAssert.DoesNotContain(offered.ToArray(), GraphicsQuality.Light);
    }

    /// <summary>
    /// What:  the line that says what the open map lowered by itself.
    /// Why:   a person would choose a quality and not know why the picture has less detail.
    /// ELI18: The map was slow and made its picture simpler. Settings says what it changed.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("", null)]
    [DataRow("detail", "The open map got slow and lowered the detail by itself.")]
    [DataRow("sharpness detail", "The open map got slow and lowered the detail and the sharpness by itself.")]
    [DataRow("detail tooSlow", "The open map got slow and lowered the detail by itself. It is still slow with the least detail.")]
    [DataRow("tooSlow", "The open map is slow, also with the least detail.")]
    public void LoweredText_WhatTheMapLowered_SaysItInOneLine(string lowered, string? expected)
    {
        // Arrange
        var parts = lowered.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // Act
        var text = GraphicsModel.LoweredText(parts);

        // Assert
        Assert.AreEqual(expected, text);
    }

    /// <summary>
    /// What:  the names of the small extras, with a number for those after the fourth.
    /// Why:   one switch would not say what it switches, or its text would fill the page.
    /// ELI18: The switch belongs to many small looks. The text names four of them and counts the others.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(2, "A, b")]
    [DataRow(6, "A, b, c, d and 2 more")]
    public void Names_SmallLooks_NamesFourAndCountsTheRest(int count, string expected)
    {
        // Arrange
        var looks = List.Take(count).ToArray();

        // Act
        var names = GraphicsModel.Names(looks);

        // Assert
        Assert.AreEqual(expected, names);
    }

    /// <summary>
    /// What:  the word for the measured cost of a look, at the limits.
    /// Why:   a heavy look could be called light.
    /// ELI18: The program measures the time of a look. The word must fit the time.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(null, LookWeight.NotMeasured)]
    [DataRow(3.2, LookWeight.Light)]
    [DataRow(3.3, LookWeight.Medium)]
    [DataRow(8.2, LookWeight.Medium)]
    [DataRow(8.3, LookWeight.Heavy)]
    public void Weight_MoreTimeForAPicture_GivesTheWord(double? ms, LookWeight expected)
    {
        // Arrange, Act
        var weight = GraphicsModel.Weight(ms);

        // Assert
        Assert.AreEqual(expected, weight);
    }

    /// <summary>
    /// What:  the cost of a look is its picture minus the plain picture.
    /// Why:   the cost of the map itself would be counted for each look.
    /// ELI18: A picture of the plain map takes time too. That time does not belong to the look.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void From_AllAnswers_GivesTheTimeOverThePlainMap()
    {
        // Arrange
        var plan = LookMeasurement.Plan(List);
        var costs = plan.Select((p, i) => new LookCost(p.Looks, 10 + i, 12 + i, null)).ToArray();

        // Act
        var measured = LookMeasurement.From(plan, costs, "chip", "1");

        // Assert
        Assert.AreEqual((10.0, 1.0, 10.0 + plan.Count - 1), (measured!.PlainMs, measured.MoreOf("a")!.Value, measured.EverythingMs!.Value));
    }

    /// <summary>
    /// What:  a part is measured with the looks that it needs, and compared with them.
    /// Why:   a part draws nothing alone: its cost would be 0 ms and it would be called light.
    /// ELI18: Some looks are a part of another look. The program measures both together and takes the time of the other look away.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("p", "a p", "a")]
    [DataRow("q", "a s q", "a+s")]
    [DataRow("r", "s r", "s")]
    public void Plan_APart_IsMeasuredWithTheLooksItNeeds(string part, string looks, string over)
    {
        // Arrange
        const string plain = "plain";

        // Act
        var plan = LookMeasurement.Plan(WithParts);

        // Assert
        var step = plan.Single(p => p.Key == part);
        Assert.AreEqual((looks, over, plain), (string.Join(' ', step.Looks), step.Over, plan.Single(p => p.Key == over).Over));
    }

    /// <summary>
    /// What:  the cost of a part is its time minus the time of the looks that it needs.
    /// Why:   the part would carry the whole cost of its look and be called heavy.
    /// ELI18: The flames take 20 and the flames with the part take 24. The part costs 4.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void From_APart_CostsWhatItAddsToItsLook()
    {
        // Arrange
        var plan = LookMeasurement.Plan(WithParts);
        var costs = plan.Select(p => new LookCost(p.Looks, p.Key switch { "a" => 20, "p" => 24, _ => 10 }, 30, null)).ToArray();

        // Act
        var measured = LookMeasurement.From(plan, costs, null, "1");

        // Assert
        Assert.AreEqual(4.0, measured!.MoreOf("p"));
    }

    /// <summary>
    /// What:  no quality holds a part without the looks that it needs.
    /// Why:   Settings would show a switch that is on and does nothing.
    /// ELI18: A part cannot work alone. The test looks for a part alone in each quality of the real list.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(GraphicsQuality.Everything)]
    [DataRow(GraphicsQuality.Balanced)]
    [DataRow(GraphicsQuality.Light)]
    [DataRow(GraphicsQuality.Plain)]
    public void LooksOf_RealList_HoldsNoPartWithoutItsLook(GraphicsQuality quality)
    {
        // Arrange
        var all = MapLooks.All;

        // Act
        var looks = GraphicsModel.LooksOf(quality);

        // Assert
        Assert.IsEmpty(all.Where(l => looks.Contains(l.Id) && GraphicsModel.Missing(l, looks).Count > 0).ToList());
    }

    /// <summary>
    /// What:  a look that goes off takes its parts with it.
    /// Why:   parts would stay on with nothing to draw them.
    /// ELI18: The person chooses plain flames. The parts of the other flames are then off too.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Style_PlainFlames_SwitchesTheirPartsOff()
    {
        // Arrange
        var choice = Chosen(GraphicsQuality.Balanced);
        var now = GraphicsModel.Resolve(choice, null, null, WithParts);

        // Act
        var next = GraphicsModel.Resolve(GraphicsModel.Style(choice, now, "flames", null, WithParts), null, null, WithParts);

        // Assert
        Assert.AreEqual("c f g s", string.Join(' ', next.Looks));
    }

    /// <summary>
    /// What:  a look that comes on again brings back the parts that the person had, and no other.
    /// Why:   the person would have to choose the parts again each time.
    /// ELI18: The person had one part on and one part off. The look goes off and on. The parts are as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Style_OffAndOnAgain_BringsBackThePartsOfThePerson()
    {
        // Arrange
        GraphicsNow Read(GraphicsChoice c) => GraphicsModel.Resolve(c, null, null, WithParts);
        var choice = Chosen(GraphicsQuality.Balanced);
        choice = GraphicsModel.Switch(choice, Read(choice), "p", false, WithParts);
        choice = GraphicsModel.Style(choice, Read(choice), "flames", null, WithParts);

        // Act
        choice = GraphicsModel.Style(choice, Read(choice), "flames", "a", WithParts);

        // Assert
        Assert.AreEqual("a c f g s q", string.Join(' ', Read(choice).Looks));
    }

    /// <summary>
    /// What:  a measurement that was stopped gives nothing.
    /// Why:   half a measurement would be saved, with costs beside the wrong looks.
    /// ELI18: The person stops the measurement. The program must not keep half of it.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void From_AnswersMissing_IsNothing()
    {
        // Arrange
        var plan = LookMeasurement.Plan(List);

        // Act
        var measured = LookMeasurement.From(plan, [new LookCost([], 10, 12, null)], "chip", "1");

        // Assert
        Assert.IsNull(measured);
    }

    /// <summary>
    /// What:  a saved measurement holds only for its version of the application and its graphics chip.
    /// Why:   the costs of another chip would be shown as the costs of this one.
    /// ELI18: The person gets a new graphics card. The old numbers are not true any more.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(true, "chip", true)]
    [DataRow(true, null, true)]
    [DataRow(true, "other", false)]
    [DataRow(false, "chip", false)]
    public void Load_SavedMeasurement_HoldsForThisVersionAndChip(bool thisVersion, string? chip, bool expected)
    {
        // Arrange
        var prefs = new Prefs(new MemoryPreferenceStore());
        prefs.SetPref(LookMeasurement.KEY, new LookMeasurement { Chip = "chip", Version = thisVersion ? BuildInfo.APP_VERSION : "0", PlainMs = 5 });

        // Act
        var loaded = LookMeasurement.Load(prefs, chip);

        // Assert
        Assert.AreEqual(expected, loaded is not null);
    }

    /// <summary>
    /// What:  only well-formed parts of a saved choice survive.
    /// Why:   a damaged value would stop the whole start of the application.
    /// ELI18: The program ignores saved values that have a wrong form.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("""{"quality":"own","looks":["g4","small"],"detail":2}""", """{"quality":"own","looks":["g4","small"],"detail":2}""")]
    [DataRow("""{"quality":"pink","looks":"g4","detail":9,"calm":1}""", "{}")]
    [DataRow("""{"quality":3,"looks":[1,null,"g9"],"lowerWhenSlow":false}""", """{"looks":["g9"],"lowerWhenSlow":false}""")]
    public void Sanitise_SavedChoice_KeepsOnlyWellFormedParts(string saved, string expected)
    {
        // Arrange
        var input = (JsonObject)JsonNode.Parse(saved)!;

        // Act
        var kept = GraphicsModel.Sanitise(input);

        // Assert
        Assert.AreEqual(expected, kept.ToJsonString());
    }

    /// <summary>
    /// What:  a choice comes back after a restart.
    /// Why:   the person would have to choose again after each start.
    /// ELI18: The person changes a switch and closes the program. The next start knows it.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Settings_SavedAndReadAgain_HoldTheChoice()
    {
        // Arrange
        var memory = new MemoryPreferenceStore();
        var first = new SettingsStore(new Prefs(memory));
        first.Init();
        first.Set(s => s with { Graphics = new GraphicsChoice { Quality = GraphicsQuality.Own, Looks = ["g9"], Detail = 2, Calm = true } });

        // Act
        var second = new SettingsStore(new Prefs(memory));
        second.Init();

        // Assert
        var g = second.Get().Graphics;
        Assert.AreEqual((GraphicsQuality.Own, "g9", 2, true, true), (g.Quality!.Value, string.Join(' ', g.Looks!), g.Detail, g.Calm, g.LowerWhenSlow));
    }
}
