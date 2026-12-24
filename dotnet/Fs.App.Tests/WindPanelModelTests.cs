// From src/ui/screens/sim/windPanelModel.test.ts.
using Fs.App.Screens.Sim;
using W = Fs.App.Screens.Sim.WindPanelModel;

namespace Fs.App.Tests;

[TestClass]
public sealed class WindPanelModelTests
{
    private const double Min = 60;
    private const double D = 4 * 3600;
    /// <summary>14:40:20: the view time of most cases (a "Now" change starts at 14:41).</summary>
    private const double V = 40 * Min + 20;

    /// <summary>2026-10-10 14:00 Sydney (AEDT, UTC+11), a Saturday.</summary>
    private static readonly WindEnv Env = new(Utc(2026, 10, 10, 3), "Australia/Sydney", D);

    private static double Utc(int y, int m, int d, int h) => new DateTimeOffset(y, m, d, h, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static double DirAt(double t) => t < 50 * Min ? 315 : 270;

    private static WhenState When0(WhenChoice c, string clock = "") => new(c, clock);

    private static WindDirectionEdit Edit(string id, double dir, double time) => new() { Id = id, Dir = dir, Time = time };

    private static WindEdit Reading(string id = "belt-kit-1", double x = 4000, double y = 3000, double radius = 1000, double dir = 84, double time = 0) =>
        new() { Id = id, X = x, Y = y, Radius = radius, Speed = 5, Dir = dir, Time = time };

    /// <summary>
    /// What:  the clock shows the scenario zone, with the day only in a scenario of more than 20 h.
    /// Why:   a time would be read on the wrong day.
    /// ELI18: A long run also shows the day.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(4, 0, "14:00")]
    [DataRow(4, 2460, "14:41")]
    [DataRow(30, 0, "Sat 14:00")]
    [DataRow(30, 39600, "Sun 01:00")]
    public void Clock_ByScenarioLength_ShowsTheDayOrNot(int hours, double t, string expected)
    {
        // Arrange
        var env = Env with { DurationS = hours * 3600 };

        // Act
        var result = W.Clock(env, t);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  a preset starts at a whole minute after the view time.
    /// Why:   the change would start at another time than the words say.
    /// ELI18: The program rounds up to the next minute.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(WhenChoice.Now, V, 41 * Min)]
    [DataRow(WhenChoice.Now, 41 * Min, 41 * Min)]
    [DataRow(WhenChoice.In10, V, 51 * Min)]
    [DataRow(WhenChoice.In30, V, 71 * Min)]
    [DataRow(WhenChoice.In60, V, 101 * Min)]
    public void ResolveWhen_APreset_StartsAtAWholeMinute(WhenChoice choice, double view, double start)
    {
        // Arrange
        // Act
        var result = W.ResolveWhen(When0(choice), view, Env);

        // Assert
        Assert.AreEqual(Fs.App.Screens.Sim.When.At(start), result);
    }

    /// <summary>
    /// What:  a preset that cannot fit says "late" or "outside".
    /// Why:   a change would be set after the end of the run.
    /// ELI18: The program refuses a time after the end.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(WhenChoice.Now, D - 50, WhenProblem.Late)]
    [DataRow(WhenChoice.Now, D, WhenProblem.Late)]
    [DataRow(WhenChoice.In10, D - 60, WhenProblem.Outside)]
    [DataRow(WhenChoice.In10, D - 50, WhenProblem.Late)]
    [DataRow(WhenChoice.In60, 3 * 3600d, WhenProblem.Outside)]
    public void ResolveWhen_APresetNearTheEnd_IsRefused(WhenChoice choice, double view, WhenProblem problem)
    {
        // Arrange
        // Act
        var result = W.ResolveWhen(When0(choice), view, Env);

        // Assert
        Assert.AreEqual(Fs.App.Screens.Sim.When.Fail(problem), result);
    }

    /// <summary>
    /// What:  a typed clock time is taken, rounded up, or refused with its reason.
    /// Why:   a wrong time would be applied without a word.
    /// ELI18: The program reads the time that you type.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("14:41", V, 41 * Min, null)]
    [DataRow("14:51", V, 51 * Min, null)]
    [DataRow("14:50:30", V, 51 * Min, null)]
    [DataRow("17:59", V, D - 60, null)]
    [DataRow("14:40", V, 0d, WhenProblem.Past)]
    [DataRow("14:00", V, 0d, WhenProblem.Past)]
    [DataRow("13:59", V, 0d, WhenProblem.NotInScenario)]
    [DataRow("18:01", V, 0d, WhenProblem.NotInScenario)]
    [DataRow("18:00", V, 0d, WhenProblem.Outside)]
    [DataRow("17:59:30", V, 0d, WhenProblem.Outside)]
    [DataRow("", V, 0d, WhenProblem.BadClock)]
    [DataRow("25:00", V, 0d, WhenProblem.BadClock)]
    [DataRow("14:61", V, 0d, WhenProblem.BadClock)]
    [DataRow("14", V, 0d, WhenProblem.BadClock)]
    [DataRow("garbage", D - 10, 0d, WhenProblem.Late)]
    public void ResolveWhen_ATypedTime_IsTakenOrRefused(string clock, double view, double start, WhenProblem? problem)
    {
        // Arrange
        // Act
        var result = W.ResolveWhen(When0(WhenChoice.At, clock), view, Env);

        // Assert
        Assert.AreEqual(problem is { } p ? Fs.App.Screens.Sim.When.Fail(p) : Fs.App.Screens.Sim.When.At(start), result);
    }

    /// <summary>
    /// What:  in a long scenario the next time that the clock reads is taken, not the nearest.
    /// Why:   the change would be placed in the past.
    /// ELI18: The program takes the next such time.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("14:30", 24.5)]
    [DataRow("21:00", 7)]
    [DataRow("09:00", 19)]
    public void ResolveWhen_ALongScenario_TakesTheNextClockTime(string clock, double hours)
    {
        // Arrange
        var env = Env with { DurationS = 30 * 3600 };

        // Act
        var result = W.ResolveWhen(When0(WhenChoice.At, clock), 5 * 3600, env);

        // Assert
        Assert.AreEqual(Fs.App.Screens.Sim.When.At(hours * 3600), result);
    }

    /// <summary>
    /// What:  the clock is read in the scenario zone across a daylight-saving change.
    /// Why:   the change would start one hour off.
    /// ELI18: The time change in spring does not move your wind change.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ResolveWhen_AcrossDaylightSaving_ReadsTheZone()
    {
        // Arrange
        var env = new WindEnv(Utc(2026, 10, 3, 12), "Australia/Sydney", 8 * 3600);

        // Act
        var result = W.ResolveWhen(When0(WhenChoice.At, "04:00"), 0, env);

        // Assert
        Assert.AreEqual("22:00", W.Clock(env, 0));
        Assert.AreEqual(Fs.App.Screens.Sim.When.At(5 * 3600), result);
    }

    /// <summary>
    /// What:  the time field opens at the "Now" start plus 10 minutes, inside the scenario.
    /// Why:   the field would open with a time that is refused.
    /// ELI18: The first time in the box works.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(V, "14:51")]
    [DataRow(0d, "14:10")]
    [DataRow(D - 300, "17:59")]
    public void DefaultClock_AViewTime_IsTenMinutesOn(double view, string expected)
    {
        // Arrange
        // Act
        var result = W.DefaultClock(view, Env);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  each refusal has its sentence.
    /// Why:   a person would see a grey button with no reason.
    /// ELI18: The panel says why it cannot apply.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(WhenProblem.BadClock, WhenChoice.At, "Enter a time such as 14:35.")]
    [DataRow(WhenProblem.NotInScenario, WhenChoice.At, "That time is not in this scenario (14:00 to 18:00).")]
    [DataRow(WhenProblem.Past, WhenChoice.At, "That time has passed. Choose a time after 14:41.")]
    [DataRow(WhenProblem.Outside, WhenChoice.In60, "The scenario ends before that time.")]
    [DataRow(WhenProblem.Outside, WhenChoice.At, "The last time you can choose is 17:59.")]
    [DataRow(WhenProblem.Late, WhenChoice.Now, "There is no time left in this scenario for a wind change.")]
    public void ProblemText_AProblem_HasItsSentence(WhenProblem problem, WhenChoice choice, string expected)
    {
        // Arrange
        // Act
        var result = W.ProblemText(problem, choice, V, Env);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  a turn says the wind before, the start, the end and a one-line plan.
    /// Why:   a person would apply a change without knowing its effect.
    /// ELI18: The panel says what will happen.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void View_ATurn_SaysWhatWillHappen()
    {
        // Arrange
        // Act
        var view = W.View(When0(WhenChoice.Now), V, Env, 225, DirAt);

        // Assert
        Assert.IsTrue(view.CanApply);
        Assert.AreEqual("", view.Message);
        Assert.AreEqual("Turn wind to SW", view.Label);
        CollectionAssert.AreEqual(new[] { "Before the change: from NW (315°).", "Starts turning at 14:41 and reaches SW (225°) by 14:56." }, view.Lines.ToArray());
        Assert.AreEqual("Starts turning at 14:41, done by 14:56.", view.Plan);
    }

    /// <summary>
    /// What:  a dial left on the wind holds it, and says that the forecast changes no longer apply.
    /// Why:   a person would turn the wind by mistake, or not know the forecast is off.
    /// ELI18: If you do not move the dial, the wind stays.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void View_ADialOnTheWind_Holds()
    {
        // Arrange
        double Near(double t) => t < 50 * Min ? 318 : 270;

        // Act
        var view = W.View(When0(WhenChoice.Now), V, Env, W.DialStart(318), Near);

        // Assert
        Assert.IsTrue(view.Holds);
        Assert.AreEqual("Hold wind from NW", view.Label);
        CollectionAssert.AreEqual(new[] { "Before the change: from NW (318°).", "Holds NW (320°) from 14:41. The forecast's later wind changes no longer apply." }, view.Lines.ToArray());
        Assert.AreEqual("Holds NW (320°) from 14:41.", view.Plan);
    }

    /// <summary>
    /// What:  a field problem is under the field, with the first line kept and Apply off.
    /// Why:   Apply would set a time that does not exist.
    /// ELI18: A bad time turns the button off.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("", "Enter a time such as 14:35.")]
    [DataRow("14:20", "That time has passed. Choose a time after 14:41.")]
    public void View_ABadTime_DisablesApply(string clock, string message)
    {
        // Arrange
        // Act
        var view = W.View(When0(WhenChoice.At, clock), V, Env, 225, DirAt);

        // Assert
        Assert.IsFalse(view.CanApply);
        Assert.AreEqual(message, view.Message);
        Assert.AreEqual("", view.Plan);
        CollectionAssert.AreEqual(new[] { "Before the change: from NW (315°)." }, view.Lines.ToArray());
    }

    /// <summary>
    /// What:  with no time left, the status says it and Apply is off.
    /// Why:   the panel would offer a change that cannot happen.
    /// ELI18: At the end of the run you cannot change the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void View_NoTimeLeft_SaysItInTheStatus()
    {
        // Arrange
        // Act
        var view = W.View(When0(WhenChoice.Now), D - 5, Env, 225, DirAt);

        // Assert
        Assert.IsFalse(view.CanApply);
        Assert.AreEqual("", view.Message);
        CollectionAssert.AreEqual(new[] { "There is no time left in this scenario for a wind change." }, view.Lines.ToArray());
    }

    /// <summary>
    /// What:  a dial holds when it is within half a step of the wind in force.
    /// Why:   a small difference would be shown as a turn.
    /// ELI18: A very small difference counts as the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(315, 315, true)]
    [DataRow(315, 317.5, true)]
    [DataRow(315, 312.5, true)]
    [DataRow(315, 317.6, false)]
    [DataRow(315, 310, false)]
    [DataRow(0, 358, true)]
    [DataRow(355, 2, false)]
    public void HoldsDirection_ADialAngle_HoldsWithinHalfAStep(double dir, double inForce, bool holds)
    {
        // Arrange
        // Act
        var result = W.HoldsDirection(dir, inForce);

        // Assert
        Assert.AreEqual(holds, result);
    }

    /// <summary>
    /// What:  each change in the list says if it has not started, is turning or is done.
    /// Why:   a person could not tell which change acts now.
    /// ELI18: The list shows the state of each change.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(30 * Min, "Wind from SW · starts 14:40 (in 10 min)")]
    [DataRow(45 * Min, "Wind from SW · turning, done by 14:55")]
    [DataRow(56 * Min, "Wind from SW · done at 14:55")]
    [DataRow(0d, "Wind from SW · starts 14:40 (in 40 min)")]
    [DataRow(40 * Min - 20, "Wind from SW · starts 14:40 (now)")]
    public void WindList_AViewTime_SaysWhereTheChangeIs(double view, string expected)
    {
        // Arrange
        // Act
        var items = W.WindList([Edit("a", 225, 40 * Min)], view, Env);

        // Assert
        Assert.AreEqual(new WindListItem("a", expected, "Remove the wind change to SW at 14:40"), items[0]);
    }

    /// <summary>
    /// What:  a reading is placed by distance and compass point from the middle.
    /// Why:   a person would remove the wrong reading.
    /// ELI18: The program says where each reading is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(4000, 5100, "2.1 km N of the middle")]
    [DataRow(6000, 3000, "2 km E of the middle")]
    [DataRow(3000, 2000, "1.4 km SW of the middle")]
    [DataRow(4000, 2000, "1 km S of the middle")]
    [DataRow(4200, 3100, "near the middle")]
    public void ReadingPlace_APoint_IsSaidFromTheMiddle(double x, double y, string expected)
    {
        // Arrange
        // Act
        var result = W.ReadingPlace(x, y, (4000, 3000));

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  a reading says its place, direction, reach, later start and belt-kit origin.
    /// Why:   a person could not tell the readings apart.
    /// ELI18: Each reading has a full description.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("belt-kit-1", true, 0, "Wind reading near the middle: from E, within 1 km (from the belt kit)")]
    [DataRow("belt-kit-1", true, 2400, "Wind reading near the middle: from E, within 1 km, starts 14:40 (from the belt kit)")]
    [DataRow("wind-7", false, 0, "Wind reading on the map: from E, within 1 km")]
    public void Readings_AReading_IsDescribed(string id, bool centred, double time, string expected)
    {
        // Arrange
        var env = centred ? Env with { Centre = (4000, 3000) } : Env;

        // Act
        var items = W.Readings([Reading(id, time: time)], 30 * Min, env);

        // Assert
        Assert.AreEqual(expected, items[0].Text);
    }

    /// <summary>
    /// What:  only the wind readings are taken from the edits, in order.
    /// Why:   other edits would show as wind readings.
    /// ELI18: The list has only wind readings.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ReadingEdits_MixedEdits_GivesTheReadingsInOrder()
    {
        // Arrange
        ScenarioEdit[] edits = [Reading("a"), Edit("w", 225, 600), Reading("b")];

        // Act
        var result = W.ReadingEdits(edits);

        // Assert
        CollectionAssert.AreEqual(new[] { "a", "b" }, result.Select(e => e.Id).ToArray());
    }
}
