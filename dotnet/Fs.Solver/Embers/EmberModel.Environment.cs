// src/embers/EmberModel.ts: ground, relief, air density and the ambient wind profile.
namespace Fs.Solver.Embers;

using Fs.Solver.Terrain;

public sealed partial class EmberModel
{
    // Bilinear ground elevation (m ASL) on the fire grid, clamped at the edges.
    private double Ground(double x, double y)
    {
        int nx = _nx;
        int ny = _ny;
        double fx = (x - _gx0) / _h;
        double fy = (y - _gy0) / _h;
        if (fx < 0) fx = 0;
        else if (fx > nx - 1) fx = nx - 1;
        if (fy < 0) fy = 0;
        else if (fy > ny - 1) fy = ny - 1;
        int i = FsConv.ToInt32(fx);
        int j = FsConv.ToInt32(fy);
        if (i > nx - 2) i = nx - 2;
        if (j > ny - 2) j = ny - 2;
        double tx = fx - i;
        double ty = fy - j;
        var e = _terrain.Elevation;
        int k = j * nx + i;
        double a = FsConv.D(e[k]);
        double b = FsConv.D(e[k + 1]);
        double c = FsConv.D(e[k + nx]);
        double d = FsConv.D(e[k + nx + 1]);
        return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
    }

    private int CellIndex(double x, double y)
    {
        double i = FsConv.Round((x - _gx0) / _h);
        double j = FsConv.Round((y - _gy0) / _h);
        return i >= 0 && j >= 0 && i < _nx && j < _ny ? FsConv.ToInt32(j) * _nx + FsConv.ToInt32(i) : -1;
    }

    private double ReliefAt(int k)
    {
        if (_reliefField == null)
        {
            int r = Math.Max(1, FsConv.ToInt32(FsConv.Round(Params.Mountain.ReliefRadius / _h)));
            var (min, max) = Analysis.SlidingMinMax(_terrain.Grid, _terrain.Elevation, r);
            var rel = new float[_nCells];
            for (int q = 0; q < _nCells; q++) rel[q] = (float)(FsConv.D(max[q]) - FsConv.D(min[q]));
            _reliefField = rel;
        }
        return FsConv.D(_reliefField[k]);
    }

    // Air density (kg/m3) at z ASL (ISA pressure, surface temperature with a 6.5 K/km lapse) or the constant override.
    private double RhoAt(double z)
    {
        if (_env.AirDensity != null) return _env.AirDensity.Value;
        double t0 = _env.TemperatureC ?? _env.Weather?.Temperature ?? 25;
        return Physics.AirDensity(t0 - 0.0065 * (z - _zRef), Physics.PressureIsa(z));
    }

    private void RebuildDensity()
    {
        _densLo = _terrain.MinElevation - 500;
        double hi = _terrain.MaxElevation + 15000;
        int n = FsConv.ToInt32(Math.Ceiling((hi - _densLo) / _densDz) + 1);
        _densLut = new double[n];
        for (int q = 0; q < n; q++) _densLut[q] = Math.Sqrt(Physics.RhoRef / RhoAt(_densLo + q * _densDz));
    }

    // Square root of rho_ref / rho_air at z ASL.
    private double DensAt(double z)
    {
        double q = FsConv.Round((z - _densLo) / _densDz);
        var lut = _densLut;
        if (q < 0) q = 0;
        else if (q >= lut.Length) q = lut.Length - 1;
        return double.IsNaN(q) ? double.NaN : lut[FsConv.ToInt32(q)];
    }

    // Ambient profile (u, v by height AGL) from the 10 m wind, the wind profile and the pressure levels above ground.
    private void RebuildProfile(WeatherHour w)
    {
        var pts = new List<(double H, double U, double V)>();
        var (u10, v10) = Units.WindToUV(w.WindSpeed10, w.WindDir10);
        pts.Add((10, u10, v10));
        foreach (var p in w.WindProfile ?? [])
        {
            var (u, v) = Units.WindToUV(p.Speed, p.Dir);
            if (p.HeightAGL > 10) pts.Add((p.HeightAGL, u, v));
        }
        foreach (var p in w.PressureLevels ?? [])
        {
            double hAgl = p.Height - _zRef;
            if (!(hAgl > 50)) continue; // drop sub-surface levels
            var (u, v) = Units.WindToUV(p.WindSpeed, p.WindDir);
            pts.Add((hAgl, u, v));
        }
        var hs = new List<double>();
        var us = new List<double>();
        var vs = new List<double>();
        // OrderBy is stable, as the sort of the TypeScript is.
        foreach (var (hh, u, v) in pts.OrderBy(a => a.H))
        {
            if (hs.Count > 0 && hh - hs[^1] < 1) continue;
            hs.Add(hh);
            us.Add(u);
            vs.Add(v);
        }
        _profH = hs.ToArray();
        _profU = us.ToArray();
        _profV = vs.ToArray();
    }

    private void ProfileAt(double zagl, float[] @out)
    {
        var hs = _profH;
        int n = hs.Length;
        if (n == 0)
        {
            @out[0] = 0;
            @out[1] = 0;
            @out[2] = 0;
            return;
        }
        if (zagl <= hs[0])
        {
            @out[0] = (float)_profU[0];
            @out[1] = (float)_profV[0];
        }
        else if (zagl >= hs[n - 1])
        {
            @out[0] = (float)_profU[n - 1];
            @out[1] = (float)_profV[n - 1];
        }
        else
        {
            int j = 1;
            while (hs[j] < zagl) j++;
            double f = (zagl - hs[j - 1]) / (hs[j] - hs[j - 1]);
            @out[0] = (float)(_profU[j - 1] + (_profU[j] - _profU[j - 1]) * f);
            @out[1] = (float)(_profV[j - 1] + (_profV[j] - _profV[j - 1]) * f);
        }
        @out[2] = 0;
    }

    // Mean horizontal ambient speed over [0, z] AGL (16-point midpoint rule).
    private double ProfileMean(double z)
    {
        if (!(z > 0))
        {
            ProfileAt(1, _tOut);
            return FsMath.Hypot(FsConv.D(_tOut[0]), FsConv.D(_tOut[1]));
        }
        double su = 0;
        double sv = 0;
        for (int q = 0; q < 16; q++)
        {
            ProfileAt(((q + 0.5) / 16) * z, _tOut);
            su += FsConv.D(_tOut[0]);
            sv += FsConv.D(_tOut[1]);
        }
        return FsMath.Hypot(su / 16, sv / 16);
    }
}
