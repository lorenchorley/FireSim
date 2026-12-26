// The one command for a computer without Node: `run.cmd` of the folder that publish-win.sh makes. It runs the standard and
// the high piece on 1, 2 and 4 threads, each in a process of its own, in turning order, and stops inside two minutes.
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

static class Matrix
{
    const double SimSeconds = 900;
    static readonly string[] Pieces = ["standard", "high"];
    static readonly int[] ThreadCounts = [1, 2, 4];

    sealed record Row(int Round, string Piece, int Threads, double FirstRunMs, double SecondRunMs, double FirstStartMs, double PeakMb);

    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: Fs.Perf --matrix <folder with standard/init.bin and high/init.bin> [seconds, default 115]");
            return 2;
        }
        string data = args[1];
        double budget = args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 115;
        var clock = Stopwatch.StartNew();
        var rows = new List<Row>();
        var last = new Dictionary<string, double>(); // seconds the last process of a piece took
        Console.WriteLine($"{Environment.OSVersion}, {Environment.ProcessorCount} logical processors, limit {budget} s");
        bool full = false;
        for (int round = 0; !full; round++)
        {
            foreach (string piece in Pieces)
            {
                for (int k = 0; k < ThreadCounts.Length && !full; k++)
                {
                    int threads = ThreadCounts[(k + round) % ThreadCounts.Length];
                    double left = budget - clock.Elapsed.TotalSeconds;
                    if (last.GetValueOrDefault(piece) > left || left <= 0)
                    {
                        full = true;
                        break;
                    }
                    double before = clock.Elapsed.TotalSeconds;
                    Row? row = Child(Path.Combine(data, piece), round, piece, threads, left);
                    if (row == null)
                    {
                        full = true;
                        break;
                    }
                    rows.Add(row);
                    last[piece] = clock.Elapsed.TotalSeconds - before;
                    Console.WriteLine($"  round {round} {piece} {threads} thread(s): first {PerMinute(row.FirstRunMs):F0}, second {PerMinute(row.SecondRunMs):F0} ms per simulated minute");
                }
                if (full) break;
            }
        }
        Print(rows);
        Console.WriteLine($"took {clock.Elapsed.TotalSeconds:F0} s");
        return rows.Count > 0 ? 0 : 1;
    }

    static double PerMinute(double runMs) => runMs / SimSeconds * 60;

    static Row? Child(string folder, int round, string piece, int threads, double secondsLeft)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true };
        // Run through `dotnet`, the process is dotnet itself and wants the assembly first.
        if (Path.GetFileNameWithoutExtension(start.FileName) == "dotnet") start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Fs.Perf.dll"));
        start.ArgumentList.Add(folder);
        start.ArgumentList.Add(SimSeconds.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(threads.ToString(CultureInfo.InvariantCulture));
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(secondsLeft)))
        {
            process.Kill(true);
            Console.WriteLine($"  round {round} {piece} {threads} thread(s): stopped at the time limit");
            return null;
        }
        if (process.ExitCode != 0)
        {
            Console.WriteLine($"  round {round} {piece} {threads} thread(s): exit code {process.ExitCode}");
            return null;
        }
        using var json = JsonDocument.Parse(output.Result.Trim().Split('\n')[^1]);
        JsonElement first = json.RootElement.GetProperty("passes")[0], second = json.RootElement.GetProperty("passes")[1];
        return new Row(round, piece, threads, first.GetProperty("runMs").GetDouble(), second.GetProperty("runMs").GetDouble(),
            first.GetProperty("startMs").GetDouble(), json.RootElement.GetProperty("memory").GetProperty("peakMb").GetDouble());
    }

    static double Median(IEnumerable<double> values)
    {
        double[] s = [.. values.Order()];
        return s.Length == 0 ? double.NaN : (s[(s.Length - 1) / 2] + s[s.Length / 2]) / 2;
    }

    static void Print(List<Row> rows)
    {
        Console.WriteLine();
        Console.WriteLine("ms per simulated minute (median of the rounds); ratio = threads / 1 thread of the same round (median, min to max), second run");
        Console.WriteLine("piece     threads rounds  first run  second run  ratio               start ms  peak MB");
        foreach (string piece in Pieces)
        {
            foreach (int threads in ThreadCounts)
            {
                Row[] of = [.. rows.Where(r => r.Piece == piece && r.Threads == threads)];
                if (of.Length == 0) continue;
                double[] ratios = [.. of.Select(r => (r, one: rows.FirstOrDefault(o => o.Piece == piece && o.Threads == 1 && o.Round == r.Round)))
                    .Where(p => p.one != null).Select(p => p.r.SecondRunMs / p.one!.SecondRunMs)];
                string ratio = ratios.Length == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{Median(ratios):F2} ({ratios.Min():F2} to {ratios.Max():F2})");
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{piece,-9} {threads,7} {of.Length,6} {Median(of.Select(r => PerMinute(r.FirstRunMs))),10:F0} {Median(of.Select(r => PerMinute(r.SecondRunMs))),11:F0}  {ratio,-19} {Median(of.Select(r => r.FirstStartMs)),8:F0} {Median(of.Select(r => r.PeakMb)),8:F0}"));
            }
        }
    }
}
