// src/scenario/params.desktopDetail.test.ts: the builder's side of the Desktop detail (0.9.0, D35): with no level the fire cell is
// exactly 0.8.0's rule, a level sets its own cell, and an area beyond what was measured is refused.
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
public sealed class DesktopDetailTests
{
    private static ScenarioRequest Request(double extent = 6000, SimOptionsPatch? options = null) =>
        new() { Centre = new LatLon { Lat = -33.7, Lon = 150.3 }, Extent = extent, Weather = new WeatherMode.Now(), Duration = 14400, Online = true, Options = options };

    /// What:  the fire cell without a detail level, at the edges of the 0.8.0 rule.
    /// Why:   saved scenarios would build on another grid.
    /// ELI18: With no new setting the grid is the same as before.
    [TestMethod]
    [DataRow(6000, null, null, 30, false)]
    [DataRow(6000, 30, TierRequest.Auto, 30, false)]
    [DataRow(6000, 20, null, 20, false)]
    [DataRow(6000, null, TierRequest.High, 20, false)]
    [DataRow(9000, 20, null, 30, true)]
    [DataRow(9000, null, TierRequest.High, 30, true)]
    [DataRow(3000, 20, TierRequest.Fast, 20, false)]
    [DataRow(6001, 20, null, 30, true)]
    [DataRow(6000, 40, null, 30, false)]
    [DataRow(12000, null, TierRequest.Standard, 30, false)]
    [TestCategory("Build")]
    public void BuiltFireCell_WithNoLevel_IsTheOldRule(int extent, int? requested, TierRequest? tier, int cell, bool coarsened)
    {
        // Arrange
        // Act
        var got = ScenarioParams.BuiltFireCell(extent, requested, tier);

        // Assert
        Assert.AreEqual(((double)cell, coarsened), got);
    }

    /// What:  a level sets its cell at every area, tier and requested cell.
    /// Why:   the label would say 10 m while the grid is coarser.
    /// ELI18: A chosen detail always gives its cell size.
    [TestMethod]
    [DataRow(DesktopDetailLevel.Finer, 20)]
    [DataRow(DesktopDetailLevel.Finest, 10)]
    [TestCategory("Build")]
    public void BuiltFireCell_WithALevel_IsTheLevelsCell(DesktopDetailLevel level, int cell)
    {
        // Arrange
        var cases = from extent in new[] { 3000, 6000, 9000, 12000 }
                    from tier in new TierRequest?[] { null, TierRequest.Fast, TierRequest.Standard, TierRequest.High }
                    from requested in new double?[] { null, 20, 30, 40 }
                    select (extent, tier, requested);

        // Act
        var got = cases.Select(c => ScenarioParams.BuiltFireCell(c.extent, c.requested, c.tier, level)).Distinct().ToList();

        // Assert
        CollectionAssert.AreEqual(new[] { ((double)cell, false) }, got);
    }

    /// What:  the level cells are multiples of the 10 m ground model.
    /// Why:   the builder would need a new elevation grid.
    /// ELI18: The cell sizes fit the ground data.
    [TestMethod]
    [DataRow(DesktopDetailLevel.Finer)]
    [DataRow(DesktopDetailLevel.Finest)]
    [TestCategory("Build")]
    public void DesktopDetailCellM_ALevel_DividesTheGroundModelAndTheAreas(DesktopDetailLevel level)
    {
        // Arrange
        // Act
        double cell = ScenarioParams.DesktopDetailCellM(level);

        // Assert
        Assert.AreEqual(0, cell % ScenarioParams.HiResCellM);
        Assert.IsTrue(new[] { 3000, 6000, 9000 }.All(e => e % cell == 0));
    }

    /// What:  a request with a level at the areas Setup offers.
    /// Why:   a warning or another extent would appear with no reason.
    /// ELI18: A detail level builds its grid with no warning.
    [TestMethod]
    [DataRow(DesktopDetailLevel.Finer, 3000, 20)]
    [DataRow(DesktopDetailLevel.Finer, 9000, 20)]
    [DataRow(DesktopDetailLevel.Finest, 6000, 10)]
    [DataRow(DesktopDetailLevel.Finest, 9000, 10)]
    [TestCategory("Build")]
    public void ResolveRequest_WithALevel_BuildsItsCellWithNoWarning(DesktopDetailLevel level, int extent, int cell)
    {
        // Arrange
        ScenarioRequest req = Request(extent, new SimOptionsPatch { DesktopDetail = level, FireCellSize = cell });

        // Act
        ResolvedRequest r = Fs.Scenario.Build.ResolveRequest(req);

        // Assert
        Assert.AreEqual(((double)cell, (double)extent, 0), (r.FireCellSize, r.Extent, r.Warnings.Count));
    }

    /// What:  a level over an area larger than 9 km.
    /// Why:   the grid would be coarsened while the label stays.
    /// ELI18: Too large an area with this detail is refused.
    [TestMethod]
    [DataRow(DesktopDetailLevel.Finest, 9001)]
    [DataRow(DesktopDetailLevel.Finer, 12000)]
    [TestCategory("Build")]
    public void ResolveRequest_WithALevelBeyondNineKilometres_IsRefused(DesktopDetailLevel level, int extent)
    {
        // Arrange
        ScenarioRequest req = Request(extent, new SimOptionsPatch { DesktopDetail = level });

        // Act
        Action act = () => Fs.Scenario.Build.ResolveRequest(req);

        // Assert
        ArgumentOutOfRangeException e = Assert.ThrowsExactly<ArgumentOutOfRangeException>(act);
        StringAssert.Contains(e.Message, "9 km or less");
        Assert.AreEqual(9000.0, ScenarioParams.DesktopDetailMaxExtentM);
    }

    /// What:  the record of the level in the options.
    /// Why:   a saved run would not say which detail made it.
    /// ELI18: The chosen detail stays written in the result.
    [TestMethod]
    [TestCategory("Build")]
    public void ResolveOptions_WithAndWithoutALevel_CarriesItOnlyWhenGiven()
    {
        // Arrange
        ScenarioRequest with = Request(options: new SimOptionsPatch { DesktopDetail = DesktopDetailLevel.Finest, MaxEmbers = 8000, FireCellSize = 10 });

        // Act
        SimOptions o = Fs.Scenario.Build.ResolveOptions(with, 6000, 10);
        SimOptions plain = Fs.Scenario.Build.ResolveOptions(Request(), 6000, 30);

        // Assert
        Assert.AreEqual(((DesktopDetailLevel?)DesktopDetailLevel.Finest, 8000, 10.0, (TierRequest?)TierRequest.Auto), (o.DesktopDetail, o.MaxEmbers, o.FireCellSize, o.Tier));
        Assert.AreEqual(((DesktopDetailLevel?)null, 4000), (plain.DesktopDetail, plain.MaxEmbers));
    }
}
