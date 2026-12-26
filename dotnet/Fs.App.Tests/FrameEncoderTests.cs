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
    /// What:  a count per status of a data-set summary is an object keyed by the words of the TypeScript.
    /// Why:   a run with a data inventory would stop the screen when the map receives the scenario.
    /// ELI18: The program can send a table whose row names are fixed words.
    /// </summary>
    [TestMethod]
    [TestCategory("Frames")]
    public void Encode_DictionaryKeyedByAWireEnum_UsesTheWords()
    {
        // Arrange
        var value = new Dictionary<Fs.Solver.Core.DatasetStatus, int> { [Fs.Solver.Core.DatasetStatus.Fallback] = 2 };

        // Act
        var (header, _) = Split(new FrameEncoder().Encode(value));

        // Assert
        Assert.AreEqual("{\"fallback\":2}", header);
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

    /// <summary>
    /// What:  a shared type is written with the names of the TypeScript: its union words, its "kind" and its pairs.
    /// Why:   the map would not know what an ignition or a brush edit is.
    /// ELI18: The message uses the same words as the map program.
    /// </summary>
    [TestMethod]
    [TestCategory("Frames")]
    public void Encode_SharedType_UsesTheTypeScriptWords()
    {
        // Arrange
        var value = new
        {
            ignition = new Ignition { Id = "i", Kind = IgnitionKind.Line, Points = [(1, 2)], Time = 0, Origin = IgnitionOrigin.Backburn },
            edit = (ScenarioEdit)new FuelEdit { Id = "e", Shape = new BrushShape.Circle { X = 0, Y = 0, Radius = 5 }, SetType = FuelType.Water },
        };

        // Act
        var (header, _) = Split(new FrameEncoder().Encode(value));

        // Assert
        Assert.AreEqual(
            "{\"ignition\":{\"id\":\"i\",\"kind\":\"line\",\"points\":[[1,2]],\"time\":0,\"origin\":\"backburn\"}," +
            "\"edit\":{\"kind\":\"fuel\",\"id\":\"e\",\"shape\":{\"kind\":\"circle\",\"x\":0,\"y\":0,\"radius\":5},\"setType\":1}}",
            header);
    }

    private sealed record Marked(string Name, [property: Fs.Solver.WireNull] double? Inspect, double? Other);

    /// <summary>
    /// What:  an empty field marked [WireNull] in a type of the screens.
    /// Why:   the weather chart reads a field left out as a time, and the page stops.
    /// ELI18: Some fields must say "nothing" in the message. The message must keep them.
    /// </summary>
    [TestMethod]
    [TestCategory("Frames")]
    public void Encode_EmptyFieldMarkedWireNull_IsWrittenAsNull()
    {
        // Arrange
        var value = new Marked("chart", null, null);
        // Act
        var (header, _) = Split(new FrameEncoder().Encode(value));
        // Assert
        Assert.AreEqual("{\"name\":\"chart\",\"inspect\":null}", header);
    }
}
