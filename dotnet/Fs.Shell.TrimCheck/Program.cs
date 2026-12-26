// Run as a trimmed program: build Katoomba from public/, burn ten minutes, write and read the scenario, a picture,
// a preference and a cache entry. Argument: the folder public/. Exit code 0 only when everything came back the same.
using Fs.App;
using Fs.App.Contracts;
using Fs.Scenario.Data;
using Fs.Solver;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

Assets.SetNodePublicDir(args[0]);
var options = SimOptions.Default();
options.Tier = TierRequest.Fast;
var scenario = await new ScenarioBuilder().BuildScenario(new ScenarioRequest
{
    Name = "Katoomba", Centre = new LatLon { Lat = -33.715, Lon = 150.285 }, Extent = 3000, DemoSiteId = "katoomba",
    Weather = new WeatherMode.Preset("hot-nw-sw-change", new DateTimeOffset(2025, 12, 20, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds()),
    Duration = 3600, Online = false, Options = options,
}, _ => { });

using var engine = new LocalEngine();
var done = new TaskCompletionSource<SimSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
engine.OnError(e => done.TrySetException(new InvalidOperationException(e)));
engine.OnSnapshot(s =>
{
    if (s.Time >= 600) done.TrySetResult(s);
});
await engine.Init(scenario);
engine.Ignite(new Ignition { Id = "a", Kind = IgnitionKind.Point, Points = [(-500, 300)], Time = 0, Radius = 60, Origin = IgnitionOrigin.Observed });
engine.Run(600);
var picture = await done.Task.WaitAsync(TimeSpan.FromMinutes(3));

var failed = 0;
void Check(string what, bool ok, string detail)
{
    Console.WriteLine($"{(ok ? "same" : "DIFFERENT")}  {what}  {detail}");
    if (!ok) failed++;
}

void RoundTrip<T>(string what, T value) where T : class
{
    var first = Codec.EncodeValue(value);
    var back = Codec.Bind<T>(Codec.DecodeValue(first));
    var second = Codec.EncodeValue(back);
    Check(what, first.AsSpan().SequenceEqual(second), $"{first.Length} bytes");
}

RoundTrip("scenario", scenario);
RoundTrip("picture", picture);
Check("fire", picture.Stats.BurntAreaHa > 1.2, $"{picture.Stats.BurntAreaHa:F2} ha");
var frame = new FrameEncoder().Encode(new { scenario, photo = true, demoSiteId = "katoomba" });
Check("frame to the map", Codec.DecodeValue(frame) is System.Collections.IDictionary d && d.Count == 3, $"{frame.Length} bytes");

var prefs = new Prefs(new MemoryPreferenceStore());
prefs.SetPref("settings", new Settings { Theme = ThemeSetting.Dark, HighContrast = true });
var kept = prefs.GetPref("settings", new Settings());
Check("preference", kept is { Theme: ThemeSetting.Dark, HighContrast: true }, kept.Theme.ToString());

var folder = Directory.CreateTempSubdirectory("fs-trim-").FullName;
Cache.SetCacheFolder(folder);
var kv = Cache.OpenCache();
await kv.Put("check", new CacheRecord<float[]> { T = 1, Url = "u", V = [1.5f, -2f], N = 8 });
var record = await kv.Get<CacheRecord<float[]>>("check");
Check("cache entry", record is { Url: "u", V: [1.5f, -2f], N: 8 }, "");

return failed == 0 ? 0 : 1;
