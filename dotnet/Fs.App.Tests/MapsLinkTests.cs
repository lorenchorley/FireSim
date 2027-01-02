// The reading of pasted text: src/ui/mapsLink.test.ts and src/ui/mapsLink.corpus.test.ts. The inputs are in
// MapsLinkCases.cs.
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
public sealed class MapsLinkTests
{
    private static string Kebab(string word) => Regex.Replace(word, "(?<!^)(?=[A-Z])", "-").ToLowerInvariant();

    private static string Reason(ParsedLocation r) => r switch
    {
        LocationNeedsNetwork => "short-link-needs-network",
        LocationFailed f => Kebab(f.Reason.ToString()),
        _ => "ok",
    };

    private static LocationFound Found(string text)
    {
        var r = MapsLink.ParseLocationText(text);
        Assert.IsInstanceOfType<LocationFound>(r, $"expected a position, got {Reason(r)}");
        return (LocationFound)r;
    }

    private static void AssertPosition(double lat, double lon, LatLon actual, double tolerance)
    {
        Assert.AreEqual(lat, actual.Lat, tolerance);
        Assert.AreEqual(lon, actual.Lon, tolerance);
    }

    /// <summary>
    /// What:  real and typical Google Maps addresses, share texts and wrapper links give their position, name, source and note.
    /// Why:   a pasted link would put the fire model on the wrong place, or on none.
    /// ELI18: A link from Google Maps gives the same place that the person means.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.Real), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    [DynamicData(nameof(MapsLinkCases.Google), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    [DynamicData(nameof(MapsLinkCases.Wrapped), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseLocationText_MapsAddress_GivesThePlace(string title, string input, double lat, double lon, string? name, string source, string? note)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = Found(input);

        // Assert
        AssertPosition(lat, lon, r.Position, 5e-7);
        Assert.AreEqual(name, r.Name, title);
        Assert.AreEqual(source, Kebab(r.Source.ToString()), title);
        Assert.AreEqual(note, r.Note, title);
    }

    /// <summary>
    /// What:  a link that cannot be used gives its reason and a sentence for the person.
    /// Why:   a route or a look-alike site could be read as a place, or the person would not know what to do.
    /// ELI18: A bad link gives no place. It gives a message that says why.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.Unusable), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseLocationText_UnusableLink_SaysWhy(string title, string input, string reason)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ParseLocationText(input);

        // Assert
        Assert.AreEqual(reason, Reason(r), title);
        Assert.IsGreaterThan(10, ((LocationFailed)r).Message.Length);
    }

    /// <summary>
    /// What:  plain coordinates in the usual written forms give their position, without a note.
    /// Why:   typed coordinates would be refused or read wrongly.
    /// ELI18: Numbers that a person types give the correct point.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.PlainCoordinates), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseCoordinates_WrittenForm_GivesThePosition(string title, string input, double lat, double lon)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ParseCoordinates(input) as LocationFound;

        // Assert
        Assert.IsNotNull(r, title);
        AssertPosition(lat, lon, r.Position, 5e-6);
        Assert.AreEqual(LocationSource.Coordinates, r.Source);
        Assert.IsNull(r.Note);
    }

    /// <summary>
    /// What:  text that is not a pair of coordinates gives no position.
    /// Why:   a postcode, a date or a phone number would move the model to an unrelated place.
    /// ELI18: Words and other numbers are not a point on the map.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.NotCoordinates), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseCoordinates_OtherText_GivesNoPosition(string input)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ParseCoordinates(input);

        // Assert
        Assert.IsNotInstanceOfType<LocationFound>(r);
    }

    /// <summary>
    /// What:  every input of the audit corpus that means a place gives that place.
    /// Why:   the parser could answer with a wrong position, the one thing it must never do.
    /// ELI18: An independent list of pasted texts gives the places that a person means.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.CorpusFound), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseLocationText_CorpusPlace_GivesTheGroundTruth(string id, string input, double lat, double lon, string? name, string? namePattern, bool note, string? source)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = Found(input);

        // Assert
        AssertPosition(lat, lon, r.Position, 5e-6);
        if (name is not null) Assert.AreEqual(name, r.Name, id);
        if (namePattern is not null) Assert.MatchesRegex(new Regex(namePattern), r.Name ?? "", id);
        if (note) Assert.IsFalse(string.IsNullOrEmpty(r.Note), id);
        if (source is not null) Assert.AreEqual(source, Kebab(r.Source.ToString()), id);
    }

    /// <summary>
    /// What:  every input of the audit corpus that means no place is refused with an accepted reason.
    /// Why:   a hostile or unrelated text would be taken for a place.
    /// ELI18: An independent list of bad texts gives no place and a clear message.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.CorpusRefused), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseLocationText_CorpusNonPlace_IsRefused(string id, string input, string[] reasons, string? name)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ParseLocationText(input);

        // Assert
        Assert.IsNotInstanceOfType<LocationFound>(r, id);
        CollectionAssert.Contains(reasons, Reason(r), id);
        if (name is not null) Assert.AreEqual(name, r.Name, id);
        Assert.IsGreaterThan(10, ((LocationFailed)r).Message.Length);
    }

    /// <summary>
    /// What:  a short link of the corpus asks for the network and keeps the name written with it.
    /// Why:   short links, the usual share of the phone, would be refused.
    /// ELI18: A short link needs one question to Google. The name stays.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.CorpusShort), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseLocationText_CorpusShortLink_NeedsTheNetwork(string id, string input, string? name)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ParseLocationText(input);

        // Assert
        Assert.IsInstanceOfType<LocationNeedsNetwork>(r, id);
        if (name is not null) Assert.AreEqual(name, r.Name, id);
    }

    /// <summary>
    /// What:  the corpus holds at least 40 different inputs of the parser tests and 60 of the audit.
    /// Why:   a broken copy of the tables would pass with almost nothing checked.
    /// ELI18: The lists of examples are long enough.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void Cases_Tables_HoldTheCorpus()
    {
        // Arrange
        var parser = MapsLinkCases.Real().Concat(MapsLinkCases.Google()).Concat(MapsLinkCases.Wrapped()).Select(r => (string)r[1]!).ToList();
        var audit = MapsLinkCases.CorpusFound().Concat(MapsLinkCases.CorpusRefused()).Concat(MapsLinkCases.CorpusShort()).ToList();

        // Act
        var distinct = audit.Select(r => (string)r[1]!).Distinct().Count();

        // Assert
        Assert.IsGreaterThanOrEqualTo(40, parser.Count);
        Assert.AreEqual(parser.Count, parser.Distinct().Count());
        Assert.IsGreaterThanOrEqualTo(60, distinct);
    }

    /// <summary>
    /// What:  every Mount Tomah input lands inside New South Wales.
    /// Why:   the NSW data would be refused for a place in NSW.
    /// ELI18: The garden of the examples is inside the state.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void ParseLocationText_MountTomahInputs_AreInsideNsw()
    {
        // Arrange
        var inputs = MapsLinkCases.Google().Concat(MapsLinkCases.Wrapped()).Where(r => Math.Abs((double)r[2]! + 33.5447) < 1e-6).Select(r => (string)r[1]!).ToList();

        // Act
        var outside = inputs.Where(i => !Nsw.IsInNsw(Found(i).Position)).ToList();

        // Assert
        Assert.IsGreaterThan(20, inputs.Count);
        Assert.IsEmpty(outside);
    }

    /// <summary>
    /// What:  the pin, the place segment, q and ll are read in that order of trust.
    /// Why:   the model would be centred on where the map was looked at, not on the place.
    /// ELI18: When a link holds more than one point, the program takes the exact one.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("https://www.google.com/maps/place/X/@10,20,15z/data=!3d-33.5447!4d150.4097")]
    [DataRow("https://www.google.com/maps/place/-33.5447,150.4097/@-33.0,150.0,10z")]
    [DataRow("https://www.google.com/maps?q=-33.5447,150.4097&ll=-33.0,150.0")]
    public void ParseLocationText_SeveralPoints_TakesTheExactOne(string input)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = Found(input);

        // Assert
        AssertPosition(-33.5447, 150.4097, r.Position, 1e-9);
    }

    /// <summary>
    /// What:  a name in q= with an ll= view gives the view, the name and the note about the view.
    /// Why:   the person would think that the exact spot was read.
    /// ELI18: When there is only the middle of the map, the program says so.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void ParseLocationText_NameWithView_GivesTheViewWithANote()
    {
        // Arrange
        const string input = "https://maps.google.com/maps?q=Mount+Tomah&ll=-33.5447,150.4097&z=14";

        // Act
        var r = Found(input);

        // Assert
        Assert.AreEqual((-33.5447, 150.4097, "Mount Tomah", LocationMessages.ViewCentre), (r.Position.Lat, r.Position.Lon, r.Name, r.Note));
    }

    /// <summary>
    /// What:  the route message is the plain sentence of the feature, and a place without coordinates keeps its name.
    /// Why:   the message on the screen would change or lose the name of the place.
    /// ELI18: The words that the person reads stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("https://www.google.com/maps/dir/Sydney/Katoomba/", "This link is a route. Open the place and share that.", null)]
    [DataRow("https://www.google.com/maps/place/Mount+Tomah/data=!4m2!3m1!1s0x6b:0x50", "This link names a place but does not say where it is. Open it in Google Maps, touch and hold the spot to drop a pin, then share that.", "Mount Tomah")]
    [DataRow("-33,5447 150,4097", LocationMessages.CommaDecimals, null)]
    [DataRow("-33,5447; 150,4097", LocationMessages.CommaDecimals, null)]
    [DataRow("the shed behind the hall", LocationMessages.NotRecognised, null)]
    public void ParseLocationText_Refusal_HasItsSentenceAndName(string input, string message, string? name)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = (LocationFailed)MapsLink.ParseLocationText(input);

        // Assert
        Assert.AreEqual((message, name), (r.Message, r.Name));
    }

    /// <summary>
    /// What:  a short link needs the network and is cleaned to an address without spaces, over https.
    /// Why:   the link would be refused, or travel in clear.
    /// ELI18: The program knows a short link and asks for it safely.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("https://maps.app.goo.gl/AbCdEf123")]
    [DataRow("http://maps.app.goo.gl/AbCdEf123")]
    [DataRow("maps.app.goo.gl/AbCdEf123")]
    [DataRow("https://goo.gl/maps/AbCdEf123456")]
    [DataRow("https://goo.gl/maps/AbCdEf123456?foo=1")]
    [DataRow("https://MAPS.APP.GOO.GL/TvPZdQo9HRmnfb4d8")]
    [DataRow("HTTP://MAPS.APP.GOO.GL/AbCdEf123")]
    [DataRow("http://goo.gl/maps/AbCdEf123")]
    public void ParseLocationText_ShortLink_NeedsTheNetworkOverHttps(string input)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = (LocationNeedsNetwork)MapsLink.ParseLocationText(input);

        // Assert
        Assert.IsTrue(MapsLink.IsMapsShortLink(r.Url) && r.Url.StartsWith("https://", StringComparison.Ordinal) && !r.Url.Any(char.IsWhiteSpace), r.Url);
    }

    /// <summary>
    /// What:  the link is found under a name and address, after Windows line breaks and inside the consent wrapper.
    /// Why:   the share text of the phone would not work.
    /// ELI18: The program finds the link inside a longer text.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("Mount Tomah Botanic Garden\nBells Line of Road, Mount Tomah NSW 2758\nhttps://maps.app.goo.gl/AbCdEf123", "Mount Tomah Botanic Garden")]
    [DataRow("Mount Tomah Botanic Garden\r\nhttps://maps.app.goo.gl/AbCdEf123.\r\n", "Mount Tomah Botanic Garden")]
    [DataRow("https://consent.google.com/m?continue=https%3A%2F%2Fmaps.app.goo.gl%2FAbCdEf123&gl=AU", null)]
    public void ParseLocationText_ShortLinkInText_GivesTheLinkAndName(string input, string? name)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = (LocationNeedsNetwork)MapsLink.ParseLocationText(input);

        // Assert
        Assert.AreEqual(("https://maps.app.goo.gl/AbCdEf123", name), (r.Url, r.Name));
    }

    /// <summary>
    /// What:  only Google's two short-link forms count as short links.
    /// Why:   the program would send a request to another site.
    /// ELI18: A link that only looks like a Google short link is not one.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("https://maps.app.goo.gl/x1", true)]
    [DataRow("https://goo.gl/maps/x1", true)]
    [DataRow("https://maps.app.goo.gl/", false)]
    [DataRow("https://goo.gl/other/x1", false)]
    [DataRow("https://goo.gl/abc", false)]
    [DataRow("https://g.co/kgs/x1", false)]
    [DataRow("https://maps.app.goo.gl.evil.example/x1", false)]
    [DataRow("https://evil.example/maps.app.goo.gl/x1", false)]
    [DataRow("ftp://maps.app.goo.gl/x1", false)]
    [DataRow("not a url", false)]
    public void IsMapsShortLink_Address_OnlyGoogleShortLinks(string url, bool expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var actual = MapsLink.IsMapsShortLink(url);

        // Assert
        Assert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  Google hosts of any country are accepted, and hosts that only look like one are not.
    /// Why:   an address of another site would be believed.
    /// ELI18: The program knows which names belong to Google.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("google.com", true)]
    [DataRow("www.google.com", true)]
    [DataRow("maps.google.com", true)]
    [DataRow("maps.google.com.au", true)]
    [DataRow("google.co.uk", true)]
    [DataRow("consent.google.de", true)]
    [DataRow("MAPS.GOOGLE.COM.BR", true)]
    [DataRow("google.com.evil.example", false)]
    [DataRow("notgoogle.com", false)]
    [DataRow("evilgoogle.co", false)]
    [DataRow("xgoogle.com", false)]
    [DataRow("google", false)]
    [DataRow("google.c", false)]
    [DataRow("google.com.", false)]
    [DataRow("google.evil", false)]
    [DataRow("goo.gl", false)]
    [DataRow("maps.app.goo.gl", false)]
    [DataRow("example.com", false)]
    public void IsGoogleHost_Host_OnlyGoogleDomains(string host, bool expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var actual = MapsLink.IsGoogleHost(host);

        // Assert
        Assert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  a longitude-first pair is swapped with a note, and a pair that works either way is latitude first.
    /// Why:   the point would be in the wrong half of the world, without a word.
    /// ELI18: The program corrects the order only when the order can be wrong.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("150.4097, -33.5447", -33.5447, 150.4097, LocationMessages.Swapped)]
    [DataRow("33.5, 80.2", 33.5, 80.2, null)]
    public void ParseLocationText_PairOrder_SwapsOnlyWhenItMust(string input, double lat, double lon, string? note)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = Found(input);

        // Assert
        Assert.AreEqual((lat, lon, note), (r.Position.Lat, r.Position.Lon, r.Note));
    }

    /// <summary>
    /// What:  numbers outside the world and the point 0, 0 are refused as such.
    /// Why:   a typing mistake would build a model in the ocean.
    /// ELI18: Impossible numbers give a message about the numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("91, 200", "out-of-range")]
    [DataRow("-95.5, 150.4", "out-of-range")]
    [DataRow("-33.5, 190.4", "out-of-range")]
    [DataRow("0, 0", "zero")]
    [DataRow("0.0 N 0.0 E", "zero")]
    public void ParseCoordinates_ImpossibleNumbers_SaysSo(string input, string reason)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ParseCoordinates(input);

        // Assert
        Assert.AreEqual(reason, Reason(r!));
    }

    /// <summary>
    /// What:  empty text, a missing text and a bare Google address give their own reasons.
    /// Why:   an empty box would show an error, or a bare address would be a place.
    /// ELI18: Nothing gives "nothing". A home page is not a place.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("", "empty")]
    [DataRow("  \n\t ", "empty")]
    [DataRow("\u200b\u200b", "empty")]
    [DataRow(null, "empty")]
    [DataRow("https://www.google.com/maps", "no-coordinates")]
    [DataRow("https://www.google.com/", "not-a-map-link")]
    public void ParseLocationText_NothingUsable_GivesTheReason(string? input, string reason)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ParseLocationText(input);

        // Assert
        Assert.AreEqual(reason, Reason(r));
    }

    /// <summary>
    /// What:  a broken percent escape does not stop the reading of the rest of the link.
    /// Why:   one bad character would throw and leave the box without an answer.
    /// ELI18: A damaged character in a link does not stop the program.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void ParseLocationText_BrokenEscape_StillReadsThePlace()
    {
        // Arrange
        const string input = "https://www.google.com/maps/place/%E0%A4%A/@-33.5447,150.4097,17z";

        // Act
        var r = MapsLink.ParseLocationText(input);

        // Assert
        Assert.IsInstanceOfType<LocationFound>(r);
    }

    /// <summary>
    /// What:  the first Google Maps link is used when there are several links.
    /// Why:   a later or unrelated link would decide the place.
    /// ELI18: The program takes the first map link.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void ParseLocationText_SeveralLinks_UsesTheFirstMapLink()
    {
        // Arrange
        const string input = "Docs: https://example.com/page and the place https://www.google.com/maps/@-33.5447,150.4097,17z and https://www.google.com/maps/@-30,150,17z";

        // Act
        var r = Found(input);

        // Assert
        AssertPosition(-33.5447, 150.4097, r.Position, 1e-9);
    }

    /// <summary>
    /// What:  a place name is tidied, cut, and refused when it is only coordinates, a link or one letter.
    /// Why:   the scenario would be named after a link or a number.
    /// ELI18: The name of the place is short, clean text.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("  Mount   Tomah \n Botanic Garden ", "Mount Tomah Botanic Garden")]
    [DataRow("<b>x</b>", "<b>x</b>")]
    [DataRow("33°32'44.2\"S 150°24'35.1\"E", null)]
    [DataRow("-33.5447, 150.4097", null)]
    [DataRow("https://example.com", null)]
    [DataRow("", null)]
    [DataRow("A", null)]
    [DataRow(null, null)]
    public void CleanPlaceName_Text_GivesANameOrNothing(string? raw, string? expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var name = MapsLink.CleanPlaceName(raw);

        // Assert
        Assert.AreEqual(expected, name);
    }

    /// <summary>
    /// What:  a very long name is cut.
    /// Why:   one pasted paragraph would fill the screen and the scenario name.
    /// ELI18: A long name becomes short.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("x", 200)]
    [DataRow("Bells Line of Road, Mount Tomah, Blue Mountains, New South Wales, Australia, Earth", 1)]
    public void CleanPlaceName_LongText_IsCut(string piece, int count)
    {
        // Arrange
        var raw = string.Concat(Enumerable.Repeat(piece, count));

        // Act
        var name = MapsLink.CleanPlaceName(raw);

        // Assert
        Assert.IsNotNull(name);
        Assert.IsLessThanOrEqualTo(60, name.Length);
    }

    /// <summary>
    /// What:  typed coordinates are kept as typed, a link becomes its coordinates, and anything else is dropped.
    /// Why:   a link with its place id would stay in the storage of the phone.
    /// ELI18: The program remembers only the two numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("-33.70, 149.86", "-33.70, 149.86")]
    [DataRow("  S 33.7 E 149.86 ", "S 33.7 E 149.86")]
    [DataRow("Mount Tomah Botanic Garden\nhttps://www.google.com/maps/place/Mount+Tomah+Botanic+Garden/@-33.5447,150.4097,17z/data=!4m6!3m5!1s0x6b1292f3c1e5d9e1:0x5017d681632a3b0!8m2!3d-33.5447!4d150.4097", "-33.54470, 150.40970")]
    [DataRow("geo:-33.5447,150.4097", "-33.54470, 150.40970")]
    [DataRow("https://maps.app.goo.gl/AbCdEf123", "")]
    [DataRow("hello", "")]
    [DataRow("", "")]
    [DataRow(null, "")]
    public void RememberableText_Input_KeepsOnlyCoordinates(string? input, string expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var kept = MapsLink.RememberableText(input);

        // Assert
        Assert.AreEqual(expected, kept);
    }

    /// <summary>
    /// What:  the text written for a position has five decimals and reads back to the same place.
    /// Why:   the remembered place would move, or would not be read at all.
    /// ELI18: The saved numbers give the same spot again, within about one metre.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void FormatCoordinateText_Position_ReadsBack()
    {
        // Arrange
        var at = new LatLon { Lat = -33.5447123456, Lon = 150.4097987654 };

        // Act
        var text = MapsLink.FormatCoordinateText(at);

        // Assert
        Assert.AreEqual("-33.54471, 150.40980", text);
        AssertPosition(-33.54471, 150.4098, Found(text).Position, 5e-6);
    }

    /// <summary>
    /// What:  the page behind a link gives its place from the canonical address, og:url, the pin, the map picture or a path.
    /// Why:   a link without coordinates in its address could never be read.
    /// ELI18: The program can find the place inside the page of Google.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("canonical", "<head><link rel=\"canonical\" href=\"https://www.google.com/maps/place/Mount+Tomah/@-33.5447,150.4097,17z/data=!3d-33.5447!4d150.4097\"></head>", null)]
    [DataRow("og:url", "<meta property=\"og:url\" content=\"https://www.google.com/maps/@-33.5447,150.4097,17z\">", null)]
    [DataRow("pin in the data", "window.APP=[[\"x\",null,\"!1s0x6b:0x50!8m2!3d-33.5447!4d150.4097!16s\"]]", null)]
    [DataRow("marker of a picture", "<meta content=\"https://maps.google.com/maps/api/staticmap?center=-33.5%2C150.4&amp;zoom=15&amp;size=900x900&amp;markers=color%3Ared%7C-33.5447%2C150.4097&amp;key=K\" property=\"og:image\">", null)]
    [DataRow("close-zoom picture", "<meta content=\"https://maps.google.com/maps/api/staticmap?center=-33.5447%2C150.4097&amp;zoom=15&amp;size=900x900&amp;key=K\" property=\"og:image\">", LocationMessages.ViewCentre)]
    [DataRow("@view in a path", "[\"/maps/place/Mount+Tomah/@-33.5447,150.4097,17z/data=!4m2\"]", null)]
    public void ScanMapsPage_PageWithAPlace_GivesIt(string what, string page, string? note)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = MapsLink.ScanMapsPage(page);

        // Assert
        Assert.IsNotNull(r, what);
        AssertPosition(-33.5447, 150.4097, r.Position, 1e-9);
        if (note is not null) Assert.AreEqual(note, r.Note, what);
    }

    /// <summary>
    /// What:  Google's default picture, a far-out picture, a pin beyond 512 kB and nothing give no place.
    /// Why:   the middle of the USA would be taken for the place that was pasted.
    /// ELI18: A page that does not say the place gives no place.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("<meta content=\"https://maps.google.com/maps/api/staticmap?center=37.0625%2C-95.677068&amp;zoom=4&amp;size=900x900&amp;language=en&amp;sensor=false&amp;key=K\" property=\"og:image\"><script>APP_INITIALIZATION_STATE=[[[2.6E7,-95.677068,37.06250000000001],[0,0,0]]]</script>", 0)]
    [DataRow("<meta content=\"https://maps.google.com/maps/api/staticmap?center=-33.5447%2C150.4097&amp;zoom=4&amp;size=900x900\" property=\"og:image\">", 0)]
    [DataRow("!3d-33.5447!4d150.4097", 600 * 1024)]
    [DataRow("", 0)]
    [DataRow(null, 0)]
    public void ScanMapsPage_NoBelievablePlace_GivesNothing(string? page, int padding)
    {
        // Arrange
        var html = page is null ? null : new string('x', padding) + page;

        // Act
        var r = MapsLink.ScanMapsPage(html!);

        // Assert
        Assert.IsNull(r);
    }

    /// <summary>
    /// What:  a text of a megabyte is read in less than 250 ms and never throws.
    /// Why:   a hostile paste would freeze the phone.
    /// ELI18: A very large text does not make the program slow.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DynamicData(nameof(MapsLinkCases.Huge), typeof(MapsLinkCases), DynamicDataDisplayName = nameof(TestRows.Name), DynamicDataDisplayNameDeclaringType = typeof(TestRows))]
    public void ParseLocationText_HugeInput_IsFast(string name, string text)
    {
        // Arrange
        var clock = Stopwatch.StartNew();

        // Act
        MapsLink.ParseLocationText(text);
        MapsLink.RememberableText(text);
        MapsLink.ParseCoordinates(text);
        var took = clock.Elapsed.TotalMilliseconds;

        // Assert
        Assert.IsLessThan(250, took, $"{name}: {took:F1} ms");
    }

    /// <summary>
    /// What:  a hostile page of 512 kB is scanned in less than 500 ms.
    /// Why:   one page of a link could freeze the phone.
    /// ELI18: A page made to be slow is still read quickly.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("<link ", 100000)]
    [DataRow("<meta ", 100000)]
    [DataRow("/maps/", 100000)]
    [DataRow("http://", 100000)]
    [DataRow("https://staticmap", 40000)]
    [DataRow("!3d1!4d", 80000)]
    [DataRow("/maps/@1.000,1.000,", 30000)]
    [DataRow("unclosed", 600 * 1024)]
    public void ScanMapsPage_HostilePage_IsFast(string piece, int count)
    {
        // Arrange
        var page = piece == "unclosed" ? "<link rel=\"canonical\" href=\"" + new string('a', count) : string.Concat(Enumerable.Repeat(piece, count));
        page = page[..Math.Min(page.Length, 600 * 1024)];
        var clock = Stopwatch.StartNew();

        // Act
        MapsLink.ScanMapsPage(page);
        var took = clock.Elapsed.TotalMilliseconds;

        // Assert
        Assert.IsLessThan(500, took, $"{piece}: {took:F0} ms");
    }

    // The fuzz of the TypeScript test, with its generator (mulberry32) and its seeds.
    private static Func<double> Rng(uint seed)
    {
        var a = seed;
        return () =>
        {
            a = unchecked(a + 0x6d2b79f5);
            var t = a;
            t = unchecked((uint)((int)(t ^ (t >> 15)) * (int)(t | 1)));
            t ^= unchecked(t + (uint)((int)(t ^ (t >> 7)) * (int)(t | 61)));
            return (t ^ (t >> 14)) / 4294967296.0;
        };
    }

    private static int Index(Func<double> rand, int count) => (int)Math.Floor(rand() * count);

    private static bool InRange(LatLon p) => double.IsFinite(p.Lat) && double.IsFinite(p.Lon) && Math.Abs(p.Lat) <= 90 && Math.Abs(p.Lon) <= 180 && !(p.Lat == 0 && p.Lon == 0);

    /// <summary>
    /// What:  12 000 random texts never throw, give only positions of the world, and remember only numbers.
    /// Why:   an unforeseen text could crash the screen or move the model outside the world.
    /// ELI18: The program reads thousands of random texts without a failure.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void ParseLocationText_RandomJunk_StaysSafe()
    {
        // Arrange
        var rand = Rng(20261007);
        var bad = new List<string>();
        var positions = 0;

        // Act
        for (var i = 0; i < 12000; i++)
        {
            var n = 1 + Index(rand, 14);
            var s = string.Concat(Enumerable.Range(0, n).Select(_ => MapsLinkCases.Pieces[Index(rand, MapsLinkCases.Pieces.Length)]).ToList());
            var r = MapsLink.ParseLocationText(s);
            if (r is LocationFound f)
            {
                positions++;
                if (!InRange(f.Position)) bad.Add(s);
            }

            var kept = MapsLink.RememberableText(s);
            var safe = kept.Length == 0 || Regex.IsMatch(kept, "^[^a-z]{3,80}$", RegexOptions.IgnoreCase) || Regex.IsMatch(kept, "^[-+0-9.,;° '\"′″NSEWnsewlatonglt:()\\[\\]]+$");
            if (!safe) bad.Add(s);
        }

        // Assert
        Assert.IsEmpty(bad, string.Join(" | ", bad.Take(3)));
        Assert.IsGreaterThan(5, positions);
    }

    /// <summary>
    /// What:  20 000 damaged copies of real inputs never throw and keep every position in the world.
    /// Why:   a half-copied link could crash the screen.
    /// ELI18: Damaged links do not break the program.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void ParseLocationText_MutatedInputs_StaysSafe()
    {
        // Arrange
        var rand = Rng(99);
        var seeds = MapsLinkCases.Real().Concat(MapsLinkCases.Google()).Concat(MapsLinkCases.Wrapped()).Select(r => (string)r[1]!)
            .Concat(["-33.5447, 150.4097", "33°32'40.9\"S 150°24'35.0\"E", "S33 32.682 E150 24.583", "geo:-33.5447,150.4097?q=x"]).ToList();
        var bad = new List<string>();
        var positions = 0;

        // Act
        for (var i = 0; i < 20000; i++)
        {
            var s = seeds[Index(rand, seeds.Count)];
            var edits = 1 + Index(rand, 4);
            for (var e = 0; e < edits; e++)
            {
                var at = Index(rand, s.Length + 1);
                var kind = rand();
                if (kind < 0.35) s = Slice(s, 0, at) + Slice(s, at + 1 + Index(rand, 3), s.Length);
                else if (kind < 0.7) s = Slice(s, 0, at) + MapsLinkCases.Pieces[Index(rand, MapsLinkCases.Pieces.Length)] + Slice(s, at, s.Length);
                else if (kind < 0.85) s = Slice(s, 0, at) + Slice(s, Math.Max(0, at - 4), at) + Slice(s, at, s.Length);
                else s = Slice(s, 0, at);
            }

            if (MapsLink.ParseLocationText(s) is LocationFound f)
            {
                positions++;
                if (!InRange(f.Position)) bad.Add(s);
            }

            MapsLink.RememberableText(s);
        }

        // Assert
        Assert.IsEmpty(bad, string.Join(" | ", bad.Take(3)));
        Assert.IsGreaterThan(1000, positions);
    }

    /// <summary>String.slice of JavaScript, for indexes that are not negative.</summary>
    private static string Slice(string s, int from, int to)
    {
        var a = Math.Min(from, s.Length);
        var b = Math.Min(to, s.Length);
        return b > a ? s[a..b] : "";
    }

    /// <summary>
    /// What:  any position written as decimals, with letters, in degrees-minutes-seconds or in a link is read back.
    /// Why:   some places of the world would be read wrongly.
    /// ELI18: A position that the program writes can be read by the program.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    public void ParseLocationText_AnyPosition_ReadsBack()
    {
        // Arrange
        var rand = Rng(7);
        var bad = new List<string>();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string F(double v, int digits) => v.ToString("F" + digits, inv);
        string Dms(double v, string positive, string negative)
        {
            var a = Math.Abs(v);
            var d = Math.Floor(a);
            var m = Math.Floor((a - d) * 60);
            var s = ((a - d) * 60 - m) * 60;
            return string.Create(inv, $"{d}°{m}'{F(s, 3)}\"{(v < 0 ? negative : positive)}");
        }

        // Act
        for (var i = 0; i < 3000; i++)
        {
            var lat = (rand() * 2 - 1) * 89.9;
            var lon = (rand() * 2 - 1) * 179.9;
            if (Math.Abs(lat) < 0.01 && Math.Abs(lon) < 0.01) continue;
            (string Text, double Tolerance)[] forms =
            [
                ($"{F(lat, 6)}, {F(lon, 6)}", 1e-6),
                ($"{F(Math.Abs(lat), 6)}° {(lat < 0 ? 'S' : 'N')}, {F(Math.Abs(lon), 6)}° {(lon < 0 ? 'W' : 'E')}", 1e-6),
                ($"{Dms(lat, "N", "S")} {Dms(lon, "E", "W")}", 1e-5),
                ($"https://www.google.com/maps/place/X/@{F(lat + 0.01, 6)},{F(lon, 6)},15z/data=!8m2!3d{F(lat, 6)}!4d{F(lon, 6)}", 1e-6),
            ];
            foreach (var (text, tolerance) in forms)
            {
                if (MapsLink.ParseLocationText(text) is not LocationFound f || Math.Abs(f.Position.Lat - lat) >= tolerance || Math.Abs(f.Position.Lon - lon) >= tolerance) bad.Add(text);
            }
        }

        // Assert
        Assert.IsEmpty(bad, string.Join(" | ", bad.Take(3)));
    }
}
