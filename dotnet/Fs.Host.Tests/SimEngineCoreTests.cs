// The real simulation behind the session thread. The guards in front of it are in SessionTests; a whole session on both
// hosts is in dotnet/conformance/real-session.mjs.
using System.Runtime.CompilerServices;
using System.Text;
using Fs.Host;
using Fs.Scenario.Data;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Core;
using Fs.Solver.Sim;

namespace Fs.Host.Tests;

[TestClass]
public sealed class SimEngineCoreTests
{
    private sealed class Port : IEngineCorePort
    {
        public CancellationTokenSource Stop { get; } = new();
        public List<string> Errors { get; } = [];
        public List<byte[]> Frames { get; } = [];
        public void Post(byte[] frame) => Frames.Add(frame);
        public void PostError(string message) => Errors.Add(message);
        public Queue<Action> Next { get; } = [];
        public void Schedule(Action next) => Next.Enqueue(next);
        public CancellationToken Stopping => Stop.Token;
    }

    private static byte[] Frame(string header)
    {
        var json = Encoding.UTF8.GetBytes(header);
        var frame = new byte[(4 + json.Length + 7) / 8 * 8];
        BitConverter.TryWriteBytes(frame, json.Length);
        json.CopyTo(frame, 4);
        return frame;
    }

    /// <summary>
    /// What:  a fire whose fields are not those of the protocol.
    /// Why:   the exception would end the session and the run with it.
    /// ELI18: The page sends a wrong message. The host says so. The simulation goes on.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void Handle_FieldOfTheWrongKind_SaysThatItCouldNotReadTheMessage()
    {
        // Arrange
        var port = new Port();
        using var core = SimEngineCore.Create()(port);
        // Act
        core.Handle("run", Frame("""{"type":"run","until":"soon"}"""));
        // Assert
        Assert.HasCount(1, port.Errors);
        StringAssert.StartsWith(port.Errors[0], "The desktop could not read a message: ");
    }

    /// <summary>
    /// What:  a message of a type that the protocol does not have.
    /// Why:   a newer page would get an error for a message that the TypeScript host leaves alone.
    /// ELI18: The simulation does not know this message. It says nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void Handle_UnknownType_SaysNothing()
    {
        // Arrange
        var port = new Port();
        using var core = SimEngineCore.Create()(port);
        // Act
        core.Handle("dance", Frame("""{"type":"dance"}"""));
        // Assert
        Assert.IsEmpty(port.Errors);
    }

    /// <summary>
    /// What:  a picture that the codec refuses to write.
    /// Why:   the page would wait for a picture that never comes, with no word about it.
    /// ELI18: The host cannot send a picture. It sends a sentence instead.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void Post_MessageTheCodecRefuses_SendsTheSentenceInstead()
    {
        // Arrange
        var port = new Port();
        using var core = SimEngineCore.Create()(port);
        var snapshot = (SimSnapshot)RuntimeHelpers.GetUninitializedObject(typeof(SimSnapshot));
        snapshot.Layers = new OrderedDictionary<string, float[]> { ["$ta"] = [1] };
        // Act
        ((IHostPort)core).Post(new FromWorker.Snapshot { SimSnapshot = snapshot });
        // Assert
        CollectionAssert.AreEqual(new[] { SimEngineCore.CannotSendMessage }, port.Errors);
    }

    /// <summary>
    /// What:  the cards in the pictures of half an hour of a real fire, without those that the forecast gives before the start.
    /// Why:   a host made without the explanations would send a fire and never a card about it.
    /// ELI18: The desktop computes a fire. It must also send at least one card that explains the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public async Task Handle_RunWithAFire_SendsACardAboutTheFire()
    {
        // Arrange
        var scenario = await Katoomba(TierRequest.Fast);
        var port = new Port();
        using var core = SimEngineCore.Create(new SimulationOptions { MinSnapshotWallMs = 0 })(port);
        var fire = new Ignition { Id = "a", Kind = IgnitionKind.Point, Points = [(-500, 300)], Time = 0, Radius = 60, Origin = IgnitionOrigin.Observed };
        // Act
        ToWorker[] messages = [new ToWorker.Init { Scenario = scenario }, new ToWorker.Ignite { Ignition = fire }, new ToWorker.Run { Until = 1800 }];
        foreach (var m in messages) core.Handle(m.Type, Codec.EncodeMessage(m));
        while (port.Next.TryDequeue(out var next)) next();
        // Assert
        var said = port.Frames.Select(f => Codec.DecodeMessage(f)).ToList();
        var forecast = said.OfType<FromWorker.Ready>().Single().ForecastInsights.Select(i => i.Id);
        Assert.IsNotEmpty(said.OfType<FromWorker.Snapshot>().Last().SimSnapshot.Insights.Select(i => i.Id).Except(forecast), string.Join("; ", port.Errors));
    }

    /// <summary>
    /// What:  the part of the simulation that waits its turn when the session ends.
    /// Why:   a page that left would keep a thread busy until the air has settled, which takes long on the full detail.
    /// ELI18: The page is gone. The simulation stops at once and sends nothing more.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public async Task Schedule_SessionHasEnded_StopsAndSendsNothing()
    {
        // Arrange
        var scenario = await Katoomba(TierRequest.Standard);
        var port = new Port();
        using var core = SimEngineCore.Create()(port);
        core.Handle("init", Codec.EncodeMessage(new ToWorker.Init { Scenario = scenario }));
        var sent = port.Frames.Count;
        // Act
        port.Stop.Cancel();
        while (port.Next.TryDequeue(out var next)) next();
        // Assert
        Assert.AreEqual((sent, 0, false), (port.Frames.Count, port.Errors.Count, core.IsReady));
    }

    /// <summary>3 km of the bundled ground of Katoomba on a hot day.</summary>
    private static async Task<ScenarioData> Katoomba(TierRequest tier)
    {
        Assets.SetNodePublicDir(PublicFolder());
        var scenario = await Fs.Scenario.Build.BuildScenario(new Fs.Scenario.ScenarioRequest
        {
            Centre = new LatLon { Lat = -33.715, Lon = 150.285 }, Extent = 3000, DemoSiteId = "katoomba", Duration = 3600, Online = false,
            Weather = new Fs.Scenario.WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = 1_766_199_600_000 },
            Options = new Fs.Scenario.SimOptionsPatch { Tier = tier },
        });
        scenario.Context = null; // the page keeps the places to itself
        return scenario;
    }

    private static string PublicFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "public", "demo"))) return Path.Combine(dir.FullName, "public");
        throw new DirectoryNotFoundException("public/demo");
    }
}
