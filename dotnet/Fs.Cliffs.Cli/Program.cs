using Fs.Cliffs;
// exploration commands; replaced by the final tool
string Arg(string n, string d = "") { int i = Array.IndexOf(args, n); return i < 0 ? d : args[i + 1]; }
double Num(string n, double d) => Arg(n) is { Length: > 0 } s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : d;
var photo = Picture.Decode(File.ReadAllBytes(Arg("--photo")));
string outDir = Arg("--out", ".");
switch (args[0])
{
    case "depth":
        foreach (var m in DepthModel.All)
        {
            var t = System.Diagnostics.Stopwatch.StartNew();
            string dir = Arg("--models");
            string path = m.Id switch { "depth-anything-v2-small" => dir + "/v2s.onnx", "depth-anything-v3-small" => dir + "/da3s/model.onnx", "depth-anything-v3-base" => dir + "/da3b/model.onnx", _ => dir + "/mono_fp16.onnx" };
            using var net = new OnnxDepthNetwork(m, path, 6);
            Console.WriteLine(net.Describe());
            double load = t.Elapsed.TotalSeconds;
            var n = net.Estimate(photo).ResizedTo(photo.Width, photo.Height);
            float lo = n.Values.Min(), hi = n.Values.Max();
            Console.WriteLine($"{m.Id}: load {load:0.0} s, run {t.Elapsed.TotalSeconds - load:0.0} s, {lo} .. {hi}, memory {Environment.WorkingSet >> 20} MB");
            var p = new Picture(photo.Width, photo.Height);
            for (int k = 0; k < n.Values.Length; k++) { byte v = (byte)(255 * (n.Values[k] - lo) / (hi - lo)); p.Rgb[k * 3] = p.Rgb[k * 3 + 1] = p.Rgb[k * 3 + 2] = v; }
            File.WriteAllBytes($"{outDir}/depth-{m.Id}.png", p.ToPng());
        }
        break;
    case "pose":
        var terrain = SiteTerrain.Load(Arg("--site"));
        var frame = new LocalFrame(terrain.Grid.Origin);
        var (x, y) = frame.ToLocal(new(Num("--lat", 0), Num("--lon", 0)));
        x += Num("--dx", 0); y += Num("--dy", 0);
        var sky = Skyline.Find(photo);
        var start = new PoseStart(new(x, y, terrain.Height(x, y) + 2), Num("--yaw", 0), 0, Num("--focal", 1033) * photo.Width / 1200, Num("--err", 30), false, Num("--search", 180));
        var r = PoseSolver.Solve(terrain, sky, [], start, photo.Width, photo.Height);
        Console.WriteLine($"start {start.Eye}\n{r}");
        for (int u = 0; u < photo.Width; u++) if (double.IsFinite(sky.Row[u])) photo.Dot(u, sky.Row[u], 1, (255, 0, 0));
        var line = PoseSolver.HorizonLine(terrain, r.Camera);
        for (int i = 1; i < line.Count; i++) photo.Line(line[i - 1].U, line[i - 1].V, line[i].U, line[i].V, 1, (0, 80, 255));
        File.WriteAllBytes($"{outDir}/pose.png", photo.ToPng());
        var b = new DepthBuffer(photo.Width, photo.Height);
        b.AddTerrain(r.Camera, terrain, PoseSolver.NearM);
        var q = new Picture(photo.Width, photo.Height);
        for (int k = 0; k < b.Id.Length; k++)
        {
            if (b.Id[k] < 0) { q.Rgb[k * 3] = 150; q.Rgb[k * 3 + 1] = 190; q.Rgb[k * 3 + 2] = 255; continue; }
            int i = b.Id[k] % terrain.Grid.Nx, j = b.Id[k] / terrain.Grid.Nx;
            var (gx, gy) = terrain.Gradient(terrain.Grid.X(i) + 5, terrain.Grid.Y(j) + 5);
            double s = Math.Clamp((0.6 * (gx * r.Camera.Forward.X + gy * r.Camera.Forward.Y) + 0.4 * (gx * r.Camera.Right.X + gy * r.Camera.Right.Y) + 0.5) / Math.Sqrt(1 + gx * gx + gy * gy), 0.05, 1), steep = Math.Atan(Math.Sqrt(gx * gx + gy * gy)) > 0.9 ? 1 : 0.6;
            q.Rgb[k * 3] = (byte)(230 * s); q.Rgb[k * 3 + 1] = (byte)(230 * s * (steep == 1 ? 0.7 : 1)); q.Rgb[k * 3 + 2] = (byte)(200 * s * (steep == 1 ? 0.4 : 0.8));
        }
        File.WriteAllBytes($"{outDir}/terrain.png", q.ToPng());
        break;
}
