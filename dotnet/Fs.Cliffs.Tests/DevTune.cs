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
            var perfect = new DepthFit { Distance = s.Depth, Width = Scene.W, Height = Scene.H, Correlation = 1, MedianError = 0 };
            foreach (var (name, f) in ((string, DepthFit)[])[("perfect", perfect), ("bent", fit)])
            foreach (double[] t in (double[][])[[1.5, 12, 1], [1.5, 6, 1], [1.5, 8, 0.8], [2.5, 12, 1], [2.5, 8, 1], [2.5, 6, 1], [2.5, 8, 0.6], [4, 12, 1]])
            {
                CliffSurface.Tune = t;
                var (m, p, k) = s.ShapeError(CliffSurface.Build(s.Terrain, cliffs, cells, s.Camera, seen, f, null), cliffs);
                File.AppendAllText(log, $"{n} {name} [{string.Join(" ", t)}]: {m:0.00} of {p:0.00} m = {m / p:P0} on {k} {s.Last}\n");
            }
        }
    }
}
