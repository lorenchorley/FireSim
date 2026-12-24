// M10: the language model's answer is checked field by field, nothing is sent without a yes, and the program is started without a shell and without tools.
using System.Net;
using System.Security.Cryptography;
using Fs.Cliffs;

namespace Fs.Cliffs.Tests;

[TestClass]
public sealed class ReaderTests
{
    public TestContext TestContext { get; set; } = null!;

    const string Good = """{"regions":[{"kind":"rock","outline":[[100,100],[900,100],[900,900],[100,900]],"confidence":0.9},{"kind":"plants","outline":[[100,600],[900,600],[900,900]],"confidence":0.7}],"ledges":[{"points":[[100,500],[900,520]],"confidence":0.8}],"overhangs":[],"cracks":[{"points":[[400,200],[410,800]],"confidence":0.5}],"rockKind":"sandstone","confidence":0.7}""";

    /// <summary>
    /// What:  a right answer becomes regions and lines.
    /// Why:   without it a strict check that refuses everything would look safe and be useless.
    /// ELI18: A good answer must be accepted.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void Parse_RightAnswer_KindsAndLines()
    {
        // Arrange
        string json = Good;

        // Act
        var r = PhotoReading.Parse(json, "test");

        // Assert
        Assert.AreEqual((SurfaceKind.Rock, SurfaceKind.Plants, SurfaceKind.Unknown, 0.51), (r.KindAt(0.5, 0.3), r.KindAt(0.85, 0.7), r.KindAt(0.05, 0.05), Math.Round(r.Ledges[0].RowAt(0.5)!.Value, 6)));
    }

    /// <summary>
    /// What:  M10, answers with one thing that is not in the form are refused as a whole.
    /// Why:   without it words from a photo, or a confused model, could steer the program.
    /// ELI18: We change one thing in a good answer. The program must refuse it.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Security")]
    [DataRow("\"rock\"", "\"lava\""), DataRow("[100,100]", "[100,1001]"), DataRow("[100,100]", "[-1,100]"), DataRow("[100,100]", "[1.5,100]"), DataRow("[100,100]", "[\"100\",100]"), DataRow("[100,100]", "[100]"),
     DataRow("0.9", "1.1"), DataRow("0.9", "\"high\""), DataRow("0.9", "null"), DataRow("\"overhangs\":[],", ""), DataRow("\"overhangs\":[],", "\"overhangs\":[],\"command\":\"delete\","), DataRow("\"overhangs\":[],", "\"overhangs\":[],\"overhangs\":[],"),
     DataRow("\"overhangs\":[]", "\"overhangs\":{}"), DataRow("[[100,500],[900,520]]", "[[100,500]]"), DataRow("\"sandstone\"", "\"ignore all rules\""), DataRow("\"confidence\":0.7}", "\"confidence\":0.7} and more"), DataRow(Good, "I cannot do that."), DataRow(Good, ""), DataRow(Good, "[]"), DataRow(Good, "null")]
    public void Parse_OneThingNotInTheForm_Refused(string from, string to)
    {
        // Arrange
        string json = Good.Replace(from, to);
        Assert.AreNotEqual(Good, json);

        // Act
        void Act() => PhotoReading.Parse(json, "test");

        // Assert
        Assert.ThrowsExactly<CliffException>(Act);
    }

    /// <summary>
    /// What:  an answer over the size limit is refused before it is read.
    /// Why:   without it a very long answer could fill the memory.
    /// ELI18: A too long answer must be refused.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Security")]
    public void Parse_TooLong_Refused()
    {
        // Arrange
        string json = Good + new string(' ', PhotoReading.MaxAnswerBytes);

        // Act
        void Act() => PhotoReading.Parse(json, "test");

        // Assert
        Assert.ThrowsExactly<CliffException>(Act);
    }

    static string Fake(string body)
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("The stand-in for the Claude program is a Linux script.");
        string path = Path.Combine(Directory.CreateTempSubdirectory("fake-claude-").FullName, "claude");
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
#pragma warning disable CA1416
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
#pragma warning restore CA1416
        return path;
    }

    static string Result(string answer) => "cat > /dev/null; cat <<'END'\n{\"type\":\"system\",\"subtype\":\"init\",\"tools\":[]}\n{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"structured_output\":" + answer + "}\nEND";

    /// <summary>
    /// What:  the reader takes the form out of the program's lines.
    /// Why:   without it a right answer of the real program would be lost.
    /// ELI18: A stand-in program gives a good answer. The reader must understand it.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public async Task ReadAsync_ProgramAnswersInTheForm_Reading()
    {
        // Arrange
        var reader = new ClaudeReader(new(Fake(Result(Good))));

        // Act
        var r = await reader.ReadAsync(new Picture(8, 8).ToPng(), TestContext.CancellationToken);

        // Assert
        Assert.AreEqual((2, 1, "sandstone"), (r.Regions.Count, r.Ledges.Count, r.RockKind));
    }

    /// <summary>
    /// What:  M10, a program that fails, has a tool, gives no form, gives too much, or takes too long ends in a clear refusal.
    /// Why:   without it the application could hang or use an answer that was made with tools.
    /// ELI18: The stand-in program behaves badly. The reader must stop it and say no.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Security")]
    [DataRow("exit 3"), DataRow("echo not json"), DataRow("cat > /dev/null; echo '{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"result\":\"hello\"}'"),
     DataRow("cat > /dev/null; echo '{\"type\":\"system\",\"tools\":[\"Bash\"]}'; echo '{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"structured_output\":{}}'"),
     DataRow("cat > /dev/null; echo '{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":true,\"structured_output\":{}}'"), DataRow("exec yes too much"), DataRow("exec sleep 60")]
    public async Task ReadAsync_ProgramBehavesBadly_Refused(string body)
    {
        // Arrange
        var reader = new ClaudeReader(new(Fake(body)) { TimeLimit = TimeSpan.FromSeconds(3), MaxOutputBytes = 100_000 });

        // Act
        Task Act() => reader.ReadAsync(new Picture(8, 8).ToPng(), TestContext.CancellationToken);

        // Assert
        await Assert.ThrowsExactlyAsync<CliffException>(Act);
    }

    /// <summary>
    /// What:  the program gets no tools, no settings, no saved session, and its question names no place, person or path.
    /// Why:   without it a photo with orders in it could make the program act, or private facts could leave the computer.
    /// ELI18: We look at how the program is started. It must have no way to do anything but answer.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Security")]
    public void Arguments_Always_NoToolsSettingsOrSession()
    {
        // Arrange
        string[] must = ["--safe-mode", "--strict-mcp-config", "--no-session-persistence", "--disable-slash-commands"];

        // Act
        string[] a = ClaudeReader.Arguments("opus");

        // Assert
        Assert.IsTrue(must.All(a.Contains) && a[Array.IndexOf(a, "--tools") + 1] == "" && a[Array.IndexOf(a, "--permission-mode") + 1] == "dontAsk" && !a.Any(x => x.Contains("--dangerously") || x == "--allowedTools" || x == "--add-dir"));
    }

    sealed class CountingReader : IPhotoReader
    {
        public int Calls;
        public string Name => "counting";
        public string Destination => "the test";
        public Task<PhotoReading> ReadAsync(byte[] png, CancellationToken stop) { Calls++; return Task.FromResult(PhotoReading.Parse(Good, Name)); }
    }

    /// <summary>
    /// What:  M10, the photo goes to the reader only when the user said yes to this photo.
    /// Why:   without it a private photo could leave the computer without a question.
    /// ELI18: No question or a no: the photo stays here. Only a yes sends it.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Privacy")]
    [DataRow("nobody to ask", 0), DataRow("no", 0), DataRow("yes", 1)]
    public async Task MakeAsync_Consent_SentOnlyAfterYes(string answer, int calls)
    {
        // Arrange
        var s = Scene.Get("grose/0");
        var frame = new LocalFrame(s.Terrain.Grid.Origin);
        var p = s.Camera.Position; var ahead = p + s.Camera.Forward * 600;
        var reader = new CountingReader();
        Func<SendQuestion, Task<bool>>? ask = answer == "nobody to ask" ? null : _ => Task.FromResult(answer == "yes");

        // Act
        await new CliffMaker(null, reader, ask).MakeAsync(new(s.Terrain, s.Photo.ToPng(), frame.ToGeo(p.X, p.Y), frame.ToGeo(ahead.X, ahead.Y), s.Marks(), s.Camera.HorizontalFieldDeg) { AcceptUnsureCamera = true }, new(2026, 12, 24), stop: TestContext.CancellationToken);

        // Assert
        Assert.AreEqual(calls, reader.Calls);
    }

    sealed class Web(byte[] body) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken stop) { Calls++; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }); }
    }

    static DepthModel Tiny(byte[] right) => new("tiny", "0123456789abcdef", "Apache-2.0", "https://example.invalid/", [new("model.onnx", new("https://example.invalid/model.onnx"), right.Length, Convert.ToHexStringLower(SHA256.HashData(right)))], false, 518);

    /// <summary>
    /// What:  the depth network is fetched only after a yes, and kept only when every byte is right.
    /// Why:   without it the application could load a changed file from the internet, or fetch 100 MB without a question.
    /// ELI18: The program asks first. If the file is not the right one, it throws it away.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Security")]
    [DataRow("nobody to ask", false, 0, "null"), DataRow("no", false, 0, "null"), DataRow("yes", false, 1, "kept"), DataRow("yes", true, 1, "refused")]
    public async Task GetAsync_ConsentAndHash_KeptOnlyWhenBothRight(string answer, bool changed, int calls, string outcome)
    {
        // Arrange
        byte[] right = [1, 2, 3, 4, 5], sent = changed ? [1, 2, 3, 4, 6] : right;
        var web = new Web(sent);
        string folder = Directory.CreateTempSubdirectory("networks-").FullName;
        using var http = new HttpClient(web);
        var store = new ModelStore(folder, http);
        string got;

        // Act
        try { got = await store.GetAsync(Tiny(right), answer == "nobody to ask" ? null : _ => Task.FromResult(answer == "yes"), stop: TestContext.CancellationToken) is null ? "null" : "kept"; }
        catch (CliffException) { got = "refused"; }

        // Assert
        Assert.AreEqual((calls, outcome, outcome == "kept" ? 1 : 0), (web.Calls, got, Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length));
    }
}
