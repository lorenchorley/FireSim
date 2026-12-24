// The state and events of the Setup screen (src/ui/screens/setup.ts). The form's rules are in SetupModel, the reading of
// pasted text in MapsLink and MapsShortLink; wwwroot/js/setup.js does what only the page can do.
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fs.App.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Fs.App.Screens;

public partial class SetupScreen : IAsyncDisposable
{
    public const string Script = "./_content/Fs.App/js/setup.js";

    private const string OUTSIDE_NSW = "Fuel, fire-history and vegetation data are NSW-only; results elsewhere use estimates.";

    [CascadingParameter] public IAppHost Host { get; set; } = default!;
    [Inject] public IClock Clock { get; set; } = default!;
    [Inject] public Prefs Prefs { get; set; } = default!;
    [Inject] public SettingsStore Settings { get; set; } = default!;
    [Inject] public SetupDraft Draft { get; set; } = default!;
    [Inject] public Dialogs Dialogs { get; set; } = default!;
    [Inject] public ILocationProvider Locator { get; set; } = default!;
    [Inject] public IClipboard Clipboard { get; set; } = default!;
    [Inject] public IJSRuntime Js { get; set; } = default!;
    /// <summary>For the seams a shell may or may not register (data plan, desktop engine, short links).</summary>
    [Inject] public IServiceProvider Provided { get; set; } = default!;

    private enum ViewKind { Empty, Typing, Looking, Ok, Error }

    private sealed record ManualView(ViewKind Kind)
    {
        public LatLon? Position { get; init; }
        public string? Name { get; init; }
        public string Label { get; init; } = "";
        public string? Note { get; init; }
        public string Message { get; init; } = "";
    }

    private sealed record DeviceZone(string Zone, int OffsetMinutes);

    private SetupState _s = default!;
    private ISetupData? _data;
    private ISetupDesktop? _desktop;
    private IShortLinkTransport? _transport;
    private IJSObjectReference? _js;
    private DotNetObjectReference<SetupScreen>? _self;
    private string _deviceZone = "";
    private bool _destroyed;
    private Action? _unsubscribeSettings;
    private Action? _unsubscribeDesktop;

    private ElementReference _box;
    private ElementReference _sites;
    /// <summary>What the box holds when the screen opens. After that the page owns the box.</summary>
    private string _boxValue = "";

    private ManualView _view = new(ViewKind.Empty);
    private string? _copied;
    private string? _pastedText;
    private CancellationTokenSource? _lookup;
    private int _lookupSeq;
    private CancellationTokenSource? _lookupWait;
    private Action? _lookupRun;
    private CancellationTokenSource? _errorWait;
    private Action? _errorRun;
    private bool _pasting;

    private bool _locating;
    private string? _gpsError;

    private bool _showErrors;
    private string? _snack;
    private int _snackId;

    private int _planSeq;
    private CancellationTokenSource? _planWait;
    private string _planHead = "Working out the data this run needs…";
    private IReadOnlyList<string> _planWarnings = [];
    private IReadOnlyList<PlanRow> _planRows = [];
    private string _planNote = "";

    private StorageView? _storage;
    private bool _saving;
    private string _packStatus = "";
    private CancellationTokenSource? _packAbort;

    private double Now => Clock.UtcNow.ToUnixTimeMilliseconds();

    protected override void OnInitialized()
    {
        _data = (ISetupData?)Provided.GetService(typeof(ISetupData));
        _desktop = (ISetupDesktop?)Provided.GetService(typeof(ISetupDesktop));
        _transport = (IShortLinkTransport?)Provided.GetService(typeof(IShortLinkTransport));
        _s = SetupModel.RestoreSetup(Prefs.GetPref<JsonObject?>(PrefKeys.Setup, null), Now);
        Draft.Current = _s;
        _boxValue = _s.ManualText;
        // The remembered coordinates come back as a result row; nothing is changed or looked up.
        if (_s.ManualText.Trim().Length > 0 && MapsLink.ParseLocationText(_s.ManualText) is LocationFound found)
            _view = new ManualView(ViewKind.Ok) { Position = found.Position, Label = SourceLabel(found.Source) };
        // The detail chips name the cell size, which depends on the performance mode (Settings).
        _unsubscribeSettings = Settings.Subscribe((_, _) => Refresh(SchedulePlan), s => s.Performance);
        // A desktop detail sets the fire cell, and a level this page cannot keep the pictures of says so at once.
        _unsubscribeDesktop = _desktop?.Subscribe(() => Refresh(() =>
        {
            _showErrors = _desktop.ChosenDetailRefusal(_s.ExtentKm) is not null;
            SchedulePlan();
        }));
        SchedulePlan();
        _ = LoadStorage();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        _self = DotNetObjectReference.Create(this);
        _js = await Js.InvokeAsync<IJSObjectReference>("import", Script);
        await _js.InvokeVoidAsync("pasteBox", _box, _self);
        await _js.InvokeVoidAsync("siteThumbs", _sites);
        _deviceZone = (await _js.InvokeAsync<DeviceZone>("deviceTimeZone")).Zone;
        StateHasChanged();
    }

    private void Refresh(Action change) => _ = InvokeAsync(() =>
    {
        if (_destroyed) return;
        change();
        StateHasChanged();
    });

    private void Update(Func<SetupState, SetupState> change)
    {
        _s = change(_s);
        Draft.Current = _s;
        _showErrors = false;
        Prefs.SetPref(PrefKeys.Setup, SetupModel.Persistable(_s));
    }

    // ── where ──

    private async Task Locate()
    {
        _locating = true;
        _gpsError = null;
        try
        {
            var fix = await Location.GetLocation(Locator, Now);
            if (_destroyed) return;
            Update(s => s with { Gps = new GpsState(fix.Position, fix.Accuracy), Where = WhereMode.Gps });
        }
        catch (Exception e)
        {
            if (_destroyed) return;
            _gpsError = e is LocationError ? e.Message : Location.FALLBACK;
            await _box.FocusAsync();
        }
        finally
        {
            _locating = false;
        }

        SchedulePlan();
    }

    private void PickSite(string id)
    {
        Update(s => s with { Where = WhereMode.Demo, DemoSiteId = id });
        SchedulePlan();
    }

    private void UseGps()
    {
        Update(s => s with { Where = WhereMode.Gps });
        SchedulePlan();
    }

    private void UseManual()
    {
        Update(s => s with { Where = WhereMode.Manual });
        SchedulePlan();
    }

    private static string ShortName(SetupDemoSite site) => site.Name.Split('–')[0].Trim();

    // ── the paste box ──

    private static string SourceLabel(LocationSource source) => source switch
    {
        LocationSource.GoogleMapsLink => "Google Maps link",
        LocationSource.GeoLink => "Map link (geo:)",
        LocationSource.OpenstreetmapLink => "OpenStreetMap link",
        _ => "Coordinates",
    };

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"https?://|geo:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkText();

    [GeneratedRegex(@"\W+")]
    private static partial Regex NonWord();

    private static string Squash(string text) => Spaces().Replace(text, "");

    private static bool HasBreaks(string text) => text.Contains('\n') || text.Contains('\r');

    /// <summary>Every change of the box; <paramref name="pasted"/> is the clipboard text of the paste that made it.</summary>
    [JSInvokable]
    public Task OnBoxInput(string shown, bool fromPaste, string? pasted) => InvokeAsync(async () =>
    {
        if (pasted is not null)
        {
            // A pasted place or link REPLACES what the box held, like the Paste button: pasted after leftover text it would
            // otherwise join it.
            var whole = pasted.Trim().Length > 0 ? MapsLink.ParseLocationText(pasted) : null;
            if (whole is LocationFound or LocationNeedsNetwork || (whole is not null && LinkText().IsMatch(pasted)))
            {
                _copied = HasBreaks(pasted) ? pasted : null;
                _pastedText = null;
                var oneLine = pasted.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
                if (shown != oneLine) await SetBox(oneLine);
                ApplyManualText(pasted, now: true);
                StateHasChanged();
                return;
            }

            // Anything else is pasted as usual. Remember its line breaks: a one-line box shows them as spaces, and
            // "Name / address / link" needs them.
            _pastedText = HasBreaks(pasted) ? pasted : null;
        }

        if (_pastedText is not null && Squash(_pastedText) == Squash(shown)) _copied = _pastedText;
        else if (_copied is null || Squash(_copied) != Squash(shown)) _copied = null;
        _pastedText = null;
        ApplyManualText(_copied ?? shown, fromPaste);
        StateHasChanged();
    });

    [JSInvokable]
    public Task OnBoxChange() => InvokeAsync(() =>
    {
        FlushManual();
        StateHasChanged();
    });

    [JSInvokable]
    public Task OnBoxEnter(string shown) => InvokeAsync(() =>
    {
        ApplyManualText(_copied is not null && Squash(_copied) == Squash(shown) ? _copied : shown, now: true);
        FlushManual();
        StateHasChanged();
    });

    private async Task SetBox(string value)
    {
        if (_js is not null) await _js.InvokeVoidAsync("setValue", _box, value);
    }

    private void CancelLookup()
    {
        _lookupSeq++;
        _lookup?.Cancel();
        _lookup = null;
        _lookupWait?.Cancel();
        _lookupRun = null;
    }

    private void CancelError()
    {
        _errorWait?.Cancel();
        _errorRun = null;
    }

    /// <summary>Run what was waiting for a pause in the typing: the short-link lookup, the "not recognised" message.</summary>
    private void FlushManual()
    {
        if (_lookupRun is { } lookup)
        {
            _lookupWait?.Cancel();
            _lookupRun = null;
            lookup();
        }

        if (_errorRun is { } error)
        {
            _errorWait?.Cancel();
            _errorRun = null;
            error();
        }
    }

    private async Task FlushAfter(int ms, CancellationToken cancel)
    {
        try
        {
            await Task.Delay(ms, cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Refresh(FlushManual);
    }

    /// <summary>Read what is in the box (a link, share text or coordinates) and make it the place; a short link is looked up.</summary>
    private void ApplyManualText(string raw, bool now)
    {
        CancelLookup();
        CancelError();
        switch (MapsLink.ParseLocationText(raw))
        {
            case LocationFound found:
                _view = new ManualView(ViewKind.Ok) { Position = found.Position, Name = found.Name, Label = SourceLabel(found.Source), Note = found.Note };
                Update(s => s with { ManualText = MapsLink.RememberableText(raw), ManualName = found.Name ?? "", Where = WhereMode.Manual });
                break;
            case LocationNeedsNetwork link:
                _view = new ManualView(ViewKind.Looking);
                Update(s => s with { ManualText = "", ManualName = "", Where = WhereMode.Manual });
                _lookupRun = () => _ = LookUp(link);
                _lookupWait = new CancellationTokenSource();
                _ = FlushAfter(now ? 0 : 450, _lookupWait.Token);
                break;
            case LocationFailed { Reason: FailReason.Empty }:
                _view = new ManualView(ViewKind.Empty);
                Update(s => s with { ManualText = "", ManualName = "", Where = WhereMode.Manual });
                break;
            case LocationFailed failed:
                // Not a place (yet): say why once the typing pauses, so the message does not flash up on every key.
                _view = new ManualView(ViewKind.Typing);
                Update(s => s with { ManualText = "", ManualName = "", Where = WhereMode.Manual });
                _errorRun = () => _view = new ManualView(ViewKind.Error) { Message = failed.Message };
                _errorWait = new CancellationTokenSource();
                _ = FlushAfter(now ? 0 : 700, _errorWait.Token);
                break;
        }

        SchedulePlan(); // the data a run needs depends on the place
    }

    /// <summary>Ask Google where a short link leads (on the phone). Editing the text cancels it.</summary>
    private async Task LookUp(LocationNeedsNetwork link)
    {
        var ctrl = new CancellationTokenSource();
        _lookup = ctrl;
        var seq = ++_lookupSeq;
        var res = await MapsShortLink.ResolveMapsShortLink(link.Url, _transport, new ResolveOptions { Signal = ctrl.Token, NameHint = link.Name });
        Refresh(() =>
        {
            if (ctrl.IsCancellationRequested || seq != _lookupSeq) return;
            _lookup = null;
            if (res.Found is { } found)
            {
                _view = new ManualView(ViewKind.Ok) { Position = found.Position, Name = found.Name, Label = "Google Maps short link", Note = found.Note };
                // Where stays as it is: the person may have picked a demo site or the GPS while Google was asked, and a late
                // answer must not take the choice back (the row then offers "Use this place").
                Update(s => s with { ManualText = MapsLink.FormatCoordinateText(found.Position), ManualName = found.Name ?? "" });
            }
            else
            {
                _view = new ManualView(ViewKind.Error) { Message = res.Message };
                Update(s => s with { ManualText = "", ManualName = "" });
            }

            SchedulePlan();
        });
    }

    private async Task PasteFromClipboard()
    {
        _pasting = true;
        var clip = await Location.ReadClipboardText(Clipboard);
        _pasting = false;
        if (_destroyed) return;
        if (!clip.Ok)
        {
            CancelError();
            _view = new ManualView(ViewKind.Error) { Message = clip.Message };
            await _box.FocusAsync();
            return;
        }

        await SetBox(clip.Text);
        _copied = clip.Text;
        ApplyManualText(clip.Text, now: true);
    }

    private async Task ClearManual()
    {
        CancelLookup();
        CancelError();
        _copied = null;
        await SetBox("");
        _view = new ManualView(ViewKind.Empty);
        Update(s => s with { ManualText = "", ManualName = "", Where = s.Where == WhereMode.Manual ? WhereMode.Demo : s.Where });
        SchedulePlan();
        await _box.FocusAsync();
    }

    // ── area and detail ──

    private static readonly IReadOnlyList<Option<int>> ExtentOptions = [.. SetupModel.EXTENTS_KM.Select(km => new Option<int>(km, FormattableString.Invariant($"{km} km")))];

    private TierRequest? Tier => SetupModel.TierOf(SettingsModel.PerformanceProfileOf(Settings.Get().Performance).Tier);

    private void SetExtent(int km)
    {
        Update(s => s with { ExtentKm = km });
        SchedulePlan();
        // A finer level may not fit this area: say so at once.
        if (_desktop?.ChosenDetail is not null) _showErrors = _desktop.ChosenDetailRefusal(km) is not null;
    }

    private void SetDetail(Detail detail)
    {
        Update(s => s with { Detail = detail });
        SchedulePlan();
    }

    // ── weather ──

    private static readonly IReadOnlyList<Option<WeatherChoice>> WeatherOptions =
    [
        new(WeatherChoice.Now, "Now", Icon: "online"),
        new(WeatherChoice.Forecast, "Forecast", Icon: "clock"),
        new(WeatherChoice.Past, "Past day", Icon: "history"),
        new(WeatherChoice.Preset, "Preset", Icon: "book"),
        new(WeatherChoice.Replay, "Historic fire", Icon: "flame"),
        new(WeatherChoice.Belt, "Belt kit", Icon: "thermometer"),
        new(WeatherChoice.Manual, "Manual", Icon: "edit"),
    ];

    private static string Intro(WeatherChoice choice) => choice switch
    {
        WeatherChoice.Now => "Live conditions and the forecast from now.",
        WeatherChoice.Forecast => "A future start time from the forecast.",
        WeatherChoice.Past => "Weather that happened on a past day.",
        WeatherChoice.Preset => "Teaching days with typical mountain fire weather.",
        WeatherChoice.Replay => "The weather of a real fire day, as a weather model reconstructed it.",
        WeatherChoice.Belt => "Your belt weather kit readings (dry and wet bulb, wind).",
        _ => "Type the conditions, with an optional wind change.",
    };

    private void SetWeather(WeatherChoice choice)
    {
        Update(s => s with { Weather = choice });
        SchedulePlan();
    }

    private void SetForecast(double time) => Update(s => s with { ForecastTime = SetupModel.RoundTo10(time) });

    private void PickReplay(ReplayOption replay)
    {
        Update(s => s with { ReplayId = replay.Id, DemoSiteId = s.Where == WhereMode.Demo ? replay.SiteId : s.DemoSiteId });
        SchedulePlan();
    }

    private void SetBelt(Func<BeltKit, BeltKit> change) => Update(s => s with { Belt = change(s.Belt) });

    private void SetManual(Func<ManualWeather, ManualWeather> change) => Update(s => s with { Manual = change(s.Manual) });

    private void SetChange(Func<ManualChangeInput, ManualChangeInput> change) => SetManual(m => m with { Change = change(m.Change) });

    private void PickBeaufort(ChangeEventArgs e)
    {
        if (int.TryParse(e.Value as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var force))
            SetBelt(b => b with { WindKmh = WeatherCalc.BeaufortRepresentativeKmh(force) });
    }

    private double OrNow(double time) => time > 0 ? time : Now;

    private static void DateChanged(ChangeEventArgs e, Action<double> onChange)
    {
        var ms = Format.FromZonedInput(e.Value as string ?? "");
        if (double.IsFinite(ms)) onChange(ms);
    }

    private bool SameZone(double value)
    {
        if (_deviceZone.Length == 0 || _deviceZone == Format.DEFAULT_TZ) return true;
        try
        {
            return Format.TzOffsetHours(value) == Format.TzOffsetHours(value, _deviceZone);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }

    private static string Number(double v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Round(double v) => Number(Core.Units.JsRound(v));
    /// <summary>toFixed(0) of JavaScript.</summary>
    private static string Whole(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
    private static string RatingKey(string rating) => Spaces().Replace(rating.ToLowerInvariant(), "-");
    private static readonly Func<double, string> OutOfTen = v => $"{Number(v)} / 10";
    private static readonly Func<double, string> Hours = v => $"{Number(v)} h";

    // ── run ──

    private IReadOnlyList<Option<int>> DurationOptions => [.. SetupModel.DurationChoices(_s.DurationH).Select(h => new Option<int>(h, FormattableString.Invariant($"{h} h")))];

    private void SetDuration(int hours) => Update(s => s with { DurationH = hours });

    private void SetOnline(bool online)
    {
        Update(s => s with { Online = online });
        SchedulePlan();
    }

    private string? DemoSiteForDesktop() => _s.Where == WhereMode.Demo ? _s.DemoSiteId : null;

    // ── data for this run ──

    private void SchedulePlan()
    {
        _planWait?.Cancel();
        _planWait = new CancellationTokenSource();
        _ = PlanAfter(_planWait.Token);
    }

    private async Task PlanAfter(CancellationToken cancel)
    {
        try
        {
            await Task.Delay(200, cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await InvokeAsync(RunPlan);
    }

    private async Task RunPlan()
    {
        if (_destroyed) return;
        var seq = ++_planSeq;
        var s = _s;
        var errors = SetupModel.ValidateSetup(s, Now, _desktop);
        if (errors.Count > 0 && SetupModel.ResolveCentre(s).Error is not null)
        {
            (_planHead, _planRows, _planWarnings, _planNote) = ("Pick a place to see the data this run needs.", [], [], "");
            StateHasChanged();
            return;
        }

        IReadOnlyList<DatasetRecord> records;
        try
        {
            var request = SetupModel.BuildRequest(s, Settings.Get(), Now, _desktop);
            if (_data is null) throw new NotImplementedException("No data planner is registered in this build.");
            records = await _data.Estimate(request);
        }
        catch (Exception e)
        {
            if (seq != _planSeq || _destroyed) return;
            Console.WriteLine($"[FireSim] data plan unavailable: {e.Message}");
            (_planHead, _planRows) = ("The data plan is not available right now.", []);
            StateHasChanged();
            return;
        }

        if (seq != _planSeq || _destroyed) return;
        var sum = SetupModel.PlanSummary(records, s.Online);
        _planHead = $"{sum.Download} · {sum.Offline}";
        _planWarnings = sum.Warnings;
        _planRows = [.. records.Where(r => r.Role is not (DatasetRole.Bundle or DatasetRole.Pack)).Select(r => SetupModel.PlanRowOf(r, s.Online))];
        var mock = Host.Services.ScenarioSource == "mock";
        _planNote = "≈ sizes are estimates of the uncompressed answers (the services usually send less); bundled sizes are exact."
            + (mock ? " This build uses the demo builder: the list is what the full builder would read." : "");
        StateHasChanged();
    }

    private static string RoleWord(DatasetRole role) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(role.ToString());

    private static string PlanLabel(PlanRow r) =>
        $"{r.Title}, {r.Provider}, {r.Badge.Label}{(r.Size.Length > 0 ? $", {r.Size.Replace("≈", "about")}" : "")}";

    // ── offline and storage ──

    private async Task LoadStorage()
    {
        if (_data is null) return;
        StorageView report;
        try
        {
            report = await _data.Report();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[FireSim] storage report unavailable: {e.Message}");
            return;
        }

        Refresh(() => _storage = report);
    }

    private async Task SavePack()
    {
        var s = _s;
        var centre = SetupModel.ResolveCentre(s);
        if (centre.Centre is null)
        {
            _packStatus = centre.Error ?? "";
            return;
        }

        if (!s.Online)
        {
            _packStatus = "Turn on “Use the network” to download an area.";
            return;
        }

        _packAbort?.Cancel();
        var ctrl = _packAbort = new CancellationTokenSource();
        _saving = true;
        try
        {
            if (_data is null) throw new NotImplementedException("Saving an area is not available in this build.");
            var saved = await _data.DownloadAreaPack(
                new AreaWanted(centre.Name ?? "", centre.Centre, s.ExtentKm * 1000, centre.DemoSiteId),
                (fraction, message) => Refresh(() => _packStatus = $"{Round(fraction * 100)} % · {message}"),
                ctrl.Token);
            var size = saved.Bytes > 0 ? $" ({SetupModel.FormatBytes(saved.Bytes)})" : "";
            var missing = saved.Warnings > 0 ? FormattableString.Invariant($" {saved.Warnings} layer(s) could not be downloaded.") : "";
            _packStatus = $"Saved “{saved.Name}”{size} for offline use.{missing}";
            await LoadStorage();
            SchedulePlan();
        }
        catch (Exception e)
        {
            if (!ctrl.IsCancellationRequested) _packStatus = $"Could not save the area: {e.Message}";
        }
        finally
        {
            _saving = false;
        }
    }

    private static string PackSub(StoredArea p) =>
        FormattableString.Invariant($"{SetupModel.FormatBytes(p.Bytes)} · saved {SetupModel.IsoDate(p.CreatedAt)} · {p.ExtentM / 1000} km square");

    private static string StorageSub(StorageView rep)
    {
        var bundled = rep.BundledAvailable ? $" · {SetupModel.FormatBytes(rep.BundledBytes)} bundled with the app" : "";
        return rep.OnDeviceBytes > 0
            ? $"{SetupModel.FormatBytes(rep.OnDeviceBytes)} added by the app ({SetupModel.FormatBytes(rep.CacheBytes)} downloaded copies, {SetupModel.FormatBytes(rep.PackBytes)} saved areas){bundled}"
            : $"Nothing downloaded or saved yet{bundled}";
    }

    private static string ClearSub(StorageView rep) =>
        rep.CacheBytes > 0 ? $"{SetupModel.FormatBytes(rep.CacheBytes)} of downloaded copies; saved areas stay" : "Nothing downloaded yet";

    private void Snack(string text)
    {
        _snack = text;
        _snackId++;
    }

    private async Task DeletePack(StoredArea pack)
    {
        var ok = await Dialogs.Confirm(new ConfirmOptions($"Delete “{pack.Name}”?",
            $"The saved area ({SetupModel.FormatBytes(pack.Bytes)}) is removed from this phone. Builds here then need a signal again. Downloaded copies and the bundled demo sites stay.",
            "Delete")
        { Danger = true });
        if (!ok || _destroyed || _data is null) return;
        // Say what happened: a delete the device refused must not be reported as done.
        bool? done;
        try
        {
            done = await _data.DeleteAreaPack(pack.Id);
        }
        catch (Exception)
        {
            done = null;
        }

        Refresh(() => Snack(done switch
        {
            null => $"Could not delete “{pack.Name}”: the phone refused to remove it",
            true => $"Deleted “{pack.Name}”",
            false => $"“{pack.Name}” was already gone",
        }));
        await LoadStorage();
        Refresh(SchedulePlan);
    }

    private async Task ClearCache(StorageView rep)
    {
        var groups = rep.Caches.Where(g => g.Bytes > 0).ToList();
        var text = $"Removes the stored copies of downloads ({SetupModel.FormatBytes(rep.CacheBytes)}). Saved areas and the bundled demo sites stay. Places you built before need a signal again.";
        var ok = await Dialogs.Confirm(new ConfirmOptions("Clear downloaded map cache?", text, "Clear")
        {
            Danger = true,
            Content = builder =>
            {
                builder.OpenElement(0, "p");
                builder.AddContent(1, text);
                builder.CloseElement();
                builder.OpenElement(2, "ul");
                builder.AddAttribute(3, "class", "dialog-list");
                foreach (var g in groups)
                {
                    builder.OpenElement(4, "li");
                    builder.AddContent(5, $"{g.Title}: {SetupModel.FormatBytes(g.Bytes)}");
                    builder.CloseElement();
                }

                builder.CloseElement();
            },
        });
        if (!ok || _destroyed || _data is null) return;
        double freed = 0;
        var failed = 0;
        foreach (var g in groups)
        {
            try
            {
                freed += await _data.ClearCache(g.Kind);
            }
            catch (Exception)
            {
                failed++;
            }
        }

        var kinds = failed == 1 ? "one kind of stored copy" : FormattableString.Invariant($"{failed} kinds of stored copies");
        Refresh(() => Snack(failed > 0 ? $"Cleared {SetupModel.FormatBytes(freed)}; could not clear {kinds}" : $"Cleared {SetupModel.FormatBytes(freed)}"));
        await LoadStorage();
        Refresh(SchedulePlan);
    }

    // ── the bottom bar ──

    private IReadOnlyList<string> Errors => SetupModel.ValidateSetup(_s, Now, _desktop);

    private string Summary
    {
        get
        {
            var site = DemoSiteList.DEMO_SITES.FirstOrDefault(x => x.Id == _s.DemoSiteId);
            var name = _s.ManualName.Trim();
            var where = _s.Where switch
            {
                WhereMode.Demo => site is null ? "Demo site" : ShortName(site),
                WhereMode.Gps => "My location",
                // The name is isolated: a right-to-left name must not reorder the "6 km · 6 h" after it.
                _ => name.Length > 0 ? $"\u2068{name}\u2069" : "Coordinates",
            };
            var weather = _s.Weather switch
            {
                WeatherChoice.Now => "live weather",
                WeatherChoice.Forecast => $"forecast {(_s.ForecastTime > 0 ? Format.FormatDateTime(_s.ForecastTime) : "")}",
                WeatherChoice.Past => "past weather",
                WeatherChoice.Preset => "preset weather",
                WeatherChoice.Replay => "historic day",
                WeatherChoice.Belt => "belt kit readings",
                _ => "manual weather",
            };
            return FormattableString.Invariant($"{where} · {_s.ExtentKm} km · {_s.DurationH} h · {weather}");
        }
    }

    private Task Build()
    {
        if (Errors.Count > 0)
        {
            _showErrors = true;
            return Task.CompletedTask;
        }

        // On the desktop engine the link is opened first: a wrong code stays here, said next to the code box.
        return _desktop is null ? Run() : RunAfter(_desktop);
    }

    private async Task RunAfter(ISetupDesktop desktop)
    {
        if (await desktop.BeforeBuild(DemoSiteForDesktop()) && !_destroyed) await Run();
    }

    private Task Run()
    {
        var gps = _s.Gps is { } g ? new GeoFix(g.Position.Lat, g.Position.Lon, g.Accuracy, null) : null;
        return Host.BuildAndRun(SetupModel.BuildRequest(_s, Settings.Get(), Now, _desktop), gps);
    }

    public async ValueTask DisposeAsync()
    {
        _destroyed = true;
        _planWait?.Cancel();
        CancelLookup();
        CancelError();
        _packAbort?.Cancel();
        _unsubscribeSettings?.Invoke();
        _unsubscribeDesktop?.Invoke();
        _self?.Dispose();
        if (_js is null) return;
        try
        {
            await _js.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }
    }
}
