// One timed piece of a recorded run: init.bin of the folder, run to the given simulation time, twice in this process (the
// first run pays the compilation of the code, the second does not). Prints one JSON line. The twin of bench.ts.
using System.Diagnostics;
using System.Text.Json;
using Fs.Explain;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

if (args.Length > 0 && args[0] == "--matrix") return Matrix.Run(args);
if (args.Length < 3)
{
    Console.Error.WriteLine("usage: Fs.Perf <recording folder> <sim seconds> <threads> [derived|ash|leaves [seconds between updates of the leaves]], or Fs.Perf --matrix <folder> [seconds]");
    return 2;
}
byte[] bytes = File.ReadAllBytes(Path.Combine(args[0], "init.bin"));
double to = double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
int threads = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
// "derived": the falling ash and the leaves that dry too, or one of them; their time is the module "derived".
string derived = args.Length > 3 ? args[3] : "";
double leafSeconds = args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : Fs.Solver.Derived.LeafParams.UpdateSeconds;

// Resident (VmRSS) or peak (VmHWM) memory of this process.
static double StatusMb(string key)
{
    if (!File.Exists("/proc/self/status"))
    {
        using var self = Process.GetCurrentProcess();
        return (key == "VmHWM" ? self.PeakWorkingSet64 : self.WorkingSet64) / 1048576.0;
    }
    string line = File.ReadLines("/proc/self/status").First(l => l.StartsWith(key + ':', StringComparison.Ordinal));
    return double.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], System.Globalization.CultureInfo.InvariantCulture) / 1024;
}

var passes = new List<object>();
object? memory = null;
for (int pass = 0; pass < 2; pass++)
{
    var init = (ToWorker.Init)Codec.DecodeMessage(bytes);
    int pictures = 0;
    long t0 = Stopwatch.GetTimestamp();
    var sim = new Simulation(init.Scenario, new SimulationOptions
    {
        MinSnapshotWallMs = 0,
        Threads = threads,
        Derived = new Fs.Solver.Derived.DerivedOptions { Ash = derived is "derived" or "ash", LeafDrying = derived is "derived" or "leaves", LeafUpdateSeconds = leafSeconds },
        ExplainFactory = InsightEngine.Create,
        Hooks = new SimulationHooks { Snapshot = _ => pictures++ },
    });
    sim.Snapshot();
    sim.SpinUp();
    double startMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    long t1 = Stopwatch.GetTimestamp();
    sim.Advance(to);
    double runMs = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
    sim.EmitRunEnd();
    passes.Add(new { startMs, runMs, simS = sim.Time, pictures, modules = sim.Perf().Modules });
    // Memory of one run, as the application holds it: nothing is collected by force.
    memory ??= new { rssMb = StatusMb("VmRSS"), peakMb = StatusMb("VmHWM"), heapMb = GC.GetTotalMemory(false) / 1048576.0 };
    GC.KeepAlive(sim);
}
Console.WriteLine(JsonSerializer.Serialize(new { passes, memory }));
return 0;
