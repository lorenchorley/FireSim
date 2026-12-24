// The result file of a site (DESIGN.md section 3): written once, and checked field by field when it is read. A file that is not right is refused.
using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fs.Cliffs;

public sealed record GridHeader(int Nx, int Ny, double CellSize, double X0, double Y0, double OriginLat, double OriginLon);
/// <param name="Source">Who took the photo or where it comes from, as the user typed it. "unknown" when not given.</param>
/// <param name="TakenOn">yyyy-mm-dd, or "unknown".</param>
public sealed record PhotoHeader(string Source, string TakenOn, string Licence, string Sha256);
public sealed record CameraHeader(double X, double Y, double Z, double YawDeg, double PitchDeg, double RollDeg, double FocalPx, int Width, int Height, double? SkylineRmsPx, double? PointsRmsPx);
public sealed record ModelHeader(string Id, string Revision, string Sha256);
public sealed record SharesHeader(double Seen, double PartlySeen, double Invented);

public sealed record CliffHeader(int Version, string PayloadSha256, string Site, GridHeader Grid, string TerrainSha256, int CellCount, int VertexCount, int TriangleCount,
    PhotoHeader Photo, CameraHeader Camera, ModelHeader? DepthModel, string Reading, SharesHeader Shares, string MadeOn, string Note);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false, MaxDepth = 6)]
[JsonSerializable(typeof(CliffHeader))]
sealed partial class CliffJson : JsonSerializerContext;

public sealed record CliffFile(CliffHeader Header, CliffMesh Mesh)
{
    public const string Extension = ".fscliff";
    public const string StandardNote = "Shape read from a photo: a guess, for the drawing only. Top, foot and height come from the terrain.";
    const int MaxHeader = 256 * 1024, MaxVertices = 4_000_000, MaxTriangles = 8_000_000;
    static ReadOnlySpan<byte> Magic => "FSCLIFF1"u8;

    static int Padded(int n) => (n + 3) & ~3;

    static byte[] Payload(CliffMesh m)
    {
        using var s = new MemoryStream();
        void Put(ReadOnlySpan<byte> b) { s.Write(b); for (int i = b.Length; i < Padded(b.Length); i++) s.WriteByte(0); }
        Put(MemoryMarshal.AsBytes(m.Cells.AsSpan()));
        Put(MemoryMarshal.AsBytes(m.Positions.AsSpan()));
        Put(MemoryMarshal.AsBytes(m.Sure.AsSpan()));
        Put(MemoryMarshal.AsBytes(m.Kind.AsSpan()));
        Put(m.RimWeight);
        Put(MemoryMarshal.AsBytes(m.Triangles.AsSpan()));
        return s.ToArray();
    }

    public static CliffFile Create(SiteTerrain t, CliffMesh mesh, PhotoHeader photo, CameraHeader camera, ModelHeader? model, string reading, DateOnly madeOn)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException();
        var g = t.Grid;
        double all = Math.Max(1, mesh.Sure.Count(s => s != Confidence.Terrain));
        double Share(Confidence c) => Math.Round(mesh.Sure.Count(s => s == c) / all, 4);
        return new(new(1, Convert.ToHexStringLower(SHA256.HashData(Payload(mesh))), t.Site, new(g.Nx, g.Ny, g.CellSize, g.X0, g.Y0, g.Origin.Lat, g.Origin.Lon), t.CornerSha256(mesh.Cells),
            mesh.Cells.Length, mesh.VertexCount, mesh.TriangleCount, photo, camera, model, reading, new(Share(Confidence.Seen), Share(Confidence.PartlySeen), Share(Confidence.Invented)),
            madeOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StandardNote), mesh);
    }

    public byte[] ToBytes()
    {
        byte[] head = JsonSerializer.SerializeToUtf8Bytes(Header, CliffJson.Default.CliffHeader), body = Payload(Mesh);
        var o = new byte[12 + Padded(head.Length) + body.Length];
        Magic.CopyTo(o);
        BinaryPrimitives.WriteInt32LittleEndian(o.AsSpan(8), head.Length);
        head.CopyTo(o, 12);
        body.CopyTo(o, 12 + Padded(head.Length));
        return o;
    }

    static CliffException Bad(string why) => new($"The cliff file was refused: {why}.");

    /// <summary>Reads and checks a file. With <paramref name="terrain"/>, it must also belong to that terrain.</summary>
    public static CliffFile Read(byte[] file, SiteTerrain? terrain = null)
    {
        if (file.Length < 16 || !file.AsSpan(0, 8).SequenceEqual(Magic)) throw Bad("it is not a cliff file of version 1");
        int n = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(8));
        if (n < 2 || n > MaxHeader || 12 + Padded(n) > file.Length) throw Bad("the length of its header is wrong");
        CliffHeader h;
        try { h = JsonSerializer.Deserialize(file.AsSpan(12, n), CliffJson.Default.CliffHeader) ?? throw Bad("its header is empty"); }
        catch (JsonException) { throw Bad("its header has a missing, unknown or wrong field"); }
        CheckHeader(h);

        long size = 4L * h.CellCount + 12L * h.VertexCount + 3L * Padded(h.VertexCount) + 12L * h.TriangleCount;
        int at = 12 + Padded(n);
        if (file.Length - at != size) throw Bad("its size does not fit its header");
        if (Convert.ToHexStringLower(SHA256.HashData(file.AsSpan(at))) != h.PayloadSha256) throw Bad("its content was changed or damaged");
        ReadOnlySpan<byte> Take(int bytes) { var s = file.AsSpan(at, bytes); at += Padded(bytes); return s; }
        var mesh = new CliffMesh(
            MemoryMarshal.Cast<byte, uint>(Take(4 * h.CellCount)).ToArray(), MemoryMarshal.Cast<byte, float>(Take(12 * h.VertexCount)).ToArray(),
            MemoryMarshal.Cast<byte, Confidence>(Take(h.VertexCount)).ToArray(), MemoryMarshal.Cast<byte, SurfaceKind>(Take(h.VertexCount)).ToArray(), Take(h.VertexCount).ToArray(),
            MemoryMarshal.Cast<byte, uint>(Take(12 * h.TriangleCount)).ToArray());
        CheckMesh(h, mesh);
        if (terrain is not null) CheckTerrain(h, mesh, terrain);
        return new(h, mesh);
    }

    static void CheckHeader(CliffHeader h)
    {
        static bool Hash(string s) => s.Length == 64 && s.All(char.IsAsciiHexDigitLower);
        static bool In(double v, double lo, double hi) => double.IsFinite(v) && v >= lo && v <= hi;
        static bool Words(string s, int most) => s.Length > 0 && s.Length <= most && !s.Any(char.IsControl);
        static bool Day(string s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        if (h.Version != 1) throw Bad("its version is not known");
        var g = h.Grid;
        if (g.Nx is < 8 or > 10000 || g.Ny is < 8 or > 10000 || !In(g.CellSize, 1, 100) || !In(g.X0, -1e6, 1e6) || !In(g.Y0, -1e6, 1e6) || !In(g.OriginLat, -90, 90) || !In(g.OriginLon, -180, 180)) throw Bad("its grid makes no sense");
        if (h.CellCount is < 1 or > CliffSurface.MaxCells || h.VertexCount is < 3 or > MaxVertices || h.TriangleCount is < 1 or > MaxTriangles) throw Bad("its counts are out of range");
        if (!Hash(h.PayloadSha256) || !Hash(h.TerrainSha256) || !Hash(h.Photo.Sha256) || h.DepthModel is { } m && (!Hash(m.Sha256) || !Words(m.Id, 100) || !Words(m.Revision, 100))) throw Bad("a hash or a name is wrong");
        if (!Words(h.Site, 100) || !Words(h.Photo.Source, 300) || !Words(h.Photo.Licence, 300) || !Words(h.Reading, 100) || !Words(h.Note, 500)) throw Bad("a text is empty, too long or has forbidden characters");
        if (!Day(h.MadeOn) || h.Photo.TakenOn != "unknown" && !Day(h.Photo.TakenOn)) throw Bad("a date is wrong");
        var c = h.Camera;
        if (!In(c.X, -1e6, 1e6) || !In(c.Y, -1e6, 1e6) || !In(c.Z, -500, 12000) || !In(c.YawDeg, 0, 360) || !In(c.PitchDeg, -90, 90) || !In(c.RollDeg, -180, 180) || !In(c.FocalPx, 10, 1e6)
            || c.Width is < 1 or > 100000 || c.Height is < 1 or > 100000 || c.SkylineRmsPx is { } a && !In(a, 0, 1e6) || c.PointsRmsPx is { } b && !In(b, 0, 1e6)) throw Bad("its camera makes no sense");
        var s = h.Shares;
        if (!In(s.Seen, 0, 1) || !In(s.PartlySeen, 0, 1) || !In(s.Invented, 0, 1) || s.Seen + s.PartlySeen + s.Invented > 1.001) throw Bad("its shares make no sense");
    }

    static void CheckMesh(CliffHeader h, CliffMesh m)
    {
        var g = h.Grid;
        var cut = new HashSet<uint>();
        double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
        for (int c = 0; c < m.Cells.Length; c++)
        {
            uint k = m.Cells[c];
            if (c > 0 && k <= m.Cells[c - 1]) throw Bad("its squares are not in order");
            int i = (int)(k % (uint)g.Nx);
            long j = k / (uint)g.Nx;
            if (i >= g.Nx - 1 || j >= g.Ny - 1) throw Bad("a square is outside the terrain");
            cut.Add(k);
            x0 = Math.Min(x0, g.X0 + i * g.CellSize); x1 = Math.Max(x1, g.X0 + (i + 1) * g.CellSize); y0 = Math.Min(y0, g.Y0 + j * g.CellSize); y1 = Math.Max(y1, g.Y0 + (j + 1) * g.CellSize);
        }
        const double most = CliffSurface.MaxShiftM + 0.1;
        for (int v = 0; v < m.VertexCount; v++)
        {
            float x = m.Positions[v * 3], y = m.Positions[v * 3 + 1], z = m.Positions[v * 3 + 2];
            if (!(x >= x0 - most && x <= x1 + most && y >= y0 - most && y <= y1 + most && z >= -500 && z <= 9000)) throw Bad("a point is far outside its cliff");
            if (m.Sure[v] > Confidence.Invented || m.Kind[v] > SurfaceKind.Water) throw Bad("a class is not known");
        }
        foreach (uint i in m.Triangles) if (i >= m.VertexCount) throw Bad("a triangle names a point that does not exist");
    }

    static void CheckTerrain(CliffHeader h, CliffMesh m, SiteTerrain t)
    {
        var a = h.Grid; var g = t.Grid;
        if (h.Site != t.Site || a.Nx != g.Nx || a.Ny != g.Ny || a.CellSize != g.CellSize || a.X0 != g.X0 || a.Y0 != g.Y0 || a.OriginLat != g.Origin.Lat || a.OriginLon != g.Origin.Lon) throw Bad("it belongs to another site or area");
        if (t.CornerSha256(m.Cells) != h.TerrainSha256) throw Bad("the terrain is not the one it was made for");
    }
}
