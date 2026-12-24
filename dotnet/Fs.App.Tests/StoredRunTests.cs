// Which stored pictures the playback uses, the run kept in memory, and the colours shared with the map.
using Fs.App.Analysis;

namespace Fs.App.Tests;

[TestClass]
public sealed class StoredRunTests
{
    private static readonly double[] EveryMinute = [.. Enumerable.Range(0, 61).Select(m => m * 60.0)];

    /// <summary>
    /// What:  the next picture at three speeds, for a run with a picture every minute.
    /// Why:   at high speed the program would send ten pictures a second and the film would stutter.
    /// ELI18: A fast film uses fewer pictures. A slow film uses each picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Playback")]
    [DataRow(1.0, 1)]
    [DataRow(240.0, 1)]
    [DataRow(1200.0, 5)]
    public void Next_Speed_LeavesPicturesOutOnlyWhenTooFast(double speed, int expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var next = PlaybackPlan.Next(EveryMinute, 0, speed);

        // Assert
        Assert.AreEqual(expected, next);
    }

    /// <summary>
    /// What:  the pictures used at a very high speed up to the end.
    /// Why:   the film would stop before the end of the run.
    /// ELI18: The last picture is always shown, at every speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Playback")]
    public void Next_VeryFast_StillReachesTheLastPicture()
    {
        // Arrange
        var used = new List<int>();

        // Act
        for (int? i = 0; i is { } at; i = PlaybackPlan.Next(EveryMinute, EveryMinute[at], 5000)) used.Add(at);

        // Assert
        Assert.AreEqual(60, used[^1]);
    }

    /// <summary>
    /// What:  the picture for a time between two pictures, and before the first.
    /// Why:   a jump in time would show a later fire.
    /// ELI18: For 2 minutes 30 the program starts from the picture of minute 2.
    /// </summary>
    [TestMethod]
    [TestCategory("Playback")]
    [DataRow(150.0, 2)]
    [DataRow(-5.0, 0)]
    [DataRow(1e9, 60)]
    public void At_Time_GivesThePictureAtOrBeforeIt(double time, int expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var index = PlaybackPlan.At(EveryMinute, time);

        // Assert
        Assert.AreEqual(expected, index);
    }

    /// <summary>
    /// What:  a run that went back to minute 1 and was calculated again.
    /// Why:   the film would mix pictures of the old and of the new fire.
    /// ELI18: If you go back and change something, the old pictures after that time must go away.
    /// </summary>
    [TestMethod]
    [TestCategory("Playback")]
    public async Task Add_AfterGoingBack_DropsTheOldPictures()
    {
        // Arrange
        var run = await DemoRun();
        var minuteOne = await run.Snapshot(1);

        // Act
        run.Add(minuteOne);

        // Assert
        CollectionAssert.AreEqual(new double[] { 0, minuteOne.Time }, run.Times.ToArray());
    }

    /// <summary>
    /// What:  a picture of the demo engine, written into the store and read back.
    /// Why:   the section and the comparison would work on other numbers than the map shows.
    /// ELI18: What goes into the store must come out the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Playback")]
    public async Task Snapshot_OfAStoredPicture_GivesTheSameFire()
    {
        // Arrange
        var run = await DemoRun(out var last);

        // Act
        var read = await run.Snapshot(run.Times.Count - 1);

        // Assert
        CollectionAssert.AreEqual(last().Fire.ArrivalTime, read.Fire.ArrivalTime);
    }

    /// <summary>
    /// What:  every colour of the keys, looked for in the file the map draws with.
    /// Why:   the key and the picture could drift apart.
    /// ELI18: The colours next to the picture must be the colours in the picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void AirColours_AreTheColoursOfTheMap()
    {
        // Arrange
        var map = Repo.Read("dotnet/Fs.Map/bridge/air/airColours.ts");
        string[] mine = [AirColours.Sinking, AirColours.Level, AirColours.Rising, .. AirColours.Section, .. AirColours.Difference, AirColours.Both, AirColours.OnlyLight, AirColours.OnlyDark];

        // Act
        var missing = mine.Where(c => !map.Contains($"'{c}'", StringComparison.Ordinal)).ToList();

        // Assert
        Assert.IsEmpty(missing);
    }

    private static Task<MemoryRun> DemoRun() => DemoRun(out _);

    private static Task<MemoryRun> DemoRun(out Func<SimSnapshot> last)
    {
        SimSnapshot? newest = null;
        last = () => newest!;
        return Make();

        async Task<MemoryRun> Make()
        {
            var clock = new FixedClock(new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero));
            var scenario = await new MockScenarioBuilder(clock) { Pace = 0 }.BuildScenario(new ScenarioRequest
            {
                Name = "Katoomba", Centre = new LatLon { Lat = -33.715, Lon = 150.285 }, Extent = 3000, DemoSiteId = "katoomba",
                Weather = new WeatherMode.Preset("hot-nw-sw-change", Format.ZonedTime("2026-01-15", 11)), Duration = 3600,
            }, _ => { });
            var run = new MemoryRun("demo", new FrameEncoder());
            var done = new TaskCompletionSource();
            using var sim = new MockSimController();
            sim.OnSnapshot(s =>
            {
                newest = s;
                run.Add(s);
                if (s.Time >= 3600) done.TrySetResult();
            });
            await sim.Init(scenario);
            sim.Ignite(new Ignition { Id = "i1", Kind = IgnitionKind.Point, Points = [(-800, -600)], Time = 0, Origin = IgnitionOrigin.Observed, Radius = 60 });
            sim.Run(3600);
            await done.Task.WaitAsync(TimeSpan.FromSeconds(60));
            return run;
        }
    }
}
