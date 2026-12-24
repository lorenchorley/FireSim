// src/sim/remote/RemoteSimController.test.ts and detect.test.ts: the desktop link client on a socket and an HTTP answer
// that the test controls.
using System.Net;
using System.Text;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class RemoteSimControllerTests
{
    const string Url = "ws://desk:4300/__firesim/engine";
    const string Closed = "The desktop connection closed.";
    const string Unreadable = "The desktop sent a message this page could not read.";

    sealed class FakeSocket : ISocketLike
    {
        public readonly List<object> Sent = [];
        public int? ClosedWith;
        public int ReadyState { get; private set; }
        public Action? OnOpen { get; set; }
        public Action<object>? OnMessage { get; set; }
        public Action<int, string?>? OnClose { get; set; }
        public Action? OnError { get; set; }
        public void Send(string data) => Sent.Add(data);
        public void Send(byte[] data) => Sent.Add(data);
        public void Close(int? code = null, string? reason = null)
        {
            ClosedWith = code ?? 1005;
            ReadyState = 3;
        }
        // The server's side, driven by the test.
        public void Open()
        {
            ReadyState = 1;
            OnOpen?.Invoke();
        }
        public void Say(object data) => OnMessage?.Invoke(data);
        public void Frame(WireMessage msg) => Say(Codec.EncodeMessage(msg));
        public void Welcome(int protocol = 2) => Say($"{{\"type\":\"welcome\",\"session\":\"abc123\",\"protocol\":{protocol},\"name\":\"Test desk\",\"cores\":8,\"node\":\"22.22.0\",\"sessions\":1,\"maxSessions\":3}}");
        public void HangUp(int code, string? reason = null)
        {
            ReadyState = 3;
            OnClose?.Invoke(code, reason);
        }
        public WireMessage[] Messages() => Sent.OfType<byte[]>().Select(b => Codec.DecodeMessage(b)).ToArray();
    }

    /// <summary>Timers that run when the test says so.</summary>
    sealed class Timers : TimeProvider
    {
        sealed class Timer(Timers owner, TimerCallback callback, object? state, TimeSpan due, TimeSpan period) : ITimer
        {
            public TimeSpan Due = owner.Now + due;
            public bool Change(TimeSpan dueTime, TimeSpan newPeriod) => false;
            public void Dispose() => owner._live.Remove(this);
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
            public void Fire()
            {
                if (period == Timeout.InfiniteTimeSpan) Dispose();
                else Due += period;
                callback(state);
            }
        }
        readonly List<Timer> _live = [];
        TimeSpan Now;
        public int Count => _live.Count;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var t = new Timer(this, callback, state, dueTime, period);
            _live.Add(t);
            return t;
        }
        public void Advance(double ms)
        {
            TimeSpan to = Now + TimeSpan.FromMilliseconds(ms);
            while (_live.Where(t => t.Due <= to).MinBy(t => t.Due) is { } next)
            {
                Now = next.Due;
                next.Fire();
            }
            Now = to;
        }
    }

    sealed record Session(RemoteSimController Controller, FakeSocket Socket, List<string> Errors, Timers Timers);

    static Task Connect(RemoteSimController c, FakeSocket s, Timers? timers = null, string code = "ABCD2345") =>
        c.Connect(new RemoteConnectOptions { Url = Url, Code = code, SocketFactory = _ => s, Time = timers });

    static async Task<Session> Connected()
    {
        var c = new RemoteSimController();
        var s = new FakeSocket();
        var timers = new Timers();
        Task p = Connect(c, s, timers);
        s.Open();
        s.Welcome();
        await p;
        var errors = new List<string>();
        c.OnError(errors.Add);
        return new Session(c, s, errors, timers);
    }

    static ScenarioData Small() => Synthetic(extent: 1500);

    static async Task<Exception> Failure(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception e)
        {
            return e;
        }
        Assert.Fail("no failure");
        return null!;
    }

    static async Task<Exception> Outcome(int code, string? reason = null)
    {
        var s = new FakeSocket();
        Task p = Connect(new RemoteSimController(), s, new Timers(), "X");
        s.Open();
        s.HangUp(code, reason);
        return await Failure(p);
    }

    /// <summary>
    /// What:  Connect says hello with the code as a text frame, ends on the welcome and sends a first ping.
    /// Why:   no desktop accepts the app.
    /// ELI18: The app gives the code to the desktop, and the desktop says welcome.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Connect_Welcome_SaysHelloAndPings()
    {
        // Arrange
        var c = new RemoteSimController();
        var s = new FakeSocket();
        Task p = Connect(c, s, new Timers());
        int beforeOpen = s.Sent.Count;

        // Act
        s.Open();
        object hello = s.Sent.Single();
        s.Welcome();
        await p;

        // Assert
        Assert.AreEqual(0, beforeOpen);
        Assert.AreEqual("{\"type\":\"hello\",\"protocol\":2,\"code\":\"ABCD2345\"}", hello);
        Assert.AreEqual("abc123", c.Session);
        Assert.AreEqual("Test desk", c.Info!.Name);
        Assert.AreEqual(8, c.Info.Cores);
        Assert.AreEqual(3, c.Info.MaxSessions);
        Assert.IsNull(c.RttMs());
        Assert.IsInstanceOfType<WireControl.Ping>(s.Messages().Single());
    }

    /// <summary>
    /// What:  a close code before the welcome becomes the right failure.
    /// Why:   the app tells the user that the code is wrong when the desktop is full, or the reverse.
    /// ELI18: The app tells you why the desktop said no.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow(4401, "That code was not right.")]
    [DataRow(4429, "Too many wrong codes from this device. Try again in a minute.")]
    [DataRow(4503, "The desktop has no free session.")]
    [DataRow(1006, "Could not reach the desktop.")]
    [DataRow(1000, "Could not reach the desktop.")]
    [DataRow(4400, "Could not reach the desktop.")]
    [DataRow(1011, "Could not reach the desktop.")]
    public async Task Connect_CloseBeforeWelcome_FailsWithTheSentenceOfTheCode(int code, string message)
    {
        // Arrange
        bool auth = code is 4401 or 4429;

        // Act
        Exception e = await Outcome(code);

        // Assert
        Assert.AreEqual(message, e.Message);
        Assert.AreEqual(auth, e is RemoteAuthError);
    }

    /// <summary>
    /// What:  a refusal for the version of the link names both versions, and only with a well formed reason.
    /// Why:   the app says "no desktop" when the user only has to update.
    /// ELI18: If the two programs are of different ages, the app says which versions they are.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Connect_VersionRefusal_NamesBothVersions()
    {
        // Arrange
        string?[] bad = [null, "", "protocol", "protocol x", "protocol 99999", "protocol 3 and more", "wrong code"];

        // Act
        Exception old = await Outcome(4426, "protocol 3");
        var others = new List<Exception>();
        foreach (string? reason in bad) others.Add(await Outcome(4426, reason));
        var s = new FakeSocket();
        Task p = Connect(new RemoteSimController(), s, new Timers());
        s.Open();
        s.Welcome(3);
        Exception welcomed = await Failure(p);

        // Assert
        Assert.IsInstanceOfType<RemoteVersionError>(old);
        Assert.AreEqual(2, ((RemoteVersionError)old).PageProtocol);
        Assert.AreEqual(3, ((RemoteVersionError)old).HostProtocol);
        foreach (Exception e in others) Assert.AreEqual("Could not reach the desktop.", e.Message);
        Assert.AreEqual(3, ((RemoteVersionError)welcomed).HostProtocol);
    }

    /// <summary>
    /// What:  Connect fails after 10 s without a welcome.
    /// Why:   the app waits for ever for a desktop that says nothing.
    /// ELI18: The app stops waiting after ten seconds.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Connect_NoWelcome_FailsAfterTenSeconds()
    {
        // Arrange
        var s = new FakeSocket();
        var timers = new Timers();
        Task p = Connect(new RemoteSimController(), s, timers);
        s.Open();

        // Act
        timers.Advance(9_999);
        bool early = p.IsCompleted;
        timers.Advance(2);
        Exception e = await Failure(p);

        // Assert
        Assert.IsFalse(early);
        Assert.AreEqual("The desktop did not answer.", e.Message);
        Assert.AreEqual(1000, s.ClosedWith);
    }

    /// <summary>
    /// What:  calls go out as codec frames, the scenario without the places context, and events come in.
    /// Why:   the desktop does not get what the user did, or the screen does not get what the desktop computed.
    /// ELI18: The app and the desktop talk with the same messages as inside one program.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Calls_AfterTheWelcome_GoOutAsFramesAndEventsComeIn()
    {
        // Arrange
        var link = await Connected();
        var (c, s) = (link.Controller, link.Socket);
        var events = new List<string>();
        c.OnReady(_ => events.Add("ready"));
        c.OnSnapshot(x => events.Add($"snapshot {x.Time}"));
        c.OnStatus(x => events.Add($"status {x.Time} {x.Running}"));
        c.OnRewound(t => events.Add($"rewound {t}"));
        ScenarioData scenario = Synthetic([PointIgnition("a", 0, 0, 0, 30)], extent: 1500);
        scenario.Context = Places.EmptyContext(scenario.Origin);

        // Act
        Task<Insight[]> ready = c.Init(scenario);
        c.Run(600);
        c.Pause();
        c.Ignite(PointIgnition("b", 5, 5, 10, 20));
        c.Rewind(60);
        c.SetOption(SimOptionKey.MaxStepS, 3);
        c.SetQuality(QualityTier.High);
        c.RemoveEdit("e");
        c.RemoveIgnition("b");
        _ = c.Explain(1, 2, 30);
        WireMessage[] sent = s.Messages();
        s.Frame(new FromWorker.Ready { ForecastInsights = [] });
        Insight[] forecast = await ready;
        s.Frame(new FromWorker.Status { Time = 5, Running = true, Speed = 100 });
        s.Frame(new FromWorker.Rewound { Time = 60 });

        // Assert
        CollectionAssert.AreEqual(
            new[] { "ping", "init", "run", "pause", "ignite", "rewind", "setOption", "setQuality", "removeEdit", "removeIgnition", "explain" },
            sent.Select(m => m.Type).ToArray());
        var init = (ToWorker.Init)sent[1];
        Assert.AreEqual(scenario.Id, init.Scenario.Id);
        Assert.IsNull(init.Scenario.Context);
        Assert.IsNotNull(scenario.Context);
        var explain = (ToWorker.Explain)sent[10];
        Assert.AreEqual(1, explain.ReqId);
        Assert.AreEqual(30, explain.Time);
        Assert.IsEmpty(forecast);
        CollectionAssert.AreEqual(new[] { "ready", "status 5 True", "rewound 60" }, events);
    }

    /// <summary>
    /// What:  a ping goes out every 5 s, the answer gives the round trip, and no ping follows Dispose.
    /// Why:   the link quality is never measured, or a dead controller keeps a timer.
    /// ELI18: The app asks "are you there" every five seconds.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Ping_EveryFiveSeconds_MeasuresTheRoundTripUntilDispose()
    {
        // Arrange
        var link = await Connected();
        var (c, s) = (link.Controller, link.Socket);
        var first = (WireControl.Ping)s.Messages().Single();

        // Act
        s.Frame(new WireControl.Pong { T = first.T });
        double? rtt = c.RttMs();
        link.Timers.Advance(5_000);
        int two = s.Messages().Count(m => m is WireControl.Ping);
        c.Dispose();
        link.Timers.Advance(20_000);

        // Assert
        Assert.IsGreaterThanOrEqualTo(0, rtt!.Value);
        Assert.AreEqual(2, two);
        Assert.AreEqual(2, s.Messages().Count(m => m is WireControl.Ping));
        Assert.AreEqual(0, link.Timers.Count);
    }

    /// <summary>
    /// What:  a closed link is one error event, the waiting calls fail with its sentence and nothing more is sent.
    /// Why:   the screen waits for ever, or shows the same error many times.
    /// ELI18: When the connection stops, the app says it one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow(1006)]
    [DataRow(1001)]
    [DataRow(4400)]
    [DataRow(1000)]
    public async Task Close_AfterTheWelcome_IsOneErrorAndEndsTheWaitingCalls(int code)
    {
        // Arrange
        var link = await Connected();
        var (c, s) = (link.Controller, link.Socket);
        Task<Insight[]> ready = c.Init(Small());
        Task<CellExplanation> asked = c.Explain(0, 0);

        // Act
        s.HangUp(code);
        int before = s.Sent.Count;
        c.Run(10);
        c.Dispose();
        s.Frame(new FromWorker.Status { Time = 1, Running = true, Speed = 1 }); // a late frame of a dead link

        // Assert
        CollectionAssert.AreEqual(new[] { Closed }, link.Errors);
        Assert.AreEqual(Closed, (await Failure(ready)).Message);
        Assert.AreEqual(Closed, (await Failure(asked)).Message);
        Assert.AreEqual(before, s.Sent.Count);
    }

    /// <summary>
    /// What:  an engine error that does not end the session is passed on, and the link stays up.
    /// Why:   one error of a calculation would cut the connection.
    /// ELI18: The desktop can report a problem and continue.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Error_FromTheHost_IsPassedOnAndTheLinkStays()
    {
        // Arrange
        var link = await Connected();
        var (c, s) = (link.Controller, link.Socket);
        var told = new List<string>();
        c.OnClosed(told.Add);
        Task<Insight[]> ready = c.Init(Small());

        // Act
        s.Frame(new FromWorker.Error { Message = Link.TooBigMessage });
        Exception e = await Failure(ready);
        int before = s.Sent.Count;
        c.Run(10);

        // Assert
        Assert.AreEqual(Link.TooBigMessage, e.Message);
        CollectionAssert.AreEqual(new[] { Link.TooBigMessage }, link.Errors);
        Assert.IsEmpty(told);
        Assert.IsNull(s.ClosedWith);
        Assert.AreEqual(before + 1, s.Sent.Count);
    }

    /// <summary>
    /// What:  a session that fails on the host is one error with the host's sentence; the close adds nothing.
    /// Why:   the user sees "connection closed" instead of the reason.
    /// ELI18: The desktop says why it stopped. The app shows this sentence only.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Close_AfterAHostError_TellsTheHostSentenceOnce()
    {
        // Arrange
        var link = await Connected();
        var (c, s) = (link.Controller, link.Socket);
        var told = new List<string>();
        c.OnClosed(told.Add);

        // Act
        s.Frame(new FromWorker.Error { Message = "The simulation engine stopped: boom" });
        int early = told.Count;
        s.HangUp(1011);

        // Assert
        Assert.AreEqual(0, early);
        CollectionAssert.AreEqual(new[] { "The simulation engine stopped: boom" }, told);
        CollectionAssert.AreEqual(new[] { "The simulation engine stopped: boom" }, link.Errors);
    }

    /// <summary>
    /// What:  a frame that cannot be read ends the link with one error.
    /// Why:   the app goes on with a connection that is out of step.
    /// ELI18: A message that makes no sense closes the connection.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Frame_Unreadable_EndsTheLinkWithOneError()
    {
        // Arrange
        var link = await Connected();
        var told = new List<string>();
        link.Controller.OnClosed(told.Add);

        // Act
        link.Socket.Say(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        // Assert
        CollectionAssert.AreEqual(new[] { Unreadable }, link.Errors);
        CollectionAssert.AreEqual(new[] { Unreadable }, told);
        Assert.AreEqual(1000, link.Socket.ClosedWith);
    }

    /// <summary>
    /// What:  a text frame and a ping of the host after the welcome do nothing.
    /// Why:   a harmless message would end the connection.
    /// ELI18: The app ignores what it does not need.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Frame_NotOfTheProtocol_IsIgnored()
    {
        // Arrange
        var link = await Connected();

        // Act
        link.Socket.Say("{\"type\":\"status\"}");
        link.Socket.Frame(new WireControl.Ping { T = 1 });

        // Assert
        Assert.IsEmpty(link.Errors);
        Assert.IsNull(link.Socket.ClosedWith);
    }

    /// <summary>
    /// What:  Dispose closes with 1000, says nothing, fails what waits and is safe twice.
    /// Why:   leaving the desktop shows an error to the user.
    /// ELI18: When you leave, there is no error message.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Dispose_ConnectedLink_ClosesQuietly()
    {
        // Arrange
        var link = await Connected();
        var (c, s) = (link.Controller, link.Socket);
        var told = new List<string>();
        c.OnClosed(told.Add);
        Task<Insight[]> ready = c.Init(Small());

        // Act
        c.Dispose();
        c.Dispose();
        s.HangUp(1000);

        // Assert
        Assert.AreEqual(1000, s.ClosedWith);
        Assert.IsEmpty(link.Errors);
        Assert.IsEmpty(told);
        Assert.AreEqual("disposed", (await Failure(ready)).Message);
    }

    /// <summary>
    /// What:  every listener of the end of the link is told once, in order, also after one that throws.
    /// Why:   one broken part of the screen would hide the end of the link from the others.
    /// ELI18: All parts of the app hear that the connection stopped.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task OnClosed_SeveralListeners_AreEachToldOnce()
    {
        // Arrange
        var link = await Connected();
        var (c, s) = (link.Controller, link.Socket);
        var log = new List<string>();
        Action off = c.OnClosed(_ => log.Add("removed"));
        c.OnClosed(_ => throw new InvalidOperationException("a listener that fails"));
        c.OnClosed(r => log.Add($"a:{r}"));
        c.OnClosed(r => log.Add($"b:{r}"));
        off();

        // Act
        s.HangUp(1006);
        s.HangUp(1006);

        // Assert
        CollectionAssert.AreEqual(new[] { $"a:{Closed}", $"b:{Closed}" }, log);
    }

    /// <summary>
    /// What:  a listener added after the link ended is told later, unless it is taken off first.
    /// Why:   a screen that opens late never learns that the link is gone.
    /// ELI18: A late listener also hears the news.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task OnClosed_AfterTheEnd_IsToldLater()
    {
        // Arrange
        var link = await Connected();
        link.Socket.HangUp(1001);
        var got = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        link.Controller.OnClosed(got.SetResult);
        string reason = await got.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        Assert.AreEqual(Closed, reason);
    }
}

[TestClass]
public sealed class DetectHostTests
{
    const string Info = "{\"app\":\"firesim-desktop-host\",\"protocol\":2,\"requiresCode\":true}";

    sealed class Answer(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public readonly List<string> Urls = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Urls) Urls.Add(request.RequestUri!.ToString());
            return answer(request, cancellationToken);
        }
    }

    static Answer Body(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));

    static Task<RemoteHostProbe?> Probe(Answer handler, string? host = "http://h:1", double? timeoutMs = null) =>
        Detect.DetectHost(new DetectHostOptions { Base = host, Handler = handler, TimeoutMs = timeoutMs });

    /// <summary>
    /// What:  the probe of a desktop host, asked only at /__firesim/host under the base and its path.
    /// Why:   a desktop behind a proxy is not found.
    /// ELI18: The app asks the desktop one question at the right address.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow("http://192.168.1.20:4300", "http://192.168.1.20:4300/__firesim/host")]
    [DataRow("https://desk.example/firesim/", "https://desk.example/firesim/__firesim/host")]
    [DataRow("https://desk.example/firesim", "https://desk.example/firesim/__firesim/host")]
    public async Task DetectHost_DesktopAnswer_ReturnsTheProbe(string host, string asked)
    {
        // Arrange
        Answer handler = Body(Info);

        // Act
        RemoteHostProbe? probe = await Probe(handler, host);

        // Assert
        Assert.AreEqual("firesim-desktop-host", probe!.App);
        Assert.AreEqual(2, probe.Protocol);
        Assert.IsTrue(probe.RequiresCode);
        CollectionAssert.AreEqual(new[] { asked }, handler.Urls);
    }

    /// <summary>
    /// What:  everything that is not the answer of a desktop host gives null.
    /// Why:   another web server is taken for a desktop.
    /// ELI18: Only the FireSim desktop is accepted.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow("<html>hello</html>")]
    [DataRow("")]
    [DataRow("null")]
    [DataRow("[{\"app\":\"firesim-desktop-host\",\"protocol\":2,\"requiresCode\":true}]")]
    [DataRow("\"firesim-desktop-host\"")]
    [DataRow("{\"app\":\"something-else\",\"protocol\":2,\"requiresCode\":true}")]
    [DataRow("{\"app\":\"firesim-desktop-host\",\"protocol\":\"2\",\"requiresCode\":true}")]
    [DataRow("{\"app\":\"firesim-desktop-host\",\"protocol\":2.5,\"requiresCode\":true}")]
    [DataRow("{\"app\":\"firesim-desktop-host\",\"protocol\":0,\"requiresCode\":true}")]
    [DataRow("{\"app\":\"firesim-desktop-host\",\"requiresCode\":true}")]
    [DataRow("{\"app\":\"firesim-desktop-host\",\"protocol\":1,\"name\":\"Desk\"}")]
    [DataRow("{\"app\":\"firesim-desktop-host\",\"protocol\":2,\"requiresCode\":\"true\"}")]
    public async Task DetectHost_WrongAnswer_ReturnsNull(string body)
    {
        // Arrange
        Answer handler = Body(body);

        // Act
        RemoteHostProbe? probe = await Probe(handler);

        // Assert
        Assert.IsNull(probe);
    }

    /// <summary>
    /// What:  an HTTP error status, a failed request and a missing base give null.
    /// Why:   a missing desktop would throw an exception at the user.
    /// ELI18: No desktop is a normal answer.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task DetectHost_FailedRequest_ReturnsNull()
    {
        // Arrange
        var refused = new Answer((_, _) => throw new HttpRequestException("refused"));

        // Act
        RemoteHostProbe? notFound = await Probe(Body("nope", HttpStatusCode.NotFound));
        RemoteHostProbe? error = await Probe(Body(Info, HttpStatusCode.InternalServerError));
        RemoteHostProbe? thrown = await Probe(refused);
        RemoteHostProbe? noBase = await Probe(Body(Info), host: null);

        // Assert
        Assert.IsNull(notFound);
        Assert.IsNull(error);
        Assert.IsNull(thrown);
        Assert.IsNull(noBase);
    }

    /// <summary>
    /// What:  any whole protocol number is passed through.
    /// Why:   an older or newer host is reported as "no desktop" and not as "update".
    /// ELI18: The app sees a desktop even if its version is different.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(99)]
    public async Task DetectHost_OtherProtocol_ReportsIt(int protocol)
    {
        // Arrange
        Answer handler = Body(Info.Replace(":2,", $":{protocol},"));

        // Act
        RemoteHostProbe? probe = await Probe(handler);

        // Assert
        Assert.AreEqual(protocol, probe!.Protocol);
    }

    /// <summary>
    /// What:  a host that does not answer in time gives null and the request is cancelled.
    /// Why:   the start of the app hangs on a dead address.
    /// ELI18: The app does not wait for a long time.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task DetectHost_NoAnswer_ReturnsNullAndCancels()
    {
        // Arrange
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hang = new Answer(async (_, token) =>
        {
            token.Register(() => cancelled.TrySetResult());
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        });

        // Act
        RemoteHostProbe? probe = await Probe(hang, timeoutMs: 50);

        // Assert
        Assert.IsNull(probe);
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
