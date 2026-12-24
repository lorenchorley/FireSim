// The comparison with the TypeScript engine: the recording named by FS_EXPLAIN_REC (a folder of *.rec.gz files).
using Fs.Explain.Tests.Replaying;

namespace Fs.Explain.Tests;

[TestClass]
public sealed class ReplayTests
{
    public TestContext TestContext { get; set; } = null!;

    /// What:  every call of a recording of the TypeScript engine gives the same answer in C#.
    /// Why:   a card, a number or a safety line can differ from the TypeScript application and nothing shows it.
    /// ELI18: The old program writes down its questions and answers. The new program gets the same questions. It must give the same answers.
    [TestMethod]
    [TestCategory("Parity")]
    public void Replay_RecordingOfTheTypeScript_GivesTheSameAnswers()
    {
        // Arrange
        string? folder = Environment.GetEnvironmentVariable("FS_EXPLAIN_REC");
        if (folder == null) Assert.Inconclusive("FS_EXPLAIN_REC names no recording (dotnet/ts-export/explain).");
        string[] files = [.. Directory.GetFiles(folder, "*.rec.gz").Order(StringComparer.Ordinal)];

        // Act
        ReplayResult result = Replay.Run(files);
        TestContext.WriteLine(result.ToString());
        File.WriteAllText(Path.Combine(folder, "replay.txt"), result.ToString());

        // Assert
        Assert.AreEqual(0, result.Different, result.ToString());
    }
}
