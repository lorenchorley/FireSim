// The phone link: Fs.Host in this process, with every guard of the command line (code, names, origins, limits).
using Fs.App;
using Fs.Host;

namespace Fs.Desktop;

/// <param name="page">The folder with the page a phone opens (index.html), which is also the bundled data.</param>
/// <param name="bind">Every interface (IPv4) unless the command line says another address.</param>
public sealed class PhoneLink(string page, string bind, int port) : IPhoneLink
{
    public const string AnyAddress = "0.0.0.0";

    private readonly SemaphoreSlim _one = new(1, 1);
    // One code for as long as the program runs: a phone that was connected finds its way back after off and on.
    private readonly string _code = Security.GenerateCode();
    private HostServer? _host;

    public PhoneLinkState State { get; private set; } = new();
    public event Action? Changed;

    public async Task TurnOn(bool allowApp)
    {
        await _one.WaitAsync();
        try
        {
            if (_host is not null) return;
            if (!File.Exists(Path.Combine(page, "index.html")))
            {
                Say(new PhoneLinkState { AppAllowed = allowApp, Problem = "This copy of FireSim was made without the page for phones." });
                return;
            }

            Say(new PhoneLinkState { Busy = true, AppAllowed = allowApp });
            try
            {
                _host = await Task.Run(() => HostServer.StartAsync(Options(allowApp)));
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"The phone link did not start: {e}");
                Say(new PhoneLinkState { AppAllowed = allowApp, Problem = HostCommand.StartError(e, port, bind).Replace(" Pick another with --port N.", " Another program, or another FireSim, uses it. Start FireSim with --phone-port=N to use another.") });
                return;
            }

            var pages = Lan.PageUrls(bind, _host.Port, _code, HostCommand.Interfaces());
            Say(new PhoneLinkState
            {
                On = true, AppAllowed = allowApp, Code = _code, PageAddresses = pages,
                HostAddresses = [.. pages.Select(p => new Uri(p).Authority)],
            });
        }
        finally
        {
            _one.Release();
        }
    }

    public async Task TurnOff()
    {
        await _one.WaitAsync();
        try
        {
            if (_host is not { } host) return;
            Say(State with { Busy = true });
            await Task.WhenAny(Task.Run(host.CloseAsync), Task.Delay(5000));
            _host = null;
            Say(new PhoneLinkState { AppAllowed = State.AppAllowed });
        }
        finally
        {
            _one.Release();
        }
    }

    private HostOptions Options(bool allowApp)
    {
        var sessions = Cli.DefaultMaxSessions(Environment.ProcessorCount);
        var sessionMib = MemoryBound.DefaultMaxSessionMib(MemoryBound.AvailableMemory(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes), sessions);
        var name = Cli.CleanName(System.Net.Dns.GetHostName());
        return new HostOptions
        {
            DistDir = page,
            Port = port,
            Bind = bind,
            Code = _code,
            Name = name.Length > 0 ? name : "FireSim desktop",
            MaxSessions = sessions,
            AllowedHosts = Security.AllowedHostNames(System.Net.Dns.GetHostName(), []),
            AllowedOrigins = allowApp ? Security.AppOrigins : [],
            MaxFrameBytes = Cli.DefaultMaxFrameMib * MemoryBound.Mib,
            Engines = WorkerEngines.Create(SimEngineCore.Create(), new EngineOptions { MaxSessionBytes = (double)sessionMib * MemoryBound.Mib, MaxQueuedBytes = Cli.DefaultMaxFrameMib * MemoryBound.Mib }),
            Log = line => Console.Error.WriteLine($"phone link: {line}"),
        };
    }

    private void Say(PhoneLinkState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
