// What the model card, the statistics and the Data sets screens read of the run on screen (the closures that
// src/ui/app.ts and screens/debugStats.ts take from the simulation screen).
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Fs.App.Screens.Sim;

public sealed class SimRunReport(SimSession session, Fs.Map.SceneView view, string? qualityAsk, DesktopSlot link) : IRunReport
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private bool _closed;

    public void Close() => _closed = true;

    public SimSnapshot? Snapshot => session.State.Get().Snapshot;
    public double? HistoryBudgetBytes => session.Snapshots.MaxBytes;
    public bool Computing => session.State.Get().Computing;
    public string? QualityAsk => qualityAsk;

    /// <summary>The run computes on a desktop, and was not started again on this device.</summary>
    public bool OnDesktop => link.Get().Run is { Restarted: false };

    public DesktopFacts? Desktop => link.Get().Run is { } r
        ? new DesktopFacts(r.Name, DesktopWords.CoresWords(r.Cores), DesktopWords.EngineWhereText(r.Name, r.Cores, r.Node, r.RttMs(), r.Closed, r.Restarted), r.Closed, r.Restarted)
        : null;

    public RunDetail? Detail
    {
        get
        {
            var sc = session.Scenario;
            if (DesktopDetailChoice.LevelOf(sc.Options) is not { } level) return null;
            var (value, note) = DesktopDetail.StatsWords(level, sc.Terrain.Grid.CellSize, sc.Options.MaxEmbers);
            return new RunDetail(DesktopDetail.RunLabel(level), value, note);
        }
    }

    public PlaybackFacts? Playback
    {
        get
        {
            var s = session.State.Get();
            var pace = s.Pace is { } p ? new PaceFacts(Layers.Word(p.Level), p.Achieved, p.WaitingShare) : null;
            return new PlaybackFacts(s.Playing, s.ViewTime, s.HeadTime, s.Speed, s.SeekTarget is not null, s.Reviewing, pace, s.WorkerSpeed);
        }
    }

    public StoreFacts? Store
    {
        get
        {
            var st = session.Snapshots;
            return new StoreFacts(st.TotalBytes, st.MaxBytes, st.KeyframeCount, st.KeyframeBytes, st.NewestBytes, st.Size, st.Spacing, st.DisplayStep, st.Range());
        }
    }

    public async Task<ViewFacts?> ViewFacts()
    {
        if (_closed) return null;
        try
        {
            var is3d = view.Kind == "3d";
            return new ViewFacts(
                Read<FrameStatsInfo>(await view.FrameStats()), Read<QualityInfo>(await view.QualityInfo()), Read<TerrainDrawStats>(await view.TerrainStats()),
                is3d, Read<WindGlyphStats>(await view.WindGlyphStats()));
        }
        catch (Exception e) when (e is JSDisconnectedException or JSException or ObjectDisposedException)
        {
            return null;
        }
    }

    public async Task<ShowTarget[]> DatasetTargets(string? layerId, string? overlay, string status, bool hasImagery)
    {
        if (_closed) return [];
        try
        {
            return await view.Handle.InvokeAsync<ShowTarget[]>("datasetTargets", layerId, overlay, status, hasImagery);
        }
        catch (Exception e) when (e is JSDisconnectedException or JSException or ObjectDisposedException)
        {
            return [];
        }
    }

    public async Task<bool> HeatPreview(ElementReference host, string overlay, string title)
    {
        if (_closed) return false;
        try
        {
            return await view.HeatPreview(host, overlay, title);
        }
        catch (Exception e) when (e is JSDisconnectedException or JSException or ObjectDisposedException)
        {
            return false;
        }
    }

    private static T? Read<T>(JsonElement? value)
        where T : class =>
        value is { ValueKind: JsonValueKind.Object } v ? v.Deserialize<T>(Json) : null;
}
