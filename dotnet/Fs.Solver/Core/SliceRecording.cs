// src/core/sliceRecording.ts: the budget and the 16-bit packing of the recorded air slices.
namespace Fs.Solver.Core;

public enum RecordedKind
{
    [Wire("prognostic")] Prognostic,
    [Wire("diagnosed")] Diagnosed,
}

public static class SliceRecording
{
    public static double SliceRecorderMaxBytes => throw new NotImplementedException();
    public static double SliceRecorderHistoryShare => throw new NotImplementedException();
    public const int SliceSampleFixedBytes = 96;
    public const int SliceWindFields = 3;
    public const int SliceAirFields = 5;
    public const double SmokeCodeFloor = 1e-6;
    public const double SmokeCodeCeil = 1e3;
    public const double SmokeCodeMaxRelativeError = 3.3e-4;

    public static double SliceRecorderBudgetBytes(double historyBytes) => throw new NotImplementedException();
    public static int SliceFieldsOf(RecordedKind kind) => throw new NotImplementedException();
    public static double SliceSampleBytes(int points, RecordedKind kind) => throw new NotImplementedException();
    public static double SliceFieldErrorBound(double scale) => throw new NotImplementedException();
    public static double PackField(float[] src, int n, short[] dst, int offset) => throw new NotImplementedException();
    public static double PackField(double[] src, int n, short[] dst, int offset) => throw new NotImplementedException();
    public static void UnpackField(short[] q, int offset, int n, double scale, float[] @out) => throw new NotImplementedException();
    public static double SmokeCode(double s) => throw new NotImplementedException();
    public static void PackSmoke(float[] src, int n, short[] dst, int offset) => throw new NotImplementedException();
    public static void PackSmoke(double[] src, int n, short[] dst, int offset) => throw new NotImplementedException();
    public static void UnpackSmoke(short[] q, int offset, int n, float[] @out) => throw new NotImplementedException();
}
