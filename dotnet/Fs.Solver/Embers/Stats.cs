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

public sealed class RollingWindow
{
    public double BinSeconds { get; }
    public int Bins { get; }
    public int HistBins { get; }
    public double[] Sums => throw new NotImplementedException();
    public double[] MaxDist => throw new NotImplementedException();
    public double[] Hist => throw new NotImplementedException();

    public RollingWindow(double binSeconds, int bins, int histBins) => throw new NotImplementedException();

    public void Advance(double t) => throw new NotImplementedException();
    public void Add(double t, int field, double v) => throw new NotImplementedException();
    public void Max(double t, double d) => throw new NotImplementedException();
    public void AddHist(double t, int bin, double v) => throw new NotImplementedException();
    public double Total(int field) => throw new NotImplementedException();
    public double MaxTotal() => throw new NotImplementedException();
    public float[] HistTotal(float[] @out) => throw new NotImplementedException();
    public RollingWindowCheckpoint Checkpoint() => throw new NotImplementedException();
    public void Restore(RollingWindowCheckpoint c) => throw new NotImplementedException();
}

public sealed class DecayRasterCheckpoint
{
    public required int[] Idx { get; set; }
    public required float[] Val { get; set; }
    public required double[] Last { get; set; }
}

public sealed class DecayRaster
{
    public double Tau { get; }
    public float[] Value => throw new NotImplementedException();

    public DecayRaster(int n, double tau) => throw new NotImplementedException();

    public void Add(int k, double v, double t) => throw new NotImplementedException();
    public float[] At(double t) => throw new NotImplementedException();
    public float[] Peek(double t) => throw new NotImplementedException();
    public DecayRasterCheckpoint Checkpoint() => throw new NotImplementedException();
    public void Restore(DecayRasterCheckpoint c) => throw new NotImplementedException();
}
