// The managed GeoTIFF reader (the TypeScript uses the npm package geotiff, so it has no test there). The files in
// TiffFiles/ were written by Pillow (libtiff) with TiffFiles/make_tiffs.py.
using Fs.Scenario.Data;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
public class TiffTests
{
    private static int Value(int x, int y) => (x * x * 31 + y * 17 + x * y) % 251;

    // The files carry no georeference, so the two tags of one are added: the reader needs a place for the image.
    private static byte[] WithPlace(byte[] tiff)
    {
        int ifd = BitConverter.ToInt32(tiff, 4);
        int entries = BitConverter.ToUInt16(tiff, ifd);
        var file = new List<byte>(tiff);
        if (file.Count % 2 != 0) file.Add(0);
        int scale = file.Count;
        foreach (double v in new[] { 1.0, 1.0, 0.0 }) file.AddRange(BitConverter.GetBytes(v));
        int tie = file.Count;
        foreach (double v in new[] { 0.0, 0.0, 0.0, 100.0, 200.0, 0.0 }) file.AddRange(BitConverter.GetBytes(v));
        int moved = file.Count;
        file.AddRange(BitConverter.GetBytes((ushort)(entries + 2)));
        file.AddRange(tiff.AsSpan(ifd + 2, entries * 12).ToArray());
        foreach (var (tag, count, offset) in new[] { (33550, 3, scale), (33922, 6, tie) })
        {
            file.AddRange(BitConverter.GetBytes((ushort)tag));
            file.AddRange(BitConverter.GetBytes((ushort)12));
            file.AddRange(BitConverter.GetBytes(count));
            file.AddRange(BitConverter.GetBytes(offset));
        }
        file.AddRange(new byte[4]);
        var result = file.ToArray();
        BitConverter.GetBytes(moved).CopyTo(result, 4);
        return result;
    }

    private static BlockSource Source(byte[] file) => new((offset, length, _) =>
    {
        int from = (int)Math.Min(offset, file.Length);
        int n = Math.Min(length, file.Length - from);
        return Task.FromResult((file.AsSpan(from, n).ToArray(), (long?)file.Length));
    }, 512, 64);

    private static Task<TiffImage> Open(string name) =>
        TiffImage.Open(Source(WithPlace(File.ReadAllBytes(Path.Combine(Kit.RepoRoot, "dotnet", "Fs.Scenario.Tests", "Data", "TiffFiles", name)))), default);

    private static double[] Expected(int x0, int y0, int x1, int y1, Func<int, int, double> value) =>
        Enumerable.Range(y0, y1 - y0).SelectMany(y => Enumerable.Range(x0, x1 - x0).Select(x => value(x, y))).ToArray();

    /// What:  LZW, deflate with a predictor, PackBits and floating-point predictor files give their pixels.
    /// Why:   the remote canopy is read as noise, without an error.
    /// ELI18: Pictures can be packed in several ways. The program unpacks each way.
    [TestMethod]
    [TestCategory("Canopy")]
    [DataRow("lzw.tif", 96, 96)]
    [DataRow("deflate-predictor2.tif", 64, 40)]
    [DataRow("packbits.tif", 64, 40)]
    [DataRow("float-predictor3.tif", 48, 24)]
    public async Task ReadWindow_CompressedFile_GivesThePixels(string name, int width, int height)
    {
        // Arrange
        Func<int, int, double> value = name switch
        {
            "packbits.tif" => (x, y) => Value(x / 9, y),
            "float-predictor3.tif" => (x, y) => Value(x, y) / 8.0 - 3,
            _ => (x, y) => Value(x, y),
        };
        var image = await Open(name);

        // Act
        var all = await image.ReadWindow(0, 0, width, height, default);
        var part = await image.ReadWindow(5, 13, 31, 22, default);

        // Assert
        Assert.AreEqual((width, height), (image.Width, image.Height));
        CollectionAssert.AreEqual(Expected(0, 0, width, height, value), all);
        CollectionAssert.AreEqual(Expected(5, 13, 31, 22, value), part);
    }

    /// What:  the box of the image comes from its scale and tie point.
    /// Why:   canopy is placed beside its true ground.
    /// ELI18: The file says where the picture is on the map.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task Open_ScaleAndTiePoint_GiveTheBox()
    {
        // Arrange

        // Act
        var image = await Open("lzw.tif");

        // Assert
        CollectionAssert.AreEqual(new double[] { 100, 104, 196, 200 }, image.BoundingBox);
        Assert.AreEqual((1.0, -1.0), (image.ResolutionX, image.ResolutionY));
    }
}
