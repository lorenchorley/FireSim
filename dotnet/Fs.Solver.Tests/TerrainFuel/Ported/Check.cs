// The comparisons of the TypeScript tests (vitest names) on MSTest.
namespace Fs.Solver.Tests.TerrainFuel;

internal static class Check
{
    /// <summary><c>toBeCloseTo(expected, digits)</c>: the difference is below half a unit of that digit.</summary>
    public static void Close(double actual, double expected, int digits, string? what = null) =>
        Assert.IsTrue(Math.Abs(actual - expected) < Math.Pow(10, -digits) / 2 || actual == expected, $"{what} expected {expected} within {digits} digits, actual {actual}");

    public static void Less(double actual, double limit, string? what = null) => Assert.IsTrue(actual < limit, $"{what} expected below {limit}, actual {actual}");
    public static void AtMost(double actual, double limit, string? what = null) => Assert.IsTrue(actual <= limit, $"{what} expected at most {limit}, actual {actual}");
    public static void Greater(double actual, double limit, string? what = null) => Assert.IsTrue(actual > limit, $"{what} expected above {limit}, actual {actual}");
    public static void AtLeast(double actual, double limit, string? what = null) => Assert.IsTrue(actual >= limit, $"{what} expected at least {limit}, actual {actual}");
}
