// The real simulation behind the session thread. The guards in front of it are in SessionTests; a whole session on both
// hosts is in dotnet/conformance/real-session.mjs.
using System.Runtime.CompilerServices;
using System.Text;
using Fs.Host;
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
        public void Schedule(Action next) { }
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
}
