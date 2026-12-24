// TEMPORARY: development scenes only.
using Fs.Cliffs;
namespace Fs.Cliffs.Tests;
[TestClass]
public sealed class DevTune
{
    [TestMethod, TestCategory("Dev")]
    public void Tune()
    {
        var log = Environment.GetEnvironmentVariable("FS_CLIFFS_LOG")!;
        foreach (string n in Scene.Development)
        {
            var s = Scene.Get(n);
            var seen = new DepthBuffer(Scene.W, Scene.H); seen.AddTerrain(s.Camera, s.Terrain, PoseSolver.NearM);
            var cliffs = new CliffFinder(s.Terrain); var cells = CliffSurface.ChooseCells(s.Terrain, cliffs, s.Camera, seen);
            var fit = DepthFit.Make(s.DistortedTruth(), seen);
            foreach (double[] t in (double[][])[[0.8, 6, 1, 0.12], [2, 6, 1, 0.12], [3, 6, 1, 0.12], [4.5, 6, 1, 0.12], [3, 6, 0.6, 0.12], [3, 6, 1, 1], [3, 3, 1, 1], [3, 6, 0, 1]])
            {
                CliffSurface.Tune = t;
                var (m, p, k) = s.ShapeError(CliffSurface.Build(s.Terrain, cliffs, cells, s.Camera, seen, fit, null), cliffs);
                File.AppendAllText(log, $"{n} [{string.Join(" ", t)}]: {m:0.00} of {p:0.00} m = {m / p:P0} on {k}\n");
            }
        }
    }
}
