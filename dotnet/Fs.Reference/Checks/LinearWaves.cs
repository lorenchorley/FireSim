using static Fs.Reference.Air.Physics;

namespace Fs.Reference.Checks;

/// <summary>
/// Exact solution of the linear, compressible, non-hydrostatic equations in a channel with constant temperature (the problem of Baldauf and Brdar 2013):
/// T'(t = 0) = dT·exp(z/2Hs)·sin(pi z/H)·exp(-(x - xc)²/d²), p' = 0, in a mean wind U. Own derivation: after scaling with exp(±z/2Hs) the coefficients are constant, so each
/// wave number across is a system of 7 ordinary equations, solved here with a matrix exponential. Periodic over L.
/// </summary>
public sealed class ChannelWaves
{
    readonly double length, height, temperature, wind, centre, delta, rhoS, c2;
    readonly double[] k, amp;
    readonly double[][] state;   // Uc, Us, W, Pc, Ps, Rc, Rs for each wave number
    readonly double kz, time;

    public ChannelWaves(double length, double height, double temperature, double wind, double width, double centre, double dT, double time)
    {
        this.length = length; this.height = height; this.temperature = temperature; this.wind = wind; this.centre = centre; this.time = time;
        delta = G / (Rd * temperature); rhoS = P0 / (Rd * temperature); c2 = Gamma * Rd * temperature; kz = Math.PI / height;
        int n = (int)Math.Ceiling(12 / width * length / (2 * Math.PI));
        k = new double[n + 1]; amp = new double[n + 1]; state = new double[n + 1][];
        for (int m = 0; m <= n; m++)
        {
            k[m] = 2 * Math.PI * m / length;
            amp[m] = (m == 0 ? 1 : 2) * Math.Sqrt(Math.PI) * width / length * Math.Exp(-k[m] * k[m] * width * width / 4);
            var a = new double[7, 7];
            double q = k[m];
            // units: momentum rho_s·u, pressure over c², so that all entries have the size of a frequency
            double c = Math.Sqrt(c2);
            a[0, 3] = -q * c; a[1, 4] = -q * c;                                                       // U' = -k p, with p in c·momentum
            a[2, 3] = kz * c; a[2, 4] = 0.5 * delta * c; a[2, 6] = -G / c;                             // W' = kz Pc + delta/2 Ps - g Rs
            a[3, 0] = q * c; a[3, 2] = -kz * c;                                                        // Pc' = c²(k Uc - kz W)
            a[4, 1] = q * c; a[4, 2] = -0.5 * delta * c + G / c;                                       // Ps' = c²(k Us - delta/2 W) + g W
            a[5, 0] = q * c; a[5, 2] = -kz * c;                                                        // Rc' = k Uc - kz W          (R in 1/c)
            a[6, 1] = q * c; a[6, 2] = 0.5 * delta * c;                                                // Rs' = k Us + delta/2 W
            var e = Exponential(a, time);
            // R(0) = -rho_s dT/T0 on the sine, times c for the units above
            double r0 = -rhoS * dT / temperature * c;
            state[m] = new double[7];
            for (int i = 0; i < 7; i++) state[m][i] = e[i, 6] * r0;
        }
    }

    /// <summary>Vertical speed (m/s) and potential temperature departure (K).</summary>
    public double W(double x, double z)
    {
        double s = 0;
        for (int m = 0; m < k.Length; m++) s += amp[m] * state[m][2] * Math.Cos(k[m] * (x - centre - wind * time));
        return s * Math.Sin(kz * z) * Math.Exp(delta * z / 2) / rhoS;
    }

    public double ThetaPrime(double x, double z)
    {
        double c = Math.Sqrt(c2), cos = Math.Cos(kz * z), sin = Math.Sin(kz * z), p = 0, r = 0;
        for (int m = 0; m < k.Length; m++)
        {
            double f = amp[m] * Math.Cos(k[m] * (x - centre - wind * time));
            p += f * (state[m][3] * cos + state[m][4] * sin) * c;
            r += f * (state[m][5] * cos + state[m][6] * sin) / c;
        }
        double p0 = P0 * Math.Exp(-delta * z), rho0 = rhoS * Math.Exp(-delta * z), scale = Math.Exp(-delta * z / 2);
        double theta0 = temperature * Math.Pow(P0 / p0, Rd / Cp);
        return theta0 * scale * (p / (Gamma * p0) - r / rho0);
    }

    static double[,] Exponential(double[,] a, double t)
    {
        int n = a.GetLength(0);
        double norm = 0;
        for (int i = 0; i < n; i++) { double s = 0; for (int j = 0; j < n; j++) s += Math.Abs(a[i, j]) * t; norm = Math.Max(norm, s); }
        int squarings = Math.Max(0, (int)Math.Ceiling(Math.Log2(Math.Max(norm, 1e-30))) + 3);
        double h = t / Math.Pow(2, squarings);
        var e = new double[n, n]; var term = new double[n, n];
        for (int i = 0; i < n; i++) e[i, i] = term[i, i] = 1;
        for (int p = 1; p <= 16; p++)
        {
            term = Multiply(term, a, h / p);
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) e[i, j] += term[i, j];
        }
        for (int s = 0; s < squarings; s++) e = Multiply(e, e, 1);
        return e;
    }

    static double[,] Multiply(double[,] a, double[,] b, double f)
    {
        int n = a.GetLength(0); var r = new double[n, n];
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { double s = 0; for (int m = 0; m < n; m++) s += a[i, m] * b[m, j]; r[i, j] = s * f; }
        return r;
    }
}

/// <summary>
/// Exact linear steady flow of a compressible atmosphere of constant temperature over a low bell-shaped hill h0·a²/(x² + a²), periodic over L, waves leaving upward:
/// w = exp(z/2Hs)·Re Σ i k U h_k exp(i(kx + mz)), m² = U²k²/c² - k² - 1/(4Hs²) + N²/U².
/// </summary>
public sealed class HillWaves
{
    readonly double wind, delta; readonly double[] k, h, m2;

    public HillWaves(double length, double temperature, double wind, double height, double halfWidth)
    {
        this.wind = wind; delta = G / (Rd * temperature);
        double c2 = Gamma * Rd * temperature, n2 = G * G / (Cp * temperature);
        int n = (int)Math.Ceiling(35 / halfWidth * length / (2 * Math.PI));
        k = new double[n]; h = new double[n]; m2 = new double[n];
        for (int i = 0; i < n; i++)
        {
            k[i] = 2 * Math.PI * (i + 1) / length;
            h[i] = 2 * Math.PI * height * halfWidth / length * Math.Exp(-k[i] * halfWidth);
            m2[i] = wind * wind * k[i] * k[i] / c2 - k[i] * k[i] - delta * delta / 4 + n2 / (wind * wind);
        }
    }

    /// <summary>x from the top of the hill.</summary>
    public double W(double x, double z)
    {
        double s = 0;
        for (int i = 0; i < k.Length; i++)
        {
            double a = k[i] * wind * h[i];
            s -= m2[i] > 0 ? a * Math.Sin(k[i] * x + Math.Sqrt(m2[i]) * z) : a * Math.Sin(k[i] * x) * Math.Exp(-Math.Sqrt(-m2[i]) * z);
        }
        return s * Math.Exp(delta * z / 2);
    }
}
