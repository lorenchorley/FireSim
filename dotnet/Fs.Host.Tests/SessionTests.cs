// What stands in front of the simulation: the intake, the hold, the session thread. From desktop/intake.test.ts,
// holdGate.test.ts and engine.test.ts.
using System.Collections.Concurrent;
using System.Text;
using Fs.Host;

namespace Fs.Host.Tests;

[TestClass]
public sealed class SessionTests
{
    private const int Each = 1000;

    private static Intake Room(int messages) => new(messages * (Each + WorkerEngines.FrameOverheadBytes));

    private static byte[] Frame(string header)
    {
        var json = Encoding.UTF8.GetBytes(header);
        var frame = new byte[(4 + json.Length + 7) / 8 * 8];
        BitConverter.TryWriteBytes(frame, json.Length);
        json.CopyTo(frame, 4);
        return frame;
    }

    private sealed class Events : IEngineEvents
    {
        public BlockingCollection<string> Said { get; } = [];
        public void Frame(byte[] bytes) => Said.Add($"frame {Encoding.UTF8.GetString(bytes, 4, BitConverter.ToInt32(bytes))}");
        public void Note(string text) => Said.Add($"note {text}");
        public void Busy(bool on) => Said.Add($"busy {on}");
        public void Failed(string message) => Said.Add($"failed {message}");
        public void Exited() => Said.Add("exited");

        public string Next() => Said.TryTake(out var s, TimeSpan.FromSeconds(10)) ? s : "nothing";
    }

    private sealed class Core(IEngineCorePort port, Action<IEngineCorePort, string> handle) : IEngineCore
    {
        public bool IsReady => true;
        public void Handle(string type, ReadOnlyMemory<byte> frame) => handle(port, type);
        public void Dispose() { }
    }

    private static (IEngineSession Session, Events Events) Start(Action<IEngineCorePort, string> handle, EngineOptions? options = null)
    {
        var events = new Events();
        return (WorkerEngines.Create(port => new Core(port, handle), options)(events), events);
    }

    /// <summary>
    /// What:  three messages of each kind that the simulation records, with room for two.
    /// Why:   a client could fill the memory with fires and changes, a few bytes at a time.
    /// ELI18: The simulation remembers each fire and each change. There is a limit. The host refuses more.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    [DataRow("ignite")]
    [DataRow("edit")]
    [DataRow("removeEdit")]
    [DataRow("removeIgnition")]
    [DataRow("setOption")]
    [DataRow("setQuality")]
    public void Take_RecordedMessageWithNoRoom_IsFalse(string type)
    {
        // Arrange
        var intake = Room(2);
        // Act
        var taken = Enumerable.Range(0, 3).Select(_ => intake.Take(type, Each, true)).ToArray();
        // Assert
        CollectionAssert.AreEqual(new[] { true, true, false }, taken);
    }

    /// <summary>
    /// What:  questions to a ready simulation, with room for one message.
    /// Why:   a long session with many questions would stop answering.
    /// ELI18: A question to a ready simulation is answered. Nothing is kept.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void Take_UnrecordedMessageWhenReady_IsNotCounted()
    {
        // Arrange
        var intake = Room(1);
        // Act
        var taken = Enumerable.Range(0, 10).Select(_ => intake.Take("explain", Each, true)).ToArray();
        // Assert
        Assert.IsTrue(taken.All(x => x));
    }

    /// <summary>
    /// What:  questions during the spin-up, with room for one.
    /// Why:   what waits for the end of the spin-up would have no limit.
    /// ELI18: The simulation is not ready. The line of messages has a maximum length.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void Take_MessageThatWaitsForTheSpinUp_IsCounted()
    {
        // Arrange
        var intake = Room(1);
        // Act
        var taken = new[] { intake.Take("explain", Each, false), intake.Take("explain", Each, false) };
        // Assert
        CollectionAssert.AreEqual(new[] { true, false }, taken);
    }

    /// <summary>
    /// What:  run, pause and init with a full budget.
    /// Why:   a user at the limit could not stop the run or start again.
    /// ELI18: The limit is reached. The user can still start, stop and begin again.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    [DataRow("run")]
    [DataRow("pause")]
    [DataRow("init")]
    public void Take_ImmediateMessageWithNoRoom_IsTrue(string type)
    {
        // Arrange
        var intake = Room(1);
        intake.Take("edit", Each, true);
        // Act
        var taken = intake.Take(type, 1_000_000_000, false);
        // Assert
        Assert.IsTrue(taken);
    }

    /// <summary>
    /// What:  a function scheduled while the gate is held.
    /// Why:   a slow link would not slow the run, and the memory would fill.
    /// ELI18: While the gate is closed, the next step waits.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void Schedule_WhileHeld_RunsOnlyAfterTheHoldIsLifted()
    {
        // Arrange
        var wakes = 0;
        var ran = new List<string>();
        var gate = new HoldGate(() => wakes++);
        gate.Hold(true);
        gate.Schedule(() => ran.Add("a"));
        gate.OnWake();
        var whileHeld = (ran.Count, wakes);
        // Act
        gate.Hold(false);
        gate.OnWake();
        // Assert
        Assert.AreEqual((0, 0), whileHeld);
        CollectionAssert.AreEqual(new[] { "a" }, ran);
    }

    /// <summary>
    /// What:  a run that continues itself, and messages that come between its steps.
    /// Why:   a Pause would wait for the end of the run.
    /// ELI18: A message is read between two steps of the run.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public async Task Schedule_RunThatContinuesItself_LetsTheNextMessageThrough()
    {
        // Arrange
        var running = true;
        var (session, events) = Start((port, type) =>
        {
            if (type == "init")
            {
                void Step()
                {
                    if (running) port.Schedule(Step);
                }
                port.Schedule(Step);
            }
            else if (type == "pause")
            {
                running = false;
                port.PostError("paused");
            }
        });
        // Act
        session.Receive(Frame("""{"type":"init","scenario":{}}"""));
        session.Receive(Frame("""{"type":"pause"}"""));
        var said = events.Next();
        await session.TerminateAsync();
        // Assert
        Assert.AreEqual("""frame {"type":"error","message":"paused"}""", said);
    }

    /// <summary>
    /// What:  more bytes waiting than the limit, then taken.
    /// Why:   a client could fill the memory while the engine is busy.
    /// ELI18: When the queue is full, the host stops reading. Later it reads again.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public async Task Receive_AboveTheQueueLimit_SaysBusyThenNotBusy()
    {
        // Arrange
        using var go = new ManualResetEventSlim();
        var (session, events) = Start((_, _) => go.Wait(10_000), new EngineOptions { MaxQueuedBytes = 3000 });
        session.Receive(Frame("""{"type":"init"}"""));
        // Act
        for (var i = 0; i < 4; i++) session.Receive(Frame("""{"type":"pause"}"""));
        var first = events.Next();
        go.Set();
        var second = events.Next();
        await session.TerminateAsync();
        // Assert
        Assert.AreEqual("busy True", first);
        Assert.AreEqual("busy False", second);
    }

    /// <summary>
    /// What:  a simulation that throws.
    /// Why:   the session would stay open and silent, or the message would carry a stack with file names.
    /// ELI18: When the engine breaks, the host says one line and ends the session.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void Handle_Throws_SaysFailedWithTheFirstLineThenExited()
    {
        // Arrange
        var (session, events) = Start((_, _) => throw new InvalidOperationException("broken\n   at C:/somewhere"));
        // Act
        session.Receive(Frame("""{"type":"init"}"""));
        var said = new[] { events.Next(), events.Next() };
        // Assert
        CollectionAssert.AreEqual(new[] { "failed The simulation engine stopped: broken", "exited" }, said);
    }

    /// <summary>
    /// What:  an error of the simulation of several lines.
    /// Why:   the rest of a stack names files of the computer of the owner.
    /// ELI18: The page gets the first line only.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public async Task Post_ErrorOfSeveralLines_SendsTheFirstLineOnly()
    {
        // Arrange
        var (session, events) = Start((port, _) => port.Post(FrameCodec.Error("first\nat /home/x")));
        // Act
        session.Receive(Frame("""{"type":"init"}"""));
        var said = events.Next();
        await session.TerminateAsync();
        // Assert
        Assert.AreEqual("""frame {"type":"error","message":"first"}""", said);
    }

    /// <summary>
    /// What:  the end of a session while the simulation waits on its own stop signal.
    /// Why:   a closed session would keep its place and its thread.
    /// ELI18: The host asks the engine to stop. The engine stops.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public async Task TerminateAsync_DuringAStep_CancelsTheTokenAndEnds()
    {
        // Arrange
        using var entered = new ManualResetEventSlim();
        var (session, events) = Start((port, _) =>
        {
            entered.Set();
            port.Stopping.WaitHandle.WaitOne(10_000);
        });
        session.Receive(Frame("""{"type":"init"}"""));
        entered.Wait(10_000);
        // Act
        var ended = session.TerminateAsync();
        var done = await Task.WhenAny(ended, Task.Delay(5000)) == ended;
        // Assert
        Assert.IsTrue(done);
        Assert.AreEqual("exited", events.Next());
    }

    /// <summary>
    /// What:  a ping and a pong of the page with other decimals.
    /// Why:   the page could not measure the link.
    /// ELI18: The answer holds the same number as the question.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    [DataRow("1234.5", "1234.5")]
    [DataRow("-0", """{"$num":"-0"}""")]
    [DataRow("""{"$num":"NaN"}""", """{"$num":"NaN"}""")]
    [DataRow("\"text\"", "\"text\"")]
    public void Pong_Ping_GivesBackTheSameValue(string sent, string answered)
    {
        // Arrange
        using var ping = FrameCodec.Read(Frame($$"""{"type":"ping","t":{{sent}}}"""), out _)!;
        // Act
        var pong = FrameCodec.Pong(ping);
        // Assert
        Assert.AreEqual($$"""{"type":"pong","t":{{answered}}}""", Encoding.UTF8.GetString(pong, 4, BitConverter.ToInt32(pong)));
        Assert.AreEqual(0, pong.Length % 8);
    }
}
