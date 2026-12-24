# Do real fires stop at cliffs? What the evidence says

Done on 2026-12-24. The method and the decision rule were written and committed before the fire data was measured: [EVIDENCE-METHOD.md](EVIDENCE-METHOD.md). One check was added after the first results,
because they could not be believed for bare rock (section 3). It is marked as such.

## The answer

**Today's rule is too strict for one kind of place: steep slopes covered by trees.** For the other two kinds the evidence does not support a new rule.

| Kind of place | Conclusion | How sure |
|---|---|---|
| Steep slope with forest, 45 to 60 degrees | **No wall.** It burns when the ground around it burns | Moderately sure that it burns. Not known: how fast, whether the fire climbed it, and whether it is held there more often than on gentler ground |
| Cliff line with ledges, gullies and passes | **A leaky wall.** Fire is slowed and broken up, and it often gets past | Fairly sure that it leaks. Not known: how much |
| Continuous bare rock face | **A wall on the ground**, that embers cross and that fire goes round | Moderately sure, from sources and from the lack of fuel. Our measurement cannot tell |

**Recommendation: one small change.** A wall cell opens when trees are known to cover 70 % or more of it, its slope is at most 60 degrees, and less than 30 % of it is steeper than 60 degrees. Every other wall stays.
The rule is specified for the C# port in [SPEC-FOR-CSHARP.md](SPEC-FOR-CSHARP.md). It is not built in the TypeScript app.

**A fire that stays below a cliff in the app is still not a sign of safety**, before and after this change.

## 1. What the sources say

How it was read matters, so it is marked: **full** (the relevant parts of the document itself), **abstract** only, or **second hand** (an extract in a search result, or another document that cites it).

### On these cliffs

| Source | Read | What it says about cliffs | Supports | Strength |
|---|---|---|---|---|
| NSW National Parks and Wildlife Service, *Blue Mountains National Park Fire Management Strategy*, 2004 (pages 22, 23 and 50 of the file) | full | Cliffs and escarpments are sometimes natural barriers, under moderate conditions. Ledges with vegetation often make them less useful for containing a fire. Of a fire from the Megalong Valley towards the upper towns: cliff lines break the run, yet the risk stays high. Elsewhere, rainforest and cliffs break a fire into fingers | a leaky wall | **strong**: the managers of this very ground. It is judgement, not measurement |
| SBS News, 1 and 2 November 2014, fire at Cliff Drive, Katoomba | full | The fire went down over the escarpment and burnt on the valley floor. The fire service feared that wind could push it back up the cliff | fire passes downwards within a day; upwards was thought possible | medium: a real fire at the edge of our Katoomba site. How it went down is not said |
| NSW Rural Fire Service, page on the Gospers Mountain fire (19 December 2019) | second hand | The fire crossed the Grose River and ran up to Anvil Rock, at Blackheath | fire gets from the valley to the cliff top | medium: the way up is not described |
| Newspaper of 3 December 1957 (Papers Past) | second hand | Fire came out of the Jamison Valley and reached the main street of Leura within minutes | idem | weak: embers explain it as well |
| Mt Wilson history page (local account) | full | Fires of 1957, 1979 and 2013 came out of, or across, deep valleys to the village. No cliff is named | fire crosses gorges | weak |
| Reports on the Ruined Castle fire, 2019, and a local paper on a past fire | second hand | Crews used cliff lines, creeks and trails together as control lines | cliffs help crews | weak |

### On steep ground and barriers in general

| Source | Read | What it says | Supports | Strength |
|---|---|---|---|---|
| Collins and others, 2019, *Global Change Biology*: 26 large fires in south-eastern Australia | full (the abstract and the parts on ground shape, author's manuscript) | Under severe fire weather, unburnt patches are rare whatever the ground is like. Slope did not affect where they were. Rock outcrops are named as places that can stay unburnt | steep forest burns like the rest | **strong** for forest; it has no result for cliffs |
| Cheney, 1981 | second hand | The slope rule may not hold above 30 degrees, because so steep a slope usually has rock and cliffs that break the fire's run | broken cliffs slow a fire | medium |
| Price and Bradstock, 2013, 999 fires around Sydney | searched for the subject | Weather and distance decide. No word on cliffs; ground shape is named as not modelled | nothing either way | - |
| Price and others, 2015, 677 fires; Price and Bradstock, 2010 | abstract | Barriers such as roads matter for where fires stop, weather matters more | barriers leak in bad weather | weak for cliffs |
| Povak and others, 2018, California | searched for the subject | The shape of the ground explains part of where fires end | ground can hold a fire | weak here |
| Butler and others, 2007 | abstract | The speed up a slope has an upper limit: that of fire up a vertical fuel bed | fuel, not steepness, decides | medium: laboratory |

### Other simulators

| Simulator | Read | Cliffs |
|---|---|---|
| Canadian fire behaviour system (source code of `cffdrs`) | full | No stop. The slope factor stays at 10 from a 70 % slope (35 degrees) |
| FARSITE / FlamMap (help pages) | one page full, the rest second hand | No rule for cliffs on the page read. Barriers are drawn by the user; ground fire does not cross them, embers do |
| CSIRO slope factors | second hand | Published for -30 to +20 degrees |

**No simulator was found that makes every slope over 45 degrees a wall.** They stop the fire where there is no fuel. This was not an exhaustive search.

**Not readable.** The two volumes of the coroner's inquiry into the 2019-20 fires, the pages of the Rural Fire Service and the parliament papers refuse automatic reading. That was respected. They are the best place to look
further: they describe the Grose Valley fire day by day.

## 2. The measurement

**Did our wall cells burn in real fires?** The severity map of the NSW Government shows at 10 m what burnt, from satellite pictures. Six bundled sites burnt in 2019-20. We looked only at cells with fire all around them
(90 % or more of the open ground nearby burnt), and compared wall cells with open ground. 1.00 = walls burn like the rest. 0 = they never burn, as in FireSim. In brackets: 95 % range.

| Site | Wall cells | All walls | Steep slope with forest | Broken cliff | Bare rock |
|---|---|---|---|---|---|
| Katoomba | 770 | 1.00 (0.99-1.01) | 1.00 (0.97-1.01) | 1.01 (0.99-1.01) | 1.01 (1.00-1.01) |
| Grose | 2,833 | 1.00 (1.00-1.00) | 1.00 (1.00-1.00) | 1.00 (0.99-1.00) | 1.00 (1.00-1.00) |
| Tomah | 1,802 | 1.00 (0.99-1.00) | 1.00 (1.00-1.00) | 1.00 (0.99-1.00) | too few |
| Kanangra | 2,867 | 0.99 (0.98-0.99) | 0.99 (0.98-1.00) | 0.99 (0.98-1.00) | 0.97 (0.95-0.99) |
| Gospers | 364 | 0.99 (0.96-1.01) | 0.99 (0.96-1.01) | too few | none |
| Budawangs | 1,046 | 1.01 (1.00-1.02) | 1.02 (1.02-1.03) | 1.02 (1.01-1.02) | 0.99 (0.97-1.03) |

Moving the picture by 30 m in four directions keeps every ratio between 0.95 and 1.02.

**Did fires end at walls?** Pairs of patches 240 m apart up a slope, with a long closed wall between them, against pairs with no wall:

| | Pairs with fire | Both burnt | Burnt below, not above | Compared with no wall |
|---|---|---|---|---|
| No wall between | 7,615 | 92 % | 3.5 % | 1 |
| Closed wall, all | 348 | 79 % | 4.2 % | 1.2 times (0.1-6.1) |
| idem, broken cliff | 193 | 88 % | 4.0 % | 1.1 times (0.1-5.9) |
| idem, bare rock | 151 | 67 % | 4.7 % | 1.3 times (0-7.5) |
| idem, forest | 4 | - | - | too few |

The ranges are so wide that this table proves neither "holds" nor "does not hold".

**The region of 45 km around the upper Blue Mountains** (39,884 wall cells; it contains Katoomba, Grose and Tomah, so it is not independent). Kinds of wall cannot be told apart here, except cells that are walls only because
their slope is over 45 degrees ("only 45"), which are close to "steep slope with forest".

- 2019-20, walls with fire all around: 1.00 (0.99-1.00) times the open ground, 19,300 cells. "Only 45": 0.99 (0.99-1.00), 8,318 cells.
- 2019-20, long closed walls: both sides burnt in 69 % of 950 pairs. Burnt below and not above: 0.9 times as often as with no wall (0.1-2.5).

**Outlines of past fires, a check that does not decide** (64 fires in the region, 43 at the six other sites). Here fires do end more often at walls:

| | Region: both burnt | Region: burnt below, not above | Other sites: idem |
|---|---|---|---|
| No wall between | 90 % | 1 | 1 |
| Long closed wall | 81 % | 2.7 times (1.4-4.5) | 6.4 times (0.8-19.8) |
| Short wall, "only 45" in the region, forest at the sites | 82 % | 2.4 times (1.6-3.3) | 4.0 times (1.6-7.0) |

Two things follow. **Walls do hold some fires, and they leak:** four times in five, both sides burnt. And **steep forest slopes also end fires more often than gentler ones do.** That speaks for a slower passage there, not for a wall. It
is a sign against our main conclusion going further than "no wall". The outlines are often drawn along cliffs by hand, so the size of the effect is not reliable.

**Fires on both sides of a wall with no other way round.** Of 36 past fires that lie wholly in the region and contain walls, 9 have burnt ground of 10 ha or more that is cut off from the rest by walls (two of the nine look like one fire
recorded twice). So it happens. How the fire got there is not known. The other 27 do not show the opposite: their burnt ground holds together round the walls, or the cut-off pieces are smaller.

**What the committed rule gives.** All three kinds burn like their surroundings, and none is shown to hold. Read as written, the rule says "no wall" for all three.

## 3. Why we do not believe all of it

*This check was made after the results, and because of them.* Bare rock has little to burn. A map that shows it as burnt as often as forest needs a test. We looked at something that cannot burn: the sealed Bells Line of Road at Tomah, inside
burnt ground. **The map shows 99 % of its centre line as burnt** (610 points). So this map cannot tell bare ground from burnt ground. That fits how it is made: it compares green leaves before and after.

The classes show the same thing. Share of the 10 m points, mean of the sites that have the kind:

| Ground | Sites | Low | Medium | High | Extreme |
|---|---|---|---|---|---|
| Steep ground, no wall (30 to 45 degrees) | 6 | 24 % | 46 % | 20 % | 8 % |
| Steep slope with forest | 6 | 17 % | 49 % | 25 % | 9 % |
| Broken cliff, trees on 70 % or more | 4 | 10 % | 47 % | 27 % | 15 % |
| Broken cliff, fewer trees | 5 | 4 % | 40 % | 28 % | 27 % |
| Bare rock | 4 | 3 % | 49 % | 23 % | 24 % |

- **Bare rock and open broken cliffs** have a pattern of their own: hardly any "low", and at most sites much more "extreme". That is how missing leaves and shadow look. It says nothing about fire. **Not accepted.**
- **Steep slopes with forest** have a pattern close to that of their steep neighbours. There the trees that the map needs are present, and the map does show thousands of small green patches left inside the burnt area, of
  one pixel to over a hundred. Where only half of the ground around burnt, forest walls burnt by about half too, like open ground. **Accepted.**
- **Broken cliffs with trees** lie between the two. **Accepted in part.**

The makers of the map also say that it is less accurate in rough ground.

**So we depart from the committed rule, towards less change:** it gives "no wall" for three kinds, and we keep that for one. For broken cliffs, a source read in full (the park's strategy) says that cliffs sometimes hold a fire, and the
rule itself then forbids a change. For bare rock, the measurement is void.

## 4. How much the change would matter

The same six starts, winds, day and air as in the [first study](RESULTS.md), 2 hours, embers on. Area burnt, mean and range over the seeds.

| Start and wind | Today (ha) | Proposed (ha) | times | Reaches the ground above, today | proposed |
|---|---|---|---|---|---|
| Grose 1, wind across | 74 (73-74) | 77 (76-78) | 1.1 | 0 of 8 | 0 of 3 |
| Grose 1, wind up | 33 (33-33) | 33 (33-33) | 1.0 | 0 of 8 | 0 of 5 |
| Grose 2, wind across | 370 (358-386) | 368 (367-369) | 1.0 | 0 of 8 | 0 of 3 |
| Grose 2, wind up | 147 (57-778) | 191 (55-737) | 1.3 | 1 of 8 | 1 of 5 |
| Kanangra 1, wind across | 743 (726-756) | 758 (742-774) | 1.0 | 8 of 8 | 4 of 4 |
| Kanangra 1, wind up | 279 (265-311) | 317 (290-384) | 1.1 | 8 of 8 | 5 of 5 |
| Kanangra 2, wind across | 512 (494-543) | 742 (674-838) | 1.4 | 8 of 8 | 3 of 3 |
| Kanangra 2, wind up | 1230 (1190-1265) | 1262 (1213-1281) | 1.0 | 8 of 8 | 5 of 5 |
| Katoomba 1, wind across | 158 (139-174) | 190 (180-199) | 1.2 | 0 of 8 | 0 of 4 |
| Katoomba 1, wind up | 396 (59-625) | 269 (72-535) | 0.7 | 6 of 8 | 3 of 6 |
| Katoomba 2, wind across | 577 (567-596) | 626 (612-635) | 1.1 | 0 of 8 | 4 of 4 |
| Katoomba 2, wind up | 567 (107-783) | 1011 (902-1148) | 1.8 | 7 of 8 | 5 of 5 |

- **At most starts little changes.** The clear cases are the second start at Katoomba and the second start at Kanangra (wind across).
- **At Katoomba, start 2, the change opens a way up on the ground.** Without embers the burnt area goes from 46 ha to 797 ha with the wind up the slope (8 runs of today's rule, 1 of the new one). With embers it goes from 567 to 1,011 ha.
- **At both starts at Grose there is still no way up on the ground.** The cliffs there stay closed.
- At Katoomba, start 1, the mean is lower (0.7 times), but the runs of both rules spread from about 60 to over 500 ha: it depends on where one ember lands. That is chance, not an effect of the rule.
- **Bolder rule, for comparison (E):** opening every wall cell with trees, however steep, lets fire up at all six starts, and burns up to 13 times today's area. It is not recommended: section 3 accepts that evidence in part only.

*What was run:* 136 runs here: 36 repeats of today's rule, all identical to the first study; 64 of the proposed rule (3 to 6 seeds with embers, 1 without); 36 of rule E (3 seeds). Eight seeds were planned for the proposed rule. The batch was cut
to spare the shared computer, so the first study's test for "more than the seeds do" was not applied. The recommendation does not rest on this section.

## 5. How the unsafe error entered

Showing ground as safe that then burns is worse than the opposite.

- It is why the forest slopes are opened although we do not know that fire *climbs* them. Leaving them closed is the unsafe side, and the evidence that they burn is good enough.
- It is why a fixed slowing is not added there: we have no number for one, and a guess would hide fire.
- It is **not** used to open broken cliffs and bare rock. Opening them all makes fires up to 14 times as large ([RESULTS.md](RESULTS.md)), and no measurement says by how much they leak. A wrong number there would mislead as well. The
  honest tool is words: the app must say that real fires get past cliffs that stop the simulated one.

## 6. Limits

- **The way the fire crossed is unknown.** A map of the burnt area does not tell fire on the ground from embers, burning debris that falls, or a fire lit by crews on the other side.
- **Steep forest may slow a fire.** The outlines of past fires say so, the severity map does not (section 2). The proposed rule has no slowing.
- **One season.** All the fires on the severity map used here are from 2019-20, a year of severe drought. In mild weather more ground stays unburnt, and the park's strategy says that is when cliffs hold.
- **The walls are estimates.** 30 m cells, a height model made from pictures, and a canopy map that nobody checked on cliffs. Under tall forest the height model may follow the tree tops, so some "cliffs" may be forest edges. That is one more
  reason to open them.
- **The kinds are ours.** No estimator of bare rock has passed its test (spike S6).
- **The rings are strict.** Where everything around burnt, almost everything burns, also a road. This part of the measurement can show that a kind burns, but it is weak at showing differences.
- **All places are in New South Wales.**
- **The limits 0.7, 60 degrees and 0.3 were chosen before the measurement and never varied.**

## 7. What would settle the rest

1. The coroner's report on the Grose Valley fire, read by a person: times and places where fire passed the cliffs.
2. Heat maps from aircraft during a fire (line scans): they show the direction, hour by hour.
3. Laser height data with photographs of a few cliff lines, to know which cells are bare rock.

## Sources and licences

| Data | Address | Licence |
|---|---|---|
| Fire extent and severity, and outlines of past fires (NSW Department in charge of the environment) | `mapprod3.environment.nsw.gov.au/arcgis/rest/services/Fire` (`FESM`, `NPWS_Fire_History`) | CC BY |
| Ground heights, 5 m (NSW Spatial Services) | `maps.six.nsw.gov.au/arcgis/rest/services/public/NSW_5M_Elevation` | CC BY 4.0 |
| Canopy height (Meta and World Resources Institute) | bundled, see `public/demo/provenance.json` | CC BY 4.0 |

Fetched on 2026-12-24. Address, date, size and checksum of each file: `results/evidence-sources.json`. The data itself is not committed.

Documents: [park strategy](https://www2.environment.nsw.gov.au/sites/default/files/blue-mountains-national-park-fire-management-strategy-040169.pdf) ·
[SBS, 2 November 2014](https://www.sbs.com.au/news/article/nsw-firefighters-continue-to-battle-blaze-in-blue-mountains/odayy7g3j) · [SBS, 1 November 2014](https://www.sbs.com.au/news/article/suspicious-blue-mtns-blaze-still-a-threat/zn24y1wzn) ·
[Collins and others, 2019](https://doi.org/10.1111/gcb.14735) · [cffdrs source](https://github.com/cffdrs/cffdrs_r) · [FARSITE help](https://owfflammaphelp62.firenet.gov/FARSITE/FARSITE_Model_Settings_Tab.htm)
