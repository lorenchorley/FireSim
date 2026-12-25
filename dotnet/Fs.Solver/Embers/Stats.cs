// src/embers/stats.ts: the rolling window of landing statistics and the decaying rasters.
namespace Fs.Solver.Embers;

/// <summary>WIN, the fields of the rolling window.</summary>
public static class Win
{
    public const int Landings = 0;
    public const int Ignitions = 1;
    public const int ShortRange = 2;
    public const int Capable = 3;
    public const int Exits = 4;
    public const int ExitAlive = 5;
    public const int ExitExpected = 6;
    public const int Count = 7;
}

public sealed class RollingWindowCheckpoint
{
    public required double Cur { get; set; }
    public required double[] Sums { get; set; }
    public required double[] MaxDist { get; set; }
    public required double[] Hist { get; set; }
}

/// <summary>Bins of weighted counters and maxima, keyed by simulation time.</summary>
public sealed class RollingWindow
{
    public double BinSeconds { get; }
    public int Bins { get; }
    public int HistBins { get; }
    public double[] Sums { get; }
    public double[] MaxDist { get; }
    public double[] Hist { get; }
    private double _curBin = -1;

    public RollingWindow(double binSeconds, int bins, int histBins)
    {
        BinSeconds = binSeconds;
        Bins = bins;
        HistBins = histBins;
        Sums = new double[bins * Win.Count];
        MaxDist = new double[bins];
        Hist = new double[bins * histBins];
    }

    /// <summary>Move the window forward to time t (s), clearing the bins that fell out of it. Never moves back.</summary>
    public void Advance(double t)
    {
        double b = Math.Floor(t / BinSeconds);
        if (_curBin < 0 || b - _curBin >= Bins)
        {
            if (_curBin >= 0)
            {
                Array.Clear(Sums);
                Array.Clear(MaxDist);
                Array.Clear(Hist);
            }
            _curBin = b;
            return;
        }
        while (_curBin < b)
        {
            _curBin++;
            ClearSlot(Slot(_curBin));
        }
    }

    // Slot of time t, or -1 when t is older than the window (or not a number: the TypeScript write is then lost).
    private int SlotFor(double t)
    {
        double b = Math.Floor(t / BinSeconds);
        if (_curBin < 0 || b > _curBin) Advance(t);
        if (_curBin - b >= Bins || !double.IsFinite(b)) return -1;
        return Slot(b);
    }

    private int Slot(double b) => FsConv.ToInt32(((b % Bins) + Bins) % Bins);

    private void ClearSlot(int s)
    {
        Array.Clear(Sums, s * Win.Count, Win.Count);
        MaxDist[s] = 0;
        Array.Clear(Hist, s * HistBins, HistBins);
    }

    public void Add(double t, int field, double v)
    {
        int s = SlotFor(t);
        if (s < 0) return;
        Sums[s * Win.Count + field] += v;
    }

    public void Max(double t, double d)
    {
        int s = SlotFor(t);
        if (s < 0) return;
        if (d > MaxDist[s]) MaxDist[s] = d;
    }

    public void AddHist(double t, int bin, double v)
    {
        int s = SlotFor(t);
        if (s < 0) return;
        Hist[s * HistBins + bin] += v;
    }

    public double Total(int field)
    {
        double a = 0;
        for (int s = 0; s < Bins; s++) a += Sums[s * Win.Count + field];
        return a;
    }

    public double MaxTotal()
    {
        double a = 0;
        for (int s = 0; s < Bins; s++)
            if (MaxDist[s] > a) a = MaxDist[s];
        return a;
    }

    public float[] HistTotal(float[] @out)
    {
        Array.Clear(@out);
        for (int s = 0; s < Bins; s++)
            for (int b = 0; b < HistBins; b++)
                if (b < @out.Length) @out[b] = (float)(FsConv.D(@out[b]) + Hist[s * HistBins + b]);
        return @out;
    }

    public RollingWindowCheckpoint Checkpoint() => new()
    {
        Cur = _curBin,
        Sums = (double[])Sums.Clone(),
        MaxDist = (double[])MaxDist.Clone(),
        Hist = (double[])Hist.Clone(),
    };

    public void Restore(RollingWindowCheckpoint c)
    {
        _curBin = c.Cur;
        c.Sums.CopyTo(Sums, 0);
        c.MaxDist.CopyTo(MaxDist, 0);
        c.Hist.CopyTo(Hist, 0);
    }
}

public sealed class DecayRasterCheckpoint
{
    public required int[] Idx { get; set; }
    public required float[] Val { get; set; }
    public required double[] Last { get; set; }
}

/// <summary>Fire-grid raster with an exponential decay applied lazily per cell.</summary>
public sealed class DecayRaster
{
    public double Tau { get; }
    public float[] Value { get; }
    private readonly double[] _last;

    public DecayRaster(int n, double tau)
    {
        Tau = tau;
        Value = new float[n];
        _last = new double[n];
    }

    public void Add(int k, double v, double t)
    {
        double dt = t - _last[k];
        double old = FsConv.D(Value[k]);
        Value[k] = (float)((old != 0 && dt > 0 ? old * FsMath.Exp(-dt / Tau) : old) + v);
        _last[k] = t;
    }

    /// <summary>Decay every cell to time t and return the raster (live buffer).</summary>
    public float[] At(double t)
    {
        var v = Value;
        var l = _last;
        for (int k = 0; k < v.Length; k++)
        {
            double x = FsConv.D(v[k]);
            if (x != 0)
            {
                double dt = t - l[k];
                if (dt > 0)
                {
                    double y = x * FsMath.Exp(-dt / Tau);
                    v[k] = (float)(y < 1e-12 ? 0 : y);
                }
            }
            l[k] = t;
        }
        return v;
    }

    /// <summary>A copy of the raster decayed to time t; the live state does not change.</summary>
    public float[] Peek(double t)
    {
        var v = Value;
        var l = _last;
        var @out = new float[v.Length];
        for (int k = 0; k < v.Length; k++)
        {
            double x = FsConv.D(v[k]);
            if (x == 0) continue;
            double dt = t - l[k];
            if (dt > 0)
            {
                double y = x * FsMath.Exp(-dt / Tau);
                @out[k] = (float)(y < 1e-12 ? 0 : y);
            }
            else @out[k] = (float)x;
        }
        return @out;
    }

    /// <summary>Sparse checkpoint: indices, values and times of the non-zero cells.</summary>
    public DecayRasterCheckpoint Checkpoint()
    {
        int n = 0;
        for (int k = 0; k < Value.Length; k++)
            if (Value[k] != 0) n++;
        var idx = new int[n];
        var val = new float[n];
        var last = new double[n];
        int j = 0;
        for (int k = 0; k < Value.Length; k++)
        {
            if (Value[k] != 0)
            {
                idx[j] = k;
                val[j] = Value[k];
                last[j] = _last[k];
                j++;
            }
        }
        return new DecayRasterCheckpoint { Idx = idx, Val = val, Last = last };
    }

    public void Restore(DecayRasterCheckpoint c)
    {
        Array.Clear(Value);
        Array.Clear(_last);
        for (int j = 0; j < c.Idx.Length; j++)
        {
            Value[c.Idx[j]] = c.Val[j];
            _last[c.Idx[j]] = c.Last[j];
        }
    }
}
