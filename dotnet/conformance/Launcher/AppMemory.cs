// What a simulation costs in memory inside the application, without a host: the engine (LocalEngine), the history (SimSession)
// and the picture that is encoded for the map at each new time shown. conformance/app.mjs makes the scenario. There is no page
// here: its own memory is not counted. Linux only (/proc).
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Fs.App;
using Fs.App.Contracts;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

static class AppMemory
{
    /// <summary>The thread of the screens.</summary>
    private sealed class Screens : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback, object?)> _queue = [];

        public Screens() => new Thread(() =>
        {
            SetSynchronizationContext(this);
            foreach (var (call, state) in _queue.GetConsumingEnumerable()) call(state);
        }) { IsBackground = true, Name = "screens" }.Start();

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public Task<T> Run<T>(Func<Task<T>> work)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(async _ =>
            {
                try
                {
                    done.SetResult(await work());
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }
            }, null);
            return done.Task;
        }
    }

    /// <summary>As SessionView: one picture at a time, the newest. With a web view the bytes also go as text in one message (its IpcCommon).</summary>
    private sealed class View(IFrameEncoder frames, Func<byte[], int>? send) : ISessionView
    {
        private SimSnapshot? _latest;
        private bool _sending;
        public int Shown;
        public long Bytes;

        public void Update(SimSnapshot snapshot)
        {
            _latest = snapshot;
            if (!_sending) _ = Pump();
        }

        private async Task Pump()
        {
            _sending = true;
            while (_latest is { } next)
            {
                _latest = null;
                var frame = frames.Encode(next);
                Shown++;
                Bytes = frame.Length;
                send?.Invoke(frame);
                await Task.Delay(5);
            }
            _sending = false;
        }

        public void SetInsights(IReadOnlyList<Insight> insights) => frames.Encode(new { insights });
        public void SetIgnitions(IReadOnlyList<Ignition> ignitions, IReadOnlyList<SpotFire> spots) => frames.Encode(new { ignitions, spots });
    }

    /// <summary>The message in which a web view of the Windows program or of Android gets the bytes: the real code of the package, given by path.</summary>
    private static Func<byte[], int> WebViewMessage(string dll)
    {
        var assembly = Assembly.LoadFrom(dll);
        var ipc = assembly.GetType("Microsoft.AspNetCore.Components.WebView.IpcCommon", true)!;
        var type = ipc.GetNestedType("OutgoingMessageType", BindingFlags.NonPublic | BindingFlags.Public)!;
        var serialize = ipc.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(m => m.Name == "Serialize" && m.GetParameters()[0].ParameterType == type);
        var word = Enum.Parse(type, "SendByteArrayToJS");
        return bytes => ((string)serialize.Invoke(null, [word, new object[] { 1, bytes }])!).Length;
    }

    private static double MiB(double n) => Math.Round(n / 1048576);

    private static double Rss(string key)
    {
        var line = File.ReadLines("/proc/self/status").First(l => l.StartsWith(key, StringComparison.Ordinal));
        return Math.Round(double.Parse(line.Split(':')[1].Replace("kB", "").Trim(), CultureInfo.InvariantCulture) / 1024);
    }

    public static async Task Run(string file, double until, double speed, int turns, int threads, string? webView)
    {
        var send = webView is null ? null : WebViewMessage(webView);
        var screens = new Screens();
        var idle = Rss("VmRSS");
        for (var turn = 1; turn <= turns; turn++)
        {
            File.WriteAllText("/proc/self/clear_refs", "5"); // the peak starts again
            var row = await One(file, until, speed, threads, screens, send);
            await Task.Delay(3000);
            Console.WriteLine(JsonSerializer.Serialize(new { turn, idle, row.held, row.peak, row.end, left = Rss("VmRSS"), leftHeap = MiB(GC.GetTotalMemory(false)),
                row.shown, row.pictureMiB, row.allocatedMiB, row.historyMiB, row.collections, row.longestPauseMs, row.gapMs99, row.gapMsMax, row.wallMs }));
        }
    }

    private static async Task<(double held, double peak, double end, int shown, double pictureMiB, double allocatedMiB, double historyMiB, int collections, double longestPauseMs, double gapMs99, double gapMsMax, long wallMs)> One(
        string file, double until, double speed, int threads, Screens screens, Func<byte[], int>? send)
    {
        var view = new View(new FrameEncoder(), send);
        var session = await screens.Run(async () =>
        {
            var scenario = ((ToWorker.Init)Codec.DecodeMessage(File.ReadAllBytes(file))).Scenario;
            var made = new SimSession(scenario, new LocalEngine(threads), view, new TimerFrameClock(a => screens.Post(_ => a(), null)), new SimSessionOptions { Post = a => screens.Post(_ => a(), null) });
            await made.Start();
            made.SetSpeed(speed);
            return made;
        });
        var allocated = GC.GetTotalAllocatedBytes();
        var before = GC.CollectionCount(2);
        var clock = Stopwatch.StartNew();
        await screens.Run(() =>
        {
            session.Play();
            return Task.FromResult(true);
        });
        // How long the thread of the screens did not answer: what a user would see of a collection.
        var gaps = new List<double>();
        var watching = true;
        var watch = screens.Run(async () =>
        {
            var last = Stopwatch.GetTimestamp();
            while (watching)
            {
                await Task.Delay(1);
                gaps.Add(Stopwatch.GetElapsedTime(last).TotalMilliseconds);
                last = Stopwatch.GetTimestamp();
            }
            return true;
        });
        double pause = 0;
        long seen = 0;
        while (session.State.Get().ViewTime < until)
        {
            if (session.State.Get().Error is { } error) throw new InvalidOperationException(error);
            var info = GC.GetGCMemoryInfo(GCKind.Any);
            if (info.Index != seen)
            {
                seen = info.Index;
                foreach (var p in info.PauseDurations) pause = Math.Max(pause, p.TotalMilliseconds);
            }
            await Task.Delay(5);
        }
        var wall = clock.ElapsedMilliseconds;
        watching = false;
        await watch;
        gaps.Sort();
        allocated = GC.GetTotalAllocatedBytes() - allocated;
        var collections = GC.CollectionCount(2) - before;
        var (peak, end) = (Rss("VmHWM"), Rss("VmRSS"));
        await screens.Run(() =>
        {
            session.Pause();
            return Task.FromResult(true);
        });
        await Task.Delay(300);
        var held = MiB(GC.GetTotalMemory(true));
        var history = MiB(session.Snapshots.TotalBytes);
        await screens.Run(() =>
        {
            session.Dispose();
            return Task.FromResult(true);
        });
        return (held, peak, end, view.Shown, Math.Round(view.Bytes / 1048576.0, 1), MiB(allocated), history, collections, Math.Round(pause, 1), Math.Round(gaps[(int)(gaps.Count * 0.99)], 1), Math.Round(gaps[^1], 1), wall);
    }
}
