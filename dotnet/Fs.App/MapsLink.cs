// "Where is this?" from whatever the user pastes (pure, never throws): plain coordinates, a Google Maps link in any of its
// forms, the text of Google Maps' Share button, a geo: link, an OpenStreetMap link and Google's wrapper links.
// From src/ui/mapsLink.ts.
//
// What the real links look like (checked against live maps.app.goo.gl links on 2026-10-07):
//   - A shared place is one redirect to .../maps/place/<Name>/@<view lat>,<view lon>,<zoom>z/data=...!3d<lat>!4d<lon>...
//     The @ pair is where the map was centred, not the place, so the !3d…!4d… pin always wins.
//   - A dropped pin is /maps/search/<lat>,+<lon>.
//   - Some place links carry no coordinates at all. They are refused with a plain message instead of being guessed.
//   - A short link holds nothing: the caller has to ask Google (MapsShortLink). This class only recognises it.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Fs.App;

public enum LocationSource { Coordinates, GoogleMapsLink, GeoLink, OpenstreetmapLink }

public enum FailReason { Empty, NotRecognised, CommaDecimals, OutOfRange, Zero, Route, KnowledgePanel, NoCoordinates, NotAMapLink }

public abstract record ParsedLocation
{
    public string? Name { get; init; }
}

/// <summary>A position was found. <see cref="Note"/> is a remark the screen shows under the result.</summary>
public sealed record LocationFound(LatLon Position, LocationSource Source) : ParsedLocation
{
    public string? Note { get; init; }
}

/// <summary>A Google short link: the caller must ask Google where it leads (only on the phone). The url is always https.</summary>
public sealed record LocationNeedsNetwork(string Message, string Url) : ParsedLocation;

public sealed record LocationFailed(FailReason Reason, string Message) : ParsedLocation;

/// <summary>The plain-English messages (one place, so the tests and the screen agree).</summary>
public static class LocationMessages
{
    public const string Empty = "Paste a Google Maps link, or type coordinates such as -33.715, 150.285.";
    public const string NotRecognised = "Not recognised yet. Paste a Google Maps link, or type coordinates such as -33.715, 150.285.";
    public const string CommaDecimals = "Use a dot for decimals, like -33.5447, 150.4097.";
    public const string OutOfRange = "Latitude must be between -90 and 90, and longitude between -180 and 180. Check the numbers.";
    public const string Zero = "Latitude 0, longitude 0 is a spot in the ocean off Africa. Check the numbers.";
    public const string Route = "This link is a route. Open the place and share that.";
    public const string KnowledgePanel = "This is a Google search link, not a Maps link. Open the place in Google Maps and share that.";
    public static string NoCoordinates => "This link names a place but does not say where it is. Open it in Google Maps, "
        + ThisDevice.Say("touch and hold the spot to drop a pin, then share that.", "right-click the spot, click the numbers at the top of the menu to copy them, then paste them here.");
    public const string NotMapLink = "That link is not from Google Maps. Open the place in Google Maps and share that link, or paste coordinates.";
    public const string ShortLink = "This is a short Google Maps link. The app has to ask Google where it leads.";
    public const string Swapped = "These looked like longitude first, so they were swapped.";
    public const string RouteEnd = "This link is a route. The point it names was used.";
    public const string ViewCentre = "The link has no exact pin, so the middle of the map view was used.";
}

public static partial class MapsLink
{
    // The JavaScript \s. [0-9] is used for its \d: the .NET classes take other characters.
    private const string Space = @"\t\n\v\f\r \u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\ufeff";
    private const string Num = @"-?[0-9]{1,3}(?:\.[0-9]+)?";
    private const RegexOptions NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static LocationFailed Fail(FailReason reason, string message, string? name = null) =>
        new(reason, message) { Name = string.IsNullOrEmpty(name) ? null : name };

    /// <summary>Decode percent-escapes without ever throwing (a bad escape is left as typed).</summary>
    private static string SafeDecode(string s) =>
        WebUrl.DecodeComponent(s) ?? AsciiEscape().Replace(s, m =>
        {
            var c = int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return c < 0x80 ? ((char)c).ToString() : m.Value;
        });

    [GeneratedRegex("%([0-9a-fA-F]{2})")]
    private static partial Regex AsciiEscape();

    private static bool Invisible(char c) => c is >= '\u200B' and <= '\u200F' or >= '\u202A' and <= '\u202E' or >= '\u2060' and <= '\u2064' or '\uFEFF' or '\u00AD';

    private static bool OddSpace(char c) => c is '\u00A0' or '\u1680' or >= '\u2000' and <= '\u200A' or '\u202F' or '\u205F' or '\u3000';

    /// <summary>
    /// Characters that cannot be seen left out, odd spaces made plain, in one pass that stops after <paramref name="longest"/> characters
    /// kept: a hostile paste can be megabytes long (a regular expression here took 250 ms on a busy computer).
    /// </summary>
    private static string StripInvisible(string s, int longest = int.MaxValue)
    {
        var kept = new System.Text.StringBuilder(Math.Min(s.Length, longest));
        foreach (var c in s)
        {
            if (Invisible(c)) continue;
            if (kept.Length == longest) break;
            kept.Append(OddSpace(c) ? ' ' : c);
        }

        return kept.ToString();
    }

    [GeneratedRegex(@"[\u2010-\u2015\u2212\uFE63\uFF0D]")]
    private static partial Regex Dashes();

    [GeneratedRegex(@"[\u00BA\u02DA\u1D52\u2070]")]
    private static partial Regex DegreeLike();

    [GeneratedRegex(@"(?:['\u2018\u2019\u2032\u02B9\u00B4\u02BC]){2}|[\u2033\u201C\u201D\u201E\u02BA\u301E\uFF02]")]
    private static partial Regex SecondMarks();

    [GeneratedRegex(@"[\u2018\u2019\u2032\u02B9\u00B4\u02BC\u02C8]")]
    private static partial Regex MinuteMarks();

    /// <summary>Typographic minus, degree, minute and second marks, and full-width digits, become plain ones.</summary>
    private static string PlainMarks(string s)
    {
        var t = MinuteMarks().Replace(SecondMarks().Replace(DegreeLike().Replace(Dashes().Replace(s, "-"), "\u00B0"), "\""), "'");
        // NFKC of the TypeScript, as far as positions need it. A lone surrogate comes out as U+FFFD.
        return CompatForms.Plain(t);
    }

    private static string CheckPair(double lat, double lon)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180) return "range";
        return lat == 0 && lon == 0 ? "zero" : "ok";
    }

    private static ParsedLocation Found(double lat, double lon, LocationSource source, string? name = null, string? note = null)
    {
        var c = CheckPair(lat, lon);
        if (c == "range") return Fail(FailReason.OutOfRange, LocationMessages.OutOfRange, name);
        if (c == "zero") return Fail(FailReason.Zero, LocationMessages.Zero, name);
        return new LocationFound(new LatLon { Lat = lat, Lon = lon }, source)
        {
            Name = string.IsNullOrEmpty(name) ? null : name,
            Note = string.IsNullOrEmpty(note) ? null : note,
        };
    }

    [GeneratedRegex(@"[\u0000-\u001F\u007F]")]
    private static partial Regex ControlChars();

    [GeneratedRegex("[" + Space + "]+")]
    private static partial Regex Spaces();

    [GeneratedRegex("^[" + Space + @"\-–—:|·•,;]+|[" + Space + @"\-–—:|·•,;]+\z")]
    private static partial Regex EdgePunctuation();

    [GeneratedRegex("^[-+]?[0-9]")]
    private static partial Regex StartsWithNumber();

    [GeneratedRegex(@"^https?:|^www\.", NoCase)]
    private static partial Regex LooksLikeAddress();

    /// <summary>A place name: single spaces, no control characters, no coordinates, at most 60 characters; else null.</summary>
    public static string? CleanPlaceName(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        var n = Spaces().Replace(ControlChars().Replace(StripInvisible(raw), " "), " ").Trim();
        n = EdgePunctuation().Replace(n, "").Trim();
        if (n.Length < 2) return null;
        // A "name" that is really a coordinate pair or only numbers is no name.
        if (StartsWithNumber().IsMatch(n) && ParseCoordinates(n) is not null) return null;
        if (!n.EnumerateRunes().Any(Rune.IsLetter)) return null;
        if (LooksLikeAddress().IsMatch(n)) return null;
        if (n.Length > 60)
        {
            var cut = n[..60];
            var comma = cut.LastIndexOf(',');
            n = comma >= 20 ? cut[..comma] : $"{cut[..59].TrimEnd()}…";
        }

        return n;
    }

    /// <summary>"Name, 12 Some Street, Town" → "Name".</summary>
    private static string FirstPart(string name)
    {
        var i = name.IndexOf(',');
        return i >= 3 ? name[..i].Trim() : name;
    }

    // ───────────── plain coordinates ─────────────

    private abstract record Tok;

    private sealed record NumTok(double V, bool Neg, string Mark, bool Plus) : Tok;

    private sealed record HemiTok(char H) : Tok;

    private sealed record LabelTok(string Axis) : Tok;

    [GeneratedRegex(@"\G([-+])?[" + Space + @"]*([0-9]+(?:\.[0-9]+)?|\.[0-9]+)[" + Space + "]*(°|'|\")?")]
    private static partial Regex NumberToken();

    [GeneratedRegex(@"\G[A-Za-z]+")]
    private static partial Regex WordToken();

    [GeneratedRegex(@"\G[" + Space + @",;/|:=()\[\]{}<>""'_*#]+")]
    private static partial Regex SeparatorToken();

    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "coordinates", "coordinate", "coords", "coord", "gps", "location", "position", "pos", "latlon", "latlong", "latlng", "at", "is", "are", "about",
        "approx", "deg", "degrees", "d", "my", "the", "here", "me", "dd", "dms",
    };

    /// <summary>Coordinate text as tokens; null when anything else is in it.</summary>
    private static List<Tok>? Tokenise(string s)
    {
        var toks = new List<Tok>();
        var i = 0;
        var guard = 0;
        while (i < s.Length)
        {
            if (++guard > 400) return null;
            var num = NumberToken().Match(s, i);
            if (num.Success && num.Length > 0)
            {
                var sign = num.Groups[1].Value;
                toks.Add(new NumTok(double.Parse(num.Groups[2].Value, CultureInfo.InvariantCulture), sign == "-", num.Groups[3].Value, sign == "+"));
                i += num.Length;
                continue;
            }

            var sep = SeparatorToken().Match(s, i);
            if (sep.Success)
            {
                i += sep.Length;
                continue;
            }

            if (s[i] is '°' or '.')
            {
                // a stray degree sign (after a letter) or full stop
                i += 1;
                continue;
            }

            var w = WordToken().Match(s, i);
            if (!w.Success) return null;
            var word = w.Value.ToLowerInvariant();
            i += w.Length;
            if (word.Length == 1 && "nsew".Contains(word[0])) toks.Add(new HemiTok(char.ToUpperInvariant(word[0])));
            else if (word == "north") toks.Add(new HemiTok('N'));
            else if (word == "south") toks.Add(new HemiTok('S'));
            else if (word == "east") toks.Add(new HemiTok('E'));
            else if (word == "west") toks.Add(new HemiTok('W'));
            else if (word is "lat" or "latitude") toks.Add(new LabelTok("lat"));
            else if (word is "lon" or "lng" or "long" or "longitude") toks.Add(new LabelTok("lon"));
            else if (!Filler.Contains(word)) return null;
        }

        return toks;
    }

    private sealed class Group
    {
        public List<NumTok> Nums { get; } = [];
        public char? Hemi { get; set; }
        public string? Label { get; set; }
    }

    private static bool IsInteger(double v) => double.IsFinite(v) && Math.Floor(v) == v;

    /// <summary>Degrees (+ minutes + seconds) of one group, signed; null when the parts do not make sense.</summary>
    private static double? GroupValue(Group g)
    {
        var n = g.Nums;
        if (n.Count == 0 || n.Count > 3) return null;
        double deg;
        double min = 0;
        double sec = 0;
        if (n.Any(x => x.Mark != ""))
        {
            // The marks say which part each number is. A number without a mark is the degrees when it comes first.
            double? d = null, m = null, s = null;
            for (var idx = 0; idx < n.Count; idx++)
            {
                var x = n[idx];
                if (x.Mark == "°" || (x.Mark == "" && idx == 0))
                {
                    if (d is not null) return null;
                    d = x.V;
                }
                else if (x.Mark == "'")
                {
                    if (m is not null) return null;
                    m = x.V;
                }
                else if (x.Mark == "\"")
                {
                    if (s is not null) return null;
                    s = x.V;
                }
                else
                {
                    return null;
                }
            }

            if (d is null) return null;
            deg = d.Value;
            min = m ?? 0;
            sec = s ?? 0;
            if (s is not null && m is null) return null;
        }
        else
        {
            deg = n[0].V;
            if (n.Count > 1) min = n[1].V;
            if (n.Count > 2) sec = n[2].V;
        }

        if (min >= 60 || sec >= 60) return null;
        if ((n.Count > 1 || min > 0 || sec > 0) && !IsInteger(deg)) return null; // 33.5° 30' is not a thing
        if (sec > 0 && !IsInteger(min)) return null;
        var mag = deg + min / 60 + sec / 3600;
        return n[0].Neg ? -mag : mag;
    }

    // The pair found, or null, or a failure reason ("range", "zero").
    private sealed record Coords(double Lat, double Lon, bool Swapped, string? Bad = null);

    private static Coords? CoordsFromTokens(List<Tok> toks)
    {
        if (toks.Count == 0) return null;
        var hasHemi = toks.Any(t => t is HemiTok);
        var hasDeg = toks.Any(t => t is NumTok { Mark: "°" });
        var groups = new List<Group>();
        var cur = new Group();
        void Push()
        {
            if (cur.Nums.Count > 0 || cur.Hemi is not null || cur.Label is not null) groups.Add(cur);
            cur = new Group();
        }

        if (hasHemi)
        {
            // Letters delimit the groups: "S 33 32.7 E 150 24.6" (a letter opens) or "33°32'44"S 150°24'35"E" (a letter closes).
            var prefix = toks[0] is HemiTok;
            foreach (var t in toks)
            {
                if (t is NumTok n)
                {
                    cur.Nums.Add(n);
                }
                else if (t is HemiTok h)
                {
                    if (prefix)
                    {
                        if (cur.Nums.Count > 0 || cur.Hemi is not null) Push();
                        cur.Hemi = h.H;
                    }
                    else
                    {
                        if (cur.Hemi is not null) return null;
                        cur.Hemi = h.H;
                        Push();
                    }
                }
                else
                {
                    return null; // letters and labels do not mix
                }
            }

            if (cur.Nums.Count > 0 || cur.Hemi is not null) Push();
        }
        else
        {
            // No letters. Degree signs start the groups, otherwise each number is a group; labels name the axes.
            var labelAt = new List<(string Axis, int At)>();
            foreach (var t in toks)
            {
                if (t is LabelTok l)
                {
                    labelAt.Add((l.Axis, groups.Count + (cur.Nums.Count > 0 ? 1 : 0)));
                }
                else if (t is NumTok n)
                {
                    if (hasDeg)
                    {
                        if (n.Mark == "°" && cur.Nums.Count > 0) Push();
                        cur.Nums.Add(n);
                    }
                    else
                    {
                        cur.Nums.Add(n);
                        Push();
                    }
                }
                else
                {
                    return null;
                }
            }

            Push();
            if (labelAt.Count == 1 && groups.Count >= 1)
            {
                groups[Math.Min(labelAt[0].At, groups.Count - 1)].Label = labelAt[0].Axis;
            }
            else if (labelAt.Count > 1)
            {
                if (labelAt.Count != groups.Count) return null;
                for (var k = 0; k < labelAt.Count; k++) groups[k].Label = labelAt[k].Axis;
            }
        }

        if (groups.Count != 2) return null;
        var (a, b) = (groups[0], groups[1]);
        var va = GroupValue(a);
        var vb = GroupValue(b);
        if (va is null || vb is null) return null;
        static string? AxisOf(Group g) => g.Hemi is 'N' or 'S' ? "lat" : g.Hemi is 'E' or 'W' ? "lon" : g.Label;
        var axA = AxisOf(a);
        var axB = AxisOf(b);
        if (axA is not null && axB is not null && axA == axB) return null;
        if (axA is not null && axB is null) axB = axA == "lat" ? "lon" : "lat";
        if (axB is not null && axA is null) axA = axB == "lat" ? "lon" : "lat";
        // A minus sign next to N or E contradicts the letter: not coordinates.
        static double? Signed(Group g, double v) => g.Hemi switch
        {
            'N' or 'E' => g.Nums[0].Neg ? null : Math.Abs(v),
            'S' or 'W' => -Math.Abs(v),
            _ => v,
        };
        var sa = Signed(a, va.Value);
        var sb = Signed(b, vb.Value);
        if (sa is null || sb is null) return null;
        double lat, lon;
        var swapped = false;
        if (axA == "lon")
        {
            lon = sa.Value;
            lat = sb.Value;
        }
        else if (axA == "lat")
        {
            lat = sa.Value;
            lon = sb.Value;
        }
        else
        {
            lat = sa.Value;
            lon = sb.Value;
            // Longitude first: the first number cannot be a latitude but the second can.
            if (Math.Abs(lat) > 90 && Math.Abs(lon) <= 90)
            {
                (lat, lon) = (lon, lat);
                swapped = true;
            }
        }

        var c = CheckPair(lat, lon);
        return c == "ok" ? new Coords(lat, lon, swapped) : new Coords(0, 0, false, c);
    }

    [GeneratedRegex("[0-9]")]
    private static partial Regex AnyDigit();

    [GeneratedRegex("[0-9],[0-9]")]
    private static partial Regex DigitCommaDigit();

    /// <summary>
    /// Coordinates from plain text ("-33.5447, 150.4097", "33.5447° S, 150.4097° E", "S33 32.737 E150 24.585" …). A
    /// longitude-first pair is swapped (and says so). Null if the text is anything else; a decimal comma is not supported.
    /// The result is a <see cref="LocationFound"/> or a <see cref="LocationFailed"/>.
    /// </summary>
    public static ParsedLocation? ParseCoordinates(string? text)
    {
        if (text is null || text.Length == 0 || text.Length > 300) return null;
        var s = PlainMarks(StripInvisible(text)).Trim();
        if (!AnyDigit().IsMatch(s)) return null;
        var toks = Tokenise(s);
        if (toks is null) return null;
        var c = CoordsFromTokens(toks);
        if (c is null)
        {
            // "-33,5447 150,4097": commas as decimal points
            if (!s.Contains('.') && DigitCommaDigit().IsMatch(s) && toks.Count(t => t is NumTok) >= 3) return Fail(FailReason.CommaDecimals, LocationMessages.CommaDecimals);
            return null;
        }

        if (c.Bad == "range") return Fail(FailReason.OutOfRange, LocationMessages.OutOfRange);
        if (c.Bad == "zero") return Fail(FailReason.Zero, LocationMessages.Zero);
        return new LocationFound(new LatLon { Lat = c.Lat, Lon = c.Lon }, LocationSource.Coordinates) { Note = c.Swapped ? LocationMessages.Swapped : null };
    }

    // ───────────── URLs ─────────────

    /// <summary>A link without the punctuation that follows it in a sentence; a ")" stays when the link has its own "(".</summary>
    private static string TrimUrl(string raw)
    {
        var open = raw.Count(c => c == '(');
        var close = raw.Count(c => c == ')');
        var end = raw.Length;
        while (end > 0)
        {
            var last = raw[end - 1];
            if (last == ')')
            {
                if (close <= open) break;
                close--;
            }
            else if (!".,;:!?]}>'\"”’»…".Contains(last))
            {
                break;
            }

            end--;
        }

        return raw[..end];
    }

    [GeneratedRegex(@"(https?://|geo:)[^" + Space + @"<>""“”«»]+", NoCase)]
    private static partial Regex WithScheme();

    // Links pasted without https:// (a share app that drops it, or typed by hand).
    [GeneratedRegex(
        @"(^|[^A-Za-z0-9_./@:-])((?:(?:www\.|maps\.|m\.)?google\.[a-z]{2,3}(?:\.[a-z]{2})?/(?:maps|url)|maps\.google\.[a-z]{2,3}(?:\.[a-z]{2})?/|(?:www\.)?goo\.gl/maps/|maps\.app\.goo\.gl/|g\.co/kgs/|(?:www\.)?openstreetmap\.org/)[^"
        + Space + @"<>""“”«»]*)",
        NoCase)]
    private static partial Regex Bare();

    private sealed record Link(string Url, int Start, int End);

    /// <summary>The links in a text, in order of appearance.</summary>
    private static List<Link> FindUrls(string text)
    {
        var output = new List<Link>();
        void Add(string raw, int start)
        {
            var u = TrimUrl(raw);
            if (u.Length > 7) output.Add(new Link(u, start, start + raw.Length));
        }

        foreach (Match m in WithScheme().Matches(text))
        {
            if (m.Groups[1].Value.Equals("geo:", StringComparison.OrdinalIgnoreCase) && m.Index > 0 && char.IsAsciiLetterOrDigit(text[m.Index - 1])) continue; // "…geo:" inside a word
            Add(m.Value, m.Index);
        }

        foreach (Match m in Bare().Matches(text))
        {
            var at = m.Index + m.Groups[1].Length;
            if (output.Any(o => at >= o.Start && at < o.End)) continue;
            Add(m.Groups[2].Value, at);
        }

        return output.OrderBy(x => x.Start).ToList();
    }

    [GeneratedRegex(@"^(?:[a-z0-9-]+\.)*google\.(?:com?\.[a-z]{2}|[a-z]{2,3})\z")]
    private static partial Regex GoogleHost();

    /// <summary>A Google host (google.com, maps.google.com.au, consent.google.de …); "google.com.evil.example" is not.</summary>
    public static bool IsGoogleHost(string host) => GoogleHost().IsMatch(host.ToLowerInvariant());

    /// <summary>Hosts a Google short link may hand over to (the short-link resolver follows nothing else).</summary>
    public static bool IsGoogleFamilyHost(string host)
    {
        var h = host.ToLowerInvariant();
        return IsGoogleHost(h) || h == "goo.gl" || h == "maps.app.goo.gl";
    }

    [GeneratedRegex("^/maps/[^/]+", NoCase)]
    private static partial Regex ShortMapsPath();

    /// <summary>True for a Google short link that holds no coordinates.</summary>
    public static bool IsMapsShortLink(string url)
    {
        var u = WebUrl.TryParse(url);
        if (u is null || u.Protocol is not ("https:" or "http:")) return false;
        var host = u.Hostname.ToLowerInvariant();
        if (host == "maps.app.goo.gl") return u.Pathname.Replace("/", "").Length > 0;
        return host is "goo.gl" or "www.goo.gl" && ShortMapsPath().IsMatch(u.Pathname);
    }

    [GeneratedRegex("!3d(" + Num + ")!4d(" + Num + ")")]
    private static partial Regex Pin();

    [GeneratedRegex("!2d(" + Num + ")!3d(" + Num + ")")]
    private static partial Regex Embed();

    [GeneratedRegex("@(" + Num + "),(" + Num + @")(?=[,/?#&]|\z)")]
    private static partial Regex At();

    [GeneratedRegex("!2m2!1d(" + Num + ")!2d(" + Num + ")")]
    private static partial Regex Waypoint();

    [GeneratedRegex("^loc:[" + Space + "]*", NoCase)]
    private static partial Regex LocPrefix();

    [GeneratedRegex(@"^([^\n\r\u2028\u2029]*?)\(([^()]{1,80})\)[" + Space + @"]*\z")]
    private static partial Regex Labelled();

    [GeneratedRegex(@"^([^\n\r\u2028\u2029]*)@([^\n\r\u2028\u2029]+)\z")]
    private static partial Regex NameAt();

    private static double N(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    // "-33.5, 150.4", "loc:-33.5,150.4", "-33.5,150.4(Label)", "Place Name@-33.5,150.4" → a result, or null.
    private static ParsedLocation? FromQueryValue(string v)
    {
        var q = PlainMarks(StripInvisible(v)).Trim();
        if (q.Length == 0) return null;
        q = LocPrefix().Replace(q, "");
        string? name = null;
        var label = Labelled().Match(q);
        if (label.Success && ParseCoordinates(label.Groups[1].Value) is not null)
        {
            name = CleanPlaceName(label.Groups[2].Value);
            q = label.Groups[1].Value;
        }

        var at = NameAt().Match(q);
        if (at.Success && ParseCoordinates(at.Groups[2].Value) is not null)
        {
            name = CleanPlaceName(FirstPart(at.Groups[1].Value)) ?? name;
            q = at.Groups[2].Value;
        }

        return ParseCoordinates(q) switch
        {
            null => null,
            LocationFound c => new LocationFound(c.Position, LocationSource.Coordinates) { Name = name },
            var failed => failed,
        };
    }

    [GeneratedRegex(@"^(?:my|your|current)[" + Space + @"]*location\z|^here\z", NoCase)]
    private static partial Regex CurrentLocation();

    [GeneratedRegex("^https?://", NoCase)]
    private static partial Regex HttpStart();

    private sealed class Query(IReadOnlyList<KeyValuePair<string, string>> pairs)
    {
        public string? Get(string key) => pairs.Where(p => p.Key == key).Select(p => p.Value).FirstOrDefault();
        public bool Has(string key) => pairs.Any(p => p.Key == key);
    }

    private static Query SearchOf(WebUrl u) => new(WebUrl.Params(u.Search));

    private static string? PathName(string[] segs, int at)
    {
        var raw = at >= 0 && at < segs.Length ? segs[at] : "";
        if (raw.Length == 0 || raw.StartsWith('@') || raw.StartsWith("data=", StringComparison.Ordinal)) return null;
        return CleanPlaceName(FirstPart(raw));
    }

    /// <summary>One Google Maps address. <paramref name="depth"/> stops a wrapper that wraps itself.</summary>
    private static ParsedLocation ParseGoogleUrl(WebUrl u, int depth)
    {
        var host = u.Hostname.ToLowerInvariant();
        var path = u.Pathname;
        var lowPath = path.ToLowerInvariant();
        var sp = SearchOf(u);

        // consent.google.com/m?continue=<the real address>, google.com/url?q=<the real address>
        var isConsent = host.StartsWith("consent.", StringComparison.Ordinal) || host.StartsWith("consent-", StringComparison.Ordinal);
        if (isConsent || lowPath == "/url" || lowPath.StartsWith("/url/", StringComparison.Ordinal))
        {
            if (depth > 3) return Fail(FailReason.NotRecognised, LocationMessages.NotRecognised);
            foreach (var key in new[] { "continue", "url", "q", "u", "dest" })
            {
                var raw = sp.Get(key);
                if (string.IsNullOrEmpty(raw)) continue;
                var target = raw.Trim();
                for (var k = 0; k < 2 && !HttpStart().IsMatch(target); k++) target = SafeDecode(target);
                if (!HttpStart().IsMatch(target)) continue;
                if (WebUrl.TryParse(target) is { } inner) return ClassifyUrl(inner, depth + 1);
            }

            return Fail(FailReason.NotAMapLink, LocationMessages.NotMapLink);
        }

        var onMapsHost = host.StartsWith("maps.", StringComparison.Ordinal) || host == "maps.google.com";
        if (!onMapsHost && !lowPath.StartsWith("/maps", StringComparison.Ordinal) && lowPath != "/m") return Fail(FailReason.NotAMapLink, LocationMessages.NotMapLink);

        var segs = path.Split('/').Select(x => SafeDecode(x.Replace('+', ' '))).ToArray();
        string Seg(int i) => i >= 0 && i < segs.Length ? segs[i] : "";
        // [ "", "maps", "place", "Name", "@..", "data=.." ]
        var mi = Array.FindIndex(segs, s => s.ToLowerInvariant() == "maps");
        var kind = Seg(mi + 1).ToLowerInvariant();
        var decodedAll = SafeDecode(path + u.Search + u.Hash);

        // ── a route: one point is fine, a real route is refused ──
        if (kind == "dir" || sp.Has("daddr") || sp.Has("destination") || sp.Get("map_action") == "dir" || sp.Get("dir_action") == "navigate")
        {
            return ParseRoute(u, segs, mi, kind);
        }

        // ── 1. the pin: !3d<lat>!4d<lon> ──
        var pin = Pin().Match(decodedAll);
        var name = kind is "place" or "search" ? PathName(segs, mi + 2) : null;
        if (pin.Success) return Found(N(pin.Groups[1].Value), N(pin.Groups[2].Value), LocationSource.GoogleMapsLink, name);

        // ── 2. an embed address: !2d<lon>!3d<lat> ──
        var emb = Embed().Match(decodedAll);
        if (emb.Success && (kind == "embed" || sp.Has("pb"))) return Found(N(emb.Groups[2].Value), N(emb.Groups[1].Value), LocationSource.GoogleMapsLink, name);

        // ── 3. the words in the path are themselves coordinates ──
        if (kind is "place" or "search" && Seg(mi + 2).Length > 0)
        {
            var c = ParseCoordinates(Seg(mi + 2));
            if (c is not null) return c is LocationFound f ? Found(f.Position.Lat, f.Position.Lon, LocationSource.GoogleMapsLink) : c;
        }

        // ── 4. the query: q=, query=, then ll= and the other map centres ──
        string? qName = null;
        foreach (var key in new[] { "q", "query" })
        {
            var v = sp.Get(key);
            if (string.IsNullOrEmpty(v)) continue;
            var r = FromQueryValue(v);
            if (r is LocationFailed) return r;
            if (r is LocationFound f) return Found(f.Position.Lat, f.Position.Lon, LocationSource.GoogleMapsLink, CleanPlaceName(f.Name) ?? name);
            qName ??= CleanPlaceName(FirstPart(v));
        }

        foreach (var key in new[] { "ll", "center", "sll", "cbll", "viewpoint" })
        {
            var v = sp.Get(key);
            if (string.IsNullOrEmpty(v)) continue;
            var c = ParseCoordinates(v);
            if (c is null) continue;
            if (c is not LocationFound f) return c;
            var note = key is "ll" or "center" or "sll" && (qName ?? name) is not null ? LocationMessages.ViewCentre : null;
            return Found(f.Position.Lat, f.Position.Lon, LocationSource.GoogleMapsLink, name ?? qName, note);
        }

        // ── 5. the map view: @<lat>,<lon>,<zoom>z ──
        var at = At().Match(decodedAll);
        if (at.Success) return Found(N(at.Groups[1].Value), N(at.Groups[2].Value), LocationSource.GoogleMapsLink, name ?? qName, (name ?? qName) is not null ? LocationMessages.ViewCentre : null);

        return Fail(FailReason.NoCoordinates, LocationMessages.NoCoordinates, name ?? qName);
    }

    /// <summary>A directions link: use the point only when it is the one clear answer.</summary>
    private static ParsedLocation ParseRoute(WebUrl u, string[] segs, int mi, string kind)
    {
        var sp = SearchOf(u);
        var refuse = Fail(FailReason.Route, LocationMessages.Route);
        var points = new List<string>();
        if (kind == "dir")
        {
            // /maps/dir/<from>/<to>/<…more>/@view/data=…  ("dir//<to>" has an empty "from": the phone's own position)
            foreach (var s in segs.Skip(mi + 2))
            {
                if (s.StartsWith('@') || s.StartsWith("data=", StringComparison.Ordinal)) break;
                points.Add(s.Trim());
            }

            while (points.Count > 0 && points[^1].Length == 0) points.RemoveAt(points.Count - 1);
        }

        var dest = sp.Get("destination") ?? sp.Get("daddr");
        var origin = sp.Get("origin") ?? sp.Get("saddr");
        if (!string.IsNullOrEmpty(dest))
        {
            points.Clear();
            if (!string.IsNullOrEmpty(origin)) points.Add(origin);
            points.Add(dest);
        }

        var named = points.Where(p => p.Length > 0 && !CurrentLocation().IsMatch(p)).ToList();
        if (named.Count != 1) return refuse;
        var c = ParseCoordinates(named[0]);
        if (c is not null) return c is LocationFound f ? Found(f.Position.Lat, f.Position.Lon, LocationSource.GoogleMapsLink, null, LocationMessages.RouteEnd) : c;
        // One named place: its waypoint is in the data part as !2m2!1d<lon>!2d<lat>; exactly one is the clear answer.
        var wp = Waypoint().Matches(SafeDecode(u.Pathname));
        if (wp.Count == 1) return Found(N(wp[0].Groups[2].Value), N(wp[0].Groups[1].Value), LocationSource.GoogleMapsLink, CleanPlaceName(FirstPart(named[0])), LocationMessages.RouteEnd);
        return refuse;
    }

    [GeneratedRegex(@"^[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?\z")]
    private static partial Regex DecimalNumber();

    /// <summary>JavaScript's Number(text).</summary>
    private static double JsNumber(string s)
    {
        var t = s.Trim();
        if (t.Length == 0) return 0;
        if (t is "Infinity" or "+Infinity") return double.PositiveInfinity;
        if (t == "-Infinity") return double.NegativeInfinity;
        if (t.Length > 2 && t[0] == '0' && char.ToLowerInvariant(t[1]) is 'x' or 'o' or 'b')
        {
            var radix = char.ToLowerInvariant(t[1]) switch { 'x' => 16, 'o' => 8, _ => 2 };
            double v = 0;
            foreach (var c in t[2..])
            {
                if (!char.IsAsciiHexDigit(c) || Uri.FromHex(c) >= radix) return double.NaN;
                v = v * radix + Uri.FromHex(c);
            }

            return v;
        }

        return DecimalNumber().IsMatch(t) ? double.Parse(t, CultureInfo.InvariantCulture) : double.NaN;
    }

    [GeneratedRegex(@"^([0-9]{1,2}(?:\.[0-9]+)?)/(" + Num + ")/(" + Num + @")\z")]
    private static partial Regex OsmHash();

    private static ParsedLocation ParseOsmUrl(WebUrl u)
    {
        var sp = SearchOf(u);
        var mlat = sp.Get("mlat");
        var mlon = sp.Get("mlon");
        if (!string.IsNullOrEmpty(mlat) && !string.IsNullOrEmpty(mlon)) return Found(JsNumber(mlat), JsNumber(mlon), LocationSource.OpenstreetmapLink);
        var hash = new Query(WebUrl.Params(u.Hash.StartsWith('#') ? u.Hash[1..] : u.Hash));
        var hm = OsmHash().Match(hash.Get("map") ?? "");
        if (hm.Success) return Found(N(hm.Groups[2].Value), N(hm.Groups[3].Value), LocationSource.OpenstreetmapLink);
        var lat = sp.Get("lat");
        var lon = sp.Get("lon");
        if (!string.IsNullOrEmpty(lat) && !string.IsNullOrEmpty(lon)) return Found(JsNumber(lat), JsNumber(lon), LocationSource.OpenstreetmapLink);
        return Fail(FailReason.NoCoordinates, LocationMessages.NoCoordinates);
    }

    [GeneratedRegex(@"\(([^()]{1,80})\)[" + Space + @"]*\z")]
    private static partial Regex TrailingLabel();

    private static ParsedLocation ParseGeoUri(string raw)
    {
        var body = raw.StartsWith("geo:", StringComparison.OrdinalIgnoreCase) ? raw[4..] : raw;
        var qi = body.IndexOf('?');
        var head = (qi >= 0 ? body[..qi] : body).Split(';')[0];
        var query = new Query(qi >= 0 ? WebUrl.Params(body[(qi + 1)..]) : []);
        var parts = head.Split(',');
        var lat = parts.Length > 0 && parts[0].Trim().Length > 0 ? JsNumber(parts[0]) : double.NaN;
        var lon = parts.Length > 1 && parts[1].Trim().Length > 0 ? JsNumber(parts[1]) : double.NaN;
        var q = query.Get("q") ?? "";
        var fromQ = q.Length > 0 ? FromQueryValue(q) : null;
        var lbl = TrailingLabel().Match(q);
        var qLabel = CleanPlaceName(lbl.Success ? lbl.Groups[1].Value : null) ?? (fromQ is LocationFound n ? CleanPlaceName(n.Name) : null);
        if (double.IsFinite(lat) && double.IsFinite(lon) && !(lat == 0 && lon == 0)) return Found(lat, lon, LocationSource.GeoLink, qLabel);
        if (fromQ is LocationFailed) return fromQ;
        if (fromQ is LocationFound f) return Found(f.Position.Lat, f.Position.Lon, LocationSource.GeoLink, qLabel);
        // geo:0,0?q=Mount+Tomah is how an app asks "find this place": it holds a name, not coordinates
        if (q.Length == 0 && double.IsFinite(lat) && double.IsFinite(lon)) return Fail(FailReason.Zero, LocationMessages.Zero);
        return Fail(FailReason.NoCoordinates, LocationMessages.NoCoordinates, CleanPlaceName(FirstPart(q)));
    }

    [GeneratedRegex(@"^/kgs(/|\z)", NoCase)]
    private static partial Regex KgsPath();

    /// <summary>Classify and parse a parsed URL.</summary>
    private static ParsedLocation ClassifyUrl(WebUrl u, int depth)
    {
        var host = u.Hostname.ToLowerInvariant();
        if (host.EndsWith('.')) host = host[..^1];
        var proto = u.Protocol.ToLowerInvariant();
        if (proto == "geo:") return ParseGeoUri(u.Href);
        if (proto is not ("https:" or "http:")) return Fail(FailReason.NotAMapLink, LocationMessages.NotMapLink);
        if (host == "g.co" && KgsPath().IsMatch(u.Pathname)) return Fail(FailReason.KnowledgePanel, LocationMessages.KnowledgePanel);
        if (host == "maps.app.goo.gl" && depth < 3)
        {
            // maps.app.goo.gl/?link=<the real address> carries the address in the link itself
            var inner = SearchOf(u).Get("link");
            if (!string.IsNullOrEmpty(inner) && HttpStart().IsMatch(inner) && WebUrl.TryParse(inner) is { } url) return ClassifyUrl(url, depth + 1);
        }

        if (IsMapsShortLink(u.Href)) return new LocationNeedsNetwork(LocationMessages.ShortLink, $"https://{host}{u.Pathname}{u.Search}");
        if (host is "openstreetmap.org" or "www.openstreetmap.org" or "osm.org" or "www.osm.org") return ParseOsmUrl(u);
        return IsGoogleHost(host) ? ParseGoogleUrl(u, depth) : Fail(FailReason.NotAMapLink, LocationMessages.NotMapLink);
    }

    // ───────────── the text around a link ─────────────

    [GeneratedRegex("^https?:", NoCase)]
    private static partial Regex HttpScheme();

    // share boilerplate is not a place name
    [GeneratedRegex(@"google maps|maps\.google|^(?:see|check out|take a look|look at|here is|here's|i'?m at|meet|location|map)(?![A-Za-z0-9_])", NoCase)]
    private static partial Regex Boilerplate();

    [GeneratedRegex(@"[:\-–—|·]+[" + Space + @"]*\z")]
    private static partial Regex TrailingSeparators();

    private static string? NameBefore(string before)
    {
        var lines = before.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => StripInvisible(l).Trim())
            .Where(l => l.Length > 0 && !HttpScheme().IsMatch(l));
        foreach (var line in lines)
        {
            // coordinates written above a link are not a place name
            if (ParseCoordinates(line) is not null) continue;
            if (Boilerplate().IsMatch(line)) continue;
            if (CleanPlaceName(FirstPart(TrailingSeparators().Replace(line, ""))) is { } n) return n;
        }

        return null;
    }

    /// <summary>
    /// Whatever was pasted → a position, or why not. Never throws. The first Google-Maps-like link in the text is used; a
    /// text with no link is read as coordinates. A short link comes back as <see cref="LocationNeedsNetwork"/>.
    /// </summary>
    public static ParsedLocation ParseLocationText(string? text)
    {
        try
        {
            return ParseInner(text ?? "");
        }
        catch (Exception)
        {
            return Fail(FailReason.NotRecognised, LocationMessages.NotRecognised);
        }
    }

    private static ParsedLocation ParseInner(string input)
    {
        var text = StripInvisible(input, 4000).Trim();
        if (text.Length == 0) return Fail(FailReason.Empty, LocationMessages.Empty);
        var urls = FindUrls(text);
        if (urls.Count == 0) return ParseCoordinates(text) ?? Fail(FailReason.NotRecognised, LocationMessages.NotRecognised);
        ParsedLocation? firstFailure = null;
        for (var idx = 0; idx < urls.Count; idx++)
        {
            var (url, start, end) = urls[idx];
            var from = idx == 0 ? 0 : urls[idx - 1].End;
            var before = from < start ? text[from..start] : "";
            var hint = NameBefore(before);
            var u = WebUrl.TryParse(url.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("geo:", StringComparison.OrdinalIgnoreCase) ? url : $"https://{url}");
            if (u is null) continue;
            var r = ClassifyUrl(u, 0);
            if (r is LocationFound found)
            {
                // a name written above the link is the person's own wording; the link's /place/<name>/ is Google's
                var name = hint ?? found.Name;
                return name is null ? found : found with { Name = name };
            }

            if (r is LocationNeedsNetwork)
            {
                // Coordinates written beside a short link beat a network round trip.
                var rest = $"{text[..start]} {text[Math.Min(end, text.Length)..]}";
                if (ParseCoordinates(rest) is LocationFound c) return hint is null ? c : c with { Name = hint };
            }

            var withName = hint is not null && r.Name is null ? r with { Name = hint } : r;
            if (firstFailure is null || (firstFailure is LocationFailed { Reason: FailReason.NotAMapLink } && r is not LocationFailed { Reason: FailReason.NotAMapLink })) firstFailure = withName;
        }

        return firstFailure ?? Fail(FailReason.NotRecognised, LocationMessages.NotRecognised);
    }

    // ───────────── the page behind a link (short-link fallback) ─────────────

    // Google's own default map (the middle of the USA at zoom 4): no place is known.
    private static bool IsGenericCentre(double lat, double lon) => Math.Abs(lat - 37.0625) < 1e-3 && Math.Abs(lon + 95.677068) < 1e-2;

    /// <summary>At most this much of a page is read (a Google Maps page is 200 to 900 kB of script).</summary>
    public const int MAX_PAGE_CHARS = 512 * 1024;

    [GeneratedRegex(@"<(?:link|meta)(?![A-Za-z0-9_])[^<>]{0,2000}>", NoCase)]
    private static partial Regex HeadTag();

    [GeneratedRegex("(?<![A-Za-z0-9_])rel=[\"']canonical[\"']", NoCase)]
    private static partial Regex RelCanonical();

    [GeneratedRegex("(?<![A-Za-z0-9_])href=[\"']([^\"']+)[\"']", NoCase)]
    private static partial Regex Href();

    [GeneratedRegex("(?<![A-Za-z0-9_])property=[\"']og:url[\"']", NoCase)]
    private static partial Regex OgUrl();

    [GeneratedRegex("(?<![A-Za-z0-9_])content=[\"']([^\"']+)[\"']", NoCase)]
    private static partial Regex MetaContent();

    [GeneratedRegex(@"@(-?[0-9]{1,3}\.[0-9]{3,}),(-?[0-9]{1,3}\.[0-9]{3,}),[0-9]+(?:\.[0-9]+)?[zma]")]
    private static partial Regex View();

    [GeneratedRegex("[" + Space + "\"'<>]")]
    private static partial Regex Break();

    /// <summary>
    /// Last resort for a page reached through a short link whose address holds no coordinates: the address it names itself, a
    /// pin, the static map picture or a view. Google's default picture is refused. Every scan is linear in the page.
    /// </summary>
    public static LocationFound? ScanMapsPage(string html)
    {
        try
        {
            var page = html[..Math.Min(html.Length, MAX_PAGE_CHARS)];
            var decoded = page.Replace("&amp;", "&", StringComparison.Ordinal);
            // 1. the page's own address
            var tags = 0;
            for (var m = HeadTag().Match(decoded); m.Success; m = m.NextMatch())
            {
                if (++tags > 400) break;
                var tag = m.Value;
                var value = RelCanonical().IsMatch(tag) ? Href().Match(tag) : OgUrl().IsMatch(tag) ? MetaContent().Match(tag) : null;
                if (value is null || !value.Success) continue;
                if (ParseLocationText(value.Groups[1].Value) is LocationFound r) return r with { Note = null };
            }

            static LocationFound PageFix(double lat, double lon, string? note = null) =>
                new(new LatLon { Lat = lat, Lon = lon }, LocationSource.GoogleMapsLink) { Note = note };

            // 2. a pin
            var pins = 0;
            for (var m = Pin().Match(decoded); m.Success; m = m.NextMatch())
            {
                if (++pins > 200) break;
                var (lat, lon) = (N(m.Groups[1].Value), N(m.Groups[2].Value));
                if (CheckPair(lat, lon) == "ok" && !IsGenericCentre(lat, lon)) return PageFix(lat, lon);
            }

            // 3. the static map picture: a marker, or a centre at a close zoom
            var lower = decoded.ToLowerInvariant();
            static bool Delimiter(char c) => c <= 32 || c is '"' or '\'' or '<' or '>';
            var at = 0;
            for (var tries = 0; tries < 100; tries++)
            {
                var i = lower.IndexOf("staticmap", Math.Min(at, lower.Length), StringComparison.Ordinal);
                if (i < 0) break;
                at = i + 9;
                var a = i;
                for (var lo = Math.Max(0, i - 400); a > lo && !Delimiter(decoded[a - 1]); a--) { }
                var b = at;
                for (var hi = Math.Min(decoded.Length, at + 2000); b < hi && !Delimiter(decoded[b]); b++) { }
                var address = decoded[a..b];
                if (!HttpStart().IsMatch(address)) continue;
                if (WebUrl.TryParse(address) is not { } url) continue;
                var q = SearchOf(url);
                var zoom = JsNumber(q.Get("zoom") ?? "0");
                var mk = q.Get("markers");
                var marker = (mk ?? "").Split('|')[^1];
                var mp = string.IsNullOrEmpty(mk) ? null : ParseCoordinates(marker[(marker.LastIndexOf(':') + 1)..]) as LocationFound;
                if (mp is not null && !IsGenericCentre(mp.Position.Lat, mp.Position.Lon)) return PageFix(mp.Position.Lat, mp.Position.Lon);
                var centre = q.Get("center");
                var cp = string.IsNullOrEmpty(centre) ? null : ParseCoordinates(centre) as LocationFound;
                if (cp is not null && zoom >= 8 && !IsGenericCentre(cp.Position.Lat, cp.Position.Lon)) return PageFix(cp.Position.Lat, cp.Position.Lon, LocationMessages.ViewCentre);
            }

            // 4. a view in a Maps path: the "/maps/" is at most 400 characters before the "@", with no break between
            var views = 0;
            for (var m = View().Match(decoded); m.Success; m = m.NextMatch())
            {
                if (++views > 50) break;
                var before = decoded[Math.Max(0, m.Index - 400)..m.Index];
                var k = before.LastIndexOf("/maps/", StringComparison.Ordinal);
                if (k < 0 || Break().IsMatch(before[k..])) continue;
                var (lat, lon) = (N(m.Groups[1].Value), N(m.Groups[2].Value));
                if (CheckPair(lat, lon) == "ok" && !IsGenericCentre(lat, lon)) return PageFix(lat, lon, LocationMessages.ViewCentre);
            }

            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ───────────── what the Setup box stores ─────────────

    /// <summary>"-33.54470, 150.40970": the text kept in the Setup form (5 decimals, about 1 m).</summary>
    public static string FormatCoordinateText(LatLon p)
    {
        static string Fixed(double v) => (v == 0 ? 0 : v).ToString("F5", CultureInfo.InvariantCulture);
        return $"{Fixed(p.Lat)}, {Fixed(p.Lon)}";
    }

    [GeneratedRegex(@"[:/]|goo\.gl", NoCase)]
    private static partial Regex LinkLike();

    /// <summary>
    /// The text of the Setup box that is safe to remember: coordinates only. Typed coordinates are kept as typed; anything
    /// with a link becomes "lat, lon", anything else is dropped, so a share link (it carries a place id) is never stored.
    /// </summary>
    public static string RememberableText(string? text)
    {
        if (text is null) return "";
        var t = text.Trim();
        if (t.Length == 0) return "";
        if (ParseLocationText(t) is not LocationFound r) return "";
        if (r.Source == LocationSource.Coordinates && t.Length <= 80 && !LinkLike().IsMatch(t)) return Spaces().Replace(t, " ");
        return FormatCoordinateText(r.Position);
    }
}
