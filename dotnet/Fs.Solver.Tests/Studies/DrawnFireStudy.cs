// How much a small fire is too large because of the margin of 0.75 cells round every ignition: grass, flat ground, constant wind of 4 m/s, against the exact front
// that starts from what was drawn (see GridStudy).
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.Studies;

[TestClass]
[DoNotParallelize]
public sealed class DrawnFireStudy
{
    private static (double X, double Y)[] Circle(double r) => [.. Enumerable.Range(0, 64).Select(q => (r * Math.Cos(q * Math.PI / 32), r * Math.Sin(q * Math.PI / 32)))];

    private static readonly Dictionary<string, (IgnitionKind Kind, (double X, double Y)[] Points)> Shapes = new()
    {
        ["circle 60 m"] = (IgnitionKind.Area, Circle(60)),
        ["circle 150 m"] = (IgnitionKind.Area, Circle(150)),
        ["square 10 m"] = (IgnitionKind.Area, [(-5, -5), (5, -5), (5, 5), (-5, 5)]),
        ["strip 20 x 300 m"] = (IgnitionKind.Area, [(-77.8, -128.6), (94.2, 117.1), (77.8, 128.6), (-94.2, -117.1)]),
        ["point"] = (IgnitionKind.Point, [(0, 0)]),
        ["line 200 m"] = (IgnitionKind.Line, [(0, -100), (0, 100)]),
    };

    /// <summary>
    /// What:  burnt area and head distance of small fires, for the three slow starts, with and without the corrections of the front and the size as drawn,
    ///        against the exact front that starts from the drawing. With cells of 30 m the mean of 9 places inside a cell.
    /// Why:   the margin round an ignition and the slow start hide each other: one corrected without the other could make small fires worse.
    /// ELI18: We draw small fires. We measure how much too large they are, with each correction on and off.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow(30.0, 3)]
    [DataRow(10.0, 1)]
    public void Ignite_SmallShapes_WritesTheErrorAgainstTheDrawing(double cell, int places)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only($"drawn {StudyOut.N(cell)}");
        double[] times = [240, 600, 1800];
        var jobs = (from shape in Shapes.Keys from scheme in new[] { "today", "front" } from rule in new[] { "none", "today", "rule" } from drawn in new[] { false, true }
                    where !drawn || Shapes[shape].Kind == IgnitionKind.Area select (shape, scheme, rule, drawn)).ToArray();
        var found = new string[jobs.Length];

        // Act
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, q =>
        {
            var (shape, scheme, rule, drawn) = jobs[q];
            var runs = new List<List<GridStudy.Row>>();
            for (int i = 0; i < places; i++)
            {
                for (int j = 0; j < places; j++)
                {
                    runs.Add(GridStudy.Burn(cell, 0, p =>
                    {
                        GrassFireStudy.Rules[rule]?.Invoke(p);
                        GridStudy.Schemes[scheme](p);
                        p.LevelSet.AreaAsDrawn = drawn;
                    }, times, (i / (double)places, j / (double)places), FuelType.Grassland, 14.4, 3000, 700, 6, Shapes[shape]));
                }
            }
            found[q] = string.Join('\n', times.Select((t, a) =>
            {
                double[] ha = [.. runs.Select(r => r[a].ExactHa * (1 + r[a].AreaPct / 100))], head = [.. runs.Select(r => r[a].ExactHead * (1 + r[a].HeadPct / 100))];
                return string.Join(',', shape, StudyOut.N(cell), scheme, rule, drawn ? "drawn" : "margin", StudyOut.N(t / 60), StudyOut.N(runs.Average(r => r[a].ExactHa), "0.000"), StudyOut.N(ha.Average(), "0.000"),
                    StudyOut.N(ha.Min(), "0.000"), StudyOut.N(ha.Max(), "0.000"), StudyOut.N(runs.Average(r => r[a].ExactHead), "0.0"), StudyOut.N(head.Average(), "0.0"));
            }));
        });

        // Assert
        StudyOut.Write($"drawn-{StudyOut.N(cell)}.csv", ["shape,cell_m,front,slow_start,size,minutes,exact_ha,ha,ha_min,ha_max,exact_head_m,head_m", .. found]);
        Assert.IsTrue(found.All(f => f.Length > 0));
    }
}
