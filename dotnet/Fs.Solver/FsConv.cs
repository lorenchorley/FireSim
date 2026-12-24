// JavaScript's number conversions: ToInt32, Math.round, Math.fround, Math.imul and the typed-array stores. No TypeScript file.
// The only file of this project, with FsMath.cs in Fs.Kernel, that may cast a float to an integer (dotnet/.editorconfig).
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Fs.Solver;

public static class FsConv
{
    const double Two32 = 4294967296.0;

    /// <summary>A float32 read into a double (exact). Written through a vector so that the x64 code is <c>vcvtps2pd</c>: a plain
    /// conversion from memory is <c>vcvtss2sd</c>, which also waits for the old value of its register (plan 10.4).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double D(float value) => Vector128.WidenLower(Vector128.CreateScalarUnsafe(value)).ToScalar();

    /// <summary>ECMAScript ToUint32 (<c>x &gt;&gt;&gt; 0</c>): truncate, then wrap modulo 2^32; NaN and infinities give 0.</summary>
    public static uint ToUint32(double x)
    {
        // The case of every index and count, without the remainder below (a library call): truncation and wrap are the casts.
        if (x >= -2147483648.0 && x < 2147483648.0) return unchecked((uint)(int)x);
        if (!double.IsFinite(x)) return 0;
        double m = Math.Truncate(x) % Two32;
        if (m < 0) m += Two32;
        return (uint)m;
    }

    /// <summary>ECMAScript ToInt32 (<c>x | 0</c>).</summary>
    public static int ToInt32(double x) => x >= -2147483648.0 && x < 2147483648.0 ? (int)x : unchecked((int)ToUint32(x));

    /// <summary>JavaScript <c>Math.round</c>: halves go up; the sign of zero is kept.</summary>
    public static double Round(double x)
    {
        double r = Math.Floor(x);
        if (x - r >= 0.5) r += 1;
        return r == 0 && double.IsNegative(x) ? -0.0 : r;
    }

    /// <summary>JavaScript <c>Math.fround</c>.</summary>
    public static double Fround(double x) => (float)x;

    /// <summary>JavaScript <c>Math.imul</c>.</summary>
    public static int Imul(int a, int b) => unchecked(a * b);

    /// <summary>A store into a Uint8Array.</summary>
    public static byte ToUint8(double x) => unchecked((byte)ToUint32(x));

    /// <summary>A store into an Int8Array.</summary>
    public static sbyte ToInt8(double x) => unchecked((sbyte)ToUint32(x));

    /// <summary>A store into a Uint16Array.</summary>
    public static ushort ToUint16(double x) => unchecked((ushort)ToUint32(x));

    /// <summary>A store into an Int16Array.</summary>
    public static short ToInt16(double x) => unchecked((short)ToUint32(x));

    /// <summary>A store into a Uint8ClampedArray: clamp to 0..255, halves to even, NaN gives 0.</summary>
    public static byte ToUint8Clamp(double x)
    {
        if (!(x > 0)) return 0;
        if (x >= 255) return 255;
        double r = Math.Floor(x);
        double d = x - r;
        if (d > 0.5 || (d == 0.5 && r % 2 != 0)) r += 1;
        return (byte)r;
    }
}
