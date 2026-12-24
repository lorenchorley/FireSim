// src/core/airView.test.ts carried over: what an atmosphere view holds and how old it is.
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.AirArea;

using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public class AirViewTests
{
    static readonly GridSpec Grid = Core.Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, 400, 100); // 4 x 4 columns
    static int Plane => Grid.Nx * Grid.Ny;

    /// <summary>A view as the producers made it before the optional fields existed (flat layout, no kind, no datum).</summary>
    static AtmosphereView Legacy(int nz)
    {
        int n = Plane * nz;
        return new AtmosphereView
        {
            Grid = Grid, Nz = nz, Levels = Enumerable.Range(0, nz).Select(k => 20f + 40 * k).ToArray(),
            TerrainHeight = new float[Plane], SurfaceU = new float[Plane], SurfaceV = new float[Plane],
            U = new float[n], V = new float[n], W = new float[n], ThetaAnomaly = new float[n], Smoke = new float[n],
        };
    }

    /// What:  the kind of a view that states none, or states one.
    /// Why:   the screens would offer fields that the view does not have.
    /// ELI18: The test asks what a picture of the air is. The answer must follow its fields.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(5, null, AirKind.Prognostic)]
    [DataRow(0, null, AirKind.Surface)]
    [DataRow(5, AtmosphereViewKind.Diagnosed, AirKind.Diagnosed)]
    [DataRow(5, AtmosphereViewKind.Prognostic, AirKind.Prognostic)]
    public void AirKind_View_GivesItsMeaning(int nz, AtmosphereViewKind? stated, AirKind expected)
    {
        // Arrange
        AtmosphereView v = Legacy(nz);
        v.Kind = stated;

        // Act
        AirKind kind = AirView.AirKind(v);

        // Assert
        Assert.AreEqual(expected, kind);
    }

    /// What:  no view.
    /// Why:   the screens would fail before the first snapshot.
    /// ELI18: The test gives nothing. The answer must be "none".
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AirKind_NoView_IsNone()
    {
        // Arrange
        AtmosphereView? v = null;

        // Act
        AirKind kind = AirView.AirKind(v);

        // Assert
        Assert.AreEqual(AirKind.None, kind);
    }

    /// What:  the layout of a view, stated or not.
    /// Why:   heights would be read in the wrong frame.
    /// ELI18: The test asks how the levels lie. Without a statement they are flat.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(null, AirLayout.Flat)]
    [DataRow(AirLayout.TerrainFollowing, AirLayout.TerrainFollowing)]
    public void AirLayout_View_IsFlatUnlessItSaysOtherwise(AirLayout? stated, AirLayout expected)
    {
        // Arrange
        AtmosphereView v = Legacy(5);
        v.Layout = stated;

        // Act
        AirLayout layout = AirView.AirLayout(v);

        // Assert
        Assert.AreEqual(expected, layout);
    }

    /// What:  the fields found in a full view.
    /// Why:   a field of the view would stay hidden.
    /// ELI18: The test looks for wind, heat and smoke in a full picture. All must be there.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AirHas_FullView_FindsEveryField()
    {
        // Arrange
        AtmosphereView v = Legacy(5);

        // Act
        var found = (AirView.AirHas(v, AirField.Wind), AirView.AirHas(v, AirField.Theta), AirView.AirHas(v, AirField.Smoke), AirView.HasAirWind(v));

        // Assert
        Assert.AreEqual((true, true, true, true), found);
    }

    /// What:  the fields found in a diagnosed view, whose temperature and smoke arrays are empty.
    /// Why:   the screens would draw empty temperature and smoke.
    /// ELI18: The test looks in a picture that has only wind. It must find only wind.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AirHas_DiagnosedView_FindsOnlyTheWind()
    {
        // Arrange
        AtmosphereView v = Legacy(5);
        v.Kind = AtmosphereViewKind.Diagnosed;
        v.ThetaAnomaly = [];
        v.Smoke = [];

        // Act
        var found = (AirView.AirHas(v, AirField.Wind), AirView.AirHas(v, AirField.Theta), AirView.AirHas(v, AirField.Smoke), AirView.HasAirWind(v));

        // Assert
        Assert.AreEqual((true, false, false, true), found);
    }

    /// What:  the fields of a surface-only view and of no view.
    /// Why:   the screens would read past an empty array.
    /// ELI18: The test looks in a picture with no levels. It must find nothing.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(true)]
    [DataRow(false)]
    public void AirHas_NoVolume_FindsNothing(bool surfaceView)
    {
        // Arrange
        AtmosphereView? v = surfaceView ? Legacy(0) : null;

        // Act
        bool any = AirView.AirHas(v, AirField.Wind) || AirView.AirHas(v, AirField.Theta) || AirView.AirHas(v, AirField.Smoke) || AirView.HasAirWind(v);

        // Assert
        Assert.IsFalse(any);
    }

    /// What:  an array shorter than the volume.
    /// Why:   a truncated field would be read past its end.
    /// ELI18: The test cuts one wind array. The wind must count as missing.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void AirHas_ShortArray_DoesNotTrustIt()
    {
        // Arrange
        AtmosphereView v = Legacy(5);
        v.W = new float[Plane * 5 - 1];

        // Act
        var found = (AirView.AirHas(v, AirField.Wind), AirView.AirHas(v, AirField.Theta));

        // Assert
        Assert.AreEqual((false, true), found);
    }

    /// What:  the height of a cell in the flat layout, with and without a datum.
    /// Why:   the air would be drawn inside or far above the ground.
    /// ELI18: The test asks how high a box is. It must add the base height.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(250.0, null, 350.0)]
    [DataRow(250.0, 300.0, 400.0)]
    [DataRow(null, null, 100.0)]
    public void CellHeightAsl_FlatLayout_AddsTheDatum(double? viewBase, double? given, double expected)
    {
        // Arrange
        AtmosphereView v = Legacy(5);
        v.BaseM = viewBase;

        // Act
        double h = AirView.CellHeightAsl(v, 3, 2, given);

        // Assert
        Assert.AreEqual(expected, h);
    }

    /// What:  the height of a cell in the terrain-following layout.
    /// Why:   the air over hills would be drawn at the wrong height.
    /// ELI18: The test asks how high a box over a hill is. The levels must follow the ground.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(0, 2, 320.0)]
    [DataRow(5, 2, 613.0)]
    [DataRow(5, 4, 829.0)]
    public void CellHeightAsl_TerrainFollowing_FollowsTheGround(int column, int level, double expected)
    {
        // Arrange
        AtmosphereView v = Legacy(5);
        v.Layout = AirLayout.TerrainFollowing;
        v.BaseM = 250;
        v.TopM = 3000;
        v.TerrainHeight[5] = 300;
        v.Levels = [10, 30, 70, 150, 310];

        // Act
        double h = AirView.CellHeightAsl(v, column, level);

        // Assert
        Assert.AreEqual(expected, h, 5e-7);
    }

    /// What:  a terrain-following view without its top.
    /// Why:   the height would become infinite or not a number.
    /// ELI18: The test leaves the top out. The levels must keep their full size.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void CellHeightAsl_NoTop_TakesAScaleOfOne()
    {
        // Arrange
        AtmosphereView v = Legacy(3);
        v.Layout = AirLayout.TerrainFollowing;
        v.BaseM = 0;
        Array.Fill(v.TerrainHeight, 100);

        // Act
        double h = AirView.CellHeightAsl(v, 1, 0);

        // Assert
        Assert.AreEqual(120, h, 5e-7);
    }

    /// What:  the view's heights against the grid of the atmosphere it describes.
    /// Why:   the screens and the solver would disagree about where the air is.
    /// ELI18: The test compares two ways to find the height of a box. They must agree.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void CellHeightAsl_ViewOfAnAtmosphereGrid_AgreesWithTheGrid()
    {
        // Arrange
        GridSpec spec = Core.Grid.MakeGridSpec(new LatLon { Lat = -33.715, Lon = 150.285 }, 6000, 100);
        var elevation = new float[spec.Nx * spec.Ny];
        for (int j = 0; j < spec.Ny; j++)
            for (int i = 0; i < spec.Nx; i++)
            {
                double a = (spec.X0 + i * 100.0) / 900;
                elevation[j * spec.Nx + i] = (float)(700 + 400 * Math.Exp(-(a * a)));
            }
        Terrain ridge = global::Fs.Solver.Terrain.Analysis.BuildTerrain(spec, elevation, "analytic test surface");
        AtmosGrid g = AtmosGrid.BuildAtmosGrid(ridge, null, null, QualityTier.Standard, 6000);
        int n = g.Nx * g.Ny;
        AtmosphereView view = Legacy(g.Nz);
        view.Grid = g.Grid;
        view.Layout = AirLayout.TerrainFollowing;
        view.Levels = g.ZetaC.Select(z => (float)z).ToArray();
        view.TerrainHeight = Enumerable.Range(0, n).Select(c => (float)(g.Zs[c] - g.ZMin)).ToArray();
        view.TopM = g.Hp;
        view.BaseM = g.ZMin;
        double worst = 0;

        // Act
        foreach (int c in (int[])[0, g.Nx * 7 + 3, n / 2, n - 1])
            for (int k = 0; k < g.Nz; k += 3)
                worst = Math.Max(worst, Math.Abs(AirView.CellHeightAsl(view, c, k) - (g.Zs[c] + g.ZetaC[k] * g.J[c])));

        // Assert
        Assert.IsTrue(worst < 5e-4, $"worst difference {worst} m");
    }

    /// What:  the time of the air of a view and how old it is.
    /// Why:   old air would be shown as current.
    /// ELI18: The test asks how old the air is. The age can never be negative.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(840.0, 0.0)]
    [DataRow(1140.0, 300.0)]
    [DataRow(800.0, 0.0)]
    public void AirAgeS_StampedView_GivesTheNonNegativeAge(double shown, double expected)
    {
        // Arrange
        AtmosphereView v = Legacy(5);
        v.Time = 14 * 60;

        // Act
        double? age = AirView.AirAgeS(v, shown);

        // Assert
        Assert.AreEqual((840.0, (double?)expected, 90.0), (AirView.AirTime(v), age, AirView.AirStaleS));
    }

    /// What:  a view without a time, with a bad time, or no view.
    /// Why:   an unstamped view would look fresh or very old.
    /// ELI18: The test gives a picture with no clock. The age must be unknown.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(true, null)]
    [DataRow(true, double.NaN)]
    [DataRow(false, null)]
    public void AirAgeS_NoUsableTime_GivesNull(bool hasView, double? time)
    {
        // Arrange
        AtmosphereView? v = hasView ? Legacy(5) : null;
        if (v != null) v.Time = time;

        // Act
        var result = (AirView.AirTime(v), AirView.AirAgeS(v, 100));

        // Assert
        Assert.AreEqual(((double?)null, (double?)null), result);
    }
}
