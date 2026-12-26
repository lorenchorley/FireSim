// src/sim/simulation.ts, the records: user actions, when they apply, what they change, and the live settings.
using System.Text;
using Fs.Solver.Atmosphere;
using Fs.Solver.Embers;
using Fs.Solver.Fuel;
using Fs.Solver.Scenario;

namespace Fs.Solver.Sim;

using ScenarioWeather = Fs.Solver.Scenario.Weather;

public sealed partial class Simulation
{
    SimRecord AddRecord(RecordBody body, double time)
    {
        var r = new SimRecord { Seq = _recordSeq++, Time = time, Body = body };
        _records.Add(r.Seq, r);
        return r;
    }

    /// <summary>A user record: a time before now rewinds to it; checkpoints after it are dropped.</summary>
    void AddUserRecord(RecordBody body, double time)
    {
        double now = LogicalNow;
        AddRecord(body, time);
        if (!_ready) return;
        DropCheckpointsAfter(time);
        if (time < _t - Eps)
        {
            Rewind(time);
        }
        else if (time < now - Eps)
        {
            // A replay is running and has not reached the record yet: results after it will differ.
            _suppressUntil = Math.Min(_suppressUntil, time);
            NotifyRewound(time);
        }
    }

    /// <summary>
    /// Delete the records that match as if they had never been made: when one had been applied, the latest checkpoint
    /// &lt;= its time is restored and the run is repeated to the current logical time without it. False when none matches.
    /// A wind direction change reaches the explain engine from its madeAt, so for it "its time" is WindRerunFrom.
    /// </summary>
    bool UndoRecords(Func<SimRecord, bool> match)
    {
        double t = double.PositiveInfinity;
        bool applied = false;
        foreach (SimRecord r in _records.Values.ToArray())
        {
            if (!match(r)) continue;
            double? wind = r.Body is RecordBody.Edit { ScenarioEdit: WindDirectionEdit w } ? WindDirection.WindRerunFrom(w) : null;
            t = Math.Min(t, wind ?? r.Time);
            if (_appliedSet.Contains(r.Seq) || (wind is double from && from < _t - Eps)) applied = true;
            _records.Remove(r.Seq);
        }
        if (!double.IsFinite(t)) return false;
        if (!_ready) return true;
        double now = LogicalNow;
        if (!applied)
        {
            // Not applied yet. If a replay is under way the results the receiver holds after t were computed with it.
            if (t < now - Eps)
            {
                DropCheckpointsAfter(t);
                _suppressUntil = Math.Min(_suppressUntil, t);
                NotifyRewound(t);
            }
            return true;
        }
        SimCheckpoint? cp = CheckpointAtOrBefore(t);
        if (cp is null) return true;
        double pending = _suppressUntil > _t + Eps ? _suppressUntil : double.PositiveInfinity;
        DropCheckpointsAfter(cp.Time);
        Restore(cp);
        _replayTarget = now > _t + Eps ? now : double.NegativeInfinity;
        _suppressUntil = Math.Min(pending, t);
        NotifyRewound(t);
        return true;
    }

    void MarkApplied(int seq)
    {
        _applied.Add(seq);
        _appliedSet.Add(seq);
    }

    static List<SimRecord> SortedRecords(IEnumerable<SimRecord> records)
    {
        var list = records.ToList();
        list.Sort(Records.RecordOrder); // a total order (time, then insertion)
        return list;
    }

    /// <summary>Step 1: records with time &lt;= t in (time, seq) order.</summary>
    void ApplyDueRecords(double t)
    {
        List<SimRecord>? due = null;
        for (int i = 0; i < _records.Count; i++)
        {
            SimRecord r = _records.GetAt(i).Value;
            if (r.Time <= t + Eps && !_appliedSet.Contains(r.Seq)) (due ??= []).Add(r);
        }
        if (due is null) return;
        due.Sort(Records.RecordOrder);
        foreach (SimRecord r in due) ApplyRecord(r, t);
    }

    void ApplyRecord(SimRecord r, double t)
    {
        RecordBody b = r.Body;
        (FuelEdit[] Fuel, WindEdit[] Wind, WindDirectionEdit[] WindDirection) before =
            b is RecordBody.Edit or RecordBody.RemoveEdit ? Records.ActiveEdits(_records, _applied) : ([], [], []);
        MarkApplied(r.Seq);
        switch (b)
        {
            case RecordBody.Ignite ignite:
                _fire.Ignite(ignite.Ignition);
                break;
            case RecordBody.Edit edit:
                if (edit.ScenarioEdit is FuelEdit fuelEdit)
                {
                    bool replaces = before.Fuel.Any(e => e.Id == fuelEdit.Id);
                    if (replaces) RebuildFuel(Records.ActiveEdits(_records, _applied).Fuel);
                    else
                    {
                        Edits.ApplyFuelEdit(_fuel, fuelEdit, _fuelBase, _history, _startMs);
                        AfterFuelChange(Edits.CellsInBrush(_fuel.Grid, fuelEdit.Shape));
                    }
                }
                else if (edit.ScenarioEdit is WindDirectionEdit) WindChanged(t);
                else SetWindEdits(Records.ActiveEdits(_records, _applied).Wind);
                break;
            case RecordBody.RemoveEdit remove:
            {
                bool wasFuel = before.Fuel.Any(e => e.Id == remove.Id);
                bool wasWind = before.Wind.Any(e => e.Id == remove.Id);
                bool wasTurn = before.WindDirection.Any(e => e.Id == remove.Id);
                var after = Records.ActiveEdits(_records, _applied);
                if (wasFuel) RebuildFuel(after.Fuel);
                if (wasWind) SetWindEdits(after.Wind);
                if (wasTurn) WindChanged(t);
                break;
            }
            case RecordBody.Option option:
                ApplyOption(option.Key, option.Value);
                break;
            case RecordBody.Quality quality:
                SwitchTier(quality.Tier, t);
                break;
        }
    }

    /// <summary>A wind direction change was applied or removed at step time t: make wx again and, if it differs, bind the stamp pair again.</summary>
    void WindChanged(double t)
    {
        if (RefreshWx()) RebindWind(_startMs + t * 1000);
    }

    /// <summary>The identity of a list of wind direction changes.</summary>
    static string TurnKey(IReadOnlyList<WindDirectionEdit> list)
    {
        var s = new StringBuilder();
        foreach (WindDirectionEdit e in list)
        {
            JsText.Quote(s, e.Id);
            s.Append(',').Append(JsText.Number(e.Dir)).Append(',').Append(JsText.Number(e.Time)).Append(';');
        }
        return s.ToString();
    }

    /// <summary>
    /// wx = the forecast with the wind direction changes of the applied records (application order). False when they are the
    /// ones it was made from. With no change wx is the forecast object itself.
    /// </summary>
    bool RefreshWx()
    {
        WindDirectionEdit[] list = Records.ActiveEdits(_records, _applied).WindDirection;
        string key = TurnKey(list);
        if (key == _wxKey) return false;
        _wxKey = key;
        _wx = list.Length > 0 ? WindDirection.ApplyWindDirection(_scenario.Weather, _startMs, list) : _scenario.Weather;
        return true;
    }

    /// <summary>
    /// The stamps moved: find the pair around tMs in the new series and give it to the atmosphere, which keeps the solved
    /// stamps whose time and values are unchanged.
    /// </summary>
    void RebindWind(double tMs)
    {
        WeatherHour[] hs = _wx.Hours;
        _stampIdx = Math.Max(0, Math.Min(ScenarioWeather.StampIndex(hs, tMs), hs.Length - 2));
        _atm.SetAmbient(hs[_stampIdx], hs[Math.Min(_stampIdx + 1, hs.Length - 1)]);
        _windDirty = true;
    }

    /// <summary>The forecast's weather at tMs, with the wind direction (10 m, profile, levels) of wx while a change is active.</summary>
    WeatherHour WeatherNow(double tMs)
    {
        WeatherHour w = ScenarioWeather.WeatherAt(_scenario.Weather, tMs);
        if (ReferenceEquals(_wx, _scenario.Weather)) return w;
        WeatherHour d = ScenarioWeather.WeatherAt(_wx, tMs);
        w.WindDir10 = d.WindDir10;
        if (d.WindProfile is not null) w.WindProfile = d.WindProfile;
        if (d.PressureLevels is not null) w.PressureLevels = d.PressureLevels;
        return w;
    }

    /// <summary>A wind direction change starts on a whole minute (the step grid follows the display step: it must not move it).</summary>
    ScenarioEdit WholeMinute(ScenarioEdit edit)
    {
        if (edit is not WindDirectionEdit turn) return edit;
        double time = WindDirection.WindDirectionTime(turn.Time, _duration);
        if (time == turn.Time) return edit;
        var copy = (WindDirectionEdit)turn.Copy();
        copy.Time = time;
        return copy;
    }

    static string WindKey(IReadOnlyList<WindEdit> list)
    {
        var s = new StringBuilder("[");
        foreach (WindEdit e in list)
        {
            JsText.Quote(s, e.Id);
            foreach (double v in (ReadOnlySpan<double>)[e.X, e.Y, e.Radius, e.Speed, e.Dir, e.Time]) s.Append(',').Append(JsText.Number(v));
            s.Append(';');
        }
        return s.ToString();
    }

    /// <summary>Hand the active wind edits to the atmosphere when they changed.</summary>
    void SetWindEdits(WindEdit[] list)
    {
        string key = WindKey(list);
        if (key == _atmWindKey) return;
        _atmWindKey = key;
        _atm.SetWindEdits(list, _startMs);
        _windDirty = true;
    }

    void ApplyOption(SimOptionKey key, SimOptionValue value)
    {
        switch (key)
        {
            case SimOptionKey.Coupling:
            {
                double c = Math.Max(0, Math.Min(1.5, NumberOf(value)));
                _opts.Coupling = double.IsFinite(c) ? c : 1;
                _atm.SetCoupling(_opts.Coupling);
                UpdatePyrogenic();
                break;
            }
            case SimOptionKey.Embers:
                _opts.Embers = FlagOf(value);
                break;
            case SimOptionKey.MountainPhenomena:
                _opts.MountainPhenomena = FlagOf(value);
                _env.MountainPhenomena = _opts.MountainPhenomena;
                _embers.SetEnvironment(new EmberEnvironment { MountainPhenomena = _opts.MountainPhenomena });
                break;
            case SimOptionKey.MaxEmbers:
            {
                double m = Math.Floor(NumberOf(value));
                if (m > 0)
                {
                    int max = m < int.MaxValue ? FsConv.ToInt32(m) : int.MaxValue;
                    _opts.MaxEmbersUser = max;
                    _embers.SetMaxEmbers(max);
                }
                break;
            }
            case SimOptionKey.MaxStepS:
            {
                double m = NumberOf(value);
                _opts.MaxStepS = double.IsFinite(m) && m > 0 ? m : 0;
                break;
            }
            case SimOptionKey.SnapshotInterval:
                // Normally applied at once by SetOption; a stored record is honoured too.
                SetSnapshotInterval(NumberOf(value));
                break;
        }
    }

    void UpdatePyrogenic()
    {
        _windDirty = true;
        _env.Coupling = _opts.Coupling;
        _env.PyrogenicOn = _tierNow == QualityTier.Fast && _opts.Coupling > 0;
        _windCtx.Coupling = _opts.Coupling;
    }

    int MaxEmbersNow() => _opts.MaxEmbersUser ?? SimParams.MaxEmbersByTier(_tierNow);

    // The display step

    double SnapshotStep()
    {
        double i = _simOptions.SnapshotInterval;
        return i > 0 ? i : SimOptions.Default().SnapshotInterval;
    }

    /// <summary>First multiple of the display step after t (float-safe).</summary>
    double NextSnapshotAfter(double t)
    {
        double i = SnapshotStep();
        return (Math.Floor(t / i + Eps) + 1) * i;
    }

    void SetSnapshotInterval(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0) return;
        _simOptions.SnapshotInterval = Math.Max(1, Math.Min(3600, seconds));
        _nextSnapshot = NextSnapshotAfter(_t);
    }

    /// <summary>Tell the receiver that results after time are stale and note it in the statistics.</summary>
    void NotifyRewound(double time)
    {
        if (_perfStats is { } stats)
        {
            stats.NoteRewind();
            double from = _restoredAt;
            _restoredAt = double.NaN;
            bool restored = double.IsFinite(from);
            stats.Event(
                restored ? PerfEventKind.Restore : PerfEventKind.Rewind,
                _t,
                restored
                    ? $"Rewound to {EngineInfoText.FormatSimTime(time)}: restored the checkpoint at {EngineInfoText.FormatSimTime(from)} and ran forward again."
                    : $"Rewound to {EngineInfoText.FormatSimTime(time)}: nothing was computed after it, so nothing was restored.");
        }
        _hooks.Rewound?.Invoke(time);
    }

    // Fuel edits

    /// <summary>Rebuild the working fuel map in place from the base and an ordered edit list (removals and replacements).</summary>
    void RebuildFuel(IReadOnlyList<FuelEdit> list)
    {
        FuelMapExt fresh = FuelMapExt.CloneFuelMap(_fuelBase);
        foreach (FuelEdit e in list) Edits.ApplyFuelEdit(fresh, e, _fuelBase, _history, _startMs);
        FuelMapExt d = _fuel;
        d.Type = Into(d.Type, fresh.Type, (byte)0)!;
        d.SurfaceHazard = Into(d.SurfaceHazard, fresh.SurfaceHazard, float.NaN)!;
        d.NearSurfaceHazard = Into(d.NearSurfaceHazard, fresh.NearSurfaceHazard, float.NaN)!;
        d.NearSurfaceHeight = Into(d.NearSurfaceHeight, fresh.NearSurfaceHeight, float.NaN)!;
        d.ElevatedHazard = Into(d.ElevatedHazard, fresh.ElevatedHazard, float.NaN)!;
        d.ElevatedHeight = Into(d.ElevatedHeight, fresh.ElevatedHeight, float.NaN)!;
        d.BarkHazard = Into(d.BarkHazard, fresh.BarkHazard, float.NaN)!;
        d.SurfaceLoad = Into(d.SurfaceLoad, fresh.SurfaceLoad, float.NaN)!;
        d.NearSurfaceLoad = Into(d.NearSurfaceLoad, fresh.NearSurfaceLoad, float.NaN)!;
        d.ElevatedLoad = Into(d.ElevatedLoad, fresh.ElevatedLoad, float.NaN)!;
        d.BarkLoad = Into(d.BarkLoad, fresh.BarkLoad, float.NaN)!;
        d.CanopyHeight = Into(d.CanopyHeight, fresh.CanopyHeight, float.NaN)!;
        d.CanopyCover = Into(d.CanopyCover, fresh.CanopyCover, float.NaN)!;
        d.Curing = Into(d.Curing, fresh.Curing, float.NaN)!;
        d.TimeSinceFire = Into(d.TimeSinceFire, fresh.TimeSinceFire, float.NaN)!;
        d.LastFireKind = Into(d.LastFireKind, fresh.LastFireKind, (byte)0)!;
        d.FuelClass = Into(d.FuelClass, fresh.FuelClass, (byte)0);
        d.Wrf = Into(d.Wrf, fresh.Wrf, float.NaN);
        d.CanopyLoad = Into(d.CanopyLoad, fresh.CanopyLoad, float.NaN);
        d.CanopyHeightEff = Into(d.CanopyHeightEff, fresh.CanopyHeightEff, float.NaN);
        d.Flags = Into(d.Flags, fresh.Flags, (ushort)0);
        d.MoistureOffset = Into(d.MoistureOffset, fresh.MoistureOffset, float.NaN);
        d.FireCount30 = Into(d.FireCount30, fresh.FireCount30, (byte)0);
        d.FireCountTfi = Into(d.FireCountTfi, fresh.FireCountTfi, (byte)0);
        d.BreakWidth = Into(d.BreakWidth, fresh.BreakWidth, float.NaN);
        d.FaBlendW = Into(d.FaBlendW, fresh.FaBlendW, float.NaN);
        d.CellContext = Into(d.CellContext, fresh.CellContext, (byte)0);
        d.SyntheticBurnTime = Into(d.SyntheticBurnTime, fresh.SyntheticBurnTime, double.NaN);
        d.Severity = Into(d.Severity, fresh.Severity, (byte)0);
        AfterFuelChange(null);
    }

    /// <summary>
    /// Copy src into dst in place. An array that only dst has was created by an earlier edit: fill it with the value of
    /// "absent in the base".
    /// </summary>
    static T[]? Into<T>(T[]? dst, T[]? src, T absent)
    {
        if (src is null)
        {
            if (dst is not null) Array.Fill(dst, absent);
            return dst;
        }
        if (dst is null || dst.Length != src.Length) return src;
        Array.Copy(src, dst, src.Length);
        return dst;
    }

    void AfterFuelChange(int[]? cells)
    {
        if (cells is { Length: 0 }) return;
        _spreadUse = null;
        _fire.RefreshFuel(cells);
        _moisture.RefreshFuel(cells);
        _explain.RefreshFuel();
        _moistureDirty = true;
    }
}
