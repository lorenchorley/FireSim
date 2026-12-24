// The estimate of what a session needs. From desktop/sessionEstimate.test.ts (the parts that need no simulation).
using System.Text.Json;
using Fs.Host;

namespace Fs.Host.Tests;

[TestClass]
public sealed class EstimateTests
{
    private const long Mib = MemoryBound.Mib;

    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement;

    private static SessionSize Size(double frameMib, double cells, double extent, double embers = 4000) => new(frameMib * Mib, cells, extent, embers);

    private static string Text(double x) => x.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Grid(double nx, double ny, double cell) => """{"grid":{"nx":NX,"ny":NY,"cellSize":CELL}}""".Replace("NX", Text(nx)).Replace("NY", Text(ny)).Replace("CELL", Text(cell));

    private static string Scenario(int n, double cell, double extent, int embers = 1000) =>
        """{"extent":EXTENT,"terrain":GRID,"fuel":GRID,"options":{"maxEmbers":EMBERS}}""".Replace("EXTENT", Text(extent)).Replace("GRID", Grid(n, n, cell)).Replace("EMBERS", Text(embers));

    /// <summary>
    /// What:  the estimates of the shapes of the plan, against the figures of the TypeScript.
    /// Why:   the two hosts would refuse different scenarios.
    /// ELI18: The two hosts give the same numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow(3000, 30, 1.7, 97_191_956)]
    [DataRow(6000, 30, 6.5, 364_965_786)]
    [DataRow(9000, 30, 14.5, 547_291_242)]
    [DataRow(6000, 10, 46.5, 1_348_638_106)]
    [DataRow(9000, 10, 104.8, 2_694_632_068)]
    [DataRow(6000, 20, 12.8, 543_726_084)]
    public void CheckSession_ShapeOfThePlan_GivesTheTypeScriptEstimate(int extent, int cell, double frameMib, double expected)
    {
        // Arrange
        var scenario = Json(Scenario(extent / cell, cell, extent));
        // Act
        var verdict = SessionEstimate.CheckSession(frameMib * Mib, scenario, null);
        // Assert
        Assert.AreEqual(expected, verdict.Estimate);
    }

    /// <summary>
    /// What:  a size that is present and is not a positive finite number.
    /// Why:   the memory guard would accept a scenario that takes all the memory.
    /// ELI18: A size that makes no sense counts as too large.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow("\"120000\"")]
    [DataRow("0")]
    [DataRow("-6000")]
    [DataRow("null")]
    [DataRow("""{"$num":"NaN"}""")]
    [DataRow("""{"$num":"Infinity"}""")]
    [DataRow("[120000]")]
    [DataRow("true")]
    public void CheckSession_ExtentNotASize_IsNotOk(string extent)
    {
        // Arrange
        var scenario = Json("""{"extent":EXTENT,"terrain":GRID}""".Replace("EXTENT", extent).Replace("GRID", Grid(200, 200, 30)));
        // Act
        var verdict = SessionEstimate.CheckSession(7 * Mib, scenario, 3072.0 * Mib);
        // Assert
        Assert.IsFalse(verdict.Ok);
        Assert.AreEqual(double.PositiveInfinity, verdict.Estimate);
    }

    /// <summary>
    /// What:  values that are not a scenario.
    /// Why:   junk would give an estimate that is not a number, or stop the host.
    /// ELI18: A scenario with missing parts counts as nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow("null")]
    [DataRow("5")]
    [DataRow("\"x\"")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("""{"terrain":5}""")]
    [DataRow("""{"terrain":{"grid":"g"}}""")]
    [DataRow("""{"options":null}""")]
    [DataRow("""{"terrainHiRes":null}""")]
    public void SizeOfScenario_NotAScenario_CountsNothing(string junk)
    {
        // Arrange and Act
        var size = SessionEstimate.SizeOfScenario(1000, Json(junk));
        // Assert
        Assert.AreEqual(new SessionSize(1000, 0, 0, 4000, 0), size);
    }

    /// <summary>
    /// What:  the 10 m terrain whose grid is, or is not, the length of its array.
    /// Why:   a false terrain would pass the guard.
    /// ELI18: The fine terrain counts. A false one is refused.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow(360_000, 360_000.0)]
    [DataRow(359_999, double.PositiveInfinity)]
    [DataRow(0, double.PositiveInfinity)]
    public void SizeOfScenario_FineTerrain_CountsOnlyAMatchingArray(int length, double expected)
    {
        // Arrange
        var scenario = Json("""{"terrainHiRes":{"grid":{"nx":600,"ny":600},"elevation":{"$ta":"f32","o":0,"n":LENGTH}}}""".Replace("LENGTH", Text(length)));
        // Act
        var size = SessionEstimate.SizeOfScenario(1, scenario);
        // Assert
        Assert.AreEqual(expected, size.HiResCells);
    }

    /// <summary>
    /// What:  a long thin grid and a grid of millimetre cells.
    /// Why:   a grid of few cells but a very long side would take gigabytes.
    /// ELI18: The host counts the full square. It refuses very small cells.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow(40_000, 1, 1.0, 1.6e9)]
    [DataRow(1, 40_000, 1.0, 1.6e9)]
    [DataRow(100, 100, 30.0, 10_000)]
    public void SizeOfScenario_LongThinGrid_CountsTheSquareOfTheLongerSide(int nx, int ny, double cell, double cells)
    {
        // Arrange
        var scenario = Json("""{"terrain":GRID}""".Replace("GRID", Grid(nx, ny, cell)));
        // Act
        var size = SessionEstimate.SizeOfScenario(0, scenario);
        // Assert
        Assert.AreEqual(cells, size.FireCells);
    }

    /// <summary>
    /// What:  cells of a millimetre.
    /// Why:   each look-up of the engine would cover a huge number of cells.
    /// ELI18: No real map has cells of one millimetre.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    public void EstimateSessionBytes_CellsSmallerThanAMetre_IsInfinite()
    {
        // Arrange
        var size = SessionEstimate.SizeOfScenario(0, Json(Scenario(100, 0.001, 3000)));
        // Act
        var bytes = SessionEstimate.EstimateSessionBytes(size);
        // Assert
        Assert.AreEqual(double.PositiveInfinity, bytes);
    }

    /// <summary>
    /// What:  an ember budget asked for during a run.
    /// Why:   one small message could take the memory that the scenario was refused.
    /// ELI18: A client asks for very many embers. The host refuses.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow("8000", true)]
    [DataRow("4000000", false)]
    [DataRow("\"4000000\"", false)]
    [DataRow("null", false)]
    [DataRow("-1", false)]
    public void WithMaxEmbers_Budget_FitsOnlyWhenItIsASmallNumber(string value, bool fits)
    {
        // Arrange
        var size = SessionEstimate.SizeOfScenario(0, Json(Scenario(100, 30, 3000)));
        var limit = 1.5 * SessionEstimate.EstimateSessionBytes(size);
        // Act
        var verdict = SessionEstimate.CheckSize(SessionEstimate.WithMaxEmbers(size, Json(value)), limit);
        // Assert
        Assert.AreEqual(fits, verdict.Ok);
    }

    /// <summary>
    /// What:  the default of --max-session-mib.
    /// Why:   the sessions together could take all the memory, or a small computer could run nothing.
    /// ELI18: The sessions share 60 % of the memory. Each gets 256 MiB or more.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow(16, 3, 3276)]
    [DataRow(16, 1, 9830)]
    [DataRow(8, 4, 1228)]
    [DataRow(1, 4, 256)]
    [DataRow(0, 3, 256)]
    [DataRow(16, 0, 9830)]
    public void DefaultMaxSessionMib_Memory_IsTheShareOfEachSession(int gib, int sessions, int expected)
    {
        // Arrange and Act
        var mib = MemoryBound.DefaultMaxSessionMib(gib * 1024.0 * Mib, sessions);
        // Assert
        Assert.AreEqual(expected, mib);
    }

    /// <summary>
    /// What:  a bigger claim of each kind.
    /// Why:   a size that the estimate ignores would not be limited.
    /// ELI18: A bigger scenario needs more memory.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEstimate")]
    [DataRow(20, 40_000, 6000, 4000)]
    [DataRow(10, 80_000, 6000, 4000)]
    [DataRow(10, 40_000, 30_000, 4000)]
    [DataRow(10, 40_000, 6000, 32_000)]
    public void EstimateSessionBytes_BiggerClaim_IsBigger(double frame, double cells, double extent, double embers)
    {
        // Arrange
        var smaller = SessionEstimate.EstimateSessionBytes(Size(10, 40_000, 6000));
        // Act
        var bigger = SessionEstimate.EstimateSessionBytes(Size(frame, cells, extent, embers));
        // Assert
        Assert.IsTrue(bigger > smaller);
    }
}
