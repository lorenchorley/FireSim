// src/core/airPack.test.ts carried over: the packed copy of the diagnosed wind.
using System.Diagnostics;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.AirArea;

[TestClass]
public class AirPackTests
{
    /// <summary>The test generator of the TypeScript (the same fields on every run).</summary>
    static Func<double> Generator(uint seed)
    {
        uint s = seed;
        return () =>
        {
            unchecked { s = (uint)((int)s * 1664525) + 1013904223u; }
            return s / 4294967296.0;
        };
    }

    static float[] Field(int n, double peak, uint seed)
    {
        Func<double> r = Generator(seed);
        var f = new float[n];
        for (int i = 0; i < n; i++) f[i] = (float)((2 * r() - 1) * peak);
        return f;
    }

    static double Worst(float[] a, float[] b)
    {
        double m = 0;
        for (int i = 0; i < a.Length; i++) m = Math.Max(m, Math.Abs((double)a[i] - b[i]));
        return m;
    }

    /// What:  the size of the packed wind of a 45 x 45 x 20 volume.
    /// Why:   the history would take twice the memory of a phone without any error.
    /// ELI18: The test counts the bytes. The small copy must use 6 bytes for each cell.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void PackWind_FullVolume_CostsSixBytesPerCell()
    {
        // Arrange
        int n = 45 * 45 * 20;

        // Act
        PackedWind p = AirPack.PackWind(Field(n, 12, 1), Field(n, 12, 2), Field(n, 2, 3))!;

        // Assert
        Assert.AreEqual((n, 3 * n, 243_000.0 + AirPack.WindPackFixedBytes), (p.Count, p.Q.Length, AirPack.PackedWindBytes(p)));
    }

    /// What:  the restored wind against the stated error bound, for fields of very different size.
    /// Why:   a restored history could show a wind that was never computed.
    /// ELI18: The test packs a wind and unpacks it. The difference must stay under the promised limit.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(0.01)]
    [DataRow(0.4)]
    [DataRow(3)]
    [DataRow(12)]
    [DataRow(30)]
    [DataRow(80)]
    public void UnpackWind_FieldOfAnySize_StaysWithinTheBound(double peak)
    {
        // Arrange
        int n = 4000;
        float[] u = Field(n, peak, 11), v = Field(n, peak * 0.7, 12), w = Field(n, peak * 0.1, 13);
        PackedWind p = AirPack.PackWind(u, v, w)!;
        var bound = AirPack.WindPackErrorBound(p);

        // Act
        var r = AirPack.UnpackWind(p);

        // Assert
        Assert.IsTrue(Worst(r.U, u) <= bound.U && Worst(r.V, v) <= bound.V && Worst(r.W, w) <= bound.W
            && bound.U <= peak * 1.0001 * AirPack.WindPackErrorPerScale / AirPack.WindPackLevels && bound.U < peak * 1.0001 / 65000);
    }

    /// What:  the bound of a 30 m/s field built to sit half way between two stored integers.
    /// Why:   a bound that is never reached hides a looser packing.
    /// ELI18: The test makes the worst wind. The error must come close to the limit.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void UnpackWind_HostileField_NearlyReachesTheBound()
    {
        // Arrange
        int n = 3000;
        double peak = 30, q = peak / AirPack.WindPackLevels;
        var u = new float[n];
        for (int i = 0; i < n; i++) u[i] = (float)(i == 0 ? peak : (i % 4000 + 0.5) * q * (i % 2 == 1 ? 1 : -1));
        PackedWind p = AirPack.PackWind(u, u, u)!;
        double bound = AirPack.WindPackErrorBound(p).U;

        // Act
        double error = Worst(AirPack.UnpackWind(p).U, u);

        // Assert
        Assert.AreEqual(0.000459, bound, 5e-6);
        Assert.IsTrue(error <= bound && error > 0.9 * 0.5 * q, $"error {error}, bound {bound}");
    }

    /// What:  a field of zeros and a constant field.
    /// Why:   a still or uniform wind could come back with noise.
    /// ELI18: The test packs a wind that does not change. It must come back the same.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void UnpackWind_ZeroAndConstantFields_GivesThemBack()
    {
        // Arrange
        var z = new float[100];
        float[] c = Enumerable.Repeat(-7.25f, 100).ToArray();

        // Act
        PackedWind p = AirPack.PackWind(z, c, z)!;
        var r = AirPack.UnpackWind(p);

        // Assert
        Assert.IsTrue(p.Scale.U == 0 && AirPack.WindPackErrorBound(p).U == 0
            && r.U.All(x => x == 0) && r.V.All(x => Math.Abs(x + 7.25) < 1e-6) && r.W.All(x => x == 0));
    }

    /// What:  the sign and the largest values of a field.
    /// Why:   the strongest gust could flip or lose its size.
    /// ELI18: The test packs the largest winds. They must come back with the same sign.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void UnpackWind_Extremes_KeepSignAndSize()
    {
        // Arrange
        float[] u = [-31.5f, 0, 12.25f, 31.5f];

        // Act
        float[] r = AirPack.UnpackWind(AirPack.PackWind(u, u, u)!).U;

        // Assert
        Assert.IsTrue(Math.Abs(r[0] + 31.5) < 5e-6 && r[1] == 0 && r[2] > 0 && Math.Abs(r[3] - 31.5) < 5e-6);
    }

    /// What:  values that are not finite.
    /// Why:   one bad cell would erase the whole field through its scale.
    /// ELI18: The test puts bad numbers in the wind. They must become zero. The other numbers must stay.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void PackWind_NotFiniteValues_StoresZeroAndKeepsTheScale()
    {
        // Arrange
        float[] u = [5, float.NaN, float.PositiveInfinity, float.NegativeInfinity, -5, 2.5f];

        // Act
        PackedWind p = AirPack.PackWind(u, u, u)!;
        float[] r = AirPack.UnpackWind(p).U;

        // Assert
        Assert.AreEqual(5.0 / AirPack.WindPackLevels, p.Scale.U, 5e-13);
        Assert.IsTrue(r[1] == 0 && r[2] == 0 && r[3] == 0 && Math.Abs(r[0] - 5) < 5e-6 && Math.Abs(r[4] + 5) < 5e-6 && Math.Abs(r[5] - 2.5) < 5e-4);
    }

    /// What:  two packings of one wind, and two restorations of one packed wind.
    /// Why:   a shared buffer would let one screen change the history.
    /// ELI18: The test packs the same wind two times. Each copy must be equal and separate.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void PackWind_SameInput_GivesEqualAndSeparateCopies()
    {
        // Arrange
        int n = 500;
        float[] u = Field(n, 9, 21), v = Field(n, 9, 22), w = Field(n, 1, 23);

        // Act
        PackedWind a = AirPack.PackWind(u, v, w)!, b = AirPack.PackWind(u, v, w)!;
        float[] first = AirPack.UnpackWind(a).U, second = AirPack.UnpackWind(a).U;

        // Assert
        CollectionAssert.AreEqual(a.Q, b.Q);
        Assert.AreEqual(a.Scale, b.Scale);
        Assert.AreNotSame(first, second);
        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual(Field(n, 9, 21)[0], u[0]);
    }

    /// What:  the time to pack and to restore a 45 x 45 x 20 volume.
    /// Why:   a slow packing would stall the simulation at each keyframe.
    /// ELI18: The test measures the time. It must be less than 40 ms.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void PackWind_FullVolume_TakesMilliseconds()
    {
        // Arrange
        int n = 45 * 45 * 20;
        float[] u = Field(n, 12, 31), v = Field(n, 12, 32), w = Field(n, 2, 33);
        PackedWind p = AirPack.PackWind(u, v, w)!; // warm up
        const int runs = 20;

        // Act
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < runs; i++) p = AirPack.PackWind(u, v, w)!;
        double pack = clock.Elapsed.TotalMilliseconds / runs;
        clock.Restart();
        for (int i = 0; i < runs; i++) AirPack.UnpackWind(p);
        double unpack = clock.Elapsed.TotalMilliseconds / runs;

        // Assert
        Assert.IsTrue(pack < 40 && unpack < 40, $"pack {pack} ms, unpack {unpack} ms");
    }

    /// What:  a view that holds no wind.
    /// Why:   an empty view would become a wind of zeros that looks real.
    /// ELI18: The test packs nothing. The answer must be nothing.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(0, 0, 0)]
    [DataRow(4, 4, 3)]
    public void PackWind_EmptyOrRagged_GivesNull(int nu, int nv, int nw)
    {
        // Arrange
        float[] u = new float[nu], v = new float[nv], w = new float[nw];

        // Act
        PackedWind? p = AirPack.PackWind(u, v, w);

        // Assert
        Assert.IsNull(p);
    }
}
