// From src/ui/speedTestModel.test.ts. One sentence of the caveat says ".NET kernels", as the port does.
using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
public sealed partial class SpeedTestModelTests
{
    private static readonly double At = new DateTimeOffset(2026, 10, 30, 14, 5, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static SpeedTestResult Result(double stencil = 25.1, double copy = 3.8, double ratioStencil = 3.2, double ratioCopy = 2.1, double? at = null) =>
        new(1, stencil, copy, ratioStencil, ratioCopy, at ?? At);

    [GeneratedRegex(@"\b(undefined|NaN|Infinity|null)\b|\[object|∞")]
    private static partial Regex Bad();

    /// <summary>
    /// What:  the whole sentence of a finished test.
    /// Why:   the warning that the number does not predict a run could be lost.
    /// ELI18: The program says the two numbers and what they do not tell.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public void SpeedTestResultWords_Result_SaysBothKernelsAndTheCaveat()
    {
        // Arrange
        var result = Result();

        // Act
        var words = SpeedTestModel.SpeedTestResultWords(result);

        // Assert
        Assert.AreEqual(
            "Air kernel 25.1 million cell updates a second (about 3.2 times slower than the build machine). Memory copy 3.8 GB a second (about 2.1 times slower). Test version 1, 14:05. One short test of the .NET kernels on one thread: heat and other apps change it, so run it twice. It does not predict a run; the simulation's own measured speed is the better number once a run exists.",
            words);
    }

    /// <summary>
    /// What:  the clock of the result is in the device's own zone, or "a moment ago".
    /// Why:   the time of a test would be wrong.
    /// ELI18: The time shown is your local time.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(600, false, "Test version 1, 00:05.")]
    [DataRow(-300, false, "Test version 1, 09:05.")]
    [DataRow(0, true, "Test version 1, a moment ago.")]
    public void SpeedTestResultWords_Time_IsLocal(double offset, bool noTime, string words)
    {
        // Arrange
        var result = Result(at: noTime ? double.NaN : null);

        // Act
        var got = SpeedTestModel.SpeedTestResultWords(result, offset);

        // Assert
        StringAssert.Contains(got, words);
    }

    /// <summary>
    /// What:  the build machine is named for both kernels when they differ in direction.
    /// Why:   "about 2.0 times faster" alone would have no subject.
    /// ELI18: When the two results disagree, each one names the other computer.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(3, 0.5, "(about 3.0 times slower than the build machine). Memory copy 3.8 GB a second (about 2.0 times faster than the build machine).")]
    [DataRow(1, 1, "(about as fast as the build machine). Memory copy 3.8 GB a second (about as fast as the build machine).")]
    public void SpeedTestResultWords_TwoRatios_NameTheBuildMachine(double stencil, double copy, string words)
    {
        // Arrange
        var result = Result(ratioStencil: stencil, ratioCopy: copy);

        // Act
        var got = SpeedTestModel.SpeedTestResultWords(result);

        // Assert
        StringAssert.Contains(got, words);
    }

    /// <summary>
    /// What:  no value prints a bad word, whatever the numbers are.
    /// Why:   the screen would show "NaN" or "Infinity".
    /// ELI18: A missing number is never shown as a strange word.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(25.1, 3.8, double.NaN, double.NaN)]
    [DataRow(0, 3.8, 3.2, 2.1)]
    [DataRow(25.1, double.NaN, 3.2, 2.1)]
    [DataRow(0.012, 0.5, 3.2, 2.1)]
    [DataRow(1234.5, 120.04, double.PositiveInfinity, -1)]
    public void SpeedTestResultWords_AnyNumbers_PrintNoBadWord(double stencil, double copy, double ratioStencil, double ratioCopy)
    {
        // Arrange
        var result = Result(stencil, copy, ratioStencil, ratioCopy);

        // Act
        var got = SpeedTestModel.SpeedTestResultWords(result);

        // Assert
        Assert.IsFalse(Bad().IsMatch(got), got);
    }

    /// <summary>
    /// What:  the row and the status line in each state.
    /// Why:   the button would give no sign that it works or why it is off.
    /// ELI18: The screen always says what the speed test does now.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    [DataRow(SpeedTestState.Idle, false, null, "Not run yet. Takes about 2 seconds.", "")]
    [DataRow(SpeedTestState.Running, false, null, "Testing, about 2 seconds.", "Testing, about 2 seconds.")]
    [DataRow(SpeedTestState.Running, true, null, "Testing, about 2 seconds.", "Testing, about 2 seconds.")]
    [DataRow(SpeedTestState.Idle, true, null, "RESULT", "Done: about 3.2 times slower than the build machine on the air kernel.")]
    [DataRow(SpeedTestState.Blocked, false, null, "Not run yet. Takes about 2 seconds.", "Pause first so the test is fair.")]
    [DataRow(SpeedTestState.Blocked, false, "The app is in the background, so the test would not be fair.", "Not run yet. Takes about 2 seconds.", "The app is in the background, so the test would not be fair.")]
    [DataRow(SpeedTestState.Blocked, true, "Pause first so the test is fair.", "RESULT", "Pause first so the test is fair.")]
    public void SpeedTestStatus_State_SaysRowAndStatus(SpeedTestState state, bool hasResult, string? reason, string row, string status)
    {
        // Arrange
        var facts = new SpeedTestFacts(state, hasResult ? Result() : null, reason);
        var expectedRow = row == "RESULT" ? SpeedTestModel.SpeedTestResultWords(Result()) : row;

        // Act
        var got = (SpeedTestModel.SpeedTestRowValue(facts), SpeedTestModel.SpeedTestStatus(facts));

        // Assert
        Assert.AreEqual((expectedRow, status), got);
    }
}
