// What the scenario tests share (src/scenario/testing.ts): the recorded service responses of tests/fixtures/live and a network
// that answers from them.
using Fs.Solver.Core;
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;

namespace Fs.Scenario.Tests.Scenario;

internal static class ScenarioKit
{
    public static readonly LatLon Katoomba = new() { Lat = -33.715, Lon = 150.285 };

    /// <summary>2026-09-27 12:00 AEST, the fixtures' fetch day.</summary>
    public const double KatoombaNow = 1790474400000;

    public static double Utc(int y, int month, int d, int h = 0, int min = 0) => new DateTimeOffset(y, month, d, h, min, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    public static string FixtureText(string name) => File.ReadAllText(Path.Combine(Kit.RepoRoot, "tests", "fixtures", "live", name));

    public static JsonElement Fixture(string name)
    {
        using JsonDocument doc = JsonDocument.Parse(FixtureText(name));
        return doc.RootElement.Clone();
    }

    /// <summary>A route answers a URL that holds every one of its texts.</summary>
    public sealed record Route(string[] Match, string Body, int Status = 200);

    public static Route Of(string fixture, params string[] match) => new(match, FixtureText(fixture));

    public static Route[] KatoombaNowRoutes() =>
    [
        Of("openmeteo-forecast-katoomba.json", "api.open-meteo.com/v1/forecast", "models=best_match"),
        Of("openmeteo-archive-katoomba-365d.json", "archive-api.open-meteo.com/v1/archive", "daily=", "end_date=2026-09-26"),
    ];

    /// <summary>The network and the stored copies of one test; dispose to put the defaults back.</summary>
    public sealed class Network : IDisposable
    {
        public FakeHandler Handler { get; }
        public IKV Kv { get; } = Data.Cache.CreateMemoryKV();
        public IEnumerable<string> Calls => Handler.Calls.Select(c => c.Url);

        public Network(params Route[] routes)
        {
            Handler = new FakeHandler((call, _, _) =>
            {
                Route? r = routes.FirstOrDefault(x => x.Match.All(m => call.Url.Contains(m, StringComparison.Ordinal)));
                return r != null
                    ? Task.FromResult(Reply.Response(System.Text.Encoding.UTF8.GetBytes(r.Body), r.Status))
                    : Task.FromException<HttpResponseMessage>(new HttpRequestException($"no route for {call.Url}"));
            });
            Data.Cache.SetDefaultCache(Kv);
            Http.SetHttpConfig(c =>
            {
                c.Handler = Handler;
                c.Platform = HttpPlatform.Native;
                c.RetryDelayMs = 1;
            });
        }

        public void Dispose()
        {
            Http.ResetHttpConfig();
            Data.Cache.SetDefaultCache(null);
        }
    }
}
