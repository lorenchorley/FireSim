// Number.prototype.toFixed as JavaScript does it (cache keys, query envelopes and file coordinates depend on it). No TypeScript file.
using System.Globalization;
using System.Numerics;

namespace Fs.Scenario.Data;

public static class JsFormat
{
    /// <summary>Rounds the exact binary value, a tie away from zero (.NET "F" formats are not used: their tie rule is another).</summary>
    public static string ToFixed(double x, int digits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(digits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(digits, 100);
        if (!double.IsFinite(x) || Math.Abs(x) >= 1e21) return x.ToString(CultureInfo.InvariantCulture).ToLowerInvariant();
        bool negative = x < 0;
        long bits = BitConverter.DoubleToInt64Bits(Math.Abs(x));
        int exponent = (bits >> 52) is var e && e == 0 ? -1074 : unchecked((int)e) - 1075;
        long mantissa = (bits & 0xfffffffffffffL) | ((bits >> 52) == 0 ? 0L : 1L << 52);
        BigInteger scaled = mantissa * BigInteger.Pow(10, digits);
        BigInteger n = exponent >= 0 ? scaled << exponent : (scaled + (BigInteger.One << (-exponent - 1))) >> -exponent;
        string s = n.ToString(CultureInfo.InvariantCulture);
        if (digits > 0)
        {
            s = s.PadLeft(digits + 1, '0');
            s = s[..^digits] + "." + s[^digits..];
        }
        return negative ? "-" + s : s;
    }
}
