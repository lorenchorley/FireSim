// Reading a photo file: metadata, turning, and the line between ground and sky.
using System.Buffers.Binary;
using Fs.Cliffs;

namespace Fs.Cliffs.Tests;

[TestClass]
public sealed class PhotoTests
{
    /// <summary>A JPEG head with an EXIF block (big-endian): place 33 37 12 S, 150 19 48 E, direction 146.5, 24 mm, 2024-05-06, turned (6).</summary>
    static byte[] Jpeg()
    {
        var t = new List<byte>();
        void U16(int v) { t.Add((byte)(v >> 8)); t.Add((byte)v); }
        void U32(int v) { U16(v >> 16 & 0xffff); U16(v & 0xffff); }
        void Entry(int tag, int type, int count, int value) { U16(tag); U16(type); U32(count); if (type == 3) { U16(value); U16(0); } else U32(value); }
        void Letter(int tag, char c) { U16(tag); U16(2); U32(2); t.Add((byte)c); t.Add(0); U16(0); }
        t.AddRange("MM"u8); U16(42); U32(8);
        // main list at 8: 3 entries, 42 bytes, ends at 50; EXIF list at 50: 2 entries, 30 bytes, ends at 80; GPS list at 80: 6 entries, 78 bytes, ends at 158
        U16(3); Entry(0x0112, 3, 1, 6); Entry(0x8769, 4, 1, 50); Entry(0x8825, 4, 1, 80); U32(0);
        U16(2); Entry(0x9003, 2, 20, 158); Entry(0xA405, 3, 1, 24); U32(0);
        U16(6); Letter(1, 'S'); Entry(2, 5, 3, 178); Letter(3, 'E'); Entry(4, 5, 3, 202); Letter(16, 'T'); Entry(17, 5, 1, 226); U32(0);
        t.AddRange("2024:05:06 10:11:12\0"u8);
        foreach (int v in (int[])[33, 1, 37, 1, 12, 1, 150, 1, 19, 1, 48, 1, 1465, 10]) U32(v);
        byte[] head = [0xFF, 0xD8, 0xFF, 0xE1, 0, 0, .. "Exif\0\0"u8];
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(4), (ushort)(t.Count + 8));
        return [.. head, .. t, 0xFF, 0xD9];
    }

    /// <summary>
    /// What:  place, direction, lens, date and turning come out of the photo's metadata.
    /// Why:   without it a photo with all its facts would start from a wrong place.
    /// ELI18: Many photos say where they were taken. The program must read this correctly.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void Read_JpegWithPlace_AllFacts()
    {
        // Arrange
        byte[] jpeg = Jpeg();

        // Act
        var f = Exif.Read(jpeg);

        // Assert
        Assert.AreEqual((-33.62, 150.33, 146.5, 24.0, new DateOnly(2024, 5, 6), 6), (Math.Round(f.Place!.Value.Lat, 6), Math.Round(f.Place.Value.Lon, 6), f.DirectionDeg, f.Focal35Mm, f.TakenOn, f.Orientation));
    }

    /// <summary>
    /// What:  metadata that is cut or has a changed byte anywhere never stops the program.
    /// Why:   without it one damaged photo could close the application.
    /// ELI18: We damage the file in every place. The program must go on.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Security")]
    public void Read_DamagedAnywhere_NoCrash()
    {
        // Arrange
        byte[] jpeg = Jpeg();
        int tried = 0;

        // Act
        for (int k = 0; k < jpeg.Length; k++)
        {
            Exif.Read(jpeg.AsSpan(0, k)); tried++;
            foreach (byte v in (byte[])[0, 0x7F, 0xFF]) { var c = (byte[])jpeg.Clone(); c[k] = v; Exif.Read(c); tried++; }
        }

        // Assert
        Assert.AreEqual(jpeg.Length * 4, tried);
    }

    /// <summary>
    /// What:  a file that is not a picture is refused with words for the user.
    /// Why:   without it a wrong file would end in a technical fault.
    /// ELI18: This file is not a photo. The program must say so.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Security")]
    [DataRow(0), DataRow(3), DataRow(500)]
    public void Decode_NotAPicture_Refused(int length)
    {
        // Arrange
        byte[] file = [.. Enumerable.Range(0, length).Select(i => (byte)(i * 7))];

        // Act
        void Act() => Picture.Decode(file);

        // Assert
        Assert.ThrowsExactly<CliffException>(Act);
    }

    /// <summary>
    /// What:  the skyline found in a drawn scene lies on the true one (median over the columns, 2 pixels).
    /// Why:   without it the camera would be fitted to a wrong line.
    /// ELI18: The program looks for the line between ground and sky. We know where it is.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("grose/0"), DataRow("kanangra/0")]
    public void Find_DrawnScene_OnTheTrueSkyline(string scene)
    {
        // Arrange
        var s = Scene.Get(scene);

        // Act
        var sky = Skyline.Find(s.Photo);

        // Assert
        var off = new List<double>();
        for (int u = 0; u < Scene.W; u++)
        {
            int v = 0;
            while (v < Scene.H && s.Square[v * Scene.W + u] < 0) v++;
            if (v is > 3 and < Scene.H - 3) off.Add(double.IsFinite(sky.Row[u]) ? Math.Abs(sky.Row[u] - v) : 1000);
        }
        off.Sort();
        Assert.IsLessThanOrEqualTo(2, off[off.Count / 2]);
    }
}
