// The cliff tool on the command line. `fs-cliffs help` prints how to use it.
using System.Globalization;
using Fs.Cliffs;

const string Help = """
    fs-cliffs make  --photo FILE --site FOLDER --out FILE.fscliff  [--eye LAT,LON] [--look-at LAT,LON] [options]
        Makes the cliff surface of a site from one photo, and a preview picture beside it (FILE.png).
        --eye, --look-at    where the photo was taken and what its middle shows; not needed when the photo itself says so
        --eye-error M       how far off --eye may be (30)            --field DEG   width of the view, if known
        --mark U,V,LAT,LON  a point in the photo (pixels) and on the map; may be given several times
        --source TEXT  --licence TEXT  --taken YYYY-MM-DD            credit, kept in the result
        --model ID          depth-anything-v2-small (default) or another of `models`; --model none: no depth network
        --models FOLDER     where the depth networks are kept        --accept-download   fetch the network if it is missing
        --reading FILE      an answer made before with `read`        --claude            ask Claude (asks you first)
        --yes-send          the answer to "may this photo be sent?" is yes, for this photo and this run only
        --accept-unsure     go on when the camera is not sure
    fs-cliffs read  --photo FILE --out FILE.json [--claude-program FILE] [--claude-model NAME] [--yes-send]
        Only asks Claude about the photo and keeps its answer.
    fs-cliffs check FILE.fscliff [--site FOLDER]     checks a result file and prints its header
    fs-cliffs models                                 lists the depth networks
    """;

var many = new List<string>();
var opt = new Dictionary<string, string>();
string[] flags = ["--accept-download", "--claude", "--yes-send", "--accept-unsure"];
var free = new List<string>();
for (int i = 1; i < args.Length; i++)
{
    if (!args[i].StartsWith("--", StringComparison.Ordinal)) free.Add(args[i]);
    else if (flags.Contains(args[i])) opt[args[i]] = "";
    else if (i + 1 >= args.Length) return Fail($"{args[i]} needs a value.");
    else if (args[i] == "--mark") many.Add(args[++i]);
    else { opt[args[i]] = args[i + 1]; i++; }
}
string? Get(string name) => opt.GetValueOrDefault(name);
string Need(string name) => Get(name) ?? throw new CliffException($"{name} is missing. See `fs-cliffs help`.");
static double[] Numbers(string s, int n)
{
    var v = s.Split(',').Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : double.NaN).ToArray();
    return v.Length == n && v.All(double.IsFinite) ? v : throw new CliffException($"\"{s}\" should be {n} numbers with commas.");
}
static int Fail(string why) { Console.Error.WriteLine(why); return 1; }
Task<bool> Ask(string question, string yes)
{
    Console.WriteLine(question);
    if (opt.ContainsKey(yes)) { Console.WriteLine($"  yes ({yes})"); return Task.FromResult(true); }
    Console.Write("  Type yes to go on: ");
    return Task.FromResult(Console.ReadLine()?.Trim() == "yes");
}
IPhotoReader Claude() => new ClaudeReader(new(Get("--claude-program") ?? ClaudeOptions.FindProgram() ?? "", Get("--claude-model") ?? "opus"));
Task<bool> MaySend(SendQuestion s) => Ask($"The photo ({s.Width} x {s.Height}, {s.Bytes / 1024} KB, without its metadata) will be sent to: {s.Destination}.", "--yes-send");

try
{
    switch (args.Length == 0 ? "help" : args[0])
    {
        case "help" or "--help": Console.WriteLine(Help); return 0;
        case "models":
            foreach (var m in DepthModel.All) Console.WriteLine($"{m.Id}  {m.TotalBytes / 1e6:0} MB  {m.Licence}  {m.LicenceSource}");
            return 0;
        case "check":
            if (free.Count != 1) return Fail("Name one file.");
            var f = CliffFile.Read(File.ReadAllBytes(free[0]), Get("--site") is { } s ? SiteTerrain.Load(s) : null);
            Console.WriteLine($"right: {f.Header}");
            return 0;
        case "read":
            {
                byte[] raw = File.ReadAllBytes(Need("--photo"));
                var p = Picture.Decode(raw, Exif.Read(raw).Orientation).LimitedTo(CliffMaker.SendSide);
                var claude = (ClaudeReader)Claude();
                byte[] png = p.ToPng();
                if (!await MaySend(new(claude.Destination, p.Width, p.Height, png.Length))) return Fail("Not sent.");
                await File.WriteAllTextAsync(Need("--out"), await claude.ReadTextAsync(png, default));
                return 0;
            }
        case "make": return await Make();
        case "dev-fit": //TEMP
            {
                var t = SiteTerrain.Load(Need("--site"));
                var photo = Picture.Decode(File.ReadAllBytes(Need("--photo")));
                var n = Numbers(Need("--cam"), 7);
                var c = new Camera(new(n[0], n[1], n[2]), n[3], n[4], n[5], photo.Width / 2.0 / Math.Tan(n[6] * Math.PI / 360), photo.Width, photo.Height);
                var b = new DepthBuffer(photo.Width, photo.Height); b.AddTerrain(c, t, 60);
                var find = new CliffFinder(t);
                var tiles = new List<Picture>();
                Picture Show(Func<int, double> f) { var p = new Picture(photo.Width, photo.Height); for (int k = 0; k < b.Id.Length; k++) { double v = f(k); if (!double.IsFinite(v)) continue; double r = Math.Clamp(v, -1, 1); (p.Rgb[k * 3], p.Rgb[k * 3 + 1], p.Rgb[k * 3 + 2]) = r < 0 ? ((byte)(255 * (1 + r)), (byte)(255 * (1 + r)), (byte)255) : ((byte)255, (byte)(255 * (1 - r)), (byte)(255 * (1 - r))); } return p; }
                foreach (var m in (DepthModel[])[DepthModel.V2Small, DepthModel.V3Base])
                {
                    using var net = new OnnxDepthNetwork(m, new ModelStore(Need("--models")).Find(m)!);
                    var near = net.Estimate(photo).ResizedTo(photo.Width, photo.Height);
                    var sky = Skyline.Find(photo); var use = new bool[b.Id.Length];
                    for (int k = 0; k < use.Length; k++) use[k] = !(k / photo.Width < sky.Row[k % photo.Width] + 2);
                    var fitted = DepthFit.Make(near, b, use);
                    var e = Enumerable.Range(0, b.Id.Length).Where(k => use[k] && b.Id[k] >= 0 && find.Label[b.Id[k]] > 0 && b.Depth[k] < 1500).Select(k => Math.Abs(fitted.Distance[k] / b.Depth[k] - 1)).Order().ToArray();
                    Console.WriteLine($"{m.Id}: correlation {fitted.Correlation:0.000}, median {fitted.MedianError:P1}; cliffs {e[e.Length / 2]:P1}, 90% {e[e.Length * 9 / 10]:P1}");
                    tiles.Add(Show(k => b.Id[k] < 0 ? double.NaN : (fitted.Distance[k] / b.Depth[k] - 1) * 3));
                }
                File.WriteAllBytes(Need("--out"), Picture.Sheet(2, [.. tiles]).ToPng());
                return 0;
            }
        default: return Fail("Unknown command. See `fs-cliffs help`.");
    }
}
catch (CliffException e) { return Fail(e.Message); }
catch (IOException e) { return Fail(e.Message); }

async Task<int> Make()
{
    var terrain = SiteTerrain.Load(Need("--site"));
    var frame = new LocalFrame(terrain.Grid.Origin);
    static GeoPoint? Geo(string? t) => t is null ? null : Numbers(t, 2) is var n ? new(n[0], n[1]) : null;
    var points = many.Select(t => { var n = Numbers(t, 4); var (x, y) = frame.ToLocal(new(n[2], n[3])); return new MarkedPoint(n[0], n[1], x, y); }).ToList();
    double? Num(string name) => Get(name) is { } t ? Numbers(t, 1)[0] : null;
    string id = Get("--model") ?? DepthModel.Default.Id;
    OnnxDepthNetwork? network = null;
    if (id != "none")
    {
        var model = DepthModel.All.FirstOrDefault(m => m.Id == id) ?? throw new CliffException("This depth network is not known. See `fs-cliffs models`.");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        string? path = await new ModelStore(Get("--models") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FireSim", "networks"), http)
            .GetAsync(model, d => Ask($"The depth network {d.ModelId} ({d.Bytes / 1e6:0} MB, licence {d.Licence}) will be fetched from {d.Host}.", "--accept-download"));
        if (path is null) Console.WriteLine("Without the depth network."); else network = new OnnxDepthNetwork(model, path);
    }
    using (network)
    {
        IPhotoReader? reader = Get("--reading") is { } file ? new KeptReader(file) : opt.ContainsKey("--claude") ? Claude() : null;
        var maker = new CliffMaker(network, reader, reader is KeptReader ? _ => Task.FromResult(true) : MaySend);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var r = await maker.MakeAsync(new(terrain, await File.ReadAllBytesAsync(Need("--photo")), Geo(Get("--eye")), Geo(Get("--look-at")), points, Num("--field"), Num("--eye-error") ?? 30,
            Source: Get("--source") ?? "unknown", Licence: Get("--licence") ?? "unknown", TakenOn: Get("--taken") is { } day ? DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null)
        { AcceptUnsureCamera = opt.ContainsKey("--accept-unsure") }, DateOnly.FromDateTime(DateTime.Now), new Steps(clock));
        string o = Need("--out");
        await File.WriteAllBytesAsync(o, r.File.ToBytes());
        var c = r.Pose.Camera;
        var m = r.File.Mesh;
        Console.WriteLine($"camera: x {c.Position.X:0} y {c.Position.Y:0} z {c.Position.Z:0}, direction {c.YawDeg:0.0}, tilt {c.PitchDeg:0.0}, roll {c.RollDeg:0.0}, field {c.HorizontalFieldDeg:0.0} degrees; skyline {r.Pose.SkylineRmsPx:0.0} px, points {r.Pose.PointsRmsPx:0.0} px, sure {r.Pose.Sure}");
        if (r.Fit is { } fit) Console.WriteLine($"relief: correlation {fit.Correlation:0.000}, median error {fit.MedianError:P1}");
        Console.WriteLine($"surface: {m.Cells.Length} squares, {m.VertexCount} points, {m.TriangleCount} triangles; seen {r.File.Header.Shares.Seen:P0}, partly {r.File.Header.Shares.PartlySeen:P0}, invented {r.File.Header.Shares.Invented:P0}; {clock.Elapsed.TotalSeconds:0} s");
        foreach (string n in r.Notes) Console.WriteLine("note: " + n);
        var side = Preview.Aside(c, m, 30);
        var sheet = Picture.Sheet(2,
            Preview.PhotoWithLines(r.Photo, r.Sky, PoseSolver.HorizonLine(terrain, c), r.Points, r.Reading), Preview.Clay(terrain, null, c),
            Preview.Clay(terrain, m, c), Preview.Clay(terrain, m, c, true),
            Preview.Clay(terrain, null, side), Preview.Clay(terrain, m, side));
        await File.WriteAllBytesAsync(Path.ChangeExtension(o, ".png"), sheet.ToPng());
    }
    return 0;
}

sealed class Steps(System.Diagnostics.Stopwatch clock) : IProgress<string>
{
    public void Report(string value) => Console.WriteLine($"[{clock.Elapsed.TotalSeconds,5:0.0} s] {value}");
}

sealed class KeptReader(string file) : IPhotoReader
{
    public string Name => "claude (kept answer)";
    public string Destination => "nowhere: the answer is in a file";
    public async Task<PhotoReading> ReadAsync(byte[] png, CancellationToken stop) => PhotoReading.Parse(await File.ReadAllTextAsync(file, stop), Name);
}
