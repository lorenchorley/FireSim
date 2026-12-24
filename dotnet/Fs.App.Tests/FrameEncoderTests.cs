using System.Buffers.Binary;
using System.Text;

namespace Fs.App.Tests;

[TestClass]
public sealed class FrameEncoderTests
{
    private static (string Header, byte[] Body) Split(byte[] frame)
    {
        var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(frame);
        return (Encoding.UTF8.GetString(frame, 4, length), frame[((4 + length + 7) & ~7)..]);
    }

    /// <summary>
    /// What:  a typed array is a placeholder in the header and its bytes are in the body, each on a multiple of 8.
    /// Why:   the map would read wrong heights or refuse the frame.
    /// ELI18: The message has a text part and a number part. The text says where each list of numbers starts.
    /// </summary>
    [TestMethod]
    [TestCategory("Frames")]
    public void Encode_TypedArrays_PutsBytesInTheBodyOnEightByteSteps()
    {
        // Arrange
        var value = new { type = new byte[] { 1, 2, 3 }, height = new float[] { 1.5f } };

        // Act
        var (header, body) = Split(new FrameEncoder().Encode(value));

        // Assert
        Assert.AreEqual("{\"type\":{\"$ta\":\"u8\",\"o\":0,\"n\":3},\"height\":{\"$ta\":\"f32\",\"o\":8,\"n\":1}}", header);
        Assert.AreEqual(1.5f, BitConverter.ToSingle(body, 8));
    }

    /// <summary>
    /// What:  a number that JSON cannot carry is written as a word.
    /// Why:   a flat cell (aspect NaN) or an unburnt cell (arrival Infinity) would stop the frame.
    /// ELI18: The program writes special numbers as words that the map understands.
    /// </summary>
    [TestMethod]
    [TestCategory("Frames")]
    public void Encode_NonFiniteNumber_WritesItAsAWord()
    {
        // Arrange
        var value = new { a = double.NaN, b = double.PositiveInfinity, c = -0.0 };

        // Act
        var (header, _) = Split(new FrameEncoder().Encode(value));

        // Assert
        Assert.AreEqual("{\"a\":{\"$num\":\"NaN\"},\"b\":{\"$num\":\"Infinity\"},\"c\":{\"$num\":\"-0\"}}", header);
    }
}
