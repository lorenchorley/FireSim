// src/embers/plume.test.ts: the sub-grid plume field.
using Fs.Solver.Embers;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class PlumeTests
{
    private const double Dxa = 200;

    /// <summary>
    /// What:  updraft of one source, its decay with height and the tilt of the axis in wind.
    /// Why:   the 3-D tiers loft embers with this field.
    /// ELI18: A fire pushes air up. Wind bends this column. The test checks the air speed at some points.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Build_OneSourceInWind_ReproducesUpdraftDecayAndTilt()
    {
        // Arrange
        var src = new PlumeSources();
        src.Push(0, 0, 500, 10, 0.25);
        var f = new PlumeField();

        // Act
        f.Build(src, Dxa, UniformWind(10, 0));

        // Assert
        Close(10 * Math.Exp(-100.0 / 200), f.Sample(100, 0, 600), 1); // at 100 m above, the axis is 100 m downwind
        Close(10, f.Sample(0, 0, 500), 1);
        Between(0.85, 1.15, f.Sample(200, 0, 600) / (0.5 * 10 * Math.Exp(-0.5)));
        Assert.AreEqual(0, f.Sample(100, 250, 600));
        Assert.AreEqual(0, f.Sample(100, 0, 300)); // below the source
        Assert.AreEqual(0, f.LastAlpha);
        f.Sample(100, 0, 600);
        Assert.AreEqual(0.25, f.LastAlpha);
    }

    /// <summary>
    /// What:  two overlapping columns give the larger updraft, with the turbulence factor of the stronger source.
    /// Why:   a sum would give impossible updrafts over a long front.
    /// ELI18: Two fires side by side do not add their air speeds. The stronger one counts.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Build_OverlappingColumns_TakesTheMaximum()
    {
        // Arrange
        var src = new PlumeSources();
        src.Push(0, 0, 500, 8, 0.25);
        src.Push(100, 0, 500, 12, 0.4);
        var f = new PlumeField();

        // Act
        f.Build(src, Dxa, UniformWind(0, 0));
        double v = f.Sample(100, 0, 500);

        // Assert
        Close(12, v, 0);
        Below(12 + 8 * 0.5, v);
        Close(0.4, f.LastAlpha, 6);
    }

    /// <summary>
    /// What:  a field without sources.
    /// Why:   a stale field would keep lofting after the fire is out.
    /// ELI18: No fire means no rising air.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Build_NoSources_IsInactive()
    {
        // Arrange
        var f = new PlumeField();

        // Act
        f.Build(new PlumeSources(), Dxa, UniformWind(5, 0));

        // Assert
        Assert.IsFalse(f.Active);
        Assert.AreEqual(0, f.Sample(0, 0, 0));
    }
}
