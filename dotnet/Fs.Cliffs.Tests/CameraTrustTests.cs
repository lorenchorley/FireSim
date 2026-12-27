// When a camera may be used: the limits, the comparison of widths of view, made-up cameras, and the one real photo of the study
// (read from studies/, where it already is; no picture of it is made or kept by these tests).
using Fs.Cliffs;

namespace Fs.Cliffs.Tests;

[TestClass]
public sealed class CameraTrustTests
{
    static CameraFit Fit(double skyline, double spread = 0, double? rival = null) => new(146, 60, skyline, double.NaN, 0, spread, rival);

    /// <summary>
    /// What:  a camera whose skyline fits to a few pixels is sure.
    /// Why:   without it a good camera could be refused and the photo would add nothing.
    /// ELI18: The two lines are near each other. The program uses the camera.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void Judge_SkylineFitsWell_Sure()
    {
        // Arrange
        var fit = Fit(4.8);

        // Act
        var (sure, refused, _) = PoseSolver.Judge(fit);

        // Assert
        Assert.IsTrue(sure && !refused);
    }

    /// <summary>
    /// What:  a camera in the middle band is not sure, and not refused.
    /// Why:   without it the user could not go on with a camera that is nearly right.
    /// ELI18: The two lines are not very near. The program asks the user.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void Judge_SkylineInMiddleBand_UnsureNotRefused()
    {
        // Arrange
        var fit = Fit(9);

        // Act
        var (sure, refused, _) = PoseSolver.Judge(fit);

        // Assert
        Assert.IsTrue(!sure && !refused);
    }

    /// <summary>
    /// What:  a camera whose skyline fails is refused, with the ways to help in the reason.
    /// Why:   without it detail from the photo would be drawn on a wrong wall.
    /// ELI18: The two lines are far apart. The program draws nothing and says what to do.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void Judge_SkylineFails_RefusedWithHelp()
    {
        // Arrange
        var fit = Fit(15.9);

        // Act
        var (_, refused, why) = PoseSolver.Judge(fit);

        // Assert
        Assert.IsTrue(refused && why.Contains("larger area", StringComparison.Ordinal) && why.Contains("two or three points", StringComparison.Ordinal) && why.Contains("width of view", StringComparison.Ordinal), why);
    }

    /// <summary>
    /// What:  two directions that fit about as well are refused.
    /// Why:   without it one of two walls would get the photo's detail by chance.
    /// ELI18: The photo can look two ways. The program does not guess.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void Judge_TwoDirections_Refused()
    {
        // Arrange
        var fit = Fit(4, rival: 200);

        // Act
        var (_, refused, _) = PoseSolver.Judge(fit);

        // Assert
        Assert.IsTrue(refused);
    }

    /// <summary>
    /// What:  a very different width of view that fits about as well is reported as a rival.
    /// Why:   without it a camera 34 degrees wide is taken for one of 60, because its skyline fits a little better.
    /// ELI18: A narrow view and a wide view both match. The program must know that it cannot choose.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void ChooseWidth_OtherWidthFitsAboutAsWell_Rival()
    {
        // Arrange
        (double, double)[] found = [(1960, 3.5), (1040, 4.8)];

        // Act
        var (_, rival) = PoseSolver.ChooseWidth(found);

        // Assert
        Assert.AreEqual(1, rival);
    }

    /// <summary>
    /// What:  a very different width that fits much worse is no rival.
    /// Why:   without it every photo with no known width would be refused.
    /// ELI18: One view matches. The other view does not. The program takes the first one.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void ChooseWidth_OtherWidthFitsMuchWorse_NoRival()
    {
        // Arrange
        (double, double)[] found = [(700, 16), (1040, 3)];

        // Act
        var (best, rival) = PoseSolver.ChooseWidth(found);

        // Assert
        Assert.IsTrue(best == 1 && rival is null);
    }

    /// <summary>
    /// What:  with drawn pictures of a known camera and no known lens, the width found is near the truth, or the camera is refused.
    /// Why:   without it a wrong width would be accepted in silence.
    /// ELI18: We know how wide the camera saw. The program must find it, or must say that it cannot.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("grose/0"), DataRow("kanangra/1")]
    public void Solve_LensUnknown_WidthNearTruthOrRefused(string name)
    {
        // Arrange
        var s = Scene.Get(name);

        // Act
        var r = PoseSolver.Solve(s.Terrain, Skyline.Find(s.Photo), [], s.WrongStart(), Scene.W, Scene.H);

        // Assert
        Console.WriteLine($"{name}: field {r.Camera.HorizontalFieldDeg:0.0} (true {s.Camera.HorizontalFieldDeg:0.0}), skyline {r.SkylineRmsPx:0.0} px, sure {r.Sure}, refused {r.Refused}. {r.Why}");
        Assert.IsTrue(r.Refused || !r.Sure || Math.Abs(r.Camera.HorizontalFieldDeg - s.Camera.HorizontalFieldDeg) < 6, $"{r.Camera.HorizontalFieldDeg:0.0} for {s.Camera.HorizontalFieldDeg:0.0}");
    }

    // The study's photo: taken at Govetts Leap, looking about 146 degrees (the study's own finding). Areas as the application builds them
    // around the bundled site: 9 km is the site itself, 6 km its middle.
    static readonly GeoPoint Eye = new(-33.6286, 150.3116);

    static SiteTerrain Area(int cells)
    {
        var all = Scene.Site("grose");
        int cut = (all.Grid.Nx - cells) / 2;
        var z = new float[cells * cells];
        for (int j = 0; j < cells; j++)
            for (int i = 0; i < cells; i++) z[j * cells + i] = all.At(i + cut, j + cut);
        return new("grose", TerrainGrid.Centred(all.Grid.Origin, cells, all.Grid.CellSize), z);
    }

    static (CliffResult? Result, string Refusal) Study(int cells, double? field, bool accept)
    {
        var terrain = Area(cells);
        var frame = new LocalFrame(terrain.Grid.Origin);
        var (x, y) = frame.ToLocal(Eye);
        var look = frame.ToGeo(x + 800 * Math.Sin(146 * Math.PI / 180), y + 800 * Math.Cos(146 * Math.PI / 180));
        byte[] photo = File.ReadAllBytes(Path.Combine(Scene.Root(), "studies", "cliff-from-photo", "01-single-photo-depth", "inputs", "photo.jpg"));
        try
        {
            var r = new CliffMaker(null).MakeAsync(new(terrain, photo, Eye, look, [], field) { AcceptUnsureCamera = accept }, new DateOnly(2026, 12, 27)).GetAwaiter().GetResult();
            Console.WriteLine($"{cells * 10} m, width {field}: direction {r.Pose.Camera.YawDeg:0.0}, field {r.Pose.Camera.HorizontalFieldDeg:0.0}, skyline {r.Pose.SkylineRmsPx:0.0} px, sure {r.Pose.Sure}. {r.Pose.Why}");
            return (r, "");
        }
        catch (CliffException e)
        {
            Console.WriteLine($"{cells * 10} m, width {field}: {e.Message}");
            return (null, e.Message);
        }
    }

    /// <summary>
    /// What:  the study's photo on the 6 km area draws nothing, also when the user accepts a camera that is not sure.
    /// Why:   without it the photo's detail is drawn on walls that the photo does not show.
    /// ELI18: The area is too small for this photo. The program refuses, always.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void MakeAsync_StudyPhotoSmallArea_Refused()
    {
        // Arrange
        const int cells = 600;

        // Act
        var (result, _) = Study(cells, null, accept: true);

        // Assert
        Assert.IsNull(result);
    }

    /// <summary>
    /// What:  the study's photo with no width of view is refused, or found with a width near 60 degrees.
    /// Why:   without it the camera 34 degrees wide comes back, which puts the detail on wrong walls.
    /// ELI18: The program does not know how wide the photo sees. It must not take a wrong width.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void MakeAsync_StudyPhotoNoWidth_NeverAWrongWidth()
    {
        // Arrange
        const int cells = 900;

        // Act
        var (result, _) = Study(cells, null, accept: true);

        // Assert
        Assert.IsTrue(result is null || Math.Abs(result.Pose.Camera.HorizontalFieldDeg - 60) < 9, $"field {result?.Pose.Camera.HorizontalFieldDeg:0.0}");
    }

    /// <summary>
    /// What:  the study's photo with its width given looks the way the study found.
    /// Why:   without it the new limits could refuse the one real photo that works.
    /// ELI18: The user says how wide the photo sees. The program finds the direction.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void MakeAsync_StudyPhotoWidthGiven_DirectionFound()
    {
        // Arrange
        const int cells = 900;

        // Act
        var (result, why) = Study(cells, 66, accept: false);

        // Assert
        Assert.IsTrue(result is not null && Math.Abs(Camera.AngleDiff(result.Pose.Camera.YawDeg, 146)) < 5, why);
    }
}
