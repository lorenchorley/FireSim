// src/terrain/hillshade.test.ts carried over.
using Fs.Solver.Core;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class HillshadeTests
{
    static GridSpec G => Synthetic.TestGrid(2000, 20);
    static int Centre => Grid.CellAt(G, 0, 0);
    static Terrain Build(float[] z) => Analysis.BuildTerrain(G, z, "x");

    /// <summary>
    /// What:  the shade of flat ground.
    /// Why:   this is the base value of the whole map shading.
    /// ELI18: Flat ground is as bright as the height of the light says.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void Hillshade_FlatGround_IsTheSineOfTheLightElevation()
    {
        // Arrange
        Terrain t = Build(Synthetic.Plane(G, 0, 0));

        // Act
        double standard = Hillshades.Hillshade(t)[Centre], low = Hillshades.Hillshade(t, 90, 30)[Centre];

        // Assert
        Close(standard, Math.Sin(45 * Units.Deg), 6);
        Close(low, 0.5, 6);
    }

    /// <summary>
    /// What:  a slope that faces the light and a steep slope that faces away.
    /// Why:   a flipped azimuth lights the wrong side.
    /// ELI18: A slope that looks at the light is bright. A steep slope that looks away is black.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void Hillshade_SlopesTowardsAndAway_AreLitAndBlack()
    {
        // Arrange
        double s = Math.Tan(45 * Units.Deg) * Math.Sqrt(0.5);
        Terrain facing = Build(Synthetic.Plane(G, s, -s));
        Terrain away = Build(Synthetic.Plane(G, -s * 1.5, s * 1.5));

        // Act
        double lit = Hillshades.Hillshade(facing, 315, 45)[Centre], dark = Hillshades.Hillshade(away, 315, 30)[Centre];

        // Assert
        Close(lit, 1, 5);
        Assert.AreEqual(0, dark);
    }

    /// <summary>
    /// What:  the shade of a cone against the ESRI formula.
    /// Why:   the formula is the reference of map shading.
    /// ELI18: C# gives the same light as the textbook formula.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void Hillshade_Cone_MatchesTheEsriFormula()
    {
        // Arrange
        Terrain t = Build(Synthetic.Cone(G, 300, 900));
        int[] cells = [Grid.CellAt(G, 300, 200), Grid.CellAt(G, -400, 100), Grid.CellAt(G, 50, -600)];

        // Act
        float[] shade = Hillshades.Hillshade(t, 250, 35);

        // Assert
        foreach (int k in cells)
        {
            double slope = t.SlopeDeg[k] * Units.Deg, aspect = t.AspectDeg[k] * Units.Deg, zenith = (90 - 35) * Units.Deg;
            double expected = Math.Max(0, Math.Cos(zenith) * Math.Cos(slope) + Math.Sin(zenith) * Math.Sin(slope) * Math.Cos(250 * Units.Deg - aspect));
            Close(shade[k], expected, 5);
        }
    }

    /// <summary>
    /// What:  the vertical exaggeration factor.
    /// Why:   the factor would be silently ignored.
    /// ELI18: A larger factor makes the slope look steeper to the light.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void Hillshade_ZFactor_ExaggeratesTheRelief()
    {
        // Arrange
        Terrain t = Build(Synthetic.Plane(G, 0.1, 0));

        // Act
        float strong = Hillshades.Hillshade(t, 270, 45, 3)[Centre], plain = Hillshades.Hillshade(t, 270, 45, 1)[Centre];

        // Assert
        Greater(strong, plain);
    }

    /// <summary>
    /// What:  the multi-light shade of flat ground.
    /// Why:   the weights must sum to one.
    /// ELI18: With several lights, flat ground stays half bright.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void MultiHillshade_FlatGround_IsHalfBright()
    {
        // Arrange
        Terrain t = Build(Synthetic.Plane(G, 0, 0));

        // Act
        double shade = Hillshades.MultiHillshade(t)[Centre];

        // Assert
        Close(shade, 0.5, 6);
    }

    /// <summary>
    /// What:  an empty list of light directions.
    /// Why:   it divided by zero and gave NaN.
    /// ELI18: With no light in the list, C# uses the normal lights.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void MultiHillshade_EmptyAzimuthList_UsesTheDefaults()
    {
        // Arrange
        Terrain t = Build(Synthetic.RandomHills(G, 9));
        float[] standard = Hillshades.MultiHillshade(t);

        // Act
        float[] empty = Hillshades.MultiHillshade(t, new MultiHillshadeOptions { Azimuths = [] });

        // Assert
        Assert.IsTrue(empty.All(float.IsFinite));
        CollectionAssert.AreEqual(standard[..100], empty[..100]);
    }

    /// <summary>
    /// What:  equal weighting against four single lights.
    /// Why:   another weighting changes the look of the map.
    /// ELI18: Equal weights give the average of the four lights.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void MultiHillshade_EqualWeighting_IsTheMeanOfTheLights()
    {
        // Arrange
        Terrain t = Build(Synthetic.RandomHills(G, 4));
        float[][] parts = [.. new double[] { 225, 270, 315, 360 }.Select(a => Hillshades.Hillshade(t, a, 40))];

        // Act
        float[] m = Hillshades.MultiHillshade(t, new MultiHillshadeOptions { Weighting = HillshadeWeighting.Equal, Elevation = 40 });

        // Assert
        foreach (int k in new[] { 10, 1234, 5000, 9999 }) Close(m[k], ((double)parts[0][k] + parts[1][k] + parts[2][k] + parts[3][k]) / 4, 5);
    }

    /// <summary>
    /// What:  aspect weighting on a cone: range and the bright side.
    /// Why:   the relief must stay readable for every orientation.
    /// ELI18: All values stay between dark and light, and the west side is brighter than the east side.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void MultiHillshade_AspectWeighting_FavoursTheAlignedLight()
    {
        // Arrange
        Terrain t = Build(Synthetic.Cone(G, 400, 900));
        int west = Grid.CellAt(G, -450, 0), east = Grid.CellAt(G, 450, 0);

        // Act
        float[] m = Hillshades.MultiHillshade(t);

        // Assert
        AtLeast(m.Min(), 0);
        AtMost(m.Max(), 1);
        Greater(m[west], Hillshades.Hillshade(t, 270, 30)[west] * 0.8);
        Greater(m[west], m[east]);
    }
}
