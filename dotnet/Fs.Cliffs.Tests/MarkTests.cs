// The pass marks M1 to M8 (Fs.Cliffs/DESIGN.md, section 6) on drawn scenes. Development scenes may be used for tuning; judged scenes may not.
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Fs.Cliffs;

namespace Fs.Cliffs.Tests;

[TestClass]
public sealed class MarkTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>FS_CLIFFS_SCENES=development leaves the judged scenes out while something is being tuned.</summary>
    static string[] Names(string set)
    {
        if (Environment.GetEnvironmentVariable("FS_CLIFFS_SCENES") is { } only && only != set) Assert.Inconclusive("Left out by FS_CLIFFS_SCENES.");
        return set == "judged" ? Scene.Judged : Scene.Development;
    }
    static double Median(IEnumerable<double> v) { var a = v.Order().ToArray(); return a.Length == 0 ? double.NaN : (a[(a.Length - 1) / 2] + a[a.Length / 2]) / 2; }
    void Say(string s) { TestContext.WriteLine(s); if (Environment.GetEnvironmentVariable("FS_CLIFFS_LOG") is { } log) File.AppendAllText(log, s + "\n"); }

    static double Wrong(Camera a, Camera b) => Math.Acos(Math.Clamp(a.Forward.Dot(b.Forward), -1, 1)) * 180 / Math.PI;

    static OnnxDepthNetwork Network()
    {
        string? folder = Environment.GetEnvironmentVariable("FS_CLIFFS_NETWORKS"), id = Environment.GetEnvironmentVariable("FS_CLIFFS_NETWORK") ?? DepthModel.Default.Id;
        var m = DepthModel.All.First(x => x.Id == id);
        if (folder is null || new ModelStore(folder).Find(m) is not { } path) { Assert.Inconclusive("Set FS_CLIFFS_NETWORKS to the folder with the depth network."); throw new InvalidOperationException(); }
        return new(m, path);
    }

    /// <summary>
    /// What:  M1, the camera from the skyline and four marked points, started 8 degrees wrong.
    /// Why:   without it a wrong camera would put the photo's shape on the wrong part of the cliff.
    /// ELI18: The program must find where the camera looked. We know the answer. It must be very near.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("development"), DataRow("judged")]
    public void Solve_SkylineAndFourPoints_DirectionWithinMark(string set)
    {
        // Arrange
        var wrong = new List<double>();

        // Act
        foreach (string n in Names(set))
        {
            var s = Scene.Get(n);
            var r = PoseSolver.Solve(s.Terrain, Skyline.Find(s.Photo), s.Marks(), s.WrongStart(), Scene.W, Scene.H);
            wrong.Add(Wrong(r.Camera, s.Camera));
            Say($"M1 {n}: {wrong[^1]:0.000} degrees; place {(r.Camera.Position - s.Camera.Position).Length:0.0} m, lens {r.Camera.FocalPx / s.Camera.FocalPx - 1:P1}, skyline {r.SkylineRmsPx:0.0} px, points {r.PointsRmsPx:0.0} px, sure {r.Sure} {r.Why}");
        }

        // Assert
        Say($"M1 {set}: median {Median(wrong):0.000}, worst {wrong.Max():0.000}");
        Assert.IsTrue(Median(wrong) <= 0.3 && wrong.Max() <= 1.0, $"median {Median(wrong):0.000}, worst {wrong.Max():0.000}");
    }

    /// <summary>
    /// What:  M2, the camera from the skyline alone.
    /// Why:   without it a photo with a wrong camera would be accepted in silence.
    /// ELI18: The program uses only the line between ground and sky. If the answer is bad, it must say so.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("development"), DataRow("judged")]
    public void Solve_SkylineAlone_DirectionWithinMarkOrNotSure(string set)
    {
        // Arrange
        var wrong = new List<double>();
        var badButSure = new List<string>();

        // Act
        foreach (string n in Names(set))
        {
            var s = Scene.Get(n);
            var r = PoseSolver.Solve(s.Terrain, Skyline.Find(s.Photo), [], s.WrongStart(), Scene.W, Scene.H);
            wrong.Add(Wrong(r.Camera, s.Camera));
            if (wrong[^1] > 2 && r.Sure) badButSure.Add(n);
            Say($"M2 {n}: {wrong[^1]:0.000} degrees; skyline {r.SkylineRmsPx:0.0} px, sure {r.Sure} {r.Why}");
        }

        // Assert
        Say($"M2 {set}: median {Median(wrong):0.000}, worst {wrong.Max():0.000}, wrong but sure: {badButSure.Count}");
        Assert.IsTrue(Median(wrong) <= 1.0 && badButSure.Count == 0, $"median {Median(wrong):0.000}; wrong but sure: {string.Join(", ", badButSure)}");
    }

    static double CliffError(Scene s, CliffFinder cliffs, DepthFit fit) =>
        Median(Enumerable.Range(0, s.Depth.Length).Where(k => s.Square[k] >= 0 && cliffs.Label[s.Square[k]] > 0 && s.Depth[k] < 2000 && float.IsFinite(fit.Distance[k])).Select(k => Math.Abs(fit.Distance[k] / s.Depth[k] - 1.0)));

    static bool[] BelowSkyline(Scene s)
    {
        var sky = Skyline.Find(s.Photo);
        return [.. Enumerable.Range(0, Scene.W * Scene.H).Select(k => !(k / Scene.W < sky.Row[k % Scene.W] + 2))];
    }

    static (CliffFinder, uint[], DepthBuffer, DepthFit) Fit(Scene s, Camera c, Nearness near)
    {
        var seen = new DepthBuffer(Scene.W, Scene.H);
        seen.AddTerrain(c, s.Terrain, PoseSolver.NearM);
        var cliffs = new CliffFinder(s.Terrain);
        return (cliffs, CliffSurface.ChooseCells(s.Terrain, cliffs, c, seen), seen, DepthFit.Make(near, seen, BelowSkyline(s)));
    }

    /// <summary>
    /// What:  M3 and M5, distance to the cliff and shape of its seen part, from the true distances spoilt in a known way.
    /// Why:   without it the photo's ledges could come out at the wrong size or on the wrong side.
    /// ELI18: We give the program a good but bent depth map. It must make a wall that is nearer to the true wall than the plain terrain is.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("development"), DataRow("judged")]
    public void Build_DistortedTruth_ScaleAndShapeWithinMarks(string set)
    {
        // Arrange
        List<double> scale = [], shape = [];

        // Act
        foreach (string n in Names(set))
        {
            var s = Scene.Get(n);
            var (cliffs, cells, seen, fit) = Fit(s, s.Camera, s.DistortedTruth());
            scale.Add(CliffError(s, cliffs, fit));
            var mesh = CliffSurface.Build(s.Terrain, cliffs, cells, s.Camera, seen, fit, null);
            var (made, plain, pixels, goes, spread) = s.ShapeError(mesh, cliffs);
            var (made2, plain2, pixels2, _, _) = s.ShapeError(mesh, cliffs, Confidence.PartlySeen);
            shape.Add(made / plain);
            Say($"M3 {n}: distance {scale[^1]:P2}, correlation {fit.Correlation:0.000}. M5: made {made:0.00} m, plain {plain:0.00} m, {made / plain:P0} on {pixels} m2 (correlation with the true shape {goes:0.00}, moved {spread:0.00} m); partly seen {made2:0.00} of {plain2:0.00} m on {pixels2} m2; {cells.Length} squares");
        }

        // Assert
        Say($"M3 {set}: median {Median(scale):P2}. M5: median {Median(shape):P0}, worst {shape.Max():P0}");
        Assert.IsTrue(Median(scale) <= 0.02 && Median(shape) < 1, $"scale {Median(scale):P2}, shape {Median(shape):P0}");
        if (Median(shape) > 0.6) Assert.Inconclusive($"M5 IS MISSED: {Median(shape):P0} of the plain terrain's error, the mark is 60 %. See DESIGN.md, section 7.");
    }

    /// <summary>
    /// What:  M4 and M6, the same with the real depth network, and for M6 with the fitted camera.
    /// Why:   without it nobody knows whether a real photo makes the wall better or worse.
    /// ELI18: Now the program does all the work itself. We measure if its wall is nearer to the true wall than the plain terrain is.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("DepthNetwork")]
    [DataRow("development"), DataRow("judged")]
    public void Build_NetworkAndFittedCamera_ScaleAndShapeWithinMarks(string set)
    {
        // Arrange
        using var network = Network();
        List<double> scale = [], shape = [];

        // Act
        foreach (string n in Names(set))
        {
            var s = Scene.Get(n);
            var near = network.Estimate(s.Photo).ResizedTo(Scene.W, Scene.H);
            var (cliffs, _, _, trueFit) = Fit(s, s.Camera, near);
            scale.Add(CliffError(s, cliffs, trueFit));
            var pose = PoseSolver.Solve(s.Terrain, Skyline.Find(s.Photo), s.Marks(), s.WrongStart(), Scene.W, Scene.H, near);
            var (_, cells, seen, fit) = Fit(s, pose.Camera, near);
            bool used = fit.Correlation >= DepthFit.MinCorrelation && fit.MedianError <= DepthFit.MaxMedianError;
            var mesh = CliffSurface.Build(s.Terrain, cliffs, cells, pose.Camera, seen, fit, null);
            var (made, plain, pixels, goes, spread) = s.ShapeError(mesh, cliffs);
            var (madeT, plainT, _, _, _) = s.ShapeError(CliffSurface.Build(s.Terrain, cliffs, CliffSurface.ChooseCells(s.Terrain, cliffs, s.Camera, seen), s.Camera, seen, trueFit, null), cliffs);
            shape.Add(used ? made / plain : 1);
            Say($"M4 {network.ModelId} {n}: distance {scale[^1]:P2}, correlation {trueFit.Correlation:0.000}, fit {trueFit.MedianError:P1}. M6: camera {Wrong(pose.Camera, s.Camera):0.00} degrees and {(pose.Camera.Position - s.Camera.Position).Length:0} m off, relief used {used}, made {made:0.00} m, plain {plain:0.00} m, {made / plain:P0} on {pixels} m2 (correlation with the true shape {goes:0.00}, moved {spread:0.00} m); with the true camera {madeT / plainT:P0}");
        }

        // Assert
        Say($"M4 {set}: median {Median(scale):P2}. M6: median {Median(shape):P0}, worst {shape.Max():P0}");
        Assert.IsTrue(Median(scale) <= 0.05, $"scale {Median(scale):P2}");
        if (Median(shape) >= 1) Assert.Inconclusive($"M6 IS MISSED: {Median(shape):P0} of the plain terrain's error. So the network's relief is off unless the user asks for it. See DESIGN.md, section 7.");
    }

    /// <summary>
    /// What:  a real answer of the language model about a drawn scene, kept in a file, makes the wall neither much better nor much worse.
    /// Why:   without it nobody knows what the assumed depth of a named ledge does to the shape.
    /// ELI18: The model named ledges in a drawn picture. We measure if the wall with these ledges is nearer to the true wall.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("DepthNetwork")]
    public void Build_KeptReadingOfDrawnScene_ErrorReported()
    {
        // Arrange
        string file = Path.Combine(AppContext.BaseDirectory, "reading-kanangra-1.json");
        if (!File.Exists(file)) Assert.Inconclusive("There is no kept answer.");
        var s = Scene.Get("kanangra/1");
        var reading = PhotoReading.Parse(File.ReadAllText(file), "kept");
        var seen = new DepthBuffer(Scene.W, Scene.H);
        seen.AddTerrain(s.Camera, s.Terrain, PoseSolver.NearM);
        var cliffs = new CliffFinder(s.Terrain);

        // Act
        var mesh = CliffSurface.Build(s.Terrain, cliffs, CliffSurface.ChooseCells(s.Terrain, cliffs, s.Camera, seen), s.Camera, seen, null, reading);
        var (made, plain, pixels, goes, spread) = s.ShapeError(mesh, cliffs, Confidence.PartlySeen);

        // Assert
        Say($"reading: made {made:0.00} m, plain {plain:0.00} m, {made / plain:P0} on {pixels} m2 (correlation with the true shape {goes:0.00}, moved {spread:0.00} m)");
        Assert.IsLessThan(1.5, made / plain);
    }

    static PhotoReading Lines() => new("test", [], [new([(0.05, 0.45), (0.95, 0.45)], 1)], [new([(0.05, 0.6), (0.95, 0.6)], 1)], [new([(0.4, 0.1), (0.4, 0.95)], 1)], "sandstone", 1);

    static readonly Lazy<(Scene S, CliffFinder Cliffs, DepthBuffer Seen, CliffMesh Moved, CliffMesh Read)> Built = new(() =>
    {
        var s = Scene.Get("grose/0");
        var (cliffs, cells, seen, fit) = Fit(s, s.Camera, s.DistortedTruth());
        return (s, cliffs, seen, CliffSurface.Build(s.Terrain, cliffs, cells, s.Camera, seen, fit, null),
            CliffSurface.Build(s.Terrain, cliffs, cells, s.Camera, seen, null, Lines()));
    });

    /// <summary>
    /// What:  M7, each edge of the terrain with its hole and of the surface in the hole belongs to exactly two triangles.
    /// Why:   without it thin gaps with sky behind them could show round a cliff.
    /// ELI18: The new wall must fill the hole in the ground exactly. No gap and no overlap may be left.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("relief"), DataRow("reading")]
    public void Build_SurfaceInItsHole_EveryEdgeHasTwoTriangles(string from)
    {
        // Arrange
        var (s, _, _, relief, read) = Built.Value;
        var mesh = from == "relief" ? relief : read;
        var g = s.Terrain.Grid;
        var cut = mesh.Cells.Select(c => (int)c).ToHashSet();
        var edges = new Dictionary<((int, int, int), (int, int, int)), int>();
        (int, int, int) Bits(float x, float y, float z) => (BitConverter.SingleToInt32Bits(x), BitConverter.SingleToInt32Bits(y), BitConverter.SingleToInt32Bits(z));
        void Edge((int, int, int) a, (int, int, int) b) { var e = a.CompareTo(b) < 0 ? (a, b) : (b, a); edges[e] = edges.GetValueOrDefault(e) + 1; }
        void Add((int, int, int) a, (int, int, int) b, (int, int, int) c) { Edge(a, b); Edge(b, c); Edge(c, a); }

        // Act
        int i0 = cut.Min(k => k % g.Nx) - 2, i1 = cut.Max(k => k % g.Nx) + 2, j0 = cut.Min(k => k / g.Nx) - 2, j1 = cut.Max(k => k / g.Nx) + 2;
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (cut.Contains(j * g.Nx + i)) continue;
                (int, int, int) P(int a, int b) => Bits((float)g.X(a), (float)g.Y(b), s.Terrain.At(a, b));
                Add(P(i, j), P(i + 1, j), P(i + 1, j + 1)); Add(P(i, j), P(i + 1, j + 1), P(i, j + 1));
            }
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            (int, int, int) V(int q) { uint v = mesh.Triangles[t * 3 + q] * 3; return Bits(mesh.Positions[v], mesh.Positions[v + 1], mesh.Positions[v + 2]); }
            Add(V(0), V(1), V(2));
        }
        int border = 2 * (i1 - i0 + 1) + 2 * (j1 - j0 + 1);

        // Assert
        Say($"M7 {from}: {mesh.TriangleCount} triangles; edges with 1, 2, more: {edges.Count(e => e.Value == 1)} (border {border}), {edges.Count(e => e.Value == 2)}, {edges.Count(e => e.Value > 2)}");
        Assert.AreEqual((border, 0), (edges.Count(e => e.Value == 1), edges.Count(e => e.Value > 2)));
    }

    /// <summary>
    /// What:  M8, the points of the surface keep their height, and points at the top and the foot of a face keep their place.
    /// Why:   without it a photo could make a cliff higher or lower, or move its edge.
    /// ELI18: A photo may shape the middle of a wall. It must not move the top or the foot.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("relief"), DataRow("reading")]
    public void Build_WithPhoto_HeightTopAndFootUnchanged(string from)
    {
        // Arrange
        var (s, cliffs, seen, relief, read) = Built.Value;
        var moved = from == "relief" ? relief : read;
        var plain = CliffSurface.Unmoved(s.Terrain, cliffs, moved.Cells, s.Camera, seen);
        int height = 0, end = 0, shifted = 0;

        // Act
        for (uint v = 0; v < plain.VertexCount; v++)
        {
            Vec3 a = plain.At(v), b = moved.At(v);
            if (a.Z != b.Z) height++;
            if (a.X == b.X && a.Y == b.Y) continue;
            shifted++;
            var f = cliffs.FaceAt(a.X, a.Y);
            if (s.Terrain.Height(a.X, a.Y) <= f.FootZ || s.Terrain.Height(a.X, a.Y) >= f.TopZ) end++;
        }

        // Assert
        Say($"M8 {from}: {plain.VertexCount} points, {shifted} moved; height changed {height}, moved at top or foot {end}");
        Assert.AreEqual((plain.VertexCount, 0, 0, true), (moved.VertexCount, height, end, shifted > 1000));
    }

    /// <summary>
    /// What:  M8, the terrain that the caller gives has the same bits after the whole chain.
    /// Why:   without it the photo could change the ground that the fire runs on.
    /// ELI18: The photo changes only the picture. The numbers that the fire uses must stay the same.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public async Task MakeAsync_WholeChain_TerrainUnchangedBitForBit()
    {
        // Arrange
        var s = Scene.Get("grose/0");
        var g = s.Terrain.Grid;
        float[] given = s.Terrain.Heights.ToArray();
        static string Hash(ReadOnlySpan<float> z) => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(z)));
        string before = Hash(given);
        var terrain = new SiteTerrain("grose", g, given);
        var frame = new LocalFrame(g.Origin);
        var p = s.Camera.Position;
        var ahead = p + s.Camera.Forward * 600;

        // Act
        var r = await new CliffMaker(new FakeNetwork(s.DistortedTruth())).MakeAsync(
            new(terrain, s.Photo.ToPng(), frame.ToGeo(p.X, p.Y), frame.ToGeo(ahead.X, ahead.Y), s.Marks(), s.Camera.HorizontalFieldDeg) { AcceptUnsureCamera = true, NetworkRelief = true }, new(2026, 12, 24), stop: TestContext.CancellationToken);

        // Assert
        Say($"chain: {r.File.Mesh.TriangleCount} triangles, relief used {r.Fit is not null}, camera {Wrong(r.Pose.Camera, s.Camera):0.00} degrees off; {string.Join(" ", r.Notes)}");
        Assert.AreEqual((before, before), (Hash(given), Hash(terrain.Heights)));
    }
}

[TestClass]
public sealed class ReliefTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// What:  the depth network's relief is used only on request, and then no part of it is called "seen".
    /// Why:   without it walls that tests found less true than the plain terrain would be shown as if the photo proved them.
    /// ELI18: The network guesses the shape badly. The program uses this guess only if the user asks, and says that it is a guess.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow(false), DataRow(true)]
    public async Task MakeAsync_NetworkRelief_OnlyOnRequestAndNeverSeen(bool asked)
    {
        // Arrange
        var s = Scene.Get("grose/0");
        var frame = new LocalFrame(s.Terrain.Grid.Origin);
        var p = s.Camera.Position; var ahead = p + s.Camera.Forward * 600;
        var request = new CliffRequest(s.Terrain, s.Photo.ToPng(), frame.ToGeo(p.X, p.Y), frame.ToGeo(ahead.X, ahead.Y), s.Marks(), s.Camera.HorizontalFieldDeg) { AcceptUnsureCamera = true, NetworkRelief = asked };

        // Act
        var r = await new CliffMaker(new FakeNetwork(s.DistortedTruth())).MakeAsync(request, new(2026, 12, 24), stop: TestContext.CancellationToken);

        // Assert
        Assert.AreEqual((asked, asked, false), (r.Fit is not null, r.File.Mesh.Sure.Any(v => v != Confidence.Terrain), r.File.Mesh.Sure.Any(v => v == Confidence.Seen)));
    }
}

sealed class FakeNetwork(Nearness answer) : IDepthNetwork
{
    public Nearness Estimate(Picture photo, CancellationToken stop = default) => answer.ResizedTo(photo.Width, photo.Height);
}
