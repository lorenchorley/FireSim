// What one session costs in memory: the C# side of desktop/measureSession.ts. conformance/measure.mjs makes the scenario.
using System.Diagnostics;
using System.Text.Json;
using Fs.Explain;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

static class Measure
{
    private sealed class Port : IHostPort
    {
        public volatile bool Ready;
        public volatile FromWorker.Status? Status;
        public volatile string? Error;
        public int Snapshots;
        public long SnapshotBytes;

        public void Post(FromWorker msg)
        {
            switch (msg)
            {
                case FromWorker.Ready: Ready = true; break;
                case FromWorker.Status s: Status = s; break;
                case FromWorker.Error e: Error = e.Message; break;
                case FromWorker.Snapshot when ++Snapshots == 3: SnapshotBytes = Codec.EncodeMessage(msg).Length; break;
            }
        }

        public void Wait(Func<bool> done)
        {
            while (!done())
            {
                if (Error is { } e) throw new InvalidOperationException(e);
                Thread.Sleep(20);
            }
        }

        public bool IdleAt(double until) => Status is { Running: false } s && s.Time >= until - 1e-6;
    }

    /// <summary>MiB with one decimal.</summary>
    private static double MiB(double n) => Math.Round(n / 1048576 * 10) / 10;

    /// <summary>After a forced collection. "heap" holds the arrays too: .NET has one managed heap.</summary>
    private static object Reading(string label)
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        using var process = Process.GetCurrentProcess();
        return new { label, rss = MiB(process.WorkingSet64), heap = MiB(GC.GetTotalMemory(false)) };
    }

    public static void Run(string file, double until, int threads)
    {
        var frame = File.ReadAllBytes(file);
        var bytes = frame.Length;
        var init = (ToWorker)Codec.DecodeMessage(frame);
        frame = null;
        var rows = new List<object> { Reading("scenario read") };
        var port = new Port();
        var host = new SimHost(port, new SimHostOptions { Simulation = new SimulationOptions { ExplainFactory = InsightEngine.Create, MinSnapshotWallMs = 0, Threads = threads } });
        var clock = Stopwatch.StartNew();
        host.Handle(init);
        port.Wait(() => port.Ready);
        rows.Add(Reading("after init (ready)"));
        // The air settles before a run starts: a run message waits behind it.
        host.Handle(new ToWorker.Run { Until = 60 });
        port.Wait(() => port.IdleAt(60));
        rows.Add(Reading("after spin-up and 60 s"));
        host.Handle(new ToWorker.Run { Until = until });
        port.Wait(() => port.IdleAt(until));
        rows.Add(Reading(FormattableString.Invariant($"after {until} s")));
        Console.WriteLine(JsonSerializer.Serialize(new { host = "cs", frameMiB = MiB(bytes), snapshotMiB = MiB(port.SnapshotBytes), wallS = clock.ElapsedMilliseconds / 1000.0, rows }));
        GC.KeepAlive(init);
        host.Dispose();
    }
}
