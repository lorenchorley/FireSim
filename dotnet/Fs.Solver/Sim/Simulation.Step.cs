// src/sim/simulation.ts, the coupling loop: one atmosphere step, the winds for the fire, spot fires and the callbacks of the embers.
using Fs.Solver.Atmosphere;
using Fs.Solver.Embers;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;

namespace Fs.Solver.Sim;

using Atmos3d = Fs.Solver.Atmosphere.Atmosphere;
using FireStatistics = Fs.Solver.Sim.Stats;
using ScenarioWeather = Fs.Solver.Scenario.Weather;
using MoistureWeather = Fs.Solver.Fuel.Moisture.Weather;

public sealed partial class Simulation
{
    readonly WindFn _windFn;
    readonly TurbFn _turbFn;
    readonly IgniteFn _igniteFn;
    readonly LandingFn _landingFn;
    /// <summary>Wall clock (ms) at the end of the last lap of the step in progress.</summary>
    double _lapMs;

    void Lap(string name)
    {
        double now = _clock();
        _perfMods[name] = _perfMods.GetValueOrDefault(name) + now - _lapMs;
        _perfStats?.AddLap(name, now - _lapMs);
        _lapMs = now;
    }

    void StepOnce()
    {
        double c0 = _clock();
        _stepStartMs = c0;
        _lapMs = c0;
        PerfStats? stats = _perfStats;
        double t = _t;
        double tMs = _startMs + t * 1000;
        SpreadEnvironment env = _env;
        WeatherSeries series = _scenario.Weather; // the forecast: the stable night and the rain read it, not wx
        GridSpec grid = _terrain.Grid;

        // 1 records and scheduled spot ignitions
        ApplyDueRecords(t);
        ApplyPendingSpots(t);
        Lap("records");

        // 2 stamps, weather, stable night (wx is read after the records: a wind direction change replaces it)
        WeatherHour[] hs = _wx.Hours;
        while (_stampIdx < hs.Length - 2 && tMs >= hs[_stampIdx + 1].Time)
        {
            _stampIdx++;
            _atm.SetAmbient(hs[_stampIdx], hs[_stampIdx + 1]);
            _windDirty = true;
        }
        _atm.SetTime(tMs);
        Lap("stamps");
        WeatherHour w = WeatherNow(tMs);
        SolarPosition sunPos = Solar.SolarPosition(tMs, grid.Origin.Lat, grid.Origin.Lon);
        env.Weather = w;
        env.Time = t;
        env.SunElevation = sunPos.Elevation;
        env.LmstHour = Physics.LmstHour(tMs, _lon);
        env.CloudFrac = Clamp01((w.CloudCover ?? 0) / 100);
        bool solarDue = t >= _nextSolar - Eps;
        double? breakEta = null;
        bool breakKnown = false;
        if (solarDue && _tierNow != QualityTier.Fast)
        {
            breakEta = _atm.Diagnostics().Inversion.BreakEta;
            breakKnown = true;
        }
        StableNightInput ni = Night.StableNightInputAt(series, tMs, MoistureWeather.RainBefore(series, tMs, 24));
        if (breakKnown) ni.BreakEta = breakEta;
        Physics.StableNight(_night, ni, Math.Max(0, (tMs - _lastNightMs) / 1000));
        _lastNightMs = tMs;
        _atm.SetNightState(_night);
        Lap("weatherNight");

        // 3 insolation, surface heating, moisture (every 600 s and at t0)
        if (solarDue)
        {
            InsolationResult sun = SolarAt(tMs);
            if (_heatingOn) _atm.SetSurfaceHeating(sun, w, _kbdi, _night);
            double dtM = double.IsFinite(_lastSolarT) ? t - _lastSolarT : 0;
            _moisture.Update(w, sun, Math.Max(0, dtM), MoistureCtx(tMs, sunPos.Elevation, w));
            _testHooks.Moisture?.Invoke(_moisture.Field, _moisture.Availability, t);
            _fire.RefreshMoistureCache(env);
            _lastSolarT = t;
            _nextSolar = (Math.Floor(t / SimParams.SolarIntervalS + Eps) + 1) * SimParams.SolarIntervalS;
            _moistureDirty = false;
        }
        else if (_moistureDirty)
        {
            // Fuel edit: compute the outputs again without advancing the state (dt = 0).
            InsolationResult sun = _lastSun ?? SolarAt(double.IsFinite(_lastSunMs) ? _lastSunMs : tMs, false);
            _moisture.Update(w, sun, 0, MoistureCtx(tMs, sunPos.Elevation, w));
            _testHooks.Moisture?.Invoke(_moisture.Field, _moisture.Availability, t);
            _fire.RefreshMoistureCache(env);
            _moistureDirty = false;
        }
        Lap("solarMoisture");

        // 4 masks and the wind for the fire
        double sector = FsConv.Round(Units.WrapDeg(w.WindDir10) / SimParams.SectorDeg) % FsConv.Round(360 / SimParams.SectorDeg);
        if (t >= _nextMask - Eps || sector != _lastSector)
        {
            _fire.RefreshMasks(env);
            _lastSector = sector;
            if (t >= _nextMask - Eps) _nextMask = (Math.Floor(t / SimParams.MinuteS + Eps) + 1) * SimParams.MinuteS;
            Lap("fireMasks");
        }
        bool fastWind = _tierNow == QualityTier.Fast && SimParams.FastWindIntervalS > 0;
        // Also on every checkpoint boundary: the step after a restore starts there, so both runs compute it again.
        bool cpBoundary = Math.Abs(t / SimParams.CheckpointIntervalS - FsConv.Round(t / SimParams.CheckpointIntervalS)) < 1e-9;
        if (!fastWind || _windDirty || cpBoundary || t >= _nextWind - Eps)
        {
            FireWinds();
            // Next: the step after the next pyrogenic solve (which runs in the step starting on an interval boundary).
            if (fastWind) _nextWind = (Math.Floor(t / SimParams.FastWindIntervalS + Eps) + 1) * SimParams.FastWindIntervalS + 1e-3;
            _windDirty = false;
        }
        Lap("surfaceWind");

        // The step: the tier bound, limited by the user's solver step and by the display step when that is smaller (never
        // below 1 s); the interval to the next boundary (60 s mark or display mark) is split into equal steps.
        double interval = SnapshotStep();
        double userCap = Math.Max(1, Math.Min(_opts.MaxStepS > 0 ? _opts.MaxStepS : double.PositiveInfinity, interval));
        double dtTier = _tierNow == QualityTier.Fast ? _atm.MaxStableDt() : Math.Min(_atm.MaxStableDt(), SimParams.DtMaxS);
        double dtMax = Math.Min(dtTier, userCap);
        // What set the step's length, for the statistics: the user's limit, else the bound the air reports.
        int airLimit = stats is null || _tierNow == QualityTier.Fast ? -1 : userCap < dtTier ? AirLimit.User : ((Atmos3d)_atm).StepLimit();
        double boundary = Math.Min((Math.Floor(t / SimParams.MinuteS + Eps) + 1) * SimParams.MinuteS, (Math.Floor(t / interval + Eps) + 1) * interval);
        double rem = boundary - t;
        double nSteps = Math.Max(1, Math.Ceiling(rem / dtMax - 1e-9));
        double dt = nSteps == 1 ? rem : rem / nSteps;
        double tEnd = nSteps == 1 ? boundary : t + dt;
        _lastDt = dt;

        // 5-6 fire
        _fire.Prepare(env);
        Lap("firePrepare");
        int subs0 = stats is null ? 0 : FireSubCount();
        _fire.Step(dt, env);
        stats?.NoteFireSubSteps(FireSubCount() - subs0);
        foreach (DebrisIgnition d in _fire.TakeDebrisIgnitions()) AddSpot(d.X, d.Y, d.Time, d.Travel, null, d.SourceCell);
        _fire.TakeBreachEvents();
        Lap("fireStep");

        // 7 fire heat of the PREVIOUS step, atmosphere step
        if (_opts.Coupling > 0) _atm.AddFireHeat(grid, _heatPrev, _crownPrev);
        Lap("fireHeat");
        _atm.Step(dt);
        if (airLimit >= 0)
        {
            var a = (Atmos3d)_atm;
            stats!.NoteAirStep(airLimit, a.MaxWindH, a.MaxWindV, a.LastProjection.Iterations);
        }
        _fire.HeatRelease().CopyTo(_heatPrev, 0);
        _fire.CrownShare().CopyTo(_crownPrev, 0);
        Lap("atmosphere");

        // 8 embers
        if (_opts.Embers)
        {
            FireAux aux = _fire.Aux();
            _embers.Emit(_fire.Field, _fuel, _fire.FrontCells(), dt, t, aux);
            _embers.Step(dt, _windFn, _turbFn, _landingFn, _igniteFn);
            Lap("embers");
        }

        // Fields for the looks of the map: they read what this step made and change nothing.
        if (_derivedFields is not null)
        {
            _derivedFields.Step(dt, _fire, env, _windFn);
            Lap("derived");
        }

        // 9 minute tasks, diagnostics, detectors
        if (tEnd >= _nextMinute - Eps)
        {
            _fire.MinuteTasks(env);
            FireAux aux = _fire.Aux();
            FireStatistics.FrontRosBlocks(_fire.Field, aux, SimParams.FrontRosBlock, _frontRos, _frbNx);
            Lap("fireMinute");
            _diag = _atm.Diagnostics();
            _plumeTopAGL = PlumeTop();
            _embers.SetEnvironment(EmberEnv());
            Lap("diagnostics");
            Insight[] ins = _explain.Update(View(tEnd));
            if (ins.Length > 0) _pendingInsights.AddRange(ins);
            _nextMinute = (Math.Floor(tEnd / SimParams.MinuteS + Eps) + 1) * SimParams.MinuteS;
            Lap("explain");
        }

        // 10 advance the clock; snapshots and checkpoints
        _t = tEnd;
        _perfSteps++;
        _perfSim += dt;
        if (_replayTarget > double.NegativeInfinity && _t >= _replayTarget - Eps) _replayTarget = double.NegativeInfinity;
        if (_suppressUntil > double.NegativeInfinity && _t >= _suppressUntil - Eps)
        {
            // The receiver kept the insights up to the suppression horizon: do not send them twice.
            double keep = _suppressUntil;
            _pendingInsights.RemoveAll(i => !(i.Time > keep + Eps));
        }
        if (_t >= _nextSnapshot - Eps)
        {
            _nextSnapshot = NextSnapshotAfter(_t);
            if (_t <= _suppressUntil + Eps || _hooks.Snapshot is null)
            {
                // Not emitted: keep the side effect of a snapshot (the ember overlay rasters decay when read) so that later
                // snapshots stay bitwise identical to an uninterrupted run.
                if (_opts.Embers) _embers.Overlays();
                if (_t <= _suppressUntil + Eps)
                {
                    _pendingInsights = [];
                    _lastSnapT = Math.Max(_lastSnapT, _t);
                }
            }
            else if (CoalesceNow())
            {
                // Too many pictures per wall second: skip this one. Its insights stay pending for the next picture.
                if (_opts.Embers) _embers.Overlays();
            }
            else
            {
                EmitSnapshot(MakeSnapshot(false));
            }
            Lap("snapshot");
        }
        if (_suppressUntil > double.NegativeInfinity && _t > _suppressUntil + Eps) _suppressUntil = double.NegativeInfinity;
        if (_t >= _nextCheckpoint - Eps)
        {
            _nextCheckpoint = (Math.Floor(_t / SimParams.CheckpointIntervalS + Eps) + 1) * SimParams.CheckpointIntervalS;
            _ring.Add(MakeCheckpoint());
            while (_ring.Count > SimParams.CheckpointRing) _ring.RemoveAt(0);
            double bytes = _ring.Sum(x => x.Bytes);
            while (_ring.Count > 1 && bytes > SimParams.CheckpointMaxBytes)
            {
                bytes -= _ring[0].Bytes;
                _ring.RemoveAt(0);
            }
            Lap("checkpoint");
        }
        double cEnd = _clock();
        _perfWall += cEnd - c0;
        _stepStartMs = double.NaN;
        if (stats is not null)
        {
            stats.NoteRecomputed(Math.Max(0, Math.Min(tEnd, _timeReached) - t));
            if (tEnd > _timeReached) _timeReached = tEnd;
            stats.EndStep(c0, cEnd, dt, _t);
        }
    }

    /// <summary>Level-set sub-steps the fire has taken so far.</summary>
    int FireSubCount() => _fire.LevelSet.SubCount;

    /// <summary>Step 4: the winds for the fire, the ridge wind and the near-surface temperature and density on the fire grid.</summary>
    void FireWinds()
    {
        SpreadEnvironment env = _env;
        FireWindContextExt ctx = _windCtx;
        FireAux aux = _fire.Aux();
        ctx.Sep = aux.Sep;
        ctx.FrontDist = aux.FrontDist;
        ctx.FirePowerW = _fire.FirePowerW();
        ctx.PlumeTopAGL = double.IsFinite(_plumeTopAGL) && _plumeTopAGL > 0 ? _plumeTopAGL : 1000;
        ctx.Time = env.Time;
        ctx.Coupling = _opts.Coupling;
        if (_opts.Coupling > 0)
        {
            // The pyrogenic correction on the prepared cells of the last prepare, with their local front normal.
            bool fast = _tierNow == QualityTier.Fast;
            _fire.HeadCells(_headMask, _headDirX, _headDirY, fast ? SimParams.PyroCorrectionMinDirection : SimParams.ResolvedHeadMinDirection);
            ctx.HeadMask = _headMask;
            ctx.HeadDirX = _headDirX;
            ctx.HeadDirY = _headDirY;
        }
        else
        {
            ctx.HeadMask = null;
            ctx.HeadDirX = null;
            ctx.HeadDirY = null;
        }
        GridSpec g = _terrain.Grid;
        _atm.SurfaceWindForFire(g, env.WindU, env.WindV, env.WindBgU, env.WindBgV, env.FireIndU, env.FireIndV, env.URidge, ctx);
        double c1 = _clock();
        _atm.AirAt(g, env.AirT, env.AirRho);
        _u10Valid = false;
        _perfMods["airAt"] = _perfMods.GetValueOrDefault("airAt") + _clock() - c1;
    }

    /// <summary>Plume top (m AGL) for the fire-influence mask: the atmosphere's 1-D plume, else the embers' Briggs height.</summary>
    double PlumeTop()
    {
        AtmosDiagnostics? d = _diag;
        if (d is not null && double.IsFinite(d.PlumeTopASL) && d.FirePowerMW > 0)
        {
            FireAux aux = _fire.Aux();
            int k = aux.HeadIndex >= 0 ? aux.HeadIndex : -1;
            double z0 = k >= 0 ? FsConv.D(_terrain.Elevation[k]) : _terrain.MinElevation;
            double above = d.PlumeTopASL - z0;
            if (above > 0) return above;
        }
        double e = _embers.Stats().PlumeTopAGL;
        return double.IsFinite(e) && e > 0 ? e : double.NaN;
    }

    MoistureContext MoistureCtx(double tMs, double sunEl, WeatherHour w)
    {
        float[] u10 = U10Now();
        float[] tArr = _fire.Field.ArrivalTime;
        byte[] bm = _burntMask;
        double lim = _t + Eps;
        for (int k = 0; k < _n; k++) bm[k] = FsConv.D(tArr[k]) <= lim ? (byte)1 : (byte)0;
        int month = DateTime.UnixEpoch.AddMilliseconds(Math.Truncate(tMs + _lon / 15 * 3.6e6)).Month;
        bool useAirT = _tierNow != QualityTier.Fast && _atm.SpunUp && _opts.MountainPhenomena;
        return new MoistureContext
        {
            Time = tMs,
            LmstHour = Physics.LmstHour(tMs, _lon),
            Month = month,
            SunElevation = sunEl,
            CloudFrac = Clamp01((w.CloudCover ?? 0) / 100),
            U10 = u10,
            AirT = useAirT ? _env.AirT : null,
            Burnt = bm,
            Kbdi = _kbdi,
            Df = _droughtFactor,
            Night = _night,
        };
    }

    /// <summary>|U_bg10| on the fire grid: from the last surface wind call, or restored from a checkpoint.</summary>
    float[] U10Now()
    {
        if (!_u10Valid)
        {
            float[] bgU = _env.WindBgU;
            float[] bgV = _env.WindBgV;
            float[] u10 = _u10;
            for (int k = 0; k < _n; k++)
            {
                double a = FsConv.D(bgU[k]);
                double b = FsConv.D(bgV[k]);
                u10[k] = (float)Math.Sqrt(a * a + b * b);
            }
            _u10Valid = true;
        }
        return _u10;
    }

    /// <summary>Insolation on the fire grid at tMs.</summary>
    InsolationResult SolarAt(double tMs, bool keep = true)
    {
        WeatherSeries series = _scenario.Weather;
        WeatherHour w = ScenarioWeather.WeatherAt(series, tMs);
        double? ghi = ScenarioWeather.GhiAt(series, tMs);
        InsolationResult sun = Solar.Insolation(_terrain, tMs, new InsolationOptions { Ghi = ghi is double g && double.IsFinite(g) ? g : null, CloudCover = w.CloudCover });
        if (keep)
        {
            _lastSun = sun;
            _lastSunMs = tMs;
        }
        return sun;
    }

    /// <summary>What an ember finds where it lands.</summary>
    LandingInfo Landing(double x, double y)
    {
        GridSpec g = _terrain.Grid;
        int k = Grid.CellAt(g, x, y);
        if (k < 0)
        {
            return new LandingInfo
            {
                Moisture = 100, FuelType = FuelType.NonFuel, Burnable = false, Burnt = false, FuelTempC = 20, SurfaceHazard = 0, NearSurfaceHazard = 0,
                Family = FuelFamily.None, Curing = 0, BedWindMs = 0, DistToFront = double.PositiveInfinity, FrontDirX = 0, FrontDirY = 0, RosLocal = 0,
            };
        }
        CellFuelParams p = FuelMapExt.FuelParamsInto(_fuel, k, _scratchFuel);
        FireField f = _fire.Field;
        float[] fd = _fire.Aux().FrontDist;
        double d = FsConv.D(fd[k]);
        // Unit vector from the nearest front to the landing point: the gradient of the distance map.
        int i = k % g.Nx;
        int j = (k - i) / g.Nx;
        double dl = i > 0 ? FsConv.D(fd[k - 1]) : d;
        double dr = i < g.Nx - 1 ? FsConv.D(fd[k + 1]) : d;
        double ddn = j > 0 ? FsConv.D(fd[k - g.Nx]) : d;
        double dup = j < g.Ny - 1 ? FsConv.D(fd[k + g.Nx]) : d;
        double gx = double.IsFinite(dl) && double.IsFinite(dr) ? dr - dl : 0;
        double gy = double.IsFinite(ddn) && double.IsFinite(dup) ? dup - ddn : 0;
        double gn = FsMath.Hypot(gx, gy);
        if (gn > 0)
        {
            gx /= gn;
            gy /= gn;
        }
        double wrf = p.Wrf > 0 ? p.Wrf : 1;
        double ub = FsMath.Hypot(FsConv.D(_env.WindBgU[k]), FsConv.D(_env.WindBgV[k]));
        return new LandingInfo
        {
            Moisture = FsConv.D(_moisture.Field[k]),
            FuelType = p.Type,
            Burnable = p.Family != FuelFamily.None && f.BurnState[k] != (byte)BurnState.NonFlammable,
            Burnt = f.ArrivalTime[k] < float.PositiveInfinity,
            FuelTempC = FsConv.D(_moisture.FuelTemp[k]),
            SurfaceHazard = p.FhsS,
            NearSurfaceHazard = p.FhsNs,
            Family = p.Family,
            Curing = p.Curing,
            BedWindMs = ub / (2 * wrf),
            DistToFront = d,
            FrontDirX = gx,
            FrontDirY = gy,
            RosLocal = FireStatistics.FrontRosAt(g, _frontRos, SimParams.FrontRosBlock, _frbNx, _frbNy, k),
        };
    }

    /// <summary>Step 1: spot ignitions scheduled by the ember model in the previous step.</summary>
    void ApplyPendingSpots(double t)
    {
        if (_pendingSpots.Count == 0) return;
        List<PendingSpot> list = _pendingSpots;
        _pendingSpots = [];
        foreach (PendingSpot s in list) AddSpot(s.X, s.Y, t, s.Travel, s.Prov, s.Prov.SourceCell);
    }

    /// <summary>Ignite a spot fire (ember or debris) and record it with its provenance when the cell caught.</summary>
    void AddSpot(double x, double y, double time, double travel, SpotProvenance? prov, int sourceCell)
    {
        GridSpec g = _terrain.Grid;
        int k = Grid.CellAt(g, x, y);
        double distance = k >= 0 ? FsConv.D(_fire.Aux().FrontDist[k]) : double.NaN;
        // Debris ignitions were already applied by the fire model; ember spots are ignited here.
        if (prov is not null && !_fire.IgniteAt(x, y, time, SpreadDriver.Spotting)) return;
        if (prov is null && k >= 0 && !(_fire.Field.ArrivalTime[k] < float.PositiveInfinity)) return;
        int si = sourceCell >= 0 && sourceCell < _n ? sourceCell % g.Nx : -1;
        int sj = si >= 0 ? (sourceCell - si) / g.Nx : -1;
        _spots.Add(new SpotFire
        {
            Id = _nextSpotId++,
            X = x,
            Y = y,
            Time = time,
            Distance = double.IsFinite(distance) ? distance : travel,
            Travel = travel,
            EmberClass = prov?.EmberClass ?? EmberClass.Heavy,
            SourceX = si >= 0 ? g.X0 + si * g.CellSize : null,
            SourceY = si >= 0 ? g.Y0 + sj * g.CellSize : null,
            MaxHeightAGL = prov?.MaxHeightAGL,
            FlightTime = prov?.FlightTime,
            LandingMoisture = prov?.LandingMoisture,
            PIgnite = prov?.PIgnite,
            LeeEddy = prov?.LeeEddy,
            RidgeDrop = prov?.RidgeDrop,
        });
    }
}
