// src/explain/text.ts: the insight card texts (spec §10.1–§10.2). Safety texts: the words are those of the TypeScript.
using System.Collections.Concurrent;

namespace Fs.Explain;

public static class Text
{
    /// <summary>The doctrine line every card ends with (spec preamble and §10.1).</summary>
    public const string Doctrine = "Education only. LACES first. Follow your Crew Leader and NSW RFS procedures.";
    /// <summary>§10.1 steep-slope note.</summary>
    public const string SteepNote = "(steeper than the tested range, so it could be faster)";
    /// <summary>§10.1 sub-grid note.</summary>
    public const string SubgridNote = "The model can't see this precisely.";

    /// <summary>How long a Wind direction change of the user's takes to turn, in minutes.</summary>
    static readonly string TurnMin = Js.Str(FsConv.Round(Params.WindChange.TurnS / 60));

    // ── Number and time formatting ──

    static double Num(Candidate c, string name, double dflt = double.NaN) => c.Values.TryGetValue(name, out var v) && v.IsNumber ? v.Number : dflt;
    static string Str(Candidate c, string name, string dflt = "") => c.Values.TryGetValue(name, out var v) && v.Text != null ? v.Text : dflt;

    /// <summary>Integer string ("12"); "?" for non-finite.</summary>
    public static string Int(double v) => double.IsFinite(v) ? Js.Str(FsConv.Round(v)) : "?";

    /// <summary>One decimal for small values, integer above 10 ("3.4", "12").</summary>
    public static string Short(double v)
    {
        if (!double.IsFinite(v)) return "?";
        if (Math.Abs(v) >= 10) return Js.Str(FsConv.Round(v));
        string s = Js.Fixed(FsConv.Round(v * 10) / 10, 1);
        return s.EndsWith(".0", StringComparison.Ordinal) ? s[..^2] : s;
    }

    /// <summary>Multiplier "×4.0" (one decimal below 10).</summary>
    public static string Times(double f)
    {
        if (!double.IsFinite(f)) return "×?";
        return f < 10 ? "×" + Js.Fixed(f, 1) : "×" + Js.Str(FsConv.Round(f));
    }

    /// <summary>m/s → km/h string.</summary>
    public static string Kmh(double ms) => Int(ms * 3.6);

    /// <summary>Distance in km ("1.2"), one decimal below 10 km.</summary>
    public static string Km(double m) => m < 10000 ? Js.Fixed(FsConv.Round(m / 100) / 10, 1) : Js.Str(FsConv.Round(m / 1000));

    /// <summary>"about 350 m/h" below 1 km/h, "about 2.4 km/h" above.</summary>
    public static string Rate(double ms)
    {
        double mh = ms * 3600;
        if (!double.IsFinite(mh)) return "an unknown rate";
        return mh < 1000 ? $"about {Int(mh)} m/h" : $"about {Short(mh / 1000)} km/h";
    }

    /// <summary>"about 45 min" / "about 2 h 10 min".</summary>
    public static string Duration(double s)
    {
        if (!double.IsFinite(s)) return "an unknown time";
        double m = Math.Max(0, FsConv.Round(s / 60));
        if (m < 60) return $"about {Js.Str(m)} min";
        double h = Math.Floor(m / 60);
        double r = m - 60 * h;
        return r == 0 ? $"about {Js.Str(h)} h" : $"about {Js.Str(h)} h {Js.Str(r)} min";
    }

    /// <summary>8-point compass word of an azimuth ("south-west"); "" for NaN.</summary>
    public static string CompassWord(double azDeg) => Units.CompassWord(azDeg);

    /// <summary>Wind name from its FROM direction: "north-westerly".</summary>
    public static string WindName(double fromDeg)
    {
        string w = CompassWord(fromDeg);
        return w.Length > 0 ? w + "erly" : "variable";
    }

    /// <summary>"north-west-facing"; "flat" for NaN.</summary>
    public static string Facing(double aspectDeg)
    {
        string w = CompassWord(aspectDeg);
        return w.Length > 0 ? w + "-facing" : "flat";
    }

    static readonly ConcurrentDictionary<string, TimeZoneInfo?> Zones = new(StringComparer.Ordinal);

    /// <summary>The Windows names of the Australian zones: .NET finds an IANA name on Windows only with ICU, which is off.</summary>
    static readonly Dictionary<string, string> WindowsZones = new(StringComparer.Ordinal)
    {
        ["Australia/Sydney"] = "AUS Eastern Standard Time",
        ["Australia/Melbourne"] = "AUS Eastern Standard Time",
        ["Australia/Canberra"] = "AUS Eastern Standard Time",
        ["Australia/Brisbane"] = "E. Australia Standard Time",
        ["Australia/Adelaide"] = "Cen. Australia Standard Time",
        ["Australia/Broken_Hill"] = "Cen. Australia Standard Time",
        ["Australia/Darwin"] = "AUS Central Standard Time",
        ["Australia/Perth"] = "W. Australia Standard Time",
        ["Australia/Hobart"] = "Tasmania Standard Time",
        ["Australia/Lord_Howe"] = "Lord Howe Standard Time",
        ["GMT"] = "UTC",
    };

    static TimeZoneInfo? TryZone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException or System.Security.SecurityException)
        {
            return null;
        }
    }

    static TimeZoneInfo? FindZone(string id) => TryZone(id) ?? (WindowsZones.TryGetValue(id, out var w) ? TryZone(w) : null);

    /// <summary>Civil clock time "3:05 pm" in the scenario time zone (default Australia/Sydney, DST-aware; spec §0.2).</summary>
    public static string Clock(double ms, string timeZone = "Australia/Sydney")
    {
        if (!double.IsFinite(ms)) return "an unknown time";
        TimeZoneInfo? zone = Zones.GetOrAdd(timeZone, FindZone);
        // Without the zone: fixed AEST (UTC+10).
        DateTime d = DateTime.UnixEpoch.AddMilliseconds(Math.Truncate(zone != null ? ms : ms + 10 * 3.6e6));
        if (zone != null) d = TimeZoneInfo.ConvertTimeFromUtc(d, zone);
        int h = d.Hour;
        return $"{Js.Str(h % 12 == 0 ? 12 : h % 12)}:{(d.Minute < 10 ? "0" : "")}{Js.Str(d.Minute)} {(h < 12 ? "am" : "pm")}";
    }

    /// <summary>Steep-slope note (with a leading space) when θ > 20°, else "".</summary>
    public static string Steep(double theta) => theta > Params.Notes.SteepDeg ? " " + SteepNote : "";
    /// <summary>Sub-grid note (with a leading space) when the share is above 30 %, else "".</summary>
    public static string Subgrid(double share) => share > Params.Notes.SubgridShare ? " " + SubgridNote : "";
    /// <summary>Safety line + doctrine.</summary>
    public static string SafetyLine(string line) => line + " " + Doctrine;

    static InsightFactor F(string label, string value, string? effect = null) => new() { Label = label, Value = value, Effect = effect };

    /// <summary>Slope factor used in texts: SF = 2^(θ/10) uphill, capped at 16 (D2, D4).</summary>
    public static double SlopeFactorText(double theta) => Math.Min(16, FsMath.Pow(2, Math.Max(0, theta) / 10));

    /// <summary>Kataburn downslope factor s/(2s − 1), s = 2^(|θ|/10) (D3).</summary>
    public static double Kataburn(double thetaDown)
    {
        double s = FsMath.Pow(2, Math.Abs(thetaDown) / 10);
        return s / (2 * s - 1);
    }

    static CardText Card(string title, string body, string safety, InsightFactor[] factors, string source, InsightConfidence confidence, params string[] layers) =>
        new() { Title = title, Body = body, Safety = safety, Factors = factors, Source = source, Confidence = confidence, ShowLayers = layers };

    // ── Card templates (spec §10.2 table) ──

    static CardText UpslopeRun(Candidate c)
    {
        double th = Num(c, "theta");
        double sf = SlopeFactorText(th);
        string lead = th > Params.Notes.SteepDeg ? "at least" : "about";
        return Card(
            "Fire runs uphill",
            $"On this {Int(th)}° slope the flames lean into the fuel above and pre-heat it, so the fire is spreading {lead} {Times(sf)} " +
            $"faster than on flat ground{Steep(th)}. Fire roughly doubles its speed for every 10° of slope. " +
            $"Watch for flames leaning uphill and smoke sweeping up the slope.{Subgrid(Num(c, "subgrid", 0))}",
            SafetyLine("Never position yourself upslope of a fire; escape routes should not go uphill."),
            [F("Slope along the spread", $"about {Int(th)}°", $"{Times(sf)} spread"), F("Spread rate", Rate(Num(c, "ros")))],
            "McArthur 1967; Noble 1980; Cruz 2021",
            InsightConfidence.Physics,
            "slope", "spread");
    }

    static CardText DownslopeBacking(Candidate c)
    {
        string v = Str(c, "variant");
        double th = Num(c, "theta");
        string safety = SafetyLine("\"Fire doesn't go downhill\" is not a safe rule; don't be on the opposite slope above a narrow gully.");
        const string source = "Sullivan 2014; IRPG 2025";
        if (v == "S10")
        {
            return Card(
                "Strong wind can push fire downhill",
                $"Strong wind down this slope can push fire downhill fast: about {Kmh(Num(c, "windDown"))} km/h is blowing down this " +
                $"{Int(Math.Abs(th))}° slope and the litter is dry (about {Int(Num(c, "moisture"))} %). Without wind a fire backs downhill " +
                "slowly, but a strong downslope wind overrides that.",
                SafetyLine("\"Fire doesn't go downhill\" is not a safe rule; check the wind direction against the slope."),
                [F("Wind down the slope", $"about {Kmh(Num(c, "windDown"))} km/h"), F("Slope", $"about {Int(Math.Abs(th))}°"), F("Litter moisture", $"about {Int(Num(c, "moisture"))} %")],
                source,
                InsightConfidence.Physics,
                "slope");
        }
        double pct = 100 * Kataburn(th);
        string @base =
            $"The fire is creeping downhill at {Rate(Num(c, "ros"))}, about {Int(pct)} % of its flat-ground speed. " +
            "Downhill spread slows but never stops (kataburn).";
        string note = Subgrid(Num(c, "subgrid", 0));
        if (v == "S43")
        {
            return Card(
                "Backing fire reaching a narrow gully",
                $"{@base} When it reaches the gully floor it will start running up the other side, which is about " +
                $"{Int(Num(c, "wall"))}° steep and already heated across the gap.{note}",
                safety,
                [F("Slope along the spread", $"about {Int(th)}°", $"about {Int(pct)} % of flat"), F("Opposite wall", $"about {Int(Num(c, "wall"))}°")],
                source,
                InsightConfidence.Physics,
                "slope");
        }
        return Card(
            "Backing downhill",
            $"{@base} Watch for burning bark and logs rolling down and starting fires below.{note}",
            safety,
            [F("Slope along the spread", $"about {Int(th)}°", $"about {Int(pct)} % of flat"), F("Spread rate", Rate(Num(c, "ros")))],
            source,
            InsightConfidence.Physics,
            "slope");
    }

    static CardText GullyChimney(Candidate c)
    {
        double a = Num(c, "axial");
        string why = Str(c, "variant") == "anabatic" ? "the sun-warmed slopes are drawing air up it" : "the wind is blowing up it";
        return Card(
            "Chimney / gully run",
            "This steep gully works like a chimney: the fire's own heat pulls air up it and the walls heat each other, so fire can " +
            $"race up it in minutes. It climbs at about {Int(a)}°{Steep(a)} and {why}. Many firefighter deaths happened in or above gullies like this." +
            Subgrid(Num(c, "subgrid", 0)),
            SafetyLine("Do not work in, above or at the head of a gully with fire below."),
            [F("Gully slope", $"about {Int(a)}°"), F("Fire from the gully base", $"about {Int(Num(c, "baseDist"))} m"), F("Attachment", Short(Num(c, "attach")))],
            "Viegas & Pita 2004; IRPG 2025",
            InsightConfidence.RuleOfThumb,
            "slope", "trench");
    }

    static CardText EruptiveSlope(Candidate c)
    {
        double th = Num(c, "theta");
        return Card(
            "Flames may \"stick\" to the slope",
            $"On ground this steep ({Int(th)}°) the flame lies down along the slope like a blowtorch{Steep(th)}. Heating jumps and the fire " +
            $"can accelerate without any wind change. Eruptive regime: model indicative only.{Subgrid(Num(c, "subgrid", 0))}",
            SafetyLine("Expect sudden runs; keep well clear above and beside."),
            [F("Slope along the spread", $"about {Int(th)}°"), F("Attachment score A", Short(Num(c, "A"))), F("Extra speed from attachment", Times(Num(c, "G")))],
            "Wu 2000; Xie 2017; Fan 2025",
            InsightConfidence.ModelEstimate,
            "slope", "attach");
    }

    static CardText RidgeCrest(Candidate c) => Card(
        "Fire reaching the ridge",
        $"The run up this slope will slow at the crest, but there the fire meets stronger wind (about {Kmh(Num(c, "uRidge"))} km/h on the ridge) " +
        "and throws embers into the next valley. Spot fires often start on the far side before the main fire gets there.",
        SafetyLine("If you are on the ridge or beyond, post a lookout facing the far side."),
        [F("Ridge-top wind", $"about {Kmh(Num(c, "uRidge"))} km/h"), F("Fire from the crest", $"about {Int(Num(c, "dist"))} m")],
        "Sharples 2009",
        InsightConfidence.RuleOfThumb,
        "wind", "embers");

    static CardText LeeSlopeEddy(Candidate c) => Card(
        "The wind on this slope blows the \"wrong\" way",
        "Behind this steep ridge the main wind lifts off; underneath, air circulates back up the slope, gusty and shifting. " +
        $"Fire here can creep uphill against the main wind.{Subgrid(Num(c, "sep", 1))}",
        SafetyLine("Embers from the ridge can land anywhere on this face."),
        [F("Lee separation score", Short(Num(c, "sep"))), F("Ridge-top wind", $"about {Kmh(Num(c, "uRidge"))} km/h"), F("Slope", $"about {Int(Num(c, "slope"))}°")],
        "Wood 1995; Sharples 2012",
        InsightConfidence.SubGrid,
        "wind");

    static CardText VorticityLateralSpread(Candidate c)
    {
        double rl = Num(c, "rl");
        bool pre = Str(c, "variant") == "pre";
        string body = pre
            ? $"Strong wind (about {Kmh(Num(c, "uRidge"))} km/h) is crossing the ridge ahead of the fire onto a steep lee slope. If the fire gets " +
              $"there it can be dragged sideways across the wind, about {Short(rl)} km/h in 10–15 min surges, while throwing embers far downwind."
            : "Wind pouring over the ridge rolls into an eddy on this steep lee slope. Fire caught in it is dragged sideways across the wind, " +
              $"about {Short(rl)} km/h in 10–15 min surges, while throwing embers far downwind.";
        return Card(
            pre ? "Lee slope ahead: fire could run sideways" : "Fire can run sideways along this lee slope",
            body + Subgrid(1),
            SafetyLine("Don't assume the flanks are safe on lee slopes."),
            [F("Lee-slope score (VLS)", Short(Num(c, "vls"))), F("Ridge-top wind", $"about {Kmh(Num(c, "uRidge"))} km/h"), F("Sideways speed", $"about {Short(rl)} km/h")],
            "Sharples 2012; Simpson 2013",
            InsightConfidence.SubGrid,
            "vls", "wind");
    }

    static CardText SaddleChannelling(Candidate c) => Card(
        "Saddle ahead",
        "Wind squeezes through the low point in the ridge and speeds up, and fire follows it into the next valley. " +
        $"This saddle is about {Km(Num(c, "dist"))} km ahead of the head fire, with about {Kmh(Num(c, "uRidge"))} km/h of wind there. " +
        "Saddles look like easy crossings, but they are fire corridors.",
        SafetyLine("Don't park, rest or plan a refuge in a saddle."),
        [F("Distance ahead", $"about {Km(Num(c, "dist"))} km"), F("Wind at the saddle", $"about {Kmh(Num(c, "uRidge"))} km/h")],
        "IRPG 2025",
        InsightConfidence.RuleOfThumb,
        "wind");

    static CardText ValleyChannelling(Candidate c) => Card(
        "This valley has its own wind",
        "Valleys steer the wind along their length whatever the wind does above the ridges: up-valley in the afternoon, down-valley at " +
        $"night. Here the valley-floor wind is from the {CompassWord(Num(c, "floorDir"))}, while the ridge-top wind is from the {CompassWord(Num(c, "ridgeDir"))}.",
        SafetyLine("Check the wind where you are, not only the forecast."),
        [F("Valley-floor wind", $"from the {CompassWord(Num(c, "floorDir"))}, about {Kmh(Num(c, "floorSpeed"))} km/h"), F("Direction difference", $"about {Int(Num(c, "diff"))}°"), F("Valley depth", $"about {Int(Num(c, "relief"))} m")],
        "Whiteman 2000",
        InsightConfidence.Physics,
        "wind");

    static CardText RidgeSpeedUp(Candidate c) => Card(
        "Stronger wind on the crest",
        $"Wind speeds up over the top of this ridge (about +{Int(100 * Num(c, "speedUp"))} %). A fire reaching it will suddenly get stronger wind, " +
        "and embers can be thrown over the other side.",
        SafetyLine("Expect a flare-up and spotting at the crest."),
        [F("Speed-up on the crest", $"about +{Int(100 * Num(c, "speedUp"))} %"), F("Crest wind", $"about {Kmh(Num(c, "uCrest"))} km/h")],
        "Jackson & Hunt 1975; Taylor & Lee 1984",
        InsightConfidence.Physics,
        "wind");

    static CardText Spotting(Candidate c)
    {
        double s = Num(c, "S");
        bool bark = Str(c, "variant") == "bark";
        string body = bark
            ? $"Stringybark here is shedding burning strips into about {Kmh(Num(c, "u10"))} km/h of wind, with litter at about {Int(Num(c, "moisture"))} %, " +
              $"so embers can be carried well ahead. The Australian operational model says up to about {Km(s)} km for this fire."
            : $"Burning bark is being carried {Km(Num(c, "d"))} km ahead. The Australian operational model says up to about {Km(s)} km for this fire.";
        return Card(
            "Embers landing far ahead",
            $"{body} In south-east Australia most spot fires land within about 5 km.",
            SafetyLine("Your location can be \"ahead of the fire\" even if the edge is far away; watch behind you."),
            bark
                ? [F("Bark hazard", Short(Num(c, "bark"))), F("Wind", $"about {Kmh(Num(c, "u10"))} km/h"), F("Operational spotting estimate", $"about {Km(s)} km")]
                : [F("Furthest ember that can light", $"about {Km(Num(c, "d"))} km"), F("Operational spotting estimate", $"about {Km(s)} km")],
            "Storey 2020; FBI-TG eq 3.51",
            InsightConfidence.ModelEstimate,
            "embers");
    }

    static CardText SpotFire(Candidate c)
    {
        double t = Num(c, "flightTime");
        double h = Num(c, "height");
        double m = Num(c, "moisture");
        string flight = double.IsFinite(t) && double.IsFinite(h) ? $" ({Int(t)} s, up to {Int(h)} m high)" : "";
        string land = double.IsFinite(m) ? $" and landed on {Int(m)} % litter" : " and landed in dry fuel";
        return Card(
            "Spot fire",
            $"An ember from {Str(c, "src", "the fire")} flew {Int(Num(c, "travel"))} m{flight}{land}. " +
            $"It has started a new fire about {Int(Num(c, "dist"))} m from the main front.",
            SafetyLine("Report spot fires; they grow and join quickly."),
            [F("Ember flight", $"about {Int(Num(c, "travel"))} m"), F("Distance from the front", $"about {Int(Num(c, "dist"))} m")],
            "FireSim ember provenance",
            InsightConfidence.ModelEstimate,
            "embers");
    }

    static CardText MassSpotting(Candidate c) => Card(
        "Mass spotting",
        $"Embers are starting many new fires ahead of the front (about {Int(Num(c, "count"))} in the last 30 min). " +
        "They will merge and the fire can jump forward suddenly.",
        SafetyLine("Treat any ember as a new fire; be ready to move."),
        [F("Spot fires (30 min, within 2 km)", Int(Num(c, "count")))],
        "Cruz 2012",
        InsightConfidence.ModelEstimate,
        "embers");

    static CardText JunctionZone(Candidate c) => Card(
        "Two fire lines meeting",
        $"Where two fires meet at a sharp angle the join races forward about {Times(Num(c, "factor"))} faster by geometry alone, and faster " +
        $"again as they feed each other. These two edges are about {Int(Num(c, "gap"))} m apart and meet at about {Int(Num(c, "alpha"))}°.",
        SafetyLine("Never be in the unburnt pocket between two fires."),
        [F("Angle between the lines", $"about {Int(Num(c, "alpha"))}°", $"{Times(Num(c, "factor"))} at the join"), F("Gap", $"about {Int(Num(c, "gap"))} m")],
        "Viegas 2012; Raposo 2018",
        InsightConfidence.Physics,
        "spread");

    static CardText WindChange(Candidate c)
    {
        string dir = CompassWord(Num(c, "toDir"));
        string time = Str(c, "clock");
        double l = Num(c, "flankM");
        double inS = Num(c, "inS");
        bool ahead = double.IsFinite(inS) && inS > 0;
        string countdown = ahead ? $" That is in {Duration(inS)}." : "";
        bool flank = double.IsFinite(l) && l > 0;
        // A change of the user's (values.user): their own words, led by what they set and when it starts.
        bool own = Num(c, "user", 0) == 1;
        string from = CompassWord(Num(c, "fromDir"));
        string sets = $"You set the wind to swing from the {from} to the {dir}, starting at about {time}{(ahead ? $" (in {Duration(inS)})" : "")}.";
        string body = own
            ? flank
                ? $"{sets} It takes {TurnMin} minutes to turn. When it has, this {Km(l)} km flank becomes the front and runs at full speed almost at once. A wide front moves fast and is hard to stop."
                : $"{sets} It takes {TurnMin} minutes to turn, and the wind will then be about {Kmh(Num(c, "postSpeed"))} km/h. " +
                  "When it has turned, the long side of the fire facing the new wind becomes the front and runs at full speed almost at once."
            : flank
                ? $"When the wind swings to the {dir} at about {time}, this {Km(l)} km flank becomes the front and runs at full speed almost at once.{countdown} A wide front moves fast and is hard to stop."
                : $"The forecast has the wind swinging from the {from} to the {dir} at about {time} (about {Kmh(Num(c, "postSpeed"))} km/h). " +
                  $"When it swings, the long side of the fire facing the new wind becomes the front and runs at full speed almost at once.{countdown}";
        InsightFactor[] factors =
        [
            F("New wind", $"from the {dir}, about {Kmh(Num(c, "postSpeed"))} km/h"),
            F("Wind shift", $"about {Int(Num(c, "shift"))}°"),
            F("Change time", $"about {time}"),
            .. flank ? [F("Exposed flank", $"about {Km(l)} km")] : Array.Empty<InsightFactor>(),
        ];
        return Card(
            own ? "Your wind change: this flank becomes the head" : "Wind change: this flank becomes the head",
            body,
            SafetyLine("Know the change time; move off the flank that will become the head, or into the black, before it."),
            factors,
            "Cheney 2001; Linton coroner 2002",
            InsightConfidence.RuleOfThumb,
            "wind", "dmz");
    }

    static CardText DeadManZone(Candidate c)
    {
        bool own = Num(c, "user", 0) == 1;
        string toDir = CompassWord(Num(c, "toDir"));
        double inS = Num(c, "inS");
        return Card(
            own ? "Dead-man zone for your wind change" : "Dead-man zone",
            own
                ? "If the wind had already turned, fire could reach anywhere in the shaded zone within 5 minutes. " +
                  $"The change you set, to the {toDir}, starts in {Duration(inS)} and takes {TurnMin} minutes to turn. The zone covers about {Int(Num(c, "areaHa"))} ha. " +
                  "The model leaves out the fire's own winds, which could make it bigger, and the slow turn means the first minutes reach less than this."
                : "If the wind changed now, fire could reach anywhere in the shaded zone within 5 minutes. " +
                  $"The change to the {toDir} is due in {Duration(inS)}, and the zone covers about {Int(Num(c, "areaHa"))} ha. " +
                  "The model leaves out the fire's own winds here, so the real zone is at least this big.",
            SafetyLine("Work close to the black or move out of the zone."),
            [F("Zone area", $"about {Int(Num(c, "areaHa"))} ha"), F("Time to the change", Duration(inS))],
            "Cheney, Gould & McCaw 2001",
            InsightConfidence.ModelEstimate,
            "dmz");
    }

    static CardText PlumeDominated(Candidate c) => Card(
        "The fire is making its own weather",
        "The fire's heat is stronger than the wind. The column stands up, winds near the fire pull toward it from all sides and can " +
        "change quickly. Normal wind-based predictions become unreliable.",
        SafetyLine("Expect erratic behaviour and inflow winds; stay near your refuge."),
        [F("Convective number (N_c)", $"about {Int(Num(c, "nc"))}"), F("Length of head affected", $"about {Int(Num(c, "lengthM"))} m")],
        "Byram 1959; Nelson 1993",
        InsightConfidence.Physics,
        "plume");

    static CardText PyroconvectionRisk(Candidate c)
    {
        string safety = SafetyLine("Crews should be in safe areas before this; vehicles are not safe from these winds.");
        if (Str(c, "variant") == "synthetic")
        {
            return Card(
                "Fire thunderstorm risk unknown",
                "Upper-air data unavailable for this date, so FireSim can't check how unstable the air above is. " +
                $"On a day this hot, dry and windy (FFDI about {Int(Num(c, "ffdi"))}), treat a fire thunderstorm as possible.",
                safety,
                [F("FFDI", $"about {Int(Num(c, "ffdi"))}"), F("Upper air", "not available")],
                "Di Virgilio 2019; Tory & Kepert 2021",
                InsightConfidence.RuleOfThumb,
                "plume");
        }
        double ch = Num(c, "cHaines");
        InsightFactor[] factors =
        [
            .. double.IsFinite(ch) ? [F("C-Haines", $"about {Short(ch)}")] : Array.Empty<InsightFactor>(),
            F("FFDI", $"about {Int(Num(c, "ffdi"))}"),
            .. Str(c, "variant") == "plume" ? [F("Plume top above cloud base", $"about {Int(Num(c, "plumeAboveLcl"))} m")] : Array.Empty<InsightFactor>(),
        ];
        return Card(
            "Fire thunderstorm possible",
            "The air above is unstable and dry. A big enough fire can build its own storm: violent gusts, downdrafts, lightning and " +
            "long-range embers. Watch the smoke column for a white cap forming.",
            safety,
            factors,
            "Di Virgilio 2019; Tory & Kepert 2021",
            InsightConfidence.RuleOfThumb,
            "plume");
    }

    static CardText FireInducedWind(Candidate c) => Card(
        "The fire is making its own wind",
        "Heat rising from the fire pulls air in from the sides; near the fire the wind can blow toward the flames, against the forecast. " +
        $"About {Kmh(Num(c, "fw"))} km/h of the wind at the fire edge is air drawn in by the fire.",
        SafetyLine("Expect gusty, shifting winds close in."),
        [F("Fire-drawn wind", $"about {Kmh(Num(c, "fw"))} km/h"), F("Share of the fire edge", $"about {Int(100 * Num(c, "share"))} %")],
        "Clark 1996; FireSim coupled atmosphere",
        InsightConfidence.ModelEstimate,
        "wind");

    static CardText AnabaticWind(Candidate c) => Card(
        "Sun-warmed slope pulling fire uphill",
        $"This slope has been in the sun; warm air creeps up it (about {Kmh(Num(c, "upslope"))} km/h) and adds to the slope effect. " +
        $"Watch for smoke drifting up the slope.{Subgrid(Num(c, "subgrid", 0))}",
        SafetyLine("Expect the fire to pick up on sunny slopes."),
        [F("Upslope breeze", $"about {Kmh(Num(c, "upslope"))} km/h"), F("Surface heating", $"about {Int(Num(c, "qh"))} W/m²"), F("Slope", $"about {Int(Num(c, "slope"))}°")],
        "Whiteman 2000; WindNinja",
        InsightConfidence.Physics,
        "wind", "sun");

    static CardText KatabaticWind(Candidate c)
    {
        double s = Num(c, "downslope");
        string speed = s >= 0.5 / 3.6 ? $"about {Kmh(Math.Max(s, 1 / 3.6))} km/h" : "slowly";
        string lead = Str(c, "variant") == "S17" ? $"The wind near the fire has turned about {Int(Num(c, "turn"))}° in the last 2 hours as the sun goes down. " : "";
        InsightFactor[] factors =
        [
            F("Downslope breeze", speed),
            .. lead.Length > 0 ? [F("Wind turn in 2 h", $"about {Int(Num(c, "turn"))}°")] : Array.Empty<InsightFactor>(),
        ];
        return Card(
            "Evening: the wind turns downhill",
            $"{lead}Cool air now drains down the slope and valley ({speed}). Upslope runs slow, the fire may back downhill, and smoke sinks into the valley.",
            SafetyLine("Re-check which side is \"the head\" at dusk."),
            factors,
            "Whiteman 2000; IRPG 2025",
            InsightConfidence.Physics,
            "wind");
    }

    static CardText ThermalBelt(Candidate c)
    {
        if (Str(c, "variant") == "ridge")
        {
            return Card(
                "Ridges don't sleep",
                $"Up here you're above the night-time cold layer. The wind keeps blowing (about {Kmh(Num(c, "uRidge"))} km/h) and the air stays dry, " +
                "so the fuel doesn't soak up moisture overnight and fire on the tops can stay active all night.",
                SafetyLine("Night doesn't always mean quiet; expect activity on the ridge tops."),
                [F("Ridge-top wind", $"about {Kmh(Num(c, "uRidge"))} km/h"), F("Height above the valley floor", $"about {Int(Num(c, "hav"))} m")],
                "Sharples 2009; BNHCRC 2017",
                InsightConfidence.Physics,
                "temperature");
        }
        return Card(
            "Thermal belt",
            "At night cold air sinks into the valley, but the middle of the slope can stay warmer and drier than both the valley and the ridge top. " +
            "Cold air has pooled in the valley; this band part-way up the slope stays warmer and drier all night " +
            $"({Int(Num(c, "moisture"))} % litter vs {Int(Num(c, "floorMoisture"))} % on the valley floor), so fire keeps burning here.",
            SafetyLine("Night doesn't always mean quiet; expect activity on mid-slopes."),
            [
                F("Litter moisture here", $"about {Int(Num(c, "moisture"))} %"),
                F("Valley floor", $"about {Int(Num(c, "floorMoisture"))} %"),
                F("Height above the valley floor", $"about {Int(Num(c, "hav"))} m"),
            ],
            "Schroeder & Buck 1970; IRPG 2025",
            InsightConfidence.Physics,
            "temperature");
    }

    static CardText InversionBreak(Candidate c)
    {
        string v = Str(c, "variant");
        string safety = SafetyLine("A quiet smoky morning is not a safe morning; re-check escape routes before mid-morning.");
        const string source = "Whiteman 1982; IRPG 2025";
        string wet = Num(c, "wet", 0) > 0 ? " The ground is wet, so the lid may break later than usual." : "";
        if (v == "smoke")
        {
            return Card(
                "Smoke trapped in the valley",
                "Cold air under a warm lid is trapping smoke here. The fire looks quiet, but it hasn't gone out. It will pick up once the sun breaks the lid.",
                safety,
                [F("Cold-pool strength", $"about {Short(Num(c, "dTheta"))} °C")],
                source, InsightConfidence.Physics, "temperature", "smoke");
        }
        if (v == "now")
        {
            return Card(
                "Morning inversion breaking now",
                "The cold lid that held the fire and smoke down overnight is breaking now. Stronger, drier wind from above is reaching the fire; " +
                "expect a jump in speed and a change in direction.",
                safety,
                [F("Cold-pool strength left", $"about {Short(Num(c, "dTheta"))} °C")],
                source, InsightConfidence.Physics, "temperature", "smoke");
        }
        string when = Str(c, "clock");
        InsightFactor[] factors =
        [
            F("Cold-pool strength", $"about {Short(Num(c, "dTheta"))} °C"),
            .. when.Length > 0 ? [F("Expected break", $"about {when}")] : Array.Empty<InsightFactor>(),
        ];
        return Card(
            "Morning inversion about to break",
            "The cold lid holding the fire and smoke down is about to break. Stronger, drier wind from above will reach the fire within minutes" +
            $"{(when.Length > 0 ? $" (expected about {when})" : "")}.{wet}",
            safety,
            factors,
            source, InsightConfidence.Physics, "temperature", "smoke");
    }

    static CardText AspectDryFuel(Candidate c)
    {
        if (Str(c, "variant") == "S38")
        {
            return Card(
                "Forces aligned",
                "Right now wind, slope and sun are all pushing the fire the same way. When all three line up, fires make their biggest runs. " +
                "When they oppose each other, the fire slows.",
                SafetyLine("Watch where wind, slope and sun will line up next: that is where the fire will make its next run."),
                [F("Wind", $"about {Kmh(Num(c, "wind"))} km/h with the spread"), F("Slope", $"about {Int(Num(c, "slope"))}° uphill"), F("Sun", "on the slope ahead")],
                "Campbell 1995; IRPG 2025",
                InsightConfidence.RuleOfThumb,
                "sun", "slope", "wind");
        }
        return Card(
            "Sunny-side slope",
            $"This {Facing(Num(c, "aspect"))} slope faces the sun; its litter is about {Short(Num(c, "dM"))} points drier than the shady side, " +
            "so the fire speeds up crossing onto it. In Australia north- and west-facing slopes get the most sun, and the bush there is often more open.",
            SafetyLine("Expect the fire to pick up on sunny slopes in the afternoon."),
            [F("Litter moisture here", $"about {Int(Num(c, "moisture"))} %"), F("Shady side", $"about {Int(Num(c, "opposite"))} %")],
            "Slijepcevic 2015; Nyman 2018",
            InsightConfidence.Physics,
            "moisture", "sun");
    }

    static CardText MoistGully(Candidate c)
    {
        string safety = SafetyLine("Moist gullies can still carry fire in drought; don't rely on them.");
        if (Str(c, "variant") == "drought")
        {
            return Card(
                "The gullies have dried out",
                $"In this drought (KBDI about {Int(Num(c, "kbdi"))}) even this sheltered wet gully has dry, available fuel " +
                $"(about {Int(100 * Num(c, "fa"))} % of it can burn). Don't expect it to slow the fire.",
                safety,
                [F("KBDI", $"about {Int(Num(c, "kbdi"))} mm"), F("Fuel available to burn", $"about {Int(100 * Num(c, "fa"))} %")],
                "FBI-TG eq 3.2; AFDRS-RP §10.1",
                InsightConfidence.RuleOfThumb,
                "moisture");
        }
        return Card(
            "Wet gully slowing the fire",
            $"This shaded gully holds moister fuel and wetter forest ({Int(Num(c, "moisture"))} %), so the fire slows here. " +
            "Little sun reaches the gully floor and the air stays damp, so its litter dries slowly.",
            safety,
            [F("Gully litter moisture", $"about {Int(Num(c, "moisture"))} %"), F("At the fire edge", $"about {Int(Num(c, "frontMoisture"))} %")],
            "FBI-TG eq 3.2; AFDRS-RP §10.1",
            InsightConfidence.RuleOfThumb,
            "moisture");
    }

    static CardText HeavyFuel(Candidate c)
    {
        double fh = Num(c, "flameHeight");
        return Card(
            "Tall understorey: flames will get taller",
            $"Shrubs and bark act as a ladder; flames here are about {Short(fh)} m. " +
            "Taller flames are hotter, harder to stop and more likely to reach the treetops.",
            SafetyLine($"Taller flames need a bigger refuge: clear ground ≥ 4 × flame height (about {Int(4 * fh)} m)."),
            [F("Flame height", $"about {Short(fh)} m"), F("Refuge clearance needed", $"about {Int(4 * fh)} m")],
            "Hines 2010; Gould 2007",
            InsightConfidence.Physics,
            "fuel");
    }

    static CardText RecentBurn(Candidate c)
    {
        double n = Num(c, "years");
        string extreme = Num(c, "extreme", 0) > 0 ? " On extreme days a recent burn may not slow a crown fire much." : "";
        return Card(
            "This area burned recently",
            $"It burned {Short(n)} years ago; litter is about {Int(Num(c, "pct"))} % of its long-unburnt amount, so the fire should slow and " +
            $"burn lower.{extreme}",
            SafetyLine("Use it as an anchor, but check for hazard trees; it won't stop embers."),
            [F("Years since fire", $"about {Short(n)}"), F("Litter", $"about {Int(Num(c, "pct"))} % of long-unburnt"), F("Distance from the head", $"about {Int(Num(c, "dist"))} m")],
            "Olson 1963; FBI-TG eq 3.52",
            InsightConfidence.Physics,
            "fuel", "history");
    }

    static CardText CrownFire(Candidate c) => Card(
        "The fire is climbing into the treetops",
        "It is hot enough to set the canopy alight; crown fire spreads faster and throws far more embers. " +
        $"Intensity here is about {Int(Num(c, "intensity"))} kW/m with flames about {Short(Num(c, "flameHeight"))} m.",
        SafetyLine("Direct attack is not possible; go to your refuge or the black."),
        [F("Fireline intensity", $"about {Int(Num(c, "intensity"))} kW/m"), F("Flame height", $"about {Short(Num(c, "flameHeight"))} m")],
        "AFDRS-RP Tables 2.9–2.11",
        InsightConfidence.RuleOfThumb,
        "intensity");

    static CardText HighDrought(Candidate c) => Card(
        "Deep drought",
        $"Drought factor {Short(Num(c, "df"))}: nearly all fine fuel is available, heavy fuels burn, and wet gullies and forests can carry fire. " +
        $"The soil dryness index (KBDI) is about {Int(Num(c, "kbdi"))} mm.",
        SafetyLine("Expect fire where you'd normally expect it to stop."),
        [F("Drought factor", Short(Num(c, "df"))), F("KBDI", $"about {Int(Num(c, "kbdi"))} mm")],
        "Griffiths 1999; Finkele 2006",
        InsightConfidence.Physics,
        "moisture");

    static CardText NightSlowdown(Candidate c) => Card(
        "Night slowdown",
        $"Cooler, moister night air has slowed the fire (litter {Int(Num(c, "moisture"))} %). The head is now spreading at about " +
        $"{Int(100 * Num(c, "ratio"))} % of today's fastest rate." +
        (Num(c, "belt", 0) > 0 ? " Mid-slopes in the thermal belt can stay active." : ""),
        SafetyLine("It will pick up again after the morning inversion breaks."),
        [F("Litter moisture", $"about {Int(Num(c, "moisture"))} %", $"up about {Short(Num(c, "rise"))} points since sunset"), F("Head spread", Rate(Num(c, "ros")))],
        "Vesta night moisture (FBI-TG eq 3.48)",
        InsightConfidence.Physics,
        "moisture");

    static CardText AfternoonPeak(Candidate c)
    {
        if (Str(c, "variant") == "S13")
        {
            double fbi = Num(c, "fbi");
            InsightFactor[] s13 =
            [
                F("Temperature", $"about {Int(Num(c, "t"))} °C"),
                F("Humidity", $"about {Int(Num(c, "rh"))} %"),
                F("Wind", $"about {Kmh(Num(c, "u10"))} km/h from the {CompassWord(Num(c, "dir"))}"),
                .. double.IsFinite(fbi) ? [F("Fire behaviour index", $"about {Int(fbi)}")] : Array.Empty<InsightFactor>(),
            ];
            return Card(
                "Hot, dry and windy",
                $"Hot, dry {WindName(Num(c, "dir"))} winds are drying the leaf litter to a crisp (about {Int(Num(c, "t"))} °C, {Int(Num(c, "rh"))} % humidity, " +
                $"{Kmh(Num(c, "u10"))} km/h). The fire will be at its most aggressive now, and a wind change later could swing it.",
                SafetyLine("Plan both for the run now and for the change later."),
                s13,
                "Mills 2008; Sharples 2009",
                InsightConfidence.RuleOfThumb,
                "moisture", "wind");
        }
        string when = Str(c, "clock");
        InsightFactor[] factors =
        [
            F("AFDRS litter moisture", $"about {Int(Num(c, "ma"))} %"),
            .. when.Length > 0 ? [F("Driest hour", $"about {when}")] : Array.Empty<InsightFactor>(),
        ];
        return Card(
            "Afternoon peak",
            $"Litter is driest and the air hottest {(when.Length > 0 ? $"about {when}" : "now")}; north- and west-facing slopes are the driest. " +
            $"Litter moisture is about {Int(Num(c, "ma"))} % by the AFDRS equations.",
            SafetyLine("Expect the biggest runs now; re-check terrain, weather and fuel."),
            factors,
            "IRPG 2025",
            InsightConfidence.RuleOfThumb,
            "moisture");
    }

    static CardText FuelBreakBreached(Candidate c)
    {
        string safety = SafetyLine("Breaks need to be wide and patrolled; embers cross them.");
        if (Str(c, "variant") == "spot")
        {
            return Card(
                "Fire crossed the break",
                $"An ember flew across a {Int(Num(c, "width"))} m break and started a fire on the other side. Breaks slow the front but don't stop embers.",
                safety,
                [F("Break width", $"about {Int(Num(c, "width"))} m"), F("Ember flight", $"about {Int(Num(c, "travel"))} m")],
                "Wilson 1988",
                InsightConfidence.RuleOfThumb,
                "fuel", "embers");
        }
        return Card(
            "Fire crossed the break",
            $"A {Int(Num(c, "width"))} m break at {Int(Num(c, "intensity"))} kW/m has about a {Int(100 * Num(c, "p"))} % chance of being crossed (Wilson). This one was crossed.",
            safety,
            [F("Break width", $"about {Int(Num(c, "width"))} m"), F("Fire intensity", $"about {Int(Num(c, "intensity"))} kW/m"), F("Chance of crossing", $"about {Int(100 * Num(c, "p"))} %")],
            "Wilson 1988",
            InsightConfidence.RuleOfThumb,
            "fuel");
    }

    static CardText RollingDebris(Candidate c) => Card(
        "Rolling embers and logs",
        $"Burning material is rolling down this {Int(Num(c, "theta"))}° slope and can start fires below you. " +
        $"One piece stopped about {Int(Num(c, "drop"))} m below the fire edge.",
        SafetyLine("Patrol below the line; don't stand in the fall line of a burning slope."),
        [F("Slope", $"about {Int(Num(c, "theta"))}°"), F("Items in the last 10 min", Int(Num(c, "count")))],
        "Watch Out #13",
        InsightConfidence.RuleOfThumb,
        "debris");

    // ── general sub-notes (spec §10.2 second table) ──

    static CardText GeneralSteep(Candidate c) => Card(
        "Steeper than the tested range",
        $"Parts of this fire are on slopes over 20° (about {Int(100 * Num(c, "share"))} % of the fire edge). Fire models are tested on gentler " +
        "ground, so spread here could be faster than shown.",
        SafetyLine("Treat steep-slope estimates as a minimum."),
        [F("Fire edge on slopes over 20°", $"about {Int(100 * Num(c, "share"))} %")],
        "Cruz 2021; FireSim validity range (spec §6.12)",
        InsightConfidence.ModelEstimate,
        "slope");

    static CardText GeneralEmbersExit(Candidate c) => Card(
        "Embers beyond the map",
        $"About {Int(100 * Num(c, "share"))} % of burning embers are carried past the edge of the model area, up to about {Short(Num(c, "dKm"))} km. " +
        "The model only follows embers inside its map.",
        SafetyLine("Spot fires can start outside this map."),
        [F("Embers leaving the map", $"about {Int(100 * Num(c, "share"))} %")],
        "FireSim ember model",
        InsightConfidence.ModelEstimate,
        "embers");

    static CardText GeneralWindDriven(Candidate c) => Card(
        "Wind-driven fire",
        $"The wind dominates this fire: it runs with the wind (about {Kmh(Num(c, "u10"))} km/h at the head) and its plume leans over. " +
        "Most of its spread comes from the wind pushing the flames onto unburnt fuel.",
        SafetyLine("Watch the wind direction; the head follows it."),
        [F("Wind at the head", $"about {Kmh(Num(c, "u10"))} km/h"), F("Convective number", $"about {Short(Num(c, "nc"))}")],
        "Byram 1959; Nelson 1993",
        InsightConfidence.Physics,
        "wind");

    static CardText GeneralLightWind(Candidate c) => Card(
        "Light winds",
        $"Winds at the head (about {Kmh(Num(c, "u10"))} km/h) are below the range the forest model was tested on, so spread here is less certain. " +
        "In light winds the slope and the fire's own heat decide where it goes.",
        SafetyLine("Small wind shifts can change the head direction."),
        [F("Wind at the head", $"about {Kmh(Num(c, "u10"))} km/h")],
        "Cruz 2021 (Vesta Mk2 data range)",
        InsightConfidence.ModelEstimate,
        "wind");

    static CardText GeneralNarrowGully(Candidate c) => Card(
        "What the model can't see",
        $"This gully (about {Int(Num(c, "width"))} m across) is narrower than the wind model's grid (about {Int(Num(c, "gridM"))} m), " +
        "so its channelled winds are only estimated. Wind squeezed into a narrow gully is often faster and gustier than the model shows.",
        SafetyLine("Expect local winds stronger than shown."),
        [F("Gully width", $"about {Int(Num(c, "width"))} m"), F("Wind grid", $"about {Int(Num(c, "gridM"))} m")],
        "FireSim atmosphere resolution",
        InsightConfidence.SubGrid,
        "trench", "wind");

    static CardText GeneralMountainWave(Candidate c)
    {
        InsightFactor[] factors =
        [
            .. double.IsFinite(Num(c, "frH")) ? [F("Froude number", Short(Num(c, "frH")))] : Array.Empty<InsightFactor>(),
            F("Ridges facing the wind", $"about {Int(100 * Num(c, "cross"))} %"),
        ];
        return Card(
            "Strong gusts possible on lee slopes",
            "Wind crossing this range in a stable layer can plunge down the far side in strong, gusty bursts (a downslope windstorm), well " +
            "beyond what the forecast wind suggests." +
            (Num(c, "synthetic", 0) > 0 ? " Upper-air data are synthetic for this date, so this is uncertain." : ""),
            SafetyLine("Expect sudden strong winds on lee slopes and in the valleys below."),
            factors,
            "Kepert 2016; Sharples 2009",
            Num(c, "synthetic", 0) > 0 ? InsightConfidence.ModelEstimate : InsightConfidence.RuleOfThumb,
            "wind");
    }

    static CardText GeneralFoehn(Candidate c) => Card(
        "Hot dry wind off the range",
        "Air crossing the range sinks and warms on this side, so it arrives hotter and drier than the air it came from. " +
        $"Temperatures can jump and humidity drop quickly (wind over the range about {Kmh(Num(c, "uAloft"))} km/h from the {CompassWord(Num(c, "dirAloft"))}).",
        SafetyLine("Expect the fire to become more active as the wind comes over the range."),
        [F("Wind above the range", $"about {Kmh(Num(c, "uAloft"))} km/h from the {CompassWord(Num(c, "dirAloft"))}")],
        "Sharples 2009; Sharples & Ma 2026",
        InsightConfidence.RuleOfThumb,
        "wind");

    static CardText General(Candidate c)
    {
        switch (Str(c, "sub"))
        {
            case "steep": return GeneralSteep(c);
            case "embers-exit": return GeneralEmbersExit(c);
            case "wind-driven": return GeneralWindDriven(c);
            case "light-wind": return GeneralLightWind(c);
            case "narrow-gully": return GeneralNarrowGully(c);
            case "mountain-wave": return GeneralMountainWave(c);
            case "foehn": return GeneralFoehn(c);
        }
        return Card(
            "Note",
            Str(c, "text", "FireSim note."),
            SafetyLine("Keep LACES in place."),
            [],
            "FireSim",
            InsightConfidence.ModelEstimate);
    }

    /// <summary>The template of every InsightKind (spec §10.2): CARD_TEXT of the TypeScript.</summary>
    public static readonly IReadOnlyDictionary<InsightKind, Func<Candidate, CardText>> CardTexts = new Dictionary<InsightKind, Func<Candidate, CardText>>
    {
        [InsightKind.UpslopeRun] = UpslopeRun,
        [InsightKind.DownslopeBacking] = DownslopeBacking,
        [InsightKind.GullyChimney] = GullyChimney,
        [InsightKind.EruptiveSlope] = EruptiveSlope,
        [InsightKind.RidgeCrest] = RidgeCrest,
        [InsightKind.LeeSlopeEddy] = LeeSlopeEddy,
        [InsightKind.VorticityLateralSpread] = VorticityLateralSpread,
        [InsightKind.SaddleChannelling] = SaddleChannelling,
        [InsightKind.ValleyChannelling] = ValleyChannelling,
        [InsightKind.RidgeSpeedUp] = RidgeSpeedUp,
        [InsightKind.Spotting] = Spotting,
        [InsightKind.SpotFire] = SpotFire,
        [InsightKind.MassSpotting] = MassSpotting,
        [InsightKind.JunctionZone] = JunctionZone,
        [InsightKind.WindChange] = WindChange,
        [InsightKind.DeadManZone] = DeadManZone,
        [InsightKind.PlumeDominated] = PlumeDominated,
        [InsightKind.PyroconvectionRisk] = PyroconvectionRisk,
        [InsightKind.FireInducedWind] = FireInducedWind,
        [InsightKind.AnabaticWind] = AnabaticWind,
        [InsightKind.KatabaticWind] = KatabaticWind,
        [InsightKind.ThermalBelt] = ThermalBelt,
        [InsightKind.InversionBreak] = InversionBreak,
        [InsightKind.AspectDryFuel] = AspectDryFuel,
        [InsightKind.MoistGully] = MoistGully,
        [InsightKind.HeavyFuel] = HeavyFuel,
        [InsightKind.RecentBurn] = RecentBurn,
        [InsightKind.CrownFire] = CrownFire,
        [InsightKind.HighDrought] = HighDrought,
        [InsightKind.NightSlowdown] = NightSlowdown,
        [InsightKind.AfternoonPeak] = AfternoonPeak,
        [InsightKind.FuelBreakBreached] = FuelBreakBreached,
        [InsightKind.RollingDebris] = RollingDebris,
        [InsightKind.General] = General,
    };

    /// <summary>Sub-note ids of the <c>general</c> kind.</summary>
    public static readonly string[] GeneralSubs = ["steep", "embers-exit", "wind-driven", "light-wind", "narrow-gully", "mountain-wave", "foehn"];
}
