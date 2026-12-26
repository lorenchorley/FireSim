// src/embers/plume.ts: the plume sources of the fire and the updraught they make.
namespace Fs.Solver.Embers;

public delegate void WindFn(double x, double y, double zAGL, float[] @out);

/// <summary>Plume source columns collected by <c>EmberModel.Emit</c>.</summary>
public sealed class PlumeSources
{
    public int N;
    public double[] X = new double[64];
    public double[] Y = new double[64];
    public double[] Z0 = new double[64];
    /// <summary>C_w·F_L^(1/3) (m/s).</summary>
    public double[] W0 = new double[64];
    public double[] Alpha = new double[64];

    public void Clear() => N = 0;

    public int Push(double x, double y, double z0, double w0, double alpha)
    {
        if (N == X.Length) Grow();
        int s = N++;
        X[s] = x;
        Y[s] = y;
        Z0[s] = z0;
        W0[s] = w0;
        Alpha[s] = alpha;
        return s;
    }

    private void Grow()
    {
        Array.Resize(ref X, X.Length * 2);
        Array.Resize(ref Y, Y.Length * 2);
        Array.Resize(ref Z0, Z0.Length * 2);
        Array.Resize(ref W0, W0.Length * 2);
        Array.Resize(ref Alpha, Alpha.Length * 2);
    }
}

public sealed class PlumeField
{
    public bool Active;
    /// <summary>α_p at the last sample (in-plume turbulence).</summary>
    public double LastAlpha;

    // Grid origin (node 0), spacing and size.
    private double _gx0;
    private double _gy0;
    private double _h = 100;
    private int _nx;
    private int _ny;
    private int _nz;
    private double _zBase;
    private double _dz = 25;
    private float[] _w = [];
    private float[] _a = [];
    // Axis scratch: per source x level.
    private double[] _ax = [];
    private double[] _ay = [];
    private readonly float[] _out = new float[3];
    private readonly TransportParams _p;

    public PlumeField(TransportParams? p = null) => _p = p ?? EmberParams.Default.Transport;

    /// <summary>Rebuild the field for the given sources, atmosphere cell size and frozen wind.</summary>
    public void Build(PlumeSources src, double dxa, WindFn wind)
    {
        int ns = src.N;
        Active = false;
        if (ns == 0) return;
        var p = _p;
        double dz = p.PlumeDz;
        int nl = FsConv.ToInt32(Math.Max(2, Math.Ceiling((p.PlumeDepthZd * p.Zd) / dz) + 1));
        if (_ax.Length < ns * nl)
        {
            _ax = new double[ns * nl];
            _ay = new double[ns * nl];
        }
        // March each tilted axis through the frozen wind.
        double xmin = double.PositiveInfinity;
        double xmax = double.NegativeInfinity;
        double ymin = double.PositiveInfinity;
        double ymax = double.NegativeInfinity;
        double zmin = double.PositiveInfinity;
        double zmax = double.NegativeInfinity;
        var @out = _out;
        for (int s = 0; s < ns; s++)
        {
            double x = src.X[s];
            double y = src.Y[s];
            double w0 = src.W0[s];
            for (int l = 0; l < nl; l++)
            {
                _ax[s * nl + l] = x;
                _ay[s * nl + l] = y;
                if (x < xmin) xmin = x;
                if (x > xmax) xmax = x;
                if (y < ymin) ymin = y;
                if (y > ymax) ymax = y;
                wind(x, y, l * dz, @out);
                x += (FsConv.D(@out[0]) / w0) * dz;
                y += (FsConv.D(@out[1]) / w0) * dz;
            }
            double z0 = src.Z0[s];
            if (z0 < zmin) zmin = z0;
            if (z0 + (nl - 1) * dz > zmax) zmax = z0 + (nl - 1) * dz;
        }
        double h = dxa / 2;
        _h = h;
        _dz = dz;
        _gx0 = Math.Floor((xmin - dxa) / h) * h;
        _gy0 = Math.Floor((ymin - dxa) / h) * h;
        _nx = FsConv.ToInt32(Math.Ceiling((xmax + dxa - _gx0) / h) + 2);
        _ny = FsConv.ToInt32(Math.Ceiling((ymax + dxa - _gy0) / h) + 2);
        _zBase = zmin;
        _nz = FsConv.ToInt32(Math.Ceiling((zmax - zmin) / dz) + 2);
        int size = _nx * _ny * _nz;
        if (_w.Length < size)
        {
            _w = new float[FsConv.ToInt32(Math.Ceiling(size * 1.25))];
            _a = new float[_w.Length];
        }
        else
        {
            Array.Clear(_w, 0, size);
            Array.Clear(_a, 0, size);
        }
        // Deposit w_sg·φ (max over sources) on the nodes within Δx_a of each axis point.
        int nxy = _nx * _ny;
        int rNodes = FsConv.ToInt32(Math.Ceiling(dxa / h));
        double dxa2 = dxa * dxa;
        double invDxa = 1 / dxa;
        for (int s = 0; s < ns; s++)
        {
            double w0 = src.W0[s];
            double z0 = src.Z0[s];
            double alpha = src.Alpha[s];
            for (int l = 0; l < nl; l++)
            {
                double wl = w0 * FsMath.Exp(-(l * dz) / p.Zd);
                if (wl < p.PlumeWMin) break;
                double cx = _ax[s * nl + l];
                double cy = _ay[s * nl + l];
                double levD = FsConv.Round((z0 + l * dz - _zBase) / dz);
                if (levD < 0 || levD >= _nz) continue;
                int lev = FsConv.ToInt32(levD);
                int ic = FsConv.ToInt32(FsConv.Round((cx - _gx0) / h));
                int jc = FsConv.ToInt32(FsConv.Round((cy - _gy0) / h));
                for (int dj = -rNodes; dj <= rNodes; dj++)
                {
                    int j = jc + dj;
                    if (j < 0 || j >= _ny) continue;
                    double yn = _gy0 + j * h;
                    for (int di = -rNodes; di <= rNodes; di++)
                    {
                        int i = ic + di;
                        if (i < 0 || i >= _nx) continue;
                        double xn = _gx0 + i * h;
                        double ddx = xn - cx;
                        double ddy = yn - cy;
                        double d2 = ddx * ddx + ddy * ddy;
                        if (d2 >= dxa2) continue;
                        double phi = 1 - Math.Sqrt(d2) * invDxa;
                        if (phi <= 0) continue;
                        double v = wl * phi;
                        int idx = lev * nxy + j * _nx + i;
                        if (v > FsConv.D(_w[idx]))
                        {
                            _w[idx] = (float)v;
                            _a[idx] = (float)alpha;
                        }
                    }
                }
            }
        }
        Active = true;
    }

    /// <summary>w_sg (m/s) at a point (z ASL); sets <see cref="LastAlpha"/>. 0 outside the plume footprints.</summary>
    public double Sample(double x, double y, double z)
    {
        if (!Active) return 0;
        double fx = (x - _gx0) / _h;
        double fy = (y - _gy0) / _h;
        double fz = (z - _zBase) / _dz;
        if (fx < 0 || fy < 0 || fz < 0) return 0;
        int i = FsConv.ToInt32(fx);
        int j = FsConv.ToInt32(fy);
        int l = FsConv.ToInt32(fz);
        if (i >= _nx - 1 || j >= _ny - 1 || l >= _nz - 1) return 0;
        double tx = fx - i;
        double ty = fy - j;
        double tz = fz - l;
        int nx = _nx;
        int nxy = nx * _ny;
        int k = l * nxy + j * nx + i;
        var w = _w;
        double c00 = FsConv.D(w[k]) + (FsConv.D(w[k + 1]) - FsConv.D(w[k])) * tx;
        double c10 = FsConv.D(w[k + nx]) + (FsConv.D(w[k + nx + 1]) - FsConv.D(w[k + nx])) * tx;
        int k1 = k + nxy;
        double c01 = FsConv.D(w[k1]) + (FsConv.D(w[k1 + 1]) - FsConv.D(w[k1])) * tx;
        double c11 = FsConv.D(w[k1 + nx]) + (FsConv.D(w[k1 + nx + 1]) - FsConv.D(w[k1 + nx])) * tx;
        double c0 = c00 + (c10 - c00) * ty;
        double c1 = c01 + (c11 - c01) * ty;
        double v = c0 + (c1 - c0) * tz;
        if (v > 0)
        {
            var a = _a;
            float am = a[k];
            if (a[k + 1] > am) am = a[k + 1];
            if (a[k1] > am) am = a[k1];
            if (a[k + nx] > am) am = a[k + nx];
            LastAlpha = am > 0 ? am : _p.AlphaP;
        }
        else LastAlpha = 0;
        return v;
    }
}
