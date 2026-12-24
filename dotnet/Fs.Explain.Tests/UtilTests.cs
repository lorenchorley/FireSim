// src/explain/util.test.ts: angle arithmetic, soft ratios, tile keys and top-K, the spatial hash, the distance
// transform, the Wilson breach vectors, the lee-of-divide test and the attachment score.
using Fs.Explain.Rules;
using Fs.Explain.Tests.Testing;

namespace Fs.Explain.Tests;

[TestClass]
public sealed class UtilTests
{
    static readonly GridSpec G = Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, 3000, 30);

    /// What:  the smallest angle between two azimuths, and NaN for an unknown one.
    /// Why:   a wind shift across north is read as a turn of 340° and raises false cards.
    /// ELI18: Two directions have a small angle between them. The program finds that angle. An unknown direction gives an unknown angle.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(350.0, 10.0, 20.0)]
    [DataRow(10.0, 350.0, 20.0)]
    [DataRow(0.0, 180.0, 180.0)]
    [DataRow(double.NaN, 3.0, double.NaN)]
    public void AngDist_TwoAzimuths_IsTheSmallestAngle(double a, double b, double expected)
    {
        // Arrange
        // Act
        double d = Util.AngDist(a, b);

        // Assert
        Assert.AreEqual(expected, d);
    }

    /// What:  the soft ratios reach 1 exactly at their threshold, are capped at 2 and are 0 for NaN.
    /// Why:   every detector fires from these ratios; an off-by-one moves every card.
    /// ELI18: A value that reaches its limit gives 1. A value below the limit gives less than 1.
    [TestMethod]
    [TestCategory("Explain")]
    public void SoftRatios_AroundTheThreshold_ReachOneExactlyWhenItHolds()
    {
        // Arrange
        // Act
        double[] exact = [Util.Ge(10, 10), Util.Ge(100, 10), Util.Ge(double.NaN, 10), Util.Le(10, 10), Util.Le(-5, 10), Util.Le(double.NaN, 10), Util.AngLe(45, 45), Util.AngLe(double.NaN, 45), Util.SoftAnd(1.5, 1.2, 0.9)];
        double[] below = [Util.Ge(9.9, 10), Util.Le(11, 10), Util.AngLe(50, 45)];

        // Assert
        CollectionAssert.AreEqual(new double[] { 1, 2, 0, 1, 2, 0, 1, 0, 0.9 }, exact);
        Assert.IsTrue(below.All(v => v < 1), string.Join(", ", below));
    }

    /// What:  the circular mean of azimuths on both sides of north.
    /// Why:   a mean of 350° and 10° that gives 180° turns every aggregated direction round.
    /// ELI18: The mean of two directions near north is near north.
    [TestMethod]
    [TestCategory("Explain")]
    public void CircularMean_AcrossNorth_IsNorth()
    {
        // Arrange
        var m = new CircularMean();

        // Act
        m.Add(350);
        m.Add(10);

        // Assert
        Assert.IsTrue(Math.Min(m.Mean(), 360 - m.Mean()) < 1e-9);
    }

    /// What:  the circular mean of two opposite azimuths.
    /// Why:   a card states a direction that the data does not have.
    /// ELI18: Two opposite directions have no mean direction.
    [TestMethod]
    [TestCategory("Explain")]
    public void CircularMean_OppositeAzimuths_IsNaN()
    {
        // Arrange
        var m = new CircularMean();

        // Act
        m.Add(0);
        m.Add(180);

        // Assert
        Assert.IsTrue(double.IsNaN(m.Mean()));
    }

    /// What:  the median of the finite values only.
    /// Why:   one NaN wind cell hides the whole median.
    /// ELI18: The middle value ignores values that are not numbers.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(new[] { 3.0, double.NaN, 1.0, double.PositiveInfinity, 2.0 }, 2.0)]
    [DataRow(new[] { 4.0, 1.0, 3.0, 2.0 }, 2.5)]
    [DataRow(new[] { double.NaN }, double.NaN)]
    public void MedianFinite_WithNonFiniteValues_IgnoresThem(double[] values, double expected)
    {
        // Arrange
        // Act
        double median = Util.MedianFinite(values);

        // Assert
        Assert.AreEqual(expected, median);
    }

    /// What:  500 m tile keys kind:x:y counted from the south-west corner.
    /// Why:   card keys change and every card is raised again after a restore.
    /// ELI18: Each square of 500 m has a name. The first square is at the south-west corner.
    [TestMethod]
    [TestCategory("Explain")]
    public void Tiles_CornerCells_HaveKeysFromTheSouthWest()
    {
        // Arrange
        var t = new Tiles(G, 500);
        int northEast = (G.Ny - 1) * G.Nx + G.Nx - 1;

        // Act
        string[] keys = [t.Key("upslope-run", t.OfCell(0)), t.Key("x", t.OfCell(northEast))];

        // Assert
        Assert.AreEqual(Math.Ceiling(G.Nx / (500 / 30.0)), t.Tnx);
        CollectionAssert.AreEqual(new[] { "upslope-run:0:0", $"x:{t.Tnx - 1}:{t.Tny - 1}" }, keys);
        Assert.AreEqual(0, t.OfPoint(-1e6, -1e6));
    }

    /// What:  the score of a tile is its K-th largest cell score, with K at most the maximum.
    /// Why:   "at least K cells" rules fire on one hot cell.
    /// ELI18: A square fires only when K cells are high. The K-th best cell gives the score.
    [TestMethod]
    [TestCategory("Explain")]
    public void TileTopK_ScoresAdded_GivesTheKthLargest()
    {
        // Arrange
        var tiles = new Tiles(G, 500);
        var acc = new TileTopK(tiles, 32);
        int t = tiles.OfCell(0);
        acc.Reset(5);

        // Act
        foreach (double v in new[] { 1.2, 0.5, 1.8, 1.1, 1.0, 0.9 }) acc.Add(0, v);
        double fifth = acc.Score(t);
        acc.Add(0, 1.05);
        double fifthAfter = acc.Score(t);
        double best = acc.Value(t, 0);
        acc.Reset(3);
        int touched = acc.TouchedCount;
        acc.Add(0, 2);
        double fewer = acc.Score(t);
        acc.Reset(40);
        for (int a = 0; a < 40; a++) acc.Add(0, 1 + a / 100.0);

        // Assert
        Assert.AreEqual(0.9, fifth, 1e-6);
        Assert.AreEqual(1.0, fifthAfter, 1e-6);
        Assert.AreEqual(1.8, best, 1e-6);
        Assert.AreEqual(0, touched);
        Assert.AreEqual(0, fewer);
        Assert.AreEqual(32, acc.Size(t));
    }

    /// What:  the nearest cell of the spatial hash against a search of every cell.
    /// Why:   distances to the front are wrong and nothing shows it.
    /// ELI18: The fast search and the slow search find the same distance.
    [TestMethod]
    [TestCategory("Explain")]
    public void CellHashNearest_RandomSets_EqualsBruteForce()
    {
        // Arrange
        var h = new CellHash(G, 250);
        double seed = 7;
        double Rnd() => (seed = seed * 16807 % 2147483647) / 2147483647;
        var wrong = new List<string>();

        // Act
        for (int trial = 0; trial < 20; trial++)
        {
            int n = 1 + (int)Math.Floor(Rnd() * 200);
            var cells = new int[n];
            for (int a = 0; a < n; a++) cells[a] = (int)Math.Floor(Rnd() * G.Nx * G.Ny);
            h.Build(cells, n);
            for (int q = 0; q < 200; q++)
            {
                double x = (Rnd() - 0.5) * 4000, y = (Rnd() - 0.5) * 4000, r = Rnd() * 3000;
                int k = h.Nearest(x, y, r);
                double bd = double.PositiveInfinity;
                foreach (int c in cells) bd = Math.Min(bd, double.Hypot(G.X0 + c % G.Nx * 30 - x, G.Y0 + c / G.Nx * 30 - y));
                if (bd > r ? k != -1 : Math.Abs(h.LastDist - bd) > 1e-6) wrong.Add($"trial {trial} query {q}");
            }
        }

        // Assert
        Assert.AreEqual(0, wrong.Count, string.Join(", ", wrong.Take(5)));
    }

    /// What:  the chamfer distance transform stays within 8 % of the true distance and names the source.
    /// Why:   every "within N metres of a ridge" rule moves.
    /// ELI18: The distance map is nearly the true distance. It also tells which cell is nearest.
    [TestMethod]
    [TestCategory("Explain")]
    public void DistanceTransform_OneSource_IsNearTheEuclideanDistance()
    {
        // Arrange
        var src = new byte[G.Nx * G.Ny];
        int c = G.Ny / 2 * G.Nx + G.Nx / 2;
        src[c] = 1;
        var d = new float[src.Length];
        var nearest = new int[src.Length];
        var wrong = new List<int>();

        // Act
        Statics.DistanceTransform(G, src, d, nearest);
        for (int k = 0; k < d.Length; k += 97)
        {
            double e = double.Hypot(k % G.Nx - c % G.Nx, k / G.Nx - c / G.Nx) * 30;
            if (d[k] < e - 1e-3 || d[k] > e * 1.083 + 1e-3 || nearest[k] != c) wrong.Add(k);
        }

        // Assert
        Assert.AreEqual(0, wrong.Count, string.Join(", ", wrong.Take(5)));
    }

    /// What:  a step along an azimuth, and −1 outside the grid.
    /// Why:   upslope probes read cells on the other side of the grid.
    /// ELI18: A step north adds rows. A step east adds columns. A step off the map gives -1.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(0.0, 300.0, 10, 0)]
    [DataRow(90.0, 300.0, 0, 10)]
    public void StepCell_InsideTheGrid_MovesAlongTheAzimuth(double az, double dist, int rows, int columns)
    {
        // Arrange
        int k0 = G.Ny / 2 * G.Nx + G.Nx / 2;

        // Act
        int k = Util.StepCell(G, k0, az, dist);

        // Assert
        Assert.AreEqual(k0 + rows * G.Nx + columns, k);
    }

    /// What:  a step that leaves the grid.
    /// Why:   a probe wraps to the other side of the map.
    /// ELI18: A step off the map gives -1.
    [TestMethod]
    [TestCategory("Explain")]
    public void StepCell_OutsideTheGrid_IsMinusOne()
    {
        // Arrange
        int k0 = G.Ny / 2 * G.Nx + G.Nx / 2;

        // Act
        int k = Util.StepCell(G, k0, 180, 1e6);

        // Assert
        Assert.AreEqual(-1, k);
    }

    /// What:  the Wilson breach probability at the vectors of spec §7.4.
    /// Why:   the fuel-break card states a wrong chance of crossing.
    /// ELI18: A fire crosses a gap with a known chance. The numbers come from the specification.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(2000.0, 3.0, false, 0.291)]
    [DataRow(2000.0, 5.0, false, 0.054)]
    [DataRow(5000.0, 10.0, true, 0.345)]
    [DataRow(5000.0, 3.0, true, 0.883)]
    [DataRow(10000.0, 3.0, true, 0.979)]
    public void WilsonBreach_SpecVectors_GivesTheProbability(double intensity, double width, bool trees, double p)
    {
        // Arrange
        // Act
        double actual = FireRules.WilsonBreach(intensity, width, trees);

        // Assert
        Assert.AreEqual(p, actual, 0.0005);
    }

    /// What:  which places are on the lee side of the Great Dividing Range.
    /// Why:   the foehn note appears on the wrong side of the mountains.
    /// ELI18: East of the mountain line, a west wind can be hot and dry.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(-33.715, 150.285, true)]
    [DataRow(-31.28, 149.0, false)]
    [DataRow(-33.87, 151.21, true)]
    [DataRow(-34.3, 146.0, false)]
    [DataRow(-27.5, 153.0, true)]
    public void LeeOfDivide_DemoSitesAndTheCoarseLine_SaysTheSide(double lat, double lon, bool lee)
    {
        // Arrange
        // Act
        bool actual = Statics.LeeOfDivide(lat, lon);

        // Assert
        Assert.AreEqual(lee, actual);
    }

    static (TestWorld World, double Score) Attachment(double deg, double trench, double windSpeed, double windDir)
    {
        var w = new TestWorld(new WorldOptions { Elevation = (_, y) => 600 + Math.Tan(deg * Math.PI / 180) * y, WindSpeed = windSpeed, WindDir = windDir });
        Array.Fill(w.Features.Trench, (float)trench);
        w.IgniteDisc(0, -1500, 100);
        CycleContext ctx = Context.StandaloneContext(w.View);
        return (w, TerrainRules.AttachmentScore(ctx, w.Cell(0, 0), 0));
    }

    /// What:  the attachment score A at the vectors of spec §7.6.
    /// Why:   the eruptive-slope card fires on the wrong slopes.
    /// ELI18: A steep slope in a trench can hold the flames to the ground. The score says how much.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(15.0, 0.0, 0.004)]
    [DataRow(20.0, 0.5, 0.104)]
    [DataRow(22.0, 1.0, 0.5)]
    [DataRow(25.0, 1.0, 0.881)]
    [DataRow(28.0, 1.0, 0.982)]
    [DataRow(30.0, 0.2, 0.398)]
    [DataRow(35.0, 1.0, 1.0)]
    public void AttachmentScore_SpecVectors_GivesA(double deg, double trench, double expected)
    {
        // Arrange
        // Act
        var (_, a) = Attachment(deg, trench, 5 / 3.6, 90);

        // Assert
        Assert.AreEqual(expected, a, 0.0005);
    }

    /// What:  the attachment score when a wind of 10 km/h or more blows against the spread.
    /// Why:   a wind that works against attachment is ignored.
    /// ELI18: A wind against the fire halves the score.
    [TestMethod]
    [TestCategory("Explain")]
    public void AttachmentScore_WindAgainstTheSpread_IsHalved()
    {
        // Arrange
        // Act
        var (_, a) = Attachment(28, 1, 20 / 3.6, 0);

        // Assert
        Assert.AreEqual(0.982 * 0.5, a, 0.0005);
    }
}
