// The desktop engine as logic with no page and no network of its own: the pairing code, the one question to a host, the choice
// of engine, the link handed to a run. The environment (HostEnv) is filled by Desktop.cs. From src/ui/desktopHost.ts.
using System.Text.RegularExpressions;
using Fs.Solver.Sim.Remote;

namespace Fs.App;

public enum EngineChoice { Device, Desktop }

/// <summary>What to say next to the code box (or the address box).</summary>
public enum EngineProblem { NeedsCode, Refused, RateLimited, Unreachable, NeedsAddress, BadAddress, NoAnswer, NotAllowed, NoSession, Version }

public sealed record HostName(string Name, int Cores);

/// <summary>What the Engine row draws. It never holds the code, only whether there is one.</summary>
public sealed record DesktopView
{
    public EngineChoice Engine { get; init; }
    public bool HasCode { get; init; }
    /// <summary>The code came with the address, so the row asks for none until it is refused.</summary>
    public bool FromLink { get; init; }
    public bool Busy { get; init; }
    public EngineProblem? Problem { get; init; }
    /// <summary>The words of a problem that carries its own.</summary>
    public string? Note { get; init; }
    /// <summary>The address is typed: the row has an address box and nobody is asked at start-up.</summary>
    public bool Typed { get; init; }
    public string Address { get; init; } = "";
    /// <summary>Whom the desktop said it was, in its welcome. Null until a link has been opened once.</summary>
    public HostName? Host { get; init; }
}

/// <summary>The code was refused: a wrong code, or the desktop has stopped taking codes from this device for a while.</summary>
public sealed class CodeRefused(RemoteAuthReason reason = RemoteAuthReason.WrongCode) : Exception("The desktop did not accept the code.")
{
    public RemoteAuthReason Reason { get; } = reason;
}

/// <summary>The desktop speaks another version of the link.</summary>
public sealed class VersionMismatch(int? page = null, int? host = null) : Exception(DesktopWords.VersionProblem(page, host))
{
    public int? Page { get; } = page;
    public int? Host { get; } = host;
}

public sealed class HostEnv
{
    /// <summary>The app's own origin: the only one it ever asks, unless the person types an address.</summary>
    public string Origin { get; init; } = "";
    /// <summary>The scheme of that origin, with its colon.</summary>
    public string Protocol { get; init; } = "";
    /// <summary>A shell with its own window (the Android app): it never asks at start-up.</summary>
    public bool Native { get; init; }
    /// <summary>The person types the desktop's address.</summary>
    public bool Typed { get; init; }
    /// <summary>The address typed last time.</summary>
    public string Address { get; init; } = "";
    /// <summary>Remember the address (the code is never given to it).</summary>
    public Action<string>? SaveAddress { get; init; }
    /// <summary>After Detect found nothing: is something listening there that the app may not read?</summary>
    public Func<string, Task<bool>>? Reach { get; init; }
    /// <summary>Keep (or, null, let go of) the files of this bundled demo site. Only on a page a host serves.</summary>
    public Action<string?>? KeepSite { get; init; }
    /// <summary>The fragment of the address the app was opened with.</summary>
    public string Hash { get; init; } = "";
    public Action<string> ReplaceHash { get; init; } = _ => { };
    public required DetectFn Detect { get; init; }
    /// <summary>Fails with <see cref="CodeRefused"/>, <see cref="VersionMismatch"/> or the failure's own error.</summary>
    public required ConnectFn Connect { get; init; }
    /// <summary>Tells the screens which run computes on the desktop (null: none).</summary>
    public required Action<DesktopRun?> PublishRun { get; init; }
    /// <summary>This device's own engine, made idle when the link opens.</summary>
    public Func<ISimController?>? Standby { get; init; }
    /// <summary>Load, once, what would be asked of the host after it has gone.</summary>
    public Action? Warm { get; init; }
    /// <summary>Runs what a link says on the screens' own thread (a link speaks from its socket's thread).</summary>
    public Action<Action> Post { get; init; } = a => a();
    /// <summary>The clock of the guard of a detection that never answers.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;
}

public sealed partial class DesktopHost
{
    /// <summary>The version of the link this app speaks.</summary>
    public const int HOST_PROTOCOL = 2;
    /// <summary>The host's own answer is allowed this long (ms).</summary>
    public const int DETECT_TIMEOUT_MS = 800;
    /// <summary>A typed address may be across a network and asleep.</summary>
    public const int TYPED_DETECT_TIMEOUT_MS = 4000;

    private sealed class Entry
    {
        public required DesktopLink Link { get; init; }
        /// <summary>The controller the run holds, once Take handed it out.</summary>
        public SwitchableController? Proxy;
        /// <summary>This device's own engine, idle, until Take gives it to the run's controller.</summary>
        public ISimController? Standby;
        public StandbyWatch? Watch;
        /// <summary>The sentence the link ended with, once it ended.</summary>
        public volatile string? Dead;
        public Action Off = () => { };
    }

    private readonly HostEnv _env;
    private readonly HostProbe? _startProbe;
    private readonly bool _typed;
    private string _code;
    private bool _fromLink;
    private Entry? _pending;
    private Entry? _taken;
    private DesktopRun? _run;
    private string? _wantedSite;
    private string? _keptSite;
    private bool _prepared;

    public Store<DesktopView> State { get; }

    /// <summary>A code as typed or linked: no spaces or dashes, capitals.</summary>
    public static string NormaliseCode(string text) => SpacesAndDashes().Replace(text, "").ToUpperInvariant();

    [GeneratedRegex(@"[\s\uFEFF-]+")]
    private static partial Regex SpacesAndDashes();

    /// <summary>The fragment's "name=value" parts, decoded as a form is.</summary>
    private static List<(string Name, string Value)> FragmentParams(string hash)
    {
        var text = hash.StartsWith('#') ? hash[1..] : hash;
        return [.. text.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            var eq = part.IndexOf('=');
            return eq < 0 ? (Decode(part), "") : (Decode(part[..eq]), Decode(part[(eq + 1)..]));
        })];

        static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
    }

    /// <summary>The code of "#code=…", or "".</summary>
    public static string CodeFromHash(string hash) => NormaliseCode(FragmentParams(hash).FirstOrDefault(p => p.Name == "code").Value ?? "");

    /// <summary>The fragment without its code: "" when nothing else is in it.</summary>
    public static string HashWithoutCode(string hash)
    {
        var p = FragmentParams(hash);
        if (p.RemoveAll(x => x.Name == "code") == 0) return hash;
        var rest = string.Join('&', p.Select(x => $"{Uri.EscapeDataString(x.Name)}={Uri.EscapeDataString(x.Value)}"));
        return rest.Length > 0 ? $"#{rest}" : "";
    }

    /// <summary>What a host says before its code, as the app believes it: the right app and a version of the link (any whole number).</summary>
    public static bool IsHostProbe(HostProbe? x) =>
        x is { App: "firesim-desktop-host" } && double.IsInteger(x.Protocol) && x.Protocol >= 1;

    /// <summary>The two protocol numbers of a version error; a number is taken only when it is a small whole number.</summary>
    public static (int? Page, int? Host) VersionNumbers(Exception? e)
    {
        static int? Small(int v) => v is >= 0 and < 1000 ? v : null;
        return e is RemoteVersionError v ? (Small(v.PageProtocol), Small(v.HostProtocol)) : (null, null);
    }

    /// <summary>Asks the address whether it is a desktop host (once); null for any failure, mismatch or silence.</summary>
    private static async Task<HostProbe?> Detect(HostEnv env, string hostBase, int timeoutMs)
    {
        using var answered = new CancellationTokenSource();
        try
        {
            var ask = env.Detect(new DetectRequest(hostBase, timeoutMs));
            // A detect that never answers is given up on a little after that, so nothing can wait for it.
            var guard = Task.Delay(TimeSpan.FromMilliseconds(timeoutMs + 700), env.Time, answered.Token);
            if (await Task.WhenAny(ask, guard) != ask) return null;
            var answer = await ask;
            return IsHostProbe(answer) ? answer : null;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            answered.Cancel();
        }
    }

    /// <summary>
    /// Start-up: take the code out of the address and, when this can be a desktop host's page, ask once. Gives the host's object
    /// when one answered, null otherwise. A typed app asks nobody: the object is made at once.
    /// </summary>
    public static async Task<DesktopHost?> StartDesktopHost(HostEnv env)
    {
        // The code leaves the address at once, whatever comes next: it must not stay in the history or a bookmark.
        var linked = CodeFromHash(env.Hash);
        if (linked != "") env.ReplaceHash(HashWithoutCode(env.Hash));
        // A typed app has no host of its own to come from: a code in its address is not used.
        var code = env.Typed ? "" : linked;
        if (env.Typed) return new DesktopHost(env, code, code != "", null);
        if (env.Native || env.Protocol is not ("http:" or "https:")) return null;
        var probe = await Detect(env, env.Origin, DETECT_TIMEOUT_MS);
        return probe is null ? null : new DesktopHost(env, code, code != "", probe);
    }

    private DesktopHost(HostEnv env, string code, bool fromLink, HostProbe? startProbe)
    {
        (_env, _code, _fromLink, _startProbe, _typed) = (env, code, fromLink, startProbe, env.Typed);
        State = new Store<DesktopView>(new DesktopView
        {
            Engine = code != "" && !_typed ? EngineChoice.Desktop : EngineChoice.Device,
            HasCode = code != "",
            FromLink = fromLink,
            Typed = _typed,
            Address = _typed ? env.Address : "",
        });
        Prepare(); // Desktop chosen from the start (the link brought a code): prepare now
    }

    /// <summary>
    /// While Desktop is chosen on a page a host serves, prepare for the host's going away: load what would be asked of it (once) and
    /// keep the chosen demo site's files. The site is let go only when a run has started on the desktop or another site is wanted.
    /// </summary>
    private void Prepare()
    {
        if (_typed || State.Get().Engine != EngineChoice.Desktop) return;
        if (!_prepared)
        {
            _prepared = true;
            try
            {
                _env.Warm?.Invoke();
            }
            catch (Exception)
            {
                // warming is a help, never a reason to fail
            }
        }

        if (_wantedSite != _keptSite) Keep(_wantedSite);
    }

    private void Keep(string? site)
    {
        _keptSite = site;
        try
        {
            _env.KeepSite?.Invoke(site);
        }
        catch (Exception)
        {
            // keeping a site is a help, never a reason to fail
        }
    }

    private Entry Open(DesktopLink link)
    {
        var e = new Entry { Link = link };
        void Ended(string reason)
        {
            e.Dead = string.IsNullOrEmpty(reason) ? DesktopWords.CLOSED_LINK : reason;
            _env.Post(() =>
            {
                if (e != _taken || _run is null) return;
                // The run's engine is gone: the map's chip says so with the link's own sentence, and the next Setup starts on This device.
                _run = _run with { Closed = true, ClosedReason = e.Dead };
                _env.PublishRun(_run);
                State.Set(s => s with { Engine = EngineChoice.Device });
            });
        }

        // The link says when it ends. A link that cannot says it with an error of its controller, and then any error ends the run.
        e.Off = link.OnClosed is { } onClosed ? onClosed(Ended) : link.Controller.OnError(Ended);
        return e;
    }

    private static void Close(Entry? e)
    {
        if (e is null) return;
        e.Off();
        e.Watch?.Stop();
        e.Standby?.Dispose();
        e.Standby = null;
        try
        {
            e.Link.Close();
        }
        catch (Exception)
        {
            // closing a link that is already gone is fine
        }
    }

    /// <summary>Is anything there that the app may not read? Never throws.</summary>
    private async Task<bool> Reaches(string hostBase)
    {
        try
        {
            return _env.Reach is { } reach && await reach(hostBase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void Choose(EngineChoice engine)
    {
        State.Set(s => s with { Engine = engine, Problem = null, Note = null });
        Prepare();
    }

    /// <summary>The address box changed.</summary>
    public void TypeAddress(string text) => State.Set(s => s with { Address = text, Problem = null, Note = null });

    /// <summary>Setup says which bundled demo site it would build (null: none).</summary>
    public void Site(string? id)
    {
        _wantedSite = id;
        Prepare();
    }

    /// <summary>The code box changed (kept in memory only).</summary>
    public void TypeCode(string text)
    {
        _code = NormaliseCode(text);
        _fromLink = false;
        State.Set(s => s with { HasCode = _code != "", FromLink = false, Problem = null, Note = null });
    }

    /// <summary>What was typed in the code box (empty for a code that came with the address: that one is never shown).</summary>
    public string TypedCode() => _fromLink ? "" : _code;

    /// <summary>Build was pressed, with the demo site it would build.</summary>
    public Task<bool> BeforeBuild(string? site)
    {
        _wantedSite = site;
        Prepare();
        return BeforeBuild();
    }

    /// <summary>
    /// Build was pressed on Setup. On This device it gives true at once. On Desktop it opens the link first and gives true when the
    /// run may start. Never throws.
    /// </summary>
    public async Task<bool> BeforeBuild()
    {
        var s = State.Get();
        if (s.Engine != EngineChoice.Desktop)
        {
            Close(_pending);
            _pending = null;
            return true;
        }

        if (s.Busy) return false;
        var hostBase = _env.Origin;
        if (_typed)
        {
            var a = DesktopAddress.ParseDesktopAddress(s.Address);
            if (!a.Ok)
            {
                State.Set(v => a.Problem == AddressProblem.Empty
                    ? v with { Problem = EngineProblem.NeedsAddress, Note = null }
                    : v with { Problem = EngineProblem.BadAddress, Note = DesktopWords.ADDRESS_PROBLEM[a.Problem!.Value] });
                return false;
            }

            hostBase = a.Base;
            _env.SaveAddress?.Invoke(s.Address.Trim());
        }

        if (_code == "")
        {
            State.Set(v => v with { Problem = EngineProblem.NeedsCode, Note = null });
            return false;
        }

        Close(_pending);
        _pending = null;
        State.Set(v => v with { Busy = true, Problem = null, Note = null });
        var probed = false;
        try
        {
            // What the desktop said before the code: the start-up question of a page it serves, or the probe of a typed address.
            var probe = _startProbe;
            if (_typed)
            {
                // Before the code goes anywhere, is there a desktop at that address?
                probe = await Detect(_env, hostBase, TYPED_DETECT_TIMEOUT_MS);
                if (probe is null)
                {
                    var there = await Reaches(hostBase);
                    State.Set(v => v with { Problem = there ? EngineProblem.NotAllowed : EngineProblem.NoAnswer });
                    return false;
                }

                probed = true;
            }

            // The probe goes with the connection: a host of another version is refused at once, and the code stays here.
            var link = await _env.Connect(new ConnectRequest(hostBase, _code, probe));
            _pending = Open(link);
            // The desktop has welcomed the app: it has told who it is, and the chip can say it.
            State.Set(v => v with { Host = new HostName(DesktopWords.CleanName(link.Info.Name), link.Info.Cores) });
            // The link is open while the host is surely up: this device's own engine is made now.
            try
            {
                _pending.Standby = _env.Standby?.Invoke();
                if (_pending.Standby is { } standby) _pending.Watch = SwitchableController.WatchStandby(standby);
            }
            catch (Exception)
            {
                _pending.Standby = null;
            }

            return true;
        }
        catch (CodeRefused e) when (e.Reason == RemoteAuthReason.RateLimited)
        {
            // The code may be the right one: it is kept, so the same button works again in a minute.
            State.Set(v => v with { Problem = EngineProblem.RateLimited });
            return false;
        }
        catch (CodeRefused)
        {
            _code = "";
            _fromLink = false;
            State.Set(v => v with { Problem = EngineProblem.Refused, HasCode = false, FromLink = false });
            return false;
        }
        catch (VersionMismatch e)
        {
            State.Set(v => v with { Problem = EngineProblem.Version, Note = e.Message });
            return false;
        }
        catch (Exception e)
        {
            var problem = e.Message.Contains("no free session", StringComparison.OrdinalIgnoreCase) ? EngineProblem.NoSession
                : _typed && probed ? EngineProblem.NotAllowed : EngineProblem.Unreachable;
            State.Set(v => v with { Problem = problem });
            return false;
        }
        finally
        {
            State.Set(v => v with { Busy = false });
        }
    }

    /// <summary>
    /// The controller of the run that is starting: the open link's on Desktop, null on This device. Throws, with the sentence the
    /// build screen shows, when Desktop was chosen and the link is not there.
    /// </summary>
    public ISimController? Take()
    {
        if (State.Get().Engine != EngineChoice.Desktop) return null;
        var e = _pending;
        _pending = null;
        if (e is null) throw new InvalidOperationException(DesktopWords.ENGINE_PROBLEM.NoLink);
        if (e.Dead is { } dead)
        {
            Close(e);
            throw new InvalidOperationException(dead);
        }

        _taken = e;
        if (_keptSite is not null) Keep(null); // the model is built: a run that has started needs none of the site's files again
        var l = e.Link;
        _run = new DesktopRun { Label = DesktopWords.RUNNING_ON_DESKTOP, Help = DesktopWords.CLOSED_LINK_HELP, Name = l.Info.Name, Cores = l.Info.Cores, Node = l.Info.Node, RttMs = l.RttMs };
        _env.PublishRun(_run);
        // The run's controller owns the standby now (and a standby that reported a failure meanwhile is not handed over).
        var usable = e.Standby is not null && e.Watch?.Bad() != true ? e.Standby : null;
        if (e.Standby is not null && usable is null) e.Standby.Dispose();
        e.Watch?.Stop();
        var proxy = new SwitchableController(l.Controller, usable);
        e.Standby = null;
        return e.Proxy = proxy;
    }

    /// <summary>The controller the run that computes on the desktop holds, or null.</summary>
    public SwitchableController? Proxy() => _taken?.Proxy;

    /// <summary>
    /// The new engine of "Continue on this device" has started: the run gives up its link, the choice goes back to This device and
    /// the run is marked as started again. Gives the run's controller, or null when no run holds a link.
    /// </summary>
    public SwitchableController? Leave()
    {
        var e = _taken;
        if (e?.Proxy is null || _run is null) return null;
        Close(e);
        Close(_pending);
        _taken = _pending = null;
        State.Set(s => s with { Engine = EngineChoice.Device, Problem = null, Note = null });
        _run = _run with { Help = null, Closed = true, Restarted = true };
        _env.PublishRun(_run);
        return e.Proxy;
    }

    /// <summary>Setup is shown again: closes a link no run took and the last run's, and forgets that run.</summary>
    public void Release()
    {
        Close(_pending);
        Close(_taken);
        _pending = null;
        _taken = null;
        _run = null;
        _env.PublishRun(null);
        State.Set(s => s with { Problem = null, Note = null }); // what was said on the last Setup is not said again on the next
    }
}
