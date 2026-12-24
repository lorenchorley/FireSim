// FsConv against what JavaScript gave for the same doubles (Probes/goldens/conv.txt.gz, made by make-frames.mjs).
using System.Globalization;
using System.Text;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class FsConvTests
{
    private static double Bits(string hex) => BitConverter.UInt64BitsToDouble(ulong.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static string Bits(double v) => double.IsNaN(v) ? "NaN" : BitConverter.DoubleToUInt64Bits(v).ToString("x16", CultureInfo.InvariantCulture);

    /// <summary>
    /// What:  each conversion of FsConv gives what JavaScript gives, for halves, limits, NaN, infinities and -0.
    /// Why:   a wrong wrap or rounding changes a value in a typed array and every result after it.
    /// ELI18: C# converts a number to an integer in the same way as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Conversions")]
    [DataRow("ToUint32", 1)]
    [DataRow("ToInt32", 2)]
    [DataRow("Round", 3)]
    [DataRow("Fround", 4)]
    [DataRow("ToUint8", 5)]
    [DataRow("ToInt8", 6)]
    [DataRow("ToUint16", 7)]
    [DataRow("ToInt16", 8)]
    [DataRow("ToUint8Clamp", 9)]
    [DataRow("Imul", 11)]
    public void Conversion_RecordedDoubles_MatchesJavaScript(string name, int column)
    {
        // Arrange
        string[][] lines = [.. Encoding.UTF8.GetString(Samples.Bytes(Path.Combine(Samples.Frames, "conv.txt.gz")))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' '))];
        string Convert(string[] p)
        {
            double v = Bits(p[0]);
            return name switch
            {
                "ToUint32" => FsConv.ToUint32(v).ToString(CultureInfo.InvariantCulture),
                "ToInt32" => FsConv.ToInt32(v).ToString(CultureInfo.InvariantCulture),
                "Round" => Bits(FsConv.Round(v)),
                "Fround" => Bits(FsConv.Fround(v)),
                "ToUint8" => FsConv.ToUint8(v).ToString(CultureInfo.InvariantCulture),
                "ToInt8" => FsConv.ToInt8(v).ToString(CultureInfo.InvariantCulture),
                "ToUint16" => FsConv.ToUint16(v).ToString(CultureInfo.InvariantCulture),
                "ToInt16" => FsConv.ToInt16(v).ToString(CultureInfo.InvariantCulture),
                "ToUint8Clamp" => FsConv.ToUint8Clamp(v).ToString(CultureInfo.InvariantCulture),
                _ => FsConv.Imul(FsConv.ToInt32(v), FsConv.ToInt32(Bits(p[10]))).ToString(CultureInfo.InvariantCulture),
            };
        }

        // Act
        var wrong = lines.Where(p => Convert(p) != (column is 3 or 4 && double.IsNaN(Bits(p[column])) ? "NaN" : p[column]))
            .Select(p => $"{Bits(p[0]):R}: C# {Convert(p)}, JavaScript {p[column]}").ToList();

        // Assert
        Assert.IsGreaterThan(1000, lines.Length);
        Assert.IsEmpty(wrong, string.Join('\n', wrong.Take(10)));
    }
}
