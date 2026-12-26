// Which air the view has. From src/ui/screens/sim/context.test.ts: the kind of the view decides, not its levels.
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class UiStateTests
{
    private static SimSnapshot With(int nz, AtmosphereViewKind? kind)
    {
        var none = Array.Empty<float>();
        var snap = Make.Snapshot(0);
        snap.Atmosphere = new AtmosphereView
        {
            Grid = Make.Grid, Nz = nz, Kind = kind, Levels = none, TerrainHeight = none, SurfaceU = none, SurfaceV = none, U = none, V = none, W = none, ThetaAnomaly = none, Smoke = none,
        };
        return snap;
    }

    /// What:  the time-stepped air counts as 3-D, with or without the kind stamp.
    /// Why:   the plume and slice features would be hidden on a full run.
    /// ELI18: The full air model is 3-D.
    [TestMethod]
    [TestCategory("SimScreen")]
    [DataRow(AtmosphereViewKind.Prognostic)]
    [DataRow(null)]
    public void Has3dAtmosphere_TimeSteppedAir_IsTrue(AtmosphereViewKind? kind)
    {
        // Arrange
        var snap = With(20, kind);
        // Act
        var is3d = UiState.Has3dAtmosphere(snap);
        // Assert
        Assert.IsTrue(is3d);
    }

    /// What:  the diagnosed wind of the fast tier is not 3-D air although it has levels.
    /// Why:   the fast tier would claim a plume it does not compute.
    /// ELI18: The fast wind is not the full air model.
    [TestMethod]
    [TestCategory("SimScreen")]
    public void Has3dAtmosphere_DiagnosedWind_IsFalse()
    {
        // Arrange
        var snap = With(20, AtmosphereViewKind.Diagnosed);
        // Act
        var is3d = UiState.Has3dAtmosphere(snap);
        // Assert
        Assert.IsFalse(is3d);
    }

    /// What:  a surface-only view or no picture is not 3-D air.
    /// Why:   the screen would read an air field that is not there.
    /// ELI18: With no air data, there is no 3-D air.
    [TestMethod]
    [TestCategory("SimScreen")]
    public void Has3dAtmosphere_NoAir_IsFalse()
    {
        // Arrange
        var surface = With(0, null);
        // Act
        var results = new[] { UiState.Has3dAtmosphere(surface), UiState.Has3dAtmosphere(Make.Snapshot(0)), UiState.Has3dAtmosphere(null) };
        // Assert
        Assert.IsFalse(results.Any(r => r));
    }
}
