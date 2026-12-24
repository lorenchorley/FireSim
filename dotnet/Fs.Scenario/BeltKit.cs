// src/scenario/beltKit.ts: the belt weather kit and weather typed by hand.
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Scenario;
using Fs.Solver.Terrain;
using Weather = Fs.Solver.Scenario.Weather;

namespace Fs.Scenario;

public sealed class BeltKitInput
{
    public required double DryBulb { get; set; }
    public required double WetBulb { get; set; }
    /// <summary>Hand-held wind speed (km/h, about 2 m).</summary>
    public required double WindKmh { get; set; }
    /// <summary>Wind direction FROM (deg).</summary>
    public required double WindDir { get; set; }
    /// <summary>Unix ms of the reading.</summary>
    public required double Time { get; set; }
    public double? PressureHpa { get; set; }
    public BeltExposure? Exposure { get; set; }
    public double? Elevation { get; set; }
    public LatLon? Location { get; set; }
    public double? CloudCover { get; set; }
    public BeltKitInput Copy() => (BeltKitInput)MemberwiseClone();
}

/// <summary>A belt-kit reading in model quantities.</summary>
public sealed class BeltKitReading
{
    public required double Time { get; set; }
    public required double Temperature { get; set; }
    public required double RelativeHumidity { get; set; }
    public required double DewPoint { get; set; }
    public required double WindSpeed10 { get; set; }
    public required double WindDir10 { get; set; }
    public required double PressureHpa { get; set; }
    public required BeltExposure Exposure { get; set; }
    public double? Elevation { get; set; }
    public LatLon? Location { get; set; }
    public double? CloudCover { get; set; }
}

/// <summary>One reading typed by hand, in model units.</summary>
public sealed class ManualReading
{
    public required double Time { get; set; }
    public required double Temperature { get; set; }
    public required double RelativeHumidity { get; set; }
    public required double WindSpeed10 { get; set; }
    public required double WindDir10 { get; set; }
    public double? DewPoint { get; set; }
    public double? WindGust10 { get; set; }
    public double? CloudCover { get; set; }
}

public sealed class ManualSeriesOptions
{
    public required LatLon Location { get; set; }
    public double? SourceElevation { get; set; }
    /// <summary>Run window: the first and last readings are held out to it (unix ms).</summary>
    public required double From { get; set; }
    public required double To { get; set; }
    public double? CloudCover { get; set; }
    public double? DroughtFactor { get; set; }
    public double? Kbdi { get; set; }
    /// <summary>Manual or BeltKit.</summary>
    public WeatherSourceKind? Kind { get; set; }
    public string? Source { get; set; }
    public string? Timezone { get; set; }
    public ManualSeriesOptions Copy() => (ManualSeriesOptions)MemberwiseClone();
}

public static class BeltKit
{
    const double H = 3.6e6;

    public static double KbdiFromDf(double df) => Drought.KbdiFromDf(df);

    /// <summary>Relative humidity (%) from dry and wet bulb (°C) at station pressure (hPa). NaN if the wet bulb is warmer.</summary>
    public static double PsychrometerRh(double dryC, double wetC, double pressureHpa)
    {
        if (!double.IsFinite(dryC) || !double.IsFinite(wetC) || wetC > dryC + 0.05) return double.NaN;
        double A = ScenarioParams.PsychroA * (1 + ScenarioParams.PsychroB * wetC);
        double e = Physics.Esat(wetC) - A * pressureHpa * (dryC - wetC);
        return Units.Clamp(100 * e / Physics.Esat(dryC), 0, 100);
    }

    /// <summary>10 m open wind (m/s) from a hand-held reading (km/h).</summary>
    public static double KitWindTo10m(double windKmh, BeltExposure exposure = BeltExposure.Open) => Math.Max(0, windKmh) / 3.6 * ScenarioParams.BeltWindRatio(exposure);

    /// <summary>Converts a belt-kit reading. Throws for an impossible wet bulb.</summary>
    public static BeltKitReading BeltKitReading(BeltKitInput inp)
    {
        BeltExposure exposure = inp.Exposure ?? BeltExposure.Open;
        double p = inp.PressureHpa ?? Physics.PressureIsa(inp.Elevation ?? 0);
        double rh = PsychrometerRh(inp.DryBulb, inp.WetBulb, p);
        if (!double.IsFinite(rh)) throw new ArgumentOutOfRangeException(null, "Belt kit: the wet bulb must not read warmer than the dry bulb.");
        var @out = new BeltKitReading
        {
            Time = inp.Time,
            Temperature = inp.DryBulb,
            RelativeHumidity = rh,
            DewPoint = Physics.DewPointC(inp.DryBulb, rh),
            WindSpeed10 = KitWindTo10m(inp.WindKmh, exposure),
            WindDir10 = Units.WrapDeg(inp.WindDir),
            PressureHpa = p,
            Exposure = exposure,
        };
        if (inp.Elevation != null) @out.Elevation = inp.Elevation;
        if (inp.Location != null) @out.Location = inp.Location.Copy();
        if (inp.CloudCover is { } cloud) @out.CloudCover = Units.Clamp(cloud, 0, 100);
        return @out;
    }

    /// <summary>Drought inputs of a manual run.</summary>
    public static (double Df, double Kbdi, List<string> Warnings) ManualDrought(double? df = null, double? kbdi = null)
    {
        bool okDf = df is { } a && double.IsFinite(a);
        bool okK = kbdi is { } b && double.IsFinite(b);
        if (okDf && okK) return (Units.Clamp(df!.Value, 0, 10), Units.Clamp(kbdi!.Value, 0, 203.2), []);
        if (okDf)
        {
            double d = Units.Clamp(df!.Value, 0, 10);
            double k = KbdiFromDf(d);
            return (d, k, [Messages.KbdiFromDf(d, k)]);
        }
        if (okK)
        {
            double k = Units.Clamp(kbdi!.Value, 0, 203.2);
            return (Drought.DroughtFactorFromX(k, Math.Min(1, Drought.DroughtXLimit(k))), k, []);
        }
        return (ScenarioParams.DefaultDf, ScenarioParams.DefaultKbdi, [Messages.DroughtDefaults]);
    }

    /// <summary>A manual series from readings: sorted, one stamp each, the ends held out to [from, to].</summary>
    public static (WeatherSeries Series, List<string> Warnings) ManualSeriesFromReadings(IReadOnlyList<ManualReading> readings, ManualSeriesOptions o)
    {
        if (readings.Count == 0) throw new ArgumentOutOfRangeException(null, "Manual weather: at least one reading is needed.");
        var warnings = new List<string>();
        // Stable, as Array.prototype.sort is.
        ManualReading[] sorted = [.. readings.OrderBy(r => r.Time)];
        double? cloudDefault = o.CloudCover;
        if (cloudDefault == null && sorted.All(r => r.CloudCover == null)) warnings.Add(Messages.ManualNoCloud);
        var hours = new List<WeatherHour>();
        foreach (ManualReading r in sorted)
        {
            WeatherHour h = ToHour(r, cloudDefault ?? 0);
            if (hours.Count > 0 && hours[^1].Time == h.Time) hours[^1] = h;
            else hours.Add(h);
        }
        HoldEnds(hours, o.From, o.To);
        var series = new WeatherSeries
        {
            Kind = o.Kind ?? WeatherSourceKind.Manual,
            Source = o.Source ?? (o.Kind == WeatherSourceKind.BeltKit ? "Belt weather kit readings" : "Manual entry"),
            Location = o.Location.Copy(),
            Timezone = o.Timezone ?? ScenarioParams.Timezone,
            Hours = [.. hours],
        };
        if (o.SourceElevation != null) series.SourceElevation = o.SourceElevation;
        var d = ManualDrought(o.DroughtFactor, o.Kbdi);
        series.DroughtFactor = d.Df;
        series.Kbdi = d.Kbdi;
        series.RainLast20 = new double[20];
        warnings.AddRange(d.Warnings);
        return (series, warnings);
    }

    static WeatherHour ToHour(ManualReading r, double cloud)
    {
        double rh = Units.Clamp(r.RelativeHumidity, 1, 100);
        var h = new WeatherHour
        {
            Time = r.Time,
            Temperature = r.Temperature,
            RelativeHumidity = rh,
            DewPoint = r.DewPoint ?? Physics.DewPointC(r.Temperature, rh),
            WindSpeed10 = Math.Max(0, r.WindSpeed10),
            WindDir10 = Units.WrapDeg(r.WindDir10),
            CloudCover = Units.Clamp(r.CloudCover ?? cloud, 0, 100),
            Precipitation = 0,
        };
        if (r.WindGust10 != null) h.WindGust10 = r.WindGust10;
        return h;
    }

    static void HoldEnds(List<WeatherHour> hours, double from, double to)
    {
        WeatherHour first = hours[0];
        if (double.IsFinite(from) && from < first.Time)
        {
            WeatherHour h = first.Copy();
            h.Time = from;
            hours.Insert(0, h);
        }
        WeatherHour last = hours[^1];
        if (double.IsFinite(to) && to > last.Time)
        {
            WeatherHour h = last.Copy();
            h.Time = to;
            hours.Add(h);
        }
    }

    /// <summary>A user's manual or belt-kit series, sorted, completed and held out to [from, to].</summary>
    public static (WeatherSeries Series, List<string> Warnings) NormaliseManualSeries(WeatherSeries input, double from, double to, double? sourceElevation = null, double? cloudCover = null)
    {
        if (input.Hours.Length == 0) throw new ArgumentOutOfRangeException(null, "Manual weather: the series has no readings.");
        ManualReading[] readings = [.. input.Hours.Select(h => new ManualReading
        {
            Time = h.Time, Temperature = h.Temperature, RelativeHumidity = h.RelativeHumidity, WindSpeed10 = h.WindSpeed10, WindDir10 = h.WindDir10,
            DewPoint = h.DewPoint, WindGust10 = h.WindGust10, CloudCover = h.CloudCover,
        })];
        WeatherSourceKind kind = input.Kind == WeatherSourceKind.BeltKit ? WeatherSourceKind.BeltKit : WeatherSourceKind.Manual;
        var opts = new ManualSeriesOptions
        {
            Location = input.Location, From = from, To = to, Kind = kind, Source = input.Source,
            Timezone = string.IsNullOrEmpty(input.Timezone) ? ScenarioParams.Timezone : input.Timezone,
        };
        double? elev = input.SourceElevation ?? sourceElevation;
        if (elev != null) opts.SourceElevation = elev;
        if (cloudCover != null) opts.CloudCover = cloudCover;
        if (input.DroughtFactor != null) opts.DroughtFactor = input.DroughtFactor;
        if (input.Kbdi != null) opts.Kbdi = input.Kbdi;
        var r = ManualSeriesFromReadings(readings, opts);
        if (input.AnnualRainfall != null) r.Series.AnnualRainfall = input.AnnualRainfall;
        if (input.NightTemplate != null) r.Series.NightTemplate = new NightTemplate { DThetaMax = input.NightTemplate.DThetaMax, HInv = input.NightTemplate.HInv };
        if (input.Warnings is { Length: > 0 }) r.Warnings.InsertRange(0, input.Warnings);
        return r;
    }

    /// <summary>Belt-kit readings as a manual series.</summary>
    public static (WeatherSeries Series, List<BeltKitReading> Readings, List<string> Warnings) BeltKitSeries(IReadOnlyList<BeltKitInput> inputs, ManualSeriesOptions o)
    {
        List<BeltKitReading> readings = [.. inputs.Select(BeltKitReading)];
        double? cloud = o.CloudCover ?? readings.FirstOrDefault(r => r.CloudCover != null)?.CloudCover;
        ManualSeriesOptions opts = o.Copy();
        if (cloud != null) opts.CloudCover = cloud;
        opts.Kind = WeatherSourceKind.BeltKit;
        opts.SourceElevation = o.SourceElevation ?? readings[0].Elevation;
        var r = ManualSeriesFromReadings([.. readings.Select(b => new ManualReading
        {
            Time = b.Time, Temperature = b.Temperature, RelativeHumidity = b.RelativeHumidity, DewPoint = b.DewPoint, WindSpeed10 = b.WindSpeed10,
            WindDir10 = b.WindDir10, CloudCover = b.CloudCover,
        })], opts);
        return (r.Series, readings, r.Warnings);
    }

    /// <summary>Weight of a reading's offset at time t: 0 to 1 over the lead, then 1 to 0 over 3 h.</summary>
    public static double BeltOffsetWeight(double t, double tr)
    {
        double lead = ScenarioParams.BeltOffsetLeadH * H;
        double decay = ScenarioParams.BeltOffsetDecayH * H;
        if (t <= tr) return lead > 0 ? Units.Clamp(1 - (tr - t) / lead, 0, 1) : t == tr ? 1 : 0;
        return Units.Clamp(1 - (t - tr) / decay, 0, 1);
    }

    /// <summary>Lapse rate (K/km) that brings the forecast to the reading's elevation.</summary>
    public static double BeltLapseRate(WeatherSeries series, WeatherHour fc, double t, double? relief = null)
    {
        if (relief is not { } r || !double.IsFinite(r)) return ScenarioParams.LapseTKPerKm;
        SolarPosition sun = Solar.SolarPosition(t, series.Location.Lat, series.Location.Lon);
        return Air.LapseRate(sun.Elevation, r, fc.BoundaryLayerHeight);
    }

    /// <summary>Applies belt-kit readings to a forecast series; returns a new series and the wind edits.</summary>
    public static (WeatherSeries Series, List<WindEdit> Edits, List<string> Warnings) ApplyBeltKitToForecast(
        WeatherSeries series, IReadOnlyList<BeltKitReading> readings, LatLon origin, double t0, double siteElevation, double? relief = null)
    {
        var hours = series.Hours.Select(h => h.Copy()).ToList();
        var edits = new List<WindEdit>();
        var warnings = new List<string>();
        var proj = new LocalProjection(origin);
        double zSrc = series.SourceElevation ?? siteElevation;
        WeatherSeries WithHours()
        {
            WeatherSeries s = series.Copy();
            s.Hours = [.. hours];
            return s;
        }
        for (int idx = 0; idx < readings.Count; idx++)
        {
            BeltKitReading r = readings[idx];
            double zr = r.Elevation ?? siteElevation;
            WeatherHour fc = Weather.WeatherAt(WithHours(), r.Time);
            double dz = (zr - zSrc) / 1000;
            double tFc = fc.Temperature - BeltLapseRate(series, fc, r.Time, relief) * dz;
            double tdFc = (fc.DewPoint ?? Physics.DewPointC(fc.Temperature, fc.RelativeHumidity)) - ScenarioParams.LapseTdKPerKm * dz;
            double dT = r.Temperature - tFc;
            double dTd = r.DewPoint - tdFc;
            // The stamps of the shape, so that it is represented exactly.
            double[] shape = [r.Time - ScenarioParams.BeltOffsetLeadH * H, r.Time, r.Time + ScenarioParams.BeltOffsetDecayH * H];
            foreach (double t in shape)
            {
                if (hours.Any(h => h.Time == t)) continue;
                var ins = Weather.InsertStamp(WithHours(), t);
                if (ins.NextPrecipitation != null)
                {
                    WeatherHour next = hours[ins.NextIndex].Copy();
                    next.Precipitation = ins.NextPrecipitation;
                    hours[ins.NextIndex] = next;
                }
                hours.Insert(Math.Min(ins.NextIndex, hours.Count), ins.Hour);
            }
            for (int i = 0; i < hours.Count; i++)
            {
                WeatherHour h = hours[i];
                double w = BeltOffsetWeight(h.Time, r.Time);
                if (w <= 0) continue;
                double temperature = h.Temperature + dT * w;
                double td = Math.Min(temperature, (h.DewPoint ?? Physics.DewPointC(h.Temperature, h.RelativeHumidity)) + dTd * w);
                WeatherHour n = h.Copy();
                n.Temperature = temperature;
                n.DewPoint = td;
                n.RelativeHumidity = Physics.RhFromTd(temperature, td);
                hours[i] = n;
            }
            warnings.Add(Messages.ForecastBeltOffset(dT, dTd));
            var (x, y) = r.Location != null ? proj.ToLocal(r.Location) : (0.0, 0.0);
            edits.Add(new WindEdit
            {
                Id = $"belt-kit-{idx + 1}",
                X = x,
                Y = y,
                Radius = ScenarioParams.BeltWindEditRadiusM,
                Speed = r.WindSpeed10,
                Dir = r.WindDir10,
                Time = Math.Max(0, (r.Time - t0) / 1000),
            });
        }
        return (WithHours(), edits, warnings);
    }
}
