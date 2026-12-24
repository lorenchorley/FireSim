// The Desktop detail setting: its choice, words and two memory rules. Carried over from src/ui/desktopDetail.test.ts,
// desktopDetailRun.test.ts and the part of desktopDetailChoice.test.ts that needs no Setup model.
using System.Text.RegularExpressions;
using Fs.Scenario;
using ScenarioRequest = Fs.App.Contracts.ScenarioRequest;
using WeatherMode = Fs.App.Contracts.WeatherMode;

namespace Fs.App.Tests;

[TestClass]
public sealed class DesktopDetailChoiceTests
{
    private static async Task<(DesktopDetailChoice Detail, DesktopHost Host)> WithHost()
    {
        var slot = new DesktopSlot();
        var host = await new Rig().Host();
        slot.State.Set(s => s with { Host = host });
        return (new DesktopDetailChoice(slot), host);
    }

    private static ScenarioRequest Request(SimOptions? options) => new()
    {
        Name = "Katoomba", Centre = null!, Extent = 6000, Weather = new WeatherMode.Preset("hot-nw-sw-change", 0), Duration = 3600, Options = options,
    };

    /// <summary>
    /// What:  with no desktop host, a chosen level does not apply.
    /// Why:   this device would build a grid it was not asked for.
    /// ELI18: Without a desktop, the app uses the standard detail.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ChosenDetail_NoHost_IsTheStandardDetail()
    {
        // Arrange
        var detail = new DesktopDetailChoice(new DesktopSlot());
        detail.State.Set(s => s with { Level = DetailChoice.Finest });
        // Act
        var chosen = detail.ChosenDetail();
        // Assert
        Assert.IsNull(chosen);
    }

    /// <summary>
    /// What:  a level applies only while the desktop is the engine chosen.
    /// Why:   a run on this device would be built with the desktop's grid.
    /// ELI18: The finer levels work only with the desktop.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(EngineChoice.Device, DetailChoice.Finest, null)]
    [DataRow(EngineChoice.Desktop, DetailChoice.Finest, DesktopDetailLevel.Finest)]
    [DataRow(EngineChoice.Desktop, DetailChoice.Finer, DesktopDetailLevel.Finer)]
    [DataRow(EngineChoice.Desktop, DetailChoice.Standard, null)]
    public async Task ChosenDetail_Host_FollowsTheEngineChosen(EngineChoice engine, DetailChoice level, DesktopDetailLevel? expected)
    {
        // Arrange
        var (detail, host) = await WithHost();
        detail.State.Set(s => s with { Level = level });
        host.Choose(engine);
        // Act
        var chosen = detail.ChosenDetail();
        // Assert
        Assert.AreEqual(expected, chosen);
    }

    /// <summary>
    /// What:  a level sets the cell, the ember cap and the record, keeps the other settings and leaves the request given untouched.
    /// Why:   the person's air tier and steps would be lost, or an earlier request would change.
    /// ELI18: A finer level changes only the grid and the embers.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopDetailLevel.Finest, 10.0)]
    [DataRow(DesktopDetailLevel.Finer, 20.0)]
    public void ApplyDetail_Level_SetsTheGridAndKeepsTheRest(DesktopDetailLevel level, double cell)
    {
        // Arrange
        var options = SimOptions.Default();
        options.Tier = TierRequest.High;
        options.MaxEmbers = 3000;
        options.SnapshotInterval = 30;
        options.MaxStepS = 5;
        var request = Request(options);
        // Act
        var made = DesktopDetailChoice.ApplyDetail(request, level).Options!;
        // Assert
        Assert.IsTrue(made.FireCellSize == cell && made.MaxEmbers == 8000 && made.DesktopDetail == level);
        Assert.IsTrue(made is { Tier: TierRequest.High, SnapshotInterval: 30, MaxStepS: 5 });
        Assert.IsTrue(options is { MaxEmbers: 3000, FireCellSize: 30, DesktopDetail: null });
    }

    /// <summary>
    /// What:  with no level the request is given back as it is.
    /// Why:   a standard run would differ from the one built before the setting existed.
    /// ELI18: The standard detail changes nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ApplyDetail_NoLevel_IsTheSameRequest()
    {
        // Arrange
        var request = Request(SimOptions.Default());
        // Act
        var made = DesktopDetailChoice.ApplyDetail(request, null);
        // Assert
        Assert.AreSame(request, made);
    }

    /// <summary>
    /// What:  the refusal is asked of the row's gate only for a chosen level.
    /// Why:   Build would be refused for a run on this device.
    /// ELI18: The app refuses an area only when you use a finer level.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DetailChoice.Standard, 9.0, null)]
    [DataRow(DetailChoice.Finest, 6.0, null)]
    [DataRow(DetailChoice.Finest, 9.0, "too large")]
    public async Task ChosenDetailRefusal_Gate_IsAskedOnlyForALevel(DetailChoice level, double km, string? expected)
    {
        // Arrange
        var (detail, host) = await WithHost();
        host.Choose(EngineChoice.Desktop);
        detail.State.Set(s => s with { Level = level });
        detail.Gate = x => x == 9 ? "too large" : null;
        // Act
        var sentence = detail.ChosenDetailRefusal(km);
        // Assert
        Assert.AreEqual(expected, sentence);
    }
}

[TestClass]
public sealed class DesktopDetailTests
{
    private const double MIB = 1024 * 1024;
    private static readonly PageClass Phone = new(true, 4);
    private static readonly PageClass Desk = new(false, 8);
    private const string Pixel = "Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 Chrome/120 Mobile Safari/537.36";
    private const string Mac = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15";
    private const string Linux = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 Chrome/120 Safari/537.36";

    private static double Base(double? gb) => DesktopDetailRun.DefaultSnapshotBudget(gb);

    /// <summary>
    /// What:  Standard is nothing; Finer is 20 m and Finest 10 m, with 8,000 embers, both multiples of the ground model.
    /// Why:   a level would give another grid than the one its words name.
    /// ELI18: Each level has its cell size.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DetailChoice.Standard, null, null)]
    [DataRow(DetailChoice.Finer, 20.0, 8000)]
    [DataRow(DetailChoice.Finest, 10.0, 8000)]
    public void LevelCellM_Level_GivesItsCellAndEmbers(DetailChoice level, double? cell, int? embers)
    {
        // Arrange
        // Act
        var (c, e) = (DesktopDetail.LevelCellM(level), DesktopDetail.LevelEmbers(level));
        // Assert
        Assert.AreEqual(cell, c);
        Assert.AreEqual(embers, e);
        Assert.AreEqual(0, (c ?? 0) % ScenarioParams.HiResCellM);
    }

    /// <summary>
    /// What:  the label of a run is the owner's words and the cell.
    /// Why:   a result of a finer grid would be shown as validated.
    /// ELI18: The app says that a finer grid is not checked.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopDetailLevel.Finest, "Finer grid, results differ, not validated · 10\u00a0m cells")]
    [DataRow(DesktopDetailLevel.Finer, "Finer grid, results differ, not validated · 20\u00a0m cells")]
    public void RunLabel_Level_SaysTheOwnersWords(DesktopDetailLevel level, string expected)
    {
        // Arrange
        // Act
        var label = DesktopDetail.RunLabel(level);
        // Assert
        Assert.AreEqual(expected, label);
    }

    /// <summary>
    /// What:  the statistics row and the model card say the label, the cell, the embers and the study's figures.
    /// Why:   a place that shows a result would leave out the warning.
    /// ELI18: Each place that shows a result shows the warning.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void Words_OfAFinerRun_CarryTheWarning()
    {
        // Arrange
        // Act
        var (value, note) = DesktopDetail.StatsWords(DesktopDetailLevel.Finer, 20, 8000);
        var card = DesktopDetail.ModelCardWords(DesktopDetailLevel.Finest, 10, 8000);
        // Assert
        Assert.AreEqual(DesktopDetail.DETAIL_LABEL, value);
        Assert.IsTrue(Regex.IsMatch(note, "20.m.*8,000 embers.*30.m cells"));
        Assert.StartsWith(DesktopDetail.DETAIL_LABEL, card);
        Assert.IsTrue(Regex.IsMatch(card, "2,483 ha at 30.m and 2,738 ha at 10.m.*1,002 and 1,520 ha with embers off.*Nothing says which is closer to a real fire", RegexOptions.Singleline));
    }

    /// <summary>
    /// What:  the chips name the cell and the hint says the cost.
    /// Why:   the person would choose a level without knowing what it costs.
    /// ELI18: The buttons show the size of the cells.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DetailChoice.Standard, "Standard", "^The usual detail of the app")]
    [DataRow(DetailChoice.Finer, "Finer · 20\u00a0m", "20 m.*8,000 embers.*About 2 times the work.*High 3-D air is allowed and stays your choice in Settings")]
    [DataRow(DetailChoice.Finest, "Finest · 10\u00a0m", "10 m.*About 9 times the work.*16 MB a picture over 6 km")]
    public void DetailHint_Level_SaysTheCost(DetailChoice level, string chip, string hint)
    {
        // Arrange
        // Act
        var (label, words) = (DesktopDetail.DetailChipLabel(level), DesktopDetail.DetailHint(level));
        // Assert
        Assert.AreEqual(chip, label);
        Assert.IsTrue(Regex.IsMatch(words, hint), words);
    }

    /// <summary>
    /// What:  the page class from the browser's words: the hint, else the user agent, with an iPad as a tablet.
    /// Why:   a phone would be given a desktop's memory budget.
    /// ELI18: The app knows if it is on a phone.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(Linux, true, 0, true)]
    [DataRow(Linux, false, 0, false)]
    [DataRow(Pixel, null, 0, true)]
    [DataRow("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)", null, 0, true)]
    [DataRow(Mac, null, 5, true)]
    [DataRow(Mac, null, 0, false)]
    [DataRow(Mac, false, 5, true)]
    [DataRow(Linux, null, 0, false)]
    public void PageClassOf_Browser_SaysIfItIsMobile(string agent, bool? hint, int touches, bool expected)
    {
        // Arrange
        var nav = new NavigatorLike { UserAgent = agent, MobileHint = hint, MaxTouchPoints = touches, DeviceMemory = 8 };
        // Act
        var page = DesktopDetail.PageClassOf(nav);
        // Assert
        Assert.AreEqual(new PageClass(expected, 8), page);
    }

    /// <summary>
    /// What:  a browser that says nothing gives an unknown class.
    /// Why:   an unknown device would be treated as a desktop.
    /// ELI18: When the device says nothing, the app does not guess.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void PageClassOf_NoNavigator_IsUnknown()
    {
        // Arrange
        // Act
        var page = DesktopDetail.PageClassOf(null);
        // Assert
        Assert.AreEqual(new PageClass(null, null), page);
    }

    /// <summary>
    /// What:  only a device that is not a phone and reports 8 GB is desktop-class.
    /// Why:   a phone would keep more history than it can and be stopped by the system.
    /// ELI18: Only a large computer gets more memory.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(false, 8.0, true)]
    [DataRow(false, 4.0, false)]
    [DataRow(false, null, false)]
    [DataRow(null, 8.0, false)]
    [DataRow(true, 8.0, false)]
    public void IsDesktopClass_Device_NeedsNotMobileAndEightGigabytes(bool? mobile, double? gb, bool expected)
    {
        // Arrange
        // Act
        var desktop = DesktopDetail.IsDesktopClass(new PageClass(mobile, gb));
        // Assert
        Assert.AreEqual(expected, desktop);
    }

    /// <summary>
    /// What:  the budget grows only on a desktop-class device with a finer level, to 384 MiB.
    /// Why:   a phone would hold more pictures than its memory allows.
    /// ELI18: A phone keeps the same memory limit at every level.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void HistoryBudgetFor_EveryDevice_GrowsOnlyOnADesktop()
    {
        // Arrange
        double?[] memories = [0.25, 0.5, 1, 2, 3, 4, 8, null];
        var phones = memories.SelectMany(gb => new[] { new PageClass(true, gb), new PageClass(null, gb) });
        var others = phones.Concat(memories.Where(gb => gb != 8).Select(gb => new PageClass(false, gb)));
        // Act
        var grown = others.Count(p => DesktopDetail.HistoryBudgetFor(DesktopDetailLevel.Finest, Base(p.MemoryGb), p) != Base(p.MemoryGb));
        var onDesktop = DesktopDetail.HistoryBudgetFor(DesktopDetailLevel.Finer, Base(8), Desk);
        var standard = DesktopDetail.HistoryBudgetFor(null, Base(8), Desk);
        // Assert
        Assert.AreEqual(0, grown);
        Assert.AreEqual(384 * MIB, onDesktop);
        Assert.AreEqual(Base(8), standard);
    }

    /// <summary>
    /// What:  the size of a picture agrees with what was measured.
    /// Why:   Setup would refuse a run that fits, or let through one that cannot be kept.
    /// ELI18: The app knows the size of one picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(6000, 10, 15, 18)]
    [DataRow(9000, 10, 35, 42)]
    [DataRow(6000, 30, 1.5, 3)]
    public void PictureBytes_Grid_AgreesWithTheMeasure(double extent, double cell, double low, double high)
    {
        // Arrange
        // Act
        var mb = DesktopDetail.PictureBytes(extent, cell) / 1e6;
        // Assert
        Assert.IsTrue(mb > low && mb < high, $"{mb} MB");
    }

    /// <summary>
    /// What:  a phone takes the runs with room for three pictures and is refused the others.
    /// Why:   the history of a run would be lost, or a possible run refused.
    /// ELI18: The app refuses a grid that is too large for this phone.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopDetailLevel.Finest, 6000, 4.0, false)]
    [DataRow(DesktopDetailLevel.Finest, 9000, 4.0, false)]
    [DataRow(DesktopDetailLevel.Finest, 6000, 1.0, false)]
    [DataRow(DesktopDetailLevel.Finest, 9000, 1.0, true)]
    [DataRow(DesktopDetailLevel.Finer, 9000, 0.25, false)]
    public void SnapshotRefusal_Phone_KeepsRoomForThree(DesktopDetailLevel level, double extent, double gb, bool refused)
    {
        // Arrange
        // Act
        var r = DesktopDetail.SnapshotRefusal(level, extent, new PageClass(true, gb), Base(gb));
        // Assert
        Assert.AreEqual(refused, r is not null);
    }

    /// <summary>
    /// What:  the refusal says the size, the room and what to choose instead.
    /// Why:   the person could not know how to go on.
    /// ELI18: The message says what you can choose.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopDetailLevel.Finest, 1.0, 0.0, "^This device cannot keep the pictures of 10.m cells over 9.km: each is about 3\\d\\.\\d.MB and its history has room for about 1 \\(6\\d\\.\\d.MB\\)\\. Choose a smaller area or the Finer level\\.$")]
    [DataRow(DesktopDetailLevel.Finest, 4.0, 20.0, "room for less than one")]
    [DataRow(DesktopDetailLevel.Finer, 4.0, 8.0, "Choose a smaller area or the standard detail\\.$")]
    public void SnapshotRefusal_Sentence_SaysWhatToChoose(DesktopDetailLevel level, double gb, double budgetMib, string expected)
    {
        // Arrange
        var budget = budgetMib > 0 ? budgetMib * MIB : Base(gb);
        // Act
        var sentence = DesktopDetail.SnapshotRefusal(level, 9000, new PageClass(true, gb), budget)!.Sentence;
        // Assert
        Assert.IsTrue(Regex.IsMatch(sentence, expected), sentence);
    }

    /// <summary>
    /// What:  a desktop, with its larger budget, takes what a phone cannot.
    /// Why:   the computer that can do the work would be refused.
    /// ELI18: A large computer accepts a larger grid.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void SnapshotRefusal_SameRun_IsTakenByADesktop()
    {
        // Arrange
        var small = 20 * MIB;
        // Act
        var onPhone = DesktopDetail.SnapshotRefusal(DesktopDetailLevel.Finest, 9000, Phone, small);
        var onDesk = DesktopDetail.SnapshotRefusal(DesktopDetailLevel.Finest, 9000, Desk, small);
        // Assert
        Assert.IsTrue(onPhone is not null && onDesk is null);
    }

    private static DeviceRefusalWords? Ask(DesktopDetailLevel level, double extent, PageClass page) =>
        DesktopDetail.DeviceRefusal(level, extent, 4 * 3600, TierRequest.Auto, 8000, page, Base(page.MemoryGb), 60);

    /// <summary>
    /// What:  whether a device can run the grid of a finer run by itself.
    /// Why:   "Continue on this device" would start a run that the system then ends.
    /// ELI18: The app checks that this device has enough memory.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopDetailLevel.Finer, 6000, true, 4.0, false)]
    [DataRow(DesktopDetailLevel.Finest, 9000, true, 4.0, true)]
    [DataRow(DesktopDetailLevel.Finest, 9000, true, 8.0, false)]
    [DataRow(DesktopDetailLevel.Finest, 6000, true, 2.0, true)]
    [DataRow(DesktopDetailLevel.Finest, 6000, false, 8.0, false)]
    public void DeviceRefusal_Device_SaysNoOnlyWhenTheMemoryIsShort(DesktopDetailLevel level, double extent, bool mobile, double gb, bool refused)
    {
        // Arrange
        // Act
        var r = Ask(level, extent, new PageClass(mobile, gb));
        // Assert
        Assert.AreEqual(refused, r is not null);
    }

    /// <summary>
    /// What:  the refusal says what is needed, what the device reports, and offers the standard detail.
    /// Why:   the grid would be lowered without the person knowing.
    /// ELI18: The app says no and offers the standard detail. It does not change the grid itself.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void DeviceRefusal_ShortOfMemory_ExplainsAndOffers()
    {
        // Arrange
        // Act
        var r = Ask(DesktopDetailLevel.Finest, 9000, Phone)!;
        // Assert
        Assert.IsTrue(Regex.IsMatch(r.Sentence, "^This device cannot run the 10.m grid of this run by itself: it needs about 1\\.9.GB of memory, it reports about 4 GB, and about a third of that is what an app can use\\. It would not be switched to a coarser grid for you\\.$"), r.Sentence);
        Assert.AreEqual("This device cannot run the 10\u00a0m grid of this run.", r.Short);
        Assert.AreEqual("Set up at the standard detail", r.Action);
    }

    /// <summary>
    /// What:  a device that reports no memory is taken as 3 GB, and the sentence says so.
    /// Why:   the person would think the figure came from their device.
    /// ELI18: If the device does not say its memory, the app says what it assumes.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void DeviceRefusal_UnknownMemory_AssumesThreeGigabytes()
    {
        // Arrange
        // Act
        var r = Ask(DesktopDetailLevel.Finest, 9000, new PageClass(null, null))!;
        // Assert
        Assert.Contains("it reports no memory size, so 3 GB is assumed", r.Sentence);
    }

    private static ScenarioData Run(DesktopDetailLevel? level, double extent)
    {
        var sc = Marks.Scenario();
        sc.Extent = extent;
        sc.Duration = 4 * 3600;
        sc.Options.FireCellSize = level is null ? 30 : DesktopDetail.LevelCellM(level.Value);
        sc.Options.MaxEmbers = level is null ? 2000 : 8000;
        sc.Options.DesktopDetail = level;
        return sc;
    }

    private static NavigatorLike Nav(string agent, bool mobile, double gb) => new() { UserAgent = agent, MobileHint = mobile, DeviceMemory = gb };

    /// <summary>
    /// What:  a run with the standard detail asks for no history budget of its own and is never refused.
    /// Why:   the session of an ordinary run would change.
    /// ELI18: A standard run works as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void MaxBytes_StandardDetail_AsksForNothing()
    {
        // Arrange
        var run = Run(null, 9000);
        var old = Nav(Pixel, true, 1);
        // Act
        var (bytes, refusal) = (DesktopDetailRun.MaxBytes(run, old), DesktopDetailRun.ContinueRefusal(run, old));
        // Assert
        Assert.IsTrue(bytes is null && refusal is null);
    }

    /// <summary>
    /// What:  a finer run gets today's budget on a phone and 384 MiB on a laptop.
    /// Why:   a phone would keep more pictures than it can.
    /// ELI18: Only the large computer gets more memory for the pictures.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopDetailLevel.Finer, Pixel, true, 8.0)]
    [DataRow(DesktopDetailLevel.Finest, Pixel, true, 1.0)]
    [DataRow(DesktopDetailLevel.Finest, Linux, false, 8.0)]
    public void MaxBytes_FinerRun_FollowsTheDevice(DesktopDetailLevel level, string agent, bool mobile, double gb)
    {
        // Arrange
        var expected = mobile ? Base(gb) : 384 * MIB;
        // Act
        var bytes = DesktopDetailRun.MaxBytes(Run(level, 6000), Nav(agent, mobile, gb));
        // Assert
        Assert.AreEqual(expected, bytes);
    }

    /// <summary>
    /// What:  from the scenario alone, whether this device can take the run over.
    /// Why:   the question would be asked with another grid than the run's.
    /// ELI18: The app reads the grid of your run.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DesktopDetailLevel.Finest, 9000, Pixel, true, 4.0, true)]
    [DataRow(DesktopDetailLevel.Finest, 9000, Pixel, true, 8.0, false)]
    [DataRow(DesktopDetailLevel.Finest, 6000, Linux, false, 8.0, false)]
    [DataRow(DesktopDetailLevel.Finest, 6000, Pixel, true, 1.0, true)]
    [DataRow(DesktopDetailLevel.Finer, 6000, Pixel, true, 4.0, false)]
    public void ContinueRefusal_FinerRun_FollowsTheDevice(DesktopDetailLevel level, double extent, string agent, bool mobile, double gb, bool refused)
    {
        // Arrange
        // Act
        var r = DesktopDetailRun.ContinueRefusal(Run(level, extent), Nav(agent, mobile, gb));
        // Assert
        Assert.AreEqual(refused, r is not null);
    }
}
