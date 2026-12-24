// Pictures for a person to judge a result: the photo with the two skylines, and the surface as plain clay, from the camera and from the side.
namespace Fs.Cliffs;

public static class Preview
{
    public static Picture PhotoWithLines(Picture photo, Skyline sky, IReadOnlyList<(double U, double V)> horizon, IReadOnlyList<MarkedPoint> points, PhotoReading? reading = null)
    {
        var p = new Picture(photo.Width, photo.Height, (byte[])photo.Rgb.Clone());
        for (int u = 0; u < p.Width; u++) if (double.IsFinite(sky.Row[u])) p.Dot(u, sky.Row[u], 1, (255, 40, 40));
        for (int i = 1; i < horizon.Count; i++) p.Line(horizon[i - 1].U, horizon[i - 1].V, horizon[i].U, horizon[i].V, 0, (30, 90, 255));
        foreach (var m in points) p.Dot(m.U, m.V, 4, (255, 255, 0));
        if (reading is null) return p;
        void Draw((double U, double V)[] l, (byte, byte, byte) c, bool closed)
        {
            for (int i = closed ? 0 : 1; i < l.Length; i++) { var (a, b) = (l[(i + l.Length - 1) % l.Length], l[i]); p.Line(a.U * p.Width, a.V * p.Height, b.U * p.Width, b.V * p.Height, 0, c); }
        }
        foreach (var r in reading.Regions) Draw(r.Outline, r.Kind switch { RegionKind.Rock => (255, 140, 0), RegionKind.Plants => (0, 220, 0), RegionKind.Water => (0, 220, 255), RegionKind.Sky => (200, 200, 255), _ => (160, 160, 160) }, true);
        foreach (var l in reading.Ledges) Draw(l.Points, (255, 255, 0), false);
        foreach (var l in reading.Overhangs) Draw(l.Points, (255, 0, 255), false);
        foreach (var l in reading.Cracks) Draw(l.Points, (0, 0, 0), false);
        return p;
    }

    /// <summary>The ground as clay, lit from the upper left of the viewer; with a surface, its squares are cut out and it is drawn in their place.</summary>
    public static Picture Clay(SiteTerrain t, CliffMesh? mesh, Camera c, bool showConfidence = false)
    {
        var b = new DepthBuffer(c.Width, c.Height);
        HashSet<int> cut = mesh is null ? [] : [.. mesh.Cells.Select(k => (int)k)];
        b.AddTerrain(c, t, PoseSolver.NearM, cut.Contains);
        int first = t.Grid.Nx * t.Grid.Ny;
        if (mesh is not null)
            for (int k = 0; k < mesh.TriangleCount; k++)
                b.Add(c, c.Sighted(mesh.At(mesh.Triangles[k * 3])), c.Sighted(mesh.At(mesh.Triangles[k * 3 + 1])), c.Sighted(mesh.At(mesh.Triangles[k * 3 + 2])), first + k);
        Vec3 light = (c.Right * -0.55 + c.Down * -0.6 + c.Forward * -0.6).Unit();
        var p = new Picture(c.Width, c.Height);
        var g = t.Grid;
        for (int k = 0; k < b.Id.Length; k++)
        {
            (double R, double G, double B) colour = (170, 200, 235);
            if (b.Id[k] >= 0)
            {
                Vec3 normal;
                colour = (205, 205, 190);
                if (b.Id[k] < first)
                {
                    int i = b.Id[k] % g.Nx, j = b.Id[k] / g.Nx;
                    var (gx, gy) = t.Gradient(g.X(i) + g.CellSize / 2, g.Y(j) + g.CellSize / 2);
                    normal = new Vec3(-gx, -gy, 1).Unit();
                }
                else
                {
                    int f = b.Id[k] - first;
                    uint v = mesh!.Triangles[f * 3];
                    Vec3 a = mesh.At(v);
                    normal = (mesh.At(mesh.Triangles[f * 3 + 1]) - a).Cross(mesh.At(mesh.Triangles[f * 3 + 2]) - a).Unit();
                    if (showConfidence) colour = mesh.Sure[v] switch { Confidence.Seen => (90, 200, 90), Confidence.PartlySeen => (240, 200, 60), Confidence.Invented => (230, 90, 70), _ => colour };
                }
                double s = 0.25 + 0.75 * Math.Max(0, normal.Dot(light));
                colour = (colour.R * s, colour.G * s, colour.B * s);
            }
            p.Rgb[k * 3] = (byte)colour.R; p.Rgb[k * 3 + 1] = (byte)colour.G; p.Rgb[k * 3 + 2] = (byte)colour.B;
        }
        return p;
    }

    /// <summary>A viewer that has walked round the middle of the surface by an angle, at the same distance and 60 m higher.</summary>
    public static Camera Aside(Camera c, CliffMesh mesh, double degrees)
    {
        Vec3 sum = default; int n = 0;
        for (uint v = 0; v < mesh.VertexCount; v++) if (mesh.Sure[v] == Confidence.Seen) { sum += mesh.At(v); n++; }
        if (n == 0) for (uint v = 0; v < mesh.VertexCount; v++) { sum += mesh.At(v); n++; }
        Vec3 middle = sum * (1.0 / n), d = c.Position - middle;
        double a = degrees * Math.PI / 180, x = d.X * Math.Cos(a) - d.Y * Math.Sin(a), y = d.X * Math.Sin(a) + d.Y * Math.Cos(a);
        return Camera.LookAt(middle + new Vec3(x, y, d.Z + 60), middle, c.FocalPx, c.Width, c.Height);
    }
}
