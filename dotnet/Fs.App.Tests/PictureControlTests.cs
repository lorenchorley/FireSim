// The picture settings and the open map (Fs.App/PictureControl.cs).
using Fs.App.Contracts;
using Fs.Map;

namespace Fs.App.Tests;

[TestClass]
public sealed class PictureControlTests
{
    private sealed class FakeMap : IPictureMap
    {
        public List<string> Looks { get; } = [];
        public List<MapPicture> Pictures { get; } = [];
        public LookCost[]? Costs { get; set; }
        public Task SetLooks(string[] ids) { Looks.Add(string.Join(' ', ids)); return Task.CompletedTask; }
        public Task SetPicture(MapPicture picture) { Pictures.Add(picture); return Task.CompletedTask; }
        public Task<LookCost[]> MeasureLooks(IReadOnlyList<string[]> sets, int detail, int maxMs) => Task.FromResult(Costs ?? [.. sets.Select((s, i) => new LookCost(s, 5 + (i * 0.1), 7 + (i * 0.1), null))]);
        public Task<PictureCost[]> TestPicture(double[] sharpness, int ms) => Task.FromResult(sharpness.Select(s => new PictureCost(s, 10, 12)).ToArray());
        public Task StopMeasuring() => Task.CompletedTask;
        public double BurningKm { get; set; } = GraphicsModel.FIRE_FROM_KM;
        public Task<string?> GraphicsChip() => Task.FromResult<string?>("chip");
        public event Action<string>? Lowered;
        public event Action<int, int>? Measured { add { } remove { } }
        public void Lower(string what) => Lowered?.Invoke(what);
    }

    private sealed class FakeWarmth : IPhoneWarmth
    {
        public PhoneWarmth Now { get; private set; } = PhoneWarmth.Cool;
        public event Action? Changed;
        public void Become(PhoneWarmth now) { Now = now; Changed?.Invoke(); }
    }

    private sealed class HandClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UnixEpoch;
    }

    private sealed class Rig
    {
        public SettingsStore Settings { get; }
        public Prefs Prefs { get; } = new(new MemoryPreferenceStore());
        public FakeMap Map { get; } = new();
        public FakeWarmth Warmth { get; } = new();
        public HandClock Clock { get; } = new();
        public List<PictureNotice> Notices { get; } = [];
        public List<StartLayers> Layers { get; } = [];
        public PictureControl Control { get; }

        public Rig(bool computer)
        {
            Settings = new SettingsStore(Prefs);
            Settings.Init();
            Control = new PictureControl(Settings, Prefs, Map, Warmth, Clock, computer, "medium", PictureStart.Of(Settings.Get(), Prefs, computer, "medium"), Layers.Add, Notices.Add);
        }
    }

    /// <summary>
    /// What:  a switch in Settings reaches the open map.
    /// Why:   the map would change only after the next build, or never.
    /// ELI18: The person changes a switch. The map gets the new list at once.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Apply_PlainChosenOnAComputer_SendsAnEmptyListToTheMap()
    {
        // Arrange
        var rig = new Rig(computer: true);

        // Act
        rig.Settings.Set(s => s with { Graphics = s.Graphics with { Quality = GraphicsQuality.Plain } });

        // Assert
        CollectionAssert.AreEqual(new[] { "" }, rig.Map.Looks);
    }

    /// <summary>
    /// What:  a view that is open on the map stays when a setting changes.
    /// Why:   the heat camera would close by itself when somebody changes a switch.
    /// ELI18: Two places switch looks. The one must not undo the other.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task ShowView_ThenAnotherQuality_KeepsTheView()
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Settings.Set(s => s with { Graphics = s.Graphics with { Quality = GraphicsQuality.Plain } });

        // Act
        await rig.Control.ShowView("g9", true); // stands for a view, none is built yet

        // Assert
        Assert.AreEqual("g9", rig.Map.Looks[^1]);
    }

    /// <summary>
    /// What:  opening a second view closes the first one in the same change of the map.
    /// Why:   the heat camera and the training lines would lie over each other, or the normal picture would flash in between.
    /// ELI18: One view is open at a time. The person opens another one. The map changes one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task SwitchView_WhileAnotherIsOpen_ChangesTheMapOnce()
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Settings.Set(s => s with { Graphics = s.Graphics with { Quality = GraphicsQuality.Plain } });
        await rig.Control.SwitchView("h20");
        rig.Map.Looks.Clear();

        // Act
        await rig.Control.SwitchView("j20");

        // Assert
        CollectionAssert.AreEqual(new[] { "j20" }, rig.Map.Looks);
    }

    /// <summary>
    /// What:  closing the view gives the looks of the settings back.
    /// Why:   the heat camera could not be left.
    /// ELI18: The person closes the special view. The map must look as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task SwitchView_ToNone_GivesTheChosenLooksBack()
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Settings.Set(s => s with { Graphics = s.Graphics with { Quality = GraphicsQuality.Light } });
        var chosen = rig.Map.Looks[^1];
        await rig.Control.SwitchView("h20");

        // Act
        await rig.Control.SwitchView(null);

        // Assert
        Assert.AreEqual(chosen, rig.Map.Looks[^1]);
    }

    /// <summary>
    /// What:  a slow map is reported once.
    /// Why:   a slow computer would show the same notice again and again.
    /// ELI18: The map is slow three times. The person reads it one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void OnLowered_ThreeTimesOnAComputer_ShowsOneNotice()
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Clock.UtcNow += PictureControl.QUIET;

        // Act
        rig.Map.Lower("detail");
        rig.Map.Lower("sharpness");
        rig.Map.Lower("detail");

        // Assert
        CollectionAssert.AreEqual(new[] { new PictureNotice(PictureControl.SLOWER, false) }, rig.Notices);
    }

    /// <summary>
    /// What:  a map that has just been opened reports nothing.
    /// Why:   every start would show a notice, because a new map is slow for a moment.
    /// ELI18: The map needs a moment to get ready. This is not a slow map.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void OnLowered_RightAfterTheStart_ShowsNoNotice()
    {
        // Arrange
        var rig = new Rig(computer: true);

        // Act
        rig.Map.Lower("detail");

        // Assert
        Assert.IsEmpty(rig.Notices);
    }

    /// <summary>
    /// What:  a map that stays too slow offers the plain picture, also right after the start.
    /// Why:   a weak computer would stay slow, and the person would not know what helps.
    /// ELI18: The least detail is still too slow. The notice has a button for the plain picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void OnLowered_TooSlowRightAfterTheStart_OffersThePlainPicture()
    {
        // Arrange
        var rig = new Rig(computer: true);

        // Act
        rig.Map.Lower("tooSlow");

        // Assert
        Assert.IsTrue(rig.Notices.Single().OfferPlain);
    }

    /// <summary>
    /// What:  what the map lowered is known until the person changes how it draws.
    /// Why:   Settings would not say it, or would still say it after the change that solved it.
    /// ELI18: The map made its picture simpler. The person then chooses another quality. The old message goes away.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(false, "detail")]
    [DataRow(true, "")]
    public void LoweredByItself_AfterADrop_HoldsUntilTheNextChoice(bool chooses, string expected)
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Map.Lower("detail");

        // Act
        if (chooses) rig.Control.UsePlain();

        // Assert
        Assert.AreEqual(expected, string.Join(' ', rig.Control.LoweredByItself));
    }

    /// <summary>
    /// What:  the button of that notice switches all looks off.
    /// Why:   the button would do nothing and the map would stay slow.
    /// ELI18: The person presses the button. The map draws the plain picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void UsePlain_LooksOn_SwitchesThemOff()
    {
        // Arrange
        var rig = new Rig(computer: true);

        // Act
        rig.Control.UsePlain();

        // Assert
        Assert.AreEqual("", rig.Map.Looks.Single());
    }

    /// <summary>
    /// What:  a warm phone gets a simpler picture at once.
    /// Why:   the phone would get hotter, and then the simulation gets slow.
    /// ELI18: The phone says that it is warm. The map draws fewer and smaller pictures.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void OnWarmth_PhoneGetsHot_LowersThePicture()
    {
        // Arrange
        var rig = new Rig(computer: false);

        // Act
        rig.Warmth.Become(PhoneWarmth.Hot);

        // Assert
        Assert.AreEqual((15, 0.5), (rig.Map.Pictures[^1].MaxFps!.Value, rig.Map.Pictures[^1].Sharpness));
    }

    /// <summary>
    /// What:  a warm phone changes nothing when the person switched this off.
    /// Why:   the switch would do nothing.
    /// ELI18: The person does not want a simpler picture. The program respects this.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void OnWarmth_SwitchedOff_LeavesThePicture()
    {
        // Arrange
        var rig = new Rig(computer: false);
        rig.Settings.Set(s => s with { Phone = s.Phone with { LowerWhenWarm = false } });

        // Act
        rig.Warmth.Become(PhoneWarmth.Hot);

        // Assert
        Assert.IsEmpty(rig.Map.Pictures);
    }

    /// <summary>
    /// What:  a part that is switched off on a phone leaves the open map.
    /// Why:   the smoke would stay until the next run.
    /// ELI18: The person switches the smoke off. The map stops drawing it at once.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Apply_SmokeOffOnAPhone_SwitchesTheLayerOff()
    {
        // Arrange
        var rig = new Rig(computer: false);
        var now = PhoneModel.Resolve(rig.Settings.Get(), null, "medium");

        // Act
        rig.Settings.Set(s => PhoneModel.Change(s, now, p => p with { Smoke = PartLevel.Off }));

        // Assert
        Assert.AreEqual(new StartLayers(Smoke: false), rig.Layers.Single());
    }

    /// <summary>
    /// What:  after a fast measurement the start value is "Everything".
    /// Why:   the measurement would have no effect on the map.
    /// ELI18: The computer is fast. The map now draws everything.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task Measure_FastComputer_StartsWithEverything()
    {
        // Arrange
        var rig = new Rig(computer: true);

        // Act
        await rig.Control.Measure();

        // Assert
        Assert.AreEqual(0, rig.Map.Pictures.Single().Detail); // the finest detail belongs to "Everything" only
    }

    /// <summary>
    /// What:  the fire on the map is saved with the measurement.
    /// Why:   a fast measurement of a small fire would start the map with everything, too slow in a large fire.
    /// ELI18: The program measures with a small fire. It remembers that the fire was small.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task Measure_SmallFire_SavesItsLength()
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Map.BurningKm = 1.5;

        // Act
        await rig.Control.Measure();

        // Assert
        Assert.AreEqual(1.5, LookMeasurement.Load(rig.Prefs)!.FireKm);
    }

    /// <summary>
    /// What:  a stopped measurement saves nothing.
    /// Why:   Settings would show costs that nobody measured.
    /// ELI18: The person stops the measurement. The program forgets it.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task Measure_Stopped_SavesNothing()
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Map.Costs = [];

        // Act
        await rig.Control.Measure();

        // Assert
        Assert.IsNull(LookMeasurement.Load(rig.Prefs));
    }

    /// <summary>
    /// What:  after the test of a fast phone, "Automatic" is the best picture.
    /// Why:   the test would have no effect on the map.
    /// ELI18: The phone is fast. The map now draws 60 pictures per second.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task Test_FastPhone_AutomaticFollowsIt()
    {
        // Arrange
        var rig = new Rig(computer: false);

        // Act
        await rig.Control.Test();

        // Assert
        Assert.AreEqual(60, rig.Map.Pictures[^1].MaxFps);
    }

    /// <summary>
    /// What:  after the map is closed, a changed setting reaches it no more.
    /// Why:   calls to a map that is gone would fail.
    /// ELI18: The map is closed. Nobody talks to it any more.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Dispose_ThenAChange_SendsNothing()
    {
        // Arrange
        var rig = new Rig(computer: true);
        rig.Control.Dispose();

        // Act
        rig.Settings.Set(s => s with { Graphics = s.Graphics with { Quality = GraphicsQuality.Plain } });

        // Assert
        Assert.IsEmpty(rig.Map.Looks);
    }
}
