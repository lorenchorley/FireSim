// The command line's work: read the flags, start the host, say the address and the code, and stop on a signal.
// Port of desktop/main.ts.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Connections;

namespace Fs.Host;

public sealed record MainEnvironment
{
    /// <summary>The built app.</summary>
    public required string DistDir { get; init; }
    /// <summary>The simulation of one session.</summary>
    public required EngineCoreFactory Engine { get; init; }
    /// <summary>Start the browser (--open). Null: the system's own.</summary>
    public Action<string>? Launch { get; init; }
    public TextWriter Out { get; init; } = Console.Out;
    public TextWriter Error { get; init; } = Console.Error;
    /// <summary>Stops the host as a signal does (a program that runs it in-process, the tests).</summary>
    public CancellationToken Stop { get; init; }
}

public static class HostCommand
{
    private static void OpenInBrowser(string url, TextWriter output)
    {
        var (command, arguments) = OperatingSystem.IsMacOS() ? ("open", new[] { url })
            : OperatingSystem.IsWindows() ? ("cmd", new[] { "/c", "start", "", url })
            : ("xdg-open", new[] { url });
        try
        {
            var info = new ProcessStartInfo(command) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in arguments) info.ArgumentList.Add(a);
            Process.Start(info)?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            output.WriteLine($"Could not open a browser ({command} is not available). Open the address above yourself.");
        }
    }

    /// <summary>The network addresses of this computer, by interface.</summary>
    public static Dictionary<string, IReadOnlyList<NetworkAddress>> Interfaces()
    {
        var result = new Dictionary<string, IReadOnlyList<NetworkAddress>>(StringComparer.Ordinal);
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus is not (OperationalStatus.Up or OperationalStatus.Unknown)) continue;
                var addresses = nic.GetIPProperties().UnicastAddresses
                    .Where(a => a.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                    .Select(a => new NetworkAddress(a.Address.ToString().Split('%')[0], a.Address.AddressFamily == AddressFamily.InterNetworkV6,
                        nic.NetworkInterfaceType == NetworkInterfaceType.Loopback || IPAddress.IsLoopback(a.Address)))
                    .ToList();
                if (addresses.Count > 0) result[nic.Name] = addresses;
            }
        }
        catch (NetworkInformationException)
        {
        }
        return result;
    }

    /// <summary>Why the host could not listen, in words.</summary>
    public static string StartError(Exception e, int port, string bind)
    {
        for (var x = e; x is not null; x = x.InnerException)
        {
            if (x is AddressInUseException) return $"Port {port} is already in use. Pick another with --port N.";
            if (x is not SocketException s) continue;
            switch (s.SocketErrorCode)
            {
                case SocketError.AddressAlreadyInUse: return $"Port {port} is already in use. Pick another with --port N.";
                case SocketError.AccessDenied: return $"Not allowed to listen on port {port}. Pick another with --port N.";
                case SocketError.AddressNotAvailable: return $"Cannot listen on {bind}: this computer has no such address. Check --bind.";
                case SocketError.AddressFamilyNotSupported: return $"Cannot listen on {bind}: this computer has no IPv6 (or it is switched off).";
            }
        }
        return $"The host could not start: {e.Message}";
    }

    /// <summary>Run the host until SIGINT, SIGTERM or <see cref="MainEnvironment.Stop"/>. The exit code: 0 after a clean stop, 1 when
    /// it could not start, 2 for a wrong flag or no built app.</summary>
    public static async Task<int> RunAsync(IReadOnlyList<string> argv, MainEnvironment env)
    {
        var hostname = Dns.GetHostName();
        CliOptions options;
        try
        {
            options = Cli.ParseArgs(argv, Environment.ProcessorCount, hostname);
        }
        catch (UsageException e)
        {
            env.Error.WriteLine($"{e.Message}\n\n{Cli.Usage}");
            return 2;
        }
        if (options.Help)
        {
            env.Out.WriteLine(Cli.Usage);
            return 0;
        }
        if (!File.Exists(Path.Join(env.DistDir, "index.html")))
        {
            env.Error.WriteLine($"There is no built app at {env.DistDir} (no index.html).\nBuild it first with:  npm run build\nand give its folder with:  --dist DIR");
            return 2;
        }
        var code = options.Code ?? Security.GenerateCode();
        var bind = Lan.BindAddress(options.Lan, options.Lan6, options.Bind);
        var allowedOrigins = (options.AllowApp ? Security.AppOrigins : []).Concat(options.AllowOrigins).Distinct().ToList();
        var maxSessionMib = options.MaxSessionMib ?? MemoryBound.DefaultMaxSessionMib(MemoryBound.AvailableMemory(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes), options.MaxSessions);
        // --open starts the browser with a one-use link, not the code: other users of the computer can read its arguments.
        var openTokens = options.Open ? new OpenTokens() : null;
        HostServer host;
        try
        {
            host = await HostServer.StartAsync(new HostOptions
            {
                DistDir = env.DistDir,
                Port = options.Port,
                Bind = bind,
                Code = code,
                Name = options.Name,
                MaxSessions = options.MaxSessions,
                AllowedHosts = Security.AllowedHostNames(hostname, options.AllowHosts),
                AllowedOrigins = allowedOrigins,
                OpenTokens = openTokens,
                MaxFrameBytes = options.MaxFrameMib * MemoryBound.Mib,
                Engines = WorkerEngines.Create(env.Engine, new EngineOptions { MaxSessionBytes = (double)maxSessionMib * MemoryBound.Mib, MaxQueuedBytes = options.MaxFrameMib * MemoryBound.Mib }),
                Log = line => env.Out.WriteLine($"{DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)} {line}"),
            });
        }
        catch (Exception e)
        {
            env.Error.WriteLine(StartError(e, options.Port, bind));
            return 1;
        }
        // The stop is ready before the banner is printed: whoever reads the banner and then interrupts finds it listening.
        var stopped = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Signal(PosixSignalContext context)
        {
            context.Cancel = true;
            stopped.TrySetResult(context.Signal.ToString());
        }
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Signal);
        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Signal);
        using var cancelled = env.Stop.Register(() => stopped.TrySetResult(null));

        var urls = Lan.PageUrls(bind, host.Port, code, Interfaces());
        var local = Lan.IsLoopback(bind);
        var output = env.Out;
        // The one place the pairing code is printed: in the address, after the #, which a browser never sends to a server.
        output.WriteLine($"FireSim desktop host \"{options.Name}\"");
        output.WriteLine(local ? "Open this on this computer:" : "Open one of these on this computer or on a phone on the same network:");
        foreach (var u in urls) output.WriteLine($"  {u}");
        if (!local && urls.Count == 0) output.WriteLine("  (no network address found: connect to a network, or leave out --lan)");
        output.WriteLine("Pairing code: the part of the address after #code= (the page asks for it when the address has none)");
        if (allowedOrigins.Count > 0) output.WriteLine($"Apps may connect from: {string.Join(", ", allowedOrigins)} (the code is still needed; any app with one of these origins can try it).");
        output.WriteLine($"Up to {options.MaxSessions} simulation{(options.MaxSessions == 1 ? "" : "s")} at once, each of at most about {maxSessionMib.ToString("N0", CultureInfo.InvariantCulture)} MiB of memory (--max-session-mib). {(local ? "" : "There is no TLS: use this only on a network you trust. ")}Ctrl+C stops it.");
        if (openTokens is not null)
        {
            if (urls.Count > 0)
            {
                output.WriteLine("Opening the page in your browser.");
                var url = OpenTokens.OpenUrl(new Uri(urls[0]).GetLeftPart(UriPartial.Authority), openTokens.Issue());
                if (env.Launch is not null) env.Launch(url);
                else OpenInBrowser(url, output);
            }
            else output.WriteLine("There is no address to open: open the page yourself.");
        }

        var signal = await stopped.Task;
        if (signal is not null) output.WriteLine($"\n{signal}: stopping.");
        await Task.WhenAny(host.CloseAsync(), Task.Delay(5000));
        return 0;
    }
}
