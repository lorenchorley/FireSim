// What a run that computes on the desktop adds to the simulation screen, as a model the screen draws: the label on the map, the
// link's sentence in the error chip and "Continue on this device". From src/ui/screens/desktopBar.ts.
namespace Fs.App;

public sealed class DesktopSimBar : IDisposable
{
    private readonly DesktopHost _host;
    private readonly DesktopSlot _slot;
    private readonly DesktopDetailChoice _detail;
    private readonly IRestartSession _session;
    private readonly Func<ISimController> _makeController;
    private readonly Action<string> _announce;
    private readonly Action? _exit;
    private readonly string _label;
    private readonly List<Action> _stops = [];
    private DeviceRefusalWords? _refusal;
    private bool _busy;
    private bool _failed;

    /// <summary>The run is this device's now.</summary>
    public bool Restarted { get; private set; }

    public event Action? Changed;

    private DesktopSimBar(DesktopHost host, DesktopSlot slot, DesktopDetailChoice detail, IRestartSession session, Func<ISimController> makeController, Action<string> announce, Action? exit)
    {
        (_host, _slot, _detail, _session, _makeController, _announce, _exit) = (host, slot, detail, session, makeController, announce, exit);
        _label = slot.Get().Run?.Label ?? "";
        Refresh();
        _stops.Add(session.OnErrorChanged(Refresh));
        _stops.Add(slot.State.Subscribe((_, _) => Refresh(), s => s.Run));
    }

    /// <summary>The bar of the run that is opening, or null when it does not compute on the desktop.</summary>
    public static DesktopSimBar? Create(DesktopSlot slot, DesktopDetailChoice detail, IRestartSession session, Func<ISimController> makeController, Action<string> announce, Action? exit = null) =>
        slot.Get() is { Run: not null, Host: { } host } ? new DesktopSimBar(host, slot, detail, session, makeController, announce, exit) : null;

    /// <summary>A run with a finer Desktop detail that this device cannot run by itself: the chip offers the standard detail instead.</summary>
    public void Refuse(DeviceRefusalWords? refusal)
    {
        _refusal = refusal;
        Changed?.Invoke();
    }

    private bool Ended => _slot.Get().Run?.Closed == true;
    private string? Error => _session.RestartState.Error;

    /// <summary>The label on the map. A 2-D map still says so.</summary>
    public string BannerText(bool map2d) => Restarted ? DesktopWords.RESTARTED_HERE : _label + (map2d ? " · 2-D map" : "");

    /// <summary>The banner's note style, once the run is this device's.</summary>
    public bool BannerIsNote => Restarted;

    /// <summary>The chip carries the link's sentence and the action.</summary>
    public bool Acts => !Restarted;

    /// <summary>The chip's sentence.</summary>
    public string ErrorText
    {
        get
        {
            if (Restarted || Error is not { } error) return "Simulation problem";
            var reason = _slot.Get().Run?.ClosedReason ?? error;
            if (_refusal is not null && Ended) return $"{reason} {_refusal.Short}";
            return _failed ? DesktopWords.CONTINUE_FAILED : Ended ? reason : error;
        }
    }

    /// <summary>The long form of the refusal, the chip's tooltip.</summary>
    public string? ErrorTitle => !Restarted && Ended && Error is not null ? _refusal?.Sentence : null;

    public string ButtonText => _refusal is not null && Ended && Error is not null ? _refusal.Action : _busy ? DesktopWords.CONTINUE_BUSY : DesktopWords.CONTINUE_HERE;

    public bool ButtonDisabled => _busy;

    public bool ButtonShown => Ended && Error is not null;

    public async Task Continue()
    {
        if (_refusal is not null)
        {
            _detail.State.Set(s => s with { Level = DetailChoice.Standard });
            _host.Choose(EngineChoice.Device);
            _exit?.Invoke();
            return;
        }

        var proxy = _host.Proxy();
        if (proxy is null || _busy || Restarted) return;
        _busy = true;
        _failed = false;
        Refresh();
        try
        {
            await DesktopRestart.ContinueOnDevice(new ContinueDeps
            {
                Session = _session,
                Proxy = proxy,
                MakeController = _makeController,
                Announce = _announce,
                // The new engine has answered: only now the desktop gives up its link, and the run, the chip and the label are this device's.
                Started = () =>
                {
                    Restarted = true;
                    _host.Leave();
                    Changed?.Invoke();
                },
            });
        }
        catch (Exception)
        {
            _failed = true;
        }
        finally
        {
            _busy = false;
            Refresh();
        }
    }

    private void Refresh()
    {
        // The link ended, and the session has not heard of it (a link that only says so through OnClosed): it hears of it now, as
        // an error, so playback stops and the chip shows.
        if (!Restarted && Ended && Error is null) _host.Proxy()?.Fail(_slot.Get().Run?.ClosedReason ?? DesktopWords.CLOSED_LINK);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        foreach (var stop in _stops) stop();
        _stops.Clear();
    }
}
