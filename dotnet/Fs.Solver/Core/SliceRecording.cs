// src/core/sliceRecording.ts: the budget and the 16-bit packing of the recorded air slices.
namespace Fs.Solver.Core;

public enum RecordedKind
{
    [Wire("prognostic")] Prognostic,
    [Wire("diagnosed")] Diagnosed,
}

public static class SliceRecording
{
    public static double SliceRecorderMaxBytes => 12 * 1048576;
    public static double SliceRecorderHistoryShare => 1.0 / 8;
    public const int SliceSampleFixedBytes = 96;
    public const int SliceWindFields = 3;
    public const int SliceAirFields = 5;
    public const double SmokeCodeFloor = 1e-6;
    public const double SmokeCodeCeil = 1e3;
    public const double SmokeCodeMaxRelativeError = 3.3e-4;

    public static double SliceRecorderBudgetBytes(double historyBytes)
    {
        double h = double.IsFinite(historyBytes) && historyBytes > 0 ? historyBytes : 0;
        return Math.Min(SliceRecorderMaxBytes, FsConv.Round(h * SliceRecorderHistoryShare));
    }

    public static int SliceFieldsOf(RecordedKind kind) => kind == RecordedKind.Prognostic ? SliceAirFields : SliceWindFields;

    public static double SliceSampleBytes(int points, RecordedKind kind) => (double)points * SliceFieldsOf(kind) * 2 + SliceSampleFixedBytes;

    public static double SliceFieldErrorBound(double scale) => scale * AirPack.WindPackErrorPerScale;

    public static double PackField(float[] src, int n, short[] dst, int offset)
    {
        double m = 0;
        for (int i = 0; i < n; i++)
        {
            double a = src[i];
            double b = a < 0 ? -a : a;
            if (b > m) m = b; // NaN never compares greater
        }
        if (m == double.PositiveInfinity)
        {
            m = 0;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Abs((double)src[i]);
                if (a > m && a != double.PositiveInfinity) m = a;
            }
        }
        double s = FsConv.Fround(m / AirPack.WindPackLevels);
        double inv = 1 / s;
        if (!(m > 0) || !(s > 0) || !double.IsFinite(inv))
        {
            Array.Clear(dst, offset, n);
            return 0;
        }
        for (int i = 0; i < n; i++)
        {
            double x = src[i] * inv;
            dst[offset + i] = FsConv.ToInt16(FsConv.ToInt32(x < 0 ? x - 0.5 : x + 0.5));
        }
        return s;
    }

    public static double PackField(double[] src, int n, short[] dst, int offset)
    {
        double m = 0;
        for (int i = 0; i < n; i++)
        {
            double a = src[i];
            double b = a < 0 ? -a : a;
            if (b > m) m = b;
        }
        if (m == double.PositiveInfinity)
        {
            m = 0;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Abs(src[i]);
                if (a > m && a != double.PositiveInfinity) m = a;
            }
        }
        double s = FsConv.Fround(m / AirPack.WindPackLevels);
        double inv = 1 / s;
        if (!(m > 0) || !(s > 0) || !double.IsFinite(inv))
        {
            Array.Clear(dst, offset, n);
            return 0;
        }
        for (int i = 0; i < n; i++)
        {
            double x = src[i] * inv;
            dst[offset + i] = FsConv.ToInt16(FsConv.ToInt32(x < 0 ? x - 0.5 : x + 0.5));
        }
        return s;
    }

    public static void UnpackField(short[] q, int offset, int n, double scale, float[] @out)
    {
        for (int i = 0; i < n; i++) @out[i] = (float)(q[offset + i] * scale);
    }

    const int SmokeCodeTop = 32767;
    const int SmokeDecades = 9;
    const int SmokeSteps = SmokeCodeTop - 1;
    static float[]? smokeTable;

    static float[] SmokeValues()
    {
        if (smokeTable is { } made) return made;
        var t = new float[SmokeCodeTop + 1];
        for (int q = 1; q <= SmokeCodeTop; q++) t[q] = (float)FsMath.Pow(10, (double)(q - 1) / SmokeSteps * SmokeDecades - 6);
        smokeTable = t;
        return t;
    }

    public static double SmokeCode(double s)
    {
        if (!(s >= SmokeCodeFloor) || s == double.PositiveInfinity) return 0;
        if (s >= SmokeCodeCeil) return SmokeCodeTop;
        return 1 + FsConv.Round((FsMath.Log10(s) + 6) / SmokeDecades * SmokeSteps);
    }

    public static void PackSmoke(float[] src, int n, short[] dst, int offset)
    {
        for (int i = 0; i < n; i++) dst[offset + i] = FsConv.ToInt16(SmokeCode(src[i]));
    }

    public static void PackSmoke(double[] src, int n, short[] dst, int offset)
    {
        for (int i = 0; i < n; i++) dst[offset + i] = FsConv.ToInt16(SmokeCode(src[i]));
    }

    public static void UnpackSmoke(short[] q, int offset, int n, float[] @out)
    {
        float[] t = SmokeValues();
        for (int i = 0; i < n; i++)
        {
            int c = q[offset + i];
            @out[i] = c > 0 ? t[c] : 0;
        }
    }
}
