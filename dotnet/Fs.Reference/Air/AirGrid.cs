using System.Numerics;

namespace Fs.Reference.Air;

/// <summary>
/// The air grid (DESIGN.md 2.2): Arakawa C, terrain-following in height, z = zeta + h(x,y)·B(zeta), J = dz/dzeta.
/// Every field has the same layout: slabs of constant j, rows of constant k, so that a column solve runs along memory.
/// Index = (j + Halo)·SlabStride + k·RowStride + (i + Halo). u is on the west face of cell i, v on the south face of j, w on the lower face of k.
/// </summary>
public sealed class AirGrid
{
    public const int Halo = 3;

    /// <summary>Room after a row, so that whole vectors can be read and written past its end.</summary>
    const int Spare = 8;

    public readonly int Nx, Ny, Nz;
    public readonly double Dx, Dy;
    public readonly int RowStride, SlabStride, Size, MapStride;

    /// <summary>zeta at faces (Nz + 1) and centres, cell depth, distance between centres around a face, all in the flat coordinate.</summary>
    public readonly double[] ZF, ZC, DZ, DZW;

    /// <summary>B at faces, and its slope over a cell (centres) and between centres (faces). B at centres is the mean of the two faces.</summary>
    public readonly double[] B, BC, DB, DBW;

    /// <summary>Mass weights of a face from the cell above and below (sum 1); the linear interpolation weights are the same two, exchanged.</summary>
    public readonly double[] WUp, WDn;

    /// <summary>First and second derivative with zeta at centre k from the five centres that begin at Start[k] (four centres next to ground and top; the fifth weight is 0),
    /// and the same derivatives of B at centres.</summary>
    public readonly double[][] D1, D2;
    public readonly int[] Start;
    public readonly double[] B1, B2;

    /// <summary>Mean over the way from centre k - 1 to centre k, from the four centres that begin at QStart[k]: the integral of the cubic through them. Used from k = 1.</summary>
    public readonly double[][] Q;
    public readonly int[] QStart;

    /// <summary>Terrain height above the zero of zeta at cell centres, with halo, index Map(i, j); and its slopes at west and south faces.</summary>
    public readonly double[] H, Hx, Hy;

    public readonly bool Flat;

    public int At(int i, int j, int k) => (j + Halo) * SlabStride + k * RowStride + i + Halo;
    public int Map(int i, int j) => (j + Halo) * MapStride + i + Halo;

    /// <param name="faces">zeta of the Nz + 1 faces, from 0 up</param>
    /// <param name="decay">B(zeta): 1 at the ground, 0 at the top</param>
    /// <param name="terrain">height at (i, j), asked for halo cells too</param>
    public AirGrid(int nx, int ny, double dx, double dy, double[] faces, Func<double, double> decay, Func<int, int, double> terrain)
    {
        Nx = nx; Ny = ny; Nz = faces.Length - 1; Dx = dx; Dy = dy;
        MapStride = RowStride = (nx + 2 * Halo + 1 + Spare + 7) / 8 * 8;
        SlabStride = (Nz + 1) * RowStride;
        Size = checked(SlabStride * (ny + 2 * Halo + 1));
        ZF = faces; ZC = new double[Nz]; DZ = new double[Nz]; DZW = new double[Nz + 1];
        B = new double[Nz + 1]; BC = new double[Nz]; DB = new double[Nz]; DBW = new double[Nz + 1];
        WUp = new double[Nz + 1]; WDn = new double[Nz + 1];
        for (int k = 0; k <= Nz; k++) B[k] = decay(faces[k]);
        for (int k = 0; k < Nz; k++)
        {
            ZC[k] = 0.5 * (ZF[k] + ZF[k + 1]);
            DZ[k] = ZF[k + 1] - ZF[k];
            BC[k] = 0.5 * (B[k] + B[k + 1]);
            DB[k] = (B[k + 1] - B[k]) / DZ[k];
        }
        for (int k = 1; k < Nz; k++)
        {
            DZW[k] = ZC[k] - ZC[k - 1];
            DBW[k] = (BC[k] - BC[k - 1]) / DZW[k];
            WUp[k] = DZ[k] / (DZ[k] + DZ[k - 1]);
            WDn[k] = DZ[k - 1] / (DZ[k] + DZ[k - 1]);
        }
        DZW[0] = DZ[0]; DZW[Nz] = DZ[Nz - 1]; DBW[0] = DB[0]; DBW[Nz] = DB[Nz - 1];

        if (Nz < 5) throw new ArgumentException("at least five levels");
        D1 = new double[Nz][]; D2 = new double[Nz][]; Start = new int[Nz]; B1 = new double[Nz]; B2 = new double[Nz]; Q = new double[Nz][]; QStart = new int[Nz];
        for (int k = 0; k < Nz; k++)
        {
            int from = Math.Clamp(k - 2, 0, Nz - 5), first = k < 2 ? 0 : k > Nz - 3 ? 1 : 0, count = k < 2 || k > Nz - 3 ? 4 : 5;
            Start[k] = from; D1[k] = new double[5]; D2[k] = new double[5];
            QStart[k] = Math.Clamp(k - 2, 0, Nz - 4); Q[k] = new double[4];
            for (int n = 0; n < count; n++)
            {
                // Lagrange polynomial that is 1 at this centre and 0 at the others, written around centre k
                var c = Lagrange(ZC, from + first, count, n, ZC[k]);
                D1[k][first + n] = c[1]; D2[k][first + n] = 2 * c[2];
                B1[k] += c[1] * BC[from + first + n]; B2[k] += 2 * c[2] * BC[from + first + n];
            }
            for (int n = 0; n < 4 && k > 0; n++)
            {
                var c = Lagrange(ZC, QStart[k], 4, n, ZC[k]); double d = -DZW[k];
                // mean of the polynomial over (d, 0)
                for (int m = 0; m < 4; m++) Q[k][n] += c[m] * Math.Pow(d, m) / (m + 1);
            }
        }

        H = new double[MapStride * (ny + 2 * Halo + 1)];
        Hx = new double[H.Length]; Hy = new double[H.Length];
        bool flat = true;
        for (int j = -Halo; j < ny + Halo; j++)
            for (int i = -Halo; i < nx + Halo; i++)
            {
                double h = terrain(i, j);
                H[Map(i, j)] = h;
                if (h != 0) flat = false;
                for (int k = 0; k < Nz; k++)
                    if (!(1 + h * DB[k] > 0.1)) throw new ArgumentException($"the grid folds at height {ZC[k]:F0} m over terrain of {h:F0} m");
            }
        Flat = flat;
        for (int j = -Halo; j < ny + Halo; j++)
            for (int i = -Halo; i < nx + Halo; i++)
            {
                if (i > -Halo) Hx[Map(i, j)] = (H[Map(i, j)] - H[Map(i - 1, j)]) / dx;
                if (j > -Halo) Hy[Map(i, j)] = (H[Map(i, j)] - H[Map(i, j - 1)]) / dy;
            }
    }

    /// <summary>Coefficients in powers of (z - about) of the polynomial that is 1 at point from + n and 0 at the other points.</summary>
    static double[] Lagrange(double[] z, int from, int count, int n, double about)
    {
        var c = new double[count]; c[0] = 1; int degree = 0;
        for (int m = 0; m < count; m++)
        {
            if (m == n) continue;
            double inv = 1 / (z[from + n] - z[from + m]), at = z[from + m] - about; degree++;
            for (int d = degree; d >= 0; d--) c[d] = ((d > 0 ? c[d - 1] : 0) - at * c[d]) * inv;
        }
        return c;
    }

    /// <summary>True height of a cell centre and of a face, above the zero of zeta.</summary>
    public double CentreHeight(int i, int j, int k) => ZC[k] + H[Map(i, j)] * BC[k];
    public double FaceHeight(int i, int j, int k) => ZF[k] + H[Map(i, j)] * B[k];
    public double J(int i, int j, int k) => 1 + H[Map(i, j)] * DB[k];

    /// <summary>Equal levels.</summary>
    public static double[] EvenLevels(int nz, double top)
    {
        var f = new double[nz + 1];
        for (int k = 0; k <= nz; k++) f[k] = top * k / nz;
        return f;
    }

    /// <summary>Levels that grow smoothly from <paramref name="lowest"/>: zeta = top·(s + a·s³)/(1 + a), the same smooth curve for any nz, so that levels of detail are nested.</summary>
    public static double[] StretchedLevels(int nz, double top, double lowest)
    {
        double even = top / nz;
        if (lowest >= even) return EvenLevels(nz, top);
        // first cell: top·(s1 + a·s1³)/(1 + a) = lowest, s1 = 1/nz
        double s1 = 1.0 / nz, a = (top * s1 - lowest) / (lowest - top * s1 * s1 * s1);
        if (!(a > 0)) throw new ArgumentException("the lowest level is too thin for this number of levels");
        var f = new double[nz + 1];
        for (int k = 0; k <= nz; k++) { double s = (double)k / nz; f[k] = top * (s + a * s * s * s) / (1 + a); }
        f[nz] = top;
        return f;
    }

    /// <summary>Gal-Chen and Somerville 1975.</summary>
    public static Func<double, double> LinearDecay(double top) => zeta => 1 - zeta / top;

    /// <summary>Smooth cubic that is 0 with zero slope from <paramref name="height"/> up; largest slope 1.5/height.</summary>
    public static Func<double, double> CubicDecay(double height) => zeta =>
    {
        double s = Math.Min(1, zeta / height);
        return (1 - s) * (1 - s) * (1 + 2 * s);
    };
}
