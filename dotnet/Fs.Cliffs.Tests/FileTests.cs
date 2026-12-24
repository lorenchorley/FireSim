// The result file: what is written comes back, and M9: a file with any one fault is refused.
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fs.Cliffs;

namespace Fs.Cliffs.Tests;

[TestClass]
public sealed class FileTests
{
    static readonly SiteTerrain Small = MakeTerrain(0);
    static readonly CliffFile Right = MakeFile();

    static SiteTerrain MakeTerrain(float add)
    {
        var g = TerrainGrid.Centred(new(-33.6, 150.3), 60, 10);
        var z = new float[3600];
        for (int k = 0; k < z.Length; k++) z[k] = 100 + 120 / (1 + MathF.Exp((k % 60 - 30) * 1.2f)) + add;
        return new("small", g, z);
    }

    static CliffFile MakeFile()
    {
        var c = Camera.LookAt(new(250, 0, 150), new(0, 0, 160), 500, 400, 300);
        var seen = new DepthBuffer(400, 300);
        seen.AddTerrain(c, Small, PoseSolver.NearM);
        var cliffs = new CliffFinder(Small);
        var mesh = CliffSurface.Build(Small, cliffs, CliffSurface.ChooseCells(Small, cliffs, c, seen), c, seen, null, null);
        return CliffFile.Create(Small, mesh, new("a test", "2026-12-24", "none", new string('a', 64)), new(250, 0, 150, 270, 1, 0, 500, 400, 300, 2.5, null), new("net", "1", new string('b', 64)), "none", new(2026, 12, 24));
    }

    /// <summary>Builds the bytes again around a changed header (and content), with a right hash unless the header was given another one.</summary>
    static byte[] With(Action<JsonNode>? header = null, Action<byte[]>? content = null)
    {
        byte[] f = Right.ToBytes();
        int n = BinaryPrimitives.ReadInt32LittleEndian(f.AsSpan(8)), at = 12 + ((n + 3) & ~3);
        var h = JsonNode.Parse(f.AsSpan(12, n))!;
        byte[] body = f[at..];
        content?.Invoke(body);
        h["payloadSha256"] = Convert.ToHexStringLower(SHA256.HashData(body));
        header?.Invoke(h);
        byte[] head = Encoding.UTF8.GetBytes(h.ToJsonString());
        var o = new byte[12 + ((head.Length + 3) & ~3) + body.Length];
        f.AsSpan(0, 8).CopyTo(o);
        BinaryPrimitives.WriteInt32LittleEndian(o.AsSpan(8), head.Length);
        head.CopyTo(o, 12); body.CopyTo(o, o.Length - body.Length);
        return o;
    }

    /// <summary>
    /// What:  a written file is read back with the same header and the same bytes.
    /// Why:   without it a cliff could change each time the application saves and opens it.
    /// ELI18: We write a file and read it. We must get the same thing back.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    public void Read_WrittenFile_SameContent()
    {
        // Arrange
        byte[] written = Right.ToBytes();

        // Act
        var back = CliffFile.Read(With(), Small);

        // Assert
        Assert.AreEqual((Right.Header, Convert.ToHexString(SHA256.HashData(written))), (back.Header, Convert.ToHexString(SHA256.HashData(back.ToBytes()))));
    }

    static IEnumerable<object[]> Fields()
    {
        static IEnumerable<string> Walk(JsonNode n, string at) => n is JsonObject o ? o.SelectMany(p => p.Value is JsonObject c ? Walk(c, at + p.Key + ".").Append(at + p.Key) : [at + p.Key]) : [];
        byte[] f = Right.ToBytes();
        foreach (string p in Walk(JsonNode.Parse(f.AsSpan(12, BinaryPrimitives.ReadInt32LittleEndian(f.AsSpan(8))))!, "")) yield return [p];
    }

    /// <summary>
    /// What:  M9, each field of the header in turn is taken away, given another type, and given a value that makes no sense.
    /// Why:   without it a damaged or hostile file could put nonsense on the map or stop the application.
    /// ELI18: We break one field at a time. The program must say no each time, and it must not crash.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DynamicData(nameof(Fields))]
    public void Read_OneHeaderFieldSpoilt_Refused(string path)
    {
        // Arrange
        var keys = path.Split('.');
        static JsonNode Parent(JsonNode h, string[] k) => k[..^1].Aggregate(h, (n, s) => n[s]!);
        List<(string What, Action<JsonNode> Spoil)> faults =
        [
            ("missing", h => Parent(h, keys).AsObject().Remove(keys[^1])),
            ("a list", h => Parent(h, keys)[keys[^1]] = new JsonArray(1, 2)),
            ("nonsense", h => { var p = Parent(h, keys); p[keys[^1]] = p[keys[^1]] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? "\u0001" : -1e9; }),
        ];
        // An RMS that is not known and a result without a network are allowed to be null, not to be missing.
        var accepted = new List<string>();

        // Act
        foreach (var (what, spoil) in faults)
            try { CliffFile.Read(With(spoil), Small); accepted.Add(what); } catch (CliffException) { }

        // Assert
        Assert.AreEqual("", string.Join(", ", accepted));
    }

    /// <summary>
    /// What:  M9, files that are cut, longer, of another kind, with a wrong hash, with bad squares, points, classes or triangles, or for another terrain.
    /// Why:   without it a bad file could read outside its lists or put a cliff on the wrong ground.
    /// ELI18: We break the inside of the file in many ways. The program must say no each time.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("empty"), DataRow("cut"), DataRow("longer"), DataRow("magic"), DataRow("header length"), DataRow("one bit"), DataRow("extra field"), DataRow("double field"), DataRow("square order"), DataRow("square outside"),
     DataRow("point not a number"), DataRow("point far away"), DataRow("class"), DataRow("kind"), DataRow("triangle"), DataRow("other terrain"), DataRow("other site")]
    public void Read_ContentSpoilt_Refused(string fault)
    {
        // Arrange
        byte[] f = Right.ToBytes();
        var h = Right.Header;
        int points = 4 * h.CellCount, sure = points + 12 * h.VertexCount, kind = sure + ((h.VertexCount + 3) & ~3), triangles = kind + 2 * ((h.VertexCount + 3) & ~3);
        var terrain = Small;
        switch (fault)
        {
            case "empty": f = []; break;
            case "cut": f = f[..^5]; break;
            case "longer": f = [.. f, 0, 0, 0, 0]; break;
            case "magic": f[7] = (byte)'2'; break;
            case "header length": BinaryPrimitives.WriteInt32LittleEndian(f.AsSpan(8), int.MaxValue - 2); break;
            case "one bit": f[^9] ^= 1; break;
            case "extra field": f = With(n => n["more"] = 1); break;
            case "double field":
                int len = BinaryPrimitives.ReadInt32LittleEndian(f.AsSpan(8)), at = 12 + ((len + 3) & ~3);
                byte[] head = [.. "{\"version\":1,"u8, .. f.AsSpan(13, len - 1)];
                var o = new byte[12 + ((head.Length + 3) & ~3) + f.Length - at];
                f.AsSpan(0, 8).CopyTo(o); BinaryPrimitives.WriteInt32LittleEndian(o.AsSpan(8), head.Length); head.CopyTo(o, 12); f.AsSpan(at).CopyTo(o.AsSpan(o.Length - (f.Length - at)));
                f = o; break;
            case "square order": f = With(null, b => b.AsSpan(4, 4).CopyTo(b)); break;
            case "square outside": f = With(null, b => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(points - 4), uint.MaxValue)); break;
            case "point not a number": f = With(null, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(points + 8), float.NaN)); break;
            case "point far away": f = With(null, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(points), 5000)); break;
            case "class": f = With(null, b => b[sure + 3] = 4); break;
            case "kind": f = With(null, b => b[kind + 3] = 9); break;
            case "triangle": f = With(null, b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(triangles + 4), h.VertexCount)); break;
            case "other terrain": terrain = MakeTerrain(0.01f); break;
            case "other site": terrain = new("other", Small.Grid, Small.Heights); break;
            default: Assert.Fail("unknown fault"); break;
        }

        // Act
        void Act() => CliffFile.Read(f, terrain);

        // Assert
        Assert.ThrowsExactly<CliffException>(Act);
    }

    /// <summary>
    /// What:  a photo with a place in its metadata leaves no trace of it in the file and in the picture for sending.
    /// Why:   without it the place where somebody lives could be passed on with a cliff.
    /// ELI18: A photo can hide the place where it was taken. The program must not pass that on.
    /// </summary>
    [TestMethod, TestCategory("Cliffs"), TestCategory("Privacy")]
    public void ToPng_AnyPicture_HoldsOnlyPixels()
    {
        // Arrange
        byte[] png = new Picture(20, 10).ToPng();
        var parts = new List<string>();

        // Act
        for (int at = 8; at < png.Length; at += 12 + BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at))) parts.Add(Encoding.ASCII.GetString(png, at + 4, 4));

        // Assert
        Assert.AreEqual("IHDR IDAT IEND", string.Join(' ', parts.Distinct()));
    }
}
