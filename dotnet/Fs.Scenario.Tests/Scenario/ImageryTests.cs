// src/scenario/imagery.test.ts: the imagery record describes the photo the view really shows. The comparison with the screens'
// crop rule is not here (ui/imagery.ts is not ported); the crops of the start message are in the parity goldens.
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class ImageryTests
{
    [ClassInitialize]
    public static void Assets_(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    /// What:  the whole bundled photo of Katoomba, its file sizes, capture day and a ledger entry.
    /// Why:   the data screen would show no source or size for the photo.
    /// ELI18: The app knows which photo it shows and how big its files are.
    [TestMethod]
    [TestCategory("Imagery")]
    public async Task DescribeImagery_Katoomba_HasTheFilesTheCaptureDayAndALedgerEntry()
    {
        // Arrange
        var ledger = new DatasetLedger();
        GridSpec grid = Grid.MakeGridSpec(ScenarioKit.Katoomba, 9000, 30);

        // Act
        ImageryInfo im = (await Imagery.DescribeImagery(grid, new LayerContext { Centre = ScenarioKit.Katoomba, Extent = 9000, Online = false, DemoSiteId = "katoomba", Ledger = ledger }))!;

        // Assert
        Assert.AreEqual("katoomba", im.SiteId);
        Assert.IsGreaterThan(100_000, im.JpgBytes);
        StringAssert.Matches(im.CapturedOn, new System.Text.RegularExpressions.Regex(@"^2026-09-2\d$"));
        StringAssert.Contains(im.ServiceCopyright, "Department of Customer Service");
        Assert.IsLessThanOrEqualTo(2048, im.DrawnPx.W);
        Assert.IsGreaterThan(0, ledger.Totals("imagery").BundledBytes);
    }

    /// What:  a place away from the demo sites.
    /// Why:   a photo of another place would be described.
    /// ELI18: Away from the example places there is no photo.
    [TestMethod]
    [TestCategory("Imagery")]
    public async Task DescribeImagery_AwayFromTheDemoSites_IsNull()
    {
        // Arrange
        var centre = new LatLon { Lat = -34.4, Lon = 150.0 };

        // Act
        ImageryInfo? im = await Imagery.DescribeImagery(Grid.MakeGridSpec(centre, 6000, 30), new LayerContext { Centre = centre, Extent = 6000, Online = false });

        // Assert
        Assert.IsNull(im);
    }
}
