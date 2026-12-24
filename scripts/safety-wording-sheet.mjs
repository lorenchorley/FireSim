#!/usr/bin/env node
// Makes docs/validity/safety-wording-review.md: the sheet on which an NSW RFS instructor marks every sentence of the app that
// tells a person what to do or avoid in a fire (docs/plans/0.10.0/CONTRACT-0.10.0.md section 4.6 c; spec section 16 items 5, 18, 19).
//
//   npm run safety:sheet                               write the sheet
//   node scripts/safety-wording-sheet.mjs --check      write nothing; exit 1 when the sheet in the repository is out of date
//   node scripts/safety-wording-sheet.mjs --json       print the items and the sheet (used by tests/build/safetyWordingSheet.test.ts)
//
// The sentences are read from the app's own modules, never typed here. What is typed here is what the app does not hold: the
// number of each sentence, when it appears in plain words, and the source that the research gives for the advice
// (docs/research/10-firefighter-education.md). The script stops when
//   - a text it needs is no longer in the app;
//   - a number is used twice;
//   - a sentence changes with the run and the sheet does not say so (`filled`);
//   - a text of the app gives advice (the word list ADVICE) and is neither on the sheet nor in LEFT_OUT.
//
// THE NUMBERS ARE STABLE. Marked sheets refer to them. A new sentence takes the next free number, wherever it stands on the
// sheet; the number of a sentence that is taken out is not used again.
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { runnerImport } from 'vite';

const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..');
export const SHEET = 'docs/validity/safety-wording-review.md';

const load = async (file) => (await runnerImport(join(ROOT, file), { root: ROOT, configFile: false, logLevel: 'error' })).module;
const source = (file) => readFileSync(join(ROOT, file), 'utf8');
/** The lines under “Not known, or known to be wrong” on the page “How sure are we?”, as the app shows them. */
const FAULTS = JSON.parse(source('src/sim/validation/card.json')).knownGaps;

const { CARD_TEXT, DOCTRINE, GENERAL_SUBS } = await load('src/explain/text.ts');
const { EXPLAIN_PARAMS: P } = await load('src/explain/params.ts');
const { refugeCheck } = await load('src/explain/safety.ts');
const { SAFETY_NOTICE, GLOSSARY, HELP_STEPS } = await load('src/ui/content.ts');
const { LAYER_CATALOG } = await load('src/render/layerCatalog.ts');
const { legendFor } = await load('src/render/legends.ts');
const { legendFor: keyFor, OVERLAY_OPTIONS } = await load('src/ui/legends.ts');
const { svtmToClass } = await load('src/fuel/svtm.ts');
const { FUEL_TYPES, resolveClass } = await load('src/fuel/catalogue.ts');
const { SCENARIO_PARAMS } = await load('src/scenario/params.ts');

const stop = (why) => {
  throw new Error(`safety-wording-sheet: ${why}`);
};

// ───────────────────────────── reading the app's texts ─────────────────────────────

/** Example values for the texts that the app fills in while a fire runs. Not from a real fire. */
const EXAMPLE = {
  theta: 15, ros: 0.08, subgrid: 0, wall: 22, windDown: 9, moisture: 6, axial: 27, baseDist: 120, attach: 0.6, A: 0.7, G: 1.8, uRidge: 7, dist: 800,
  sep: 0.7, slope: 26, vls: 0.8, rl: 2.1, floorDir: 20, floorSpeed: 3, ridgeDir: 300, diff: 80, relief: 400, speedUp: 0.4, uCrest: 9, S: 2400, d: 1300,
  u10: 9, bark: 3.5, travel: 850, flightTime: 70, height: 400, src: 'a burning ribbon of bark', count: 14, factor: 3.9, alpha: 30, gap: 220,
  fromDir: 315, toDir: 225, shift: 90, postSpeed: 12, inS: 2400, clock: '4:00 pm', flankM: 1800, areaHa: 35, nc: 14, lengthM: 300, cHaines: 11.2,
  ffdi: 64, plumeAboveLcl: 900, fw: 3, share: 0.4, upslope: 1.6, qh: 320, downslope: 1.2, turn: 120, floorMoisture: 14, hav: 90, dTheta: 5.2, wet: 0,
  aspect: 350, opposite: 11, dM: 3, wind: 8, kbdi: 170, fa: 0.9, frontMoisture: 7, flameHeight: 12, years: 2, pct: 35, extreme: 0, intensity: 12000,
  df: 9.5, ratio: 0.3, rise: 5, belt: 0, ma: 4, dir: 300, t: 38, rh: 12, fbi: 60, width: 12, p: 0.4, drop: 60, dKm: 12, gridM: 200, frH: 0.9,
  cross: 0.5, synthetic: 0, dirAloft: 300, uAloft: 20,
};
/** The same fields with other values: a sentence that differs between the two is filled in by the app. */
const OTHER = Object.fromEntries(Object.entries(EXAMPLE).map(([k, v]) => [k, typeof v === 'number' ? v * 1.25 : `other ${v}`]));

const render = (kind, variant, values = EXAMPLE) =>
  (CARD_TEXT[kind] ?? stop(`no card "${kind}"`))({ key: 'k', x: 0, y: 0, score: 1, severity: 'info', values: { ...values, variant, sub: variant } });
const sentencesOf = (s) => s.split(/(?<=[.!?])\s+(?=[A-Z“"(])/);
const pick = (text, start, where) => sentencesOf(text).find((s) => s.startsWith(start)) ?? stop(`"${start}…" is no longer in ${where}`);

/** The safety line of a card without the closing words that every card has (they are a sentence of their own on the sheet). */
function safetyOf(kind, variant, values) {
  const s = render(kind, variant, values).safety;
  return s.endsWith(DOCTRINE) ? s.slice(0, -DOCTRINE.length).trim() : stop(`the safety line of ${kind}/${variant} does not end with the closing words`);
}

/** The sources that a card names, each once, with the short names of the two fire danger documents and the equation numbers in plain words. */
const plainSource = (sources) =>
  [...new Set(sources.join('; ').replace(/ eqs? [\d.]+/g, '').replace(/ \(spec [^)]*\)/g, '').replace(/FBI-TG/g, 'fire danger guide 2022').replace(/AFDRS-RP/g, 'fire danger report 2019').replace(/IRPG 2025/g, G).split('; '))].join('; ');

/** A card: its safety line, and the sentences of its explanation that give advice too (`says`: [variant, first words]). */
const card = (kind, o = {}) => {
  const variants = o.variants ?? [''];
  const read = (values) => [
    ...new Set(variants.map((v) => safetyOf(kind, v, values))),
    ...(o.says ?? []).map(([v, start]) => pick(render(kind, v, values).body, start, `the card ${kind}/${v}`)),
  ];
  const texts = read(EXAMPLE);
  if (new Set(variants.map((v) => safetyOf(kind, v))).size !== 1) stop(`the variants of ${kind} no longer share one safety line`);
  const titles = [...new Set(variants.map((v) => `“${render(kind, v).title}”`))];
  return { where: `Card ${titles.join(' or ')}`, texts, varies: read(OTHER).some((s, i) => s !== texts[i]), named: plainSource(variants.map((v) => render(kind, v).source)), cover: variants.map((v) => `${kind}/${v}`) };
};
const glossary = (term, ...starts) => {
  const g = GLOSSARY.find((e) => e.term === term) ?? stop(`no glossary entry "${term}"`);
  return { where: `Help, word list, “${term}”`, texts: starts.map((s) => pick(g.body, s, `the word list, ${term}`)) };
};
const layer = (id) => LAYER_CATALOG.find((l) => l.id === id) ?? stop(`no map layer "${id}"`);
const layerWhy = (...ids) => ({ where: ids.map((id) => `Map layer “${layer(id).title}”, the (i) button`).join('; '), texts: ids.map((id) => layer(id).why) });
const legendNote = (overlay, start) => pick(legendFor(overlay).note, start, `the map key ${overlay}`);
/** One sentence of the known faults on the page “How sure are we?”. */
const fault = (start) => FAULTS.flatMap(sentencesOf).find((s) => s.startsWith(start)) ?? stop(`"${start}…" is no longer among the known faults of card.json`);
/** The classes of a map key with their meanings, as the key on the map shows them. */
const keyClasses = (overlay) => (keyFor(overlay).classes ?? stop(`the map key ${overlay} has no classes`)).filter((c) => c.note).map((c) => `${c.label} ${keyFor(overlay).unit}: ${c.note}`);
/** A text written inside a screen's code: found by its first words, up to the end of its string. */
const inCode = (file, start) => {
  const s = source(file);
  const at = s.indexOf(start);
  if (at < 0) stop(`"${start}…" is no longer in ${file}`);
  return s.slice(at, at + s.slice(at).search(/['`]/));
};
const cut = (text, start) => pick(text, start, 'a joined text');

// ───────────────────────────── the items ─────────────────────────────

const NONE = 'No source recorded for this advice.';
const G = 'US pocket guide';
const pct = (f) => `${Math.round(100 * f)} %`;
const spots = P.massSpotting;
const pyro = P.pyro;
const small = refugeCheck(30, 12, 5, 10).note;
const large = refugeCheck(120, 12, 15, 30).note;

/** Part A: position, way out, refuge, attack. */
const PART_A = [
  { group: 'A wind change' },
  { n: 1, ...card('wind-change'), when: `A wind change is coming within ${P.windChange.horizonS / 3600} hours: a turn of ${P.windChange.minShiftDeg}° or more, with wind of ${P.windChange.minPostKmh} km/h or more after it. The user can also set such a change.`, src: 'Worded by FireSim from the paper on the dead-man zone (Cheney and others 2001) and the Linton coroner’s report (2002). Both are known to us from summaries only.', ask: 'Burnt ground in forest is not always safe: trees fall, and unburnt treetops can still burn. Should the sentence say so? “The black” is also in numbers 2, 3 and 21.' },
  { n: 2, ...card('dead-man-zone'), when: `A wind change is less than ${P.dmz.horizonS / 3600} hour away. The map shades the ground that the fire could reach within ${P.dmz.minutes} minutes after the change.`, src: 'Worded by FireSim from the same paper (summary only). Working from the burnt edge is recorded as widely taught, with no document read.' },
  { n: 3, ...glossary('Dead man zone', 'Get into the black'), when: 'The user looks up the word.', src: 'As for number 2.' },
  { n: 4, where: `Map layer “${layer('dmz').title}”, the (i) button and the map key`, texts: [layer('dmz').why, legendNote('dmz', 'Never be here')], when: 'The user asks what the shaded zone is, or reads the map key.', src: NONE, ask: 'Numbers 2, 3 and 4 are about the same zone. Do they agree well enough? May a person work inside the zone if a refuge is near?' },
  { group: 'The refuge' },
  { n: 5, ...card('heavy-fuel'), when: 'The fire enters thick shrubs, heavy leaf litter or loose bark.', filled: `“${4 * EXAMPLE.flameHeight} m” is an example. The app puts in 4 times the flame height it worked out, here ${EXAMPLE.flameHeight} m.`, src: `NSW RFS protocol for prescribed burning, the LACES text (4 times the flame height). ${G}, pages 5 and 6, gives the same rule for flat ground with no wind.`, ask: 'This card does not say that slope or wind calls for more. Number 6 does.' },
  { n: 6, ...glossary('LACES', 'A refuge needs'), when: 'The user looks up the word.', src: `As for number 5. ${G}, page 5: the size may more than double in wind over 16 km/h or on a slope over about 11°.`, ask: 'The NSW RFS text also asks for a refuge within 100 m if there is only one escape route, and for an escape route that can be used at a jogging pace. The app says neither. Should it?' },
  { n: 7, where: 'Not on any screen yet. Written for a check of the size of a clearing', texts: [small, large], when: 'It would appear when the user marks a clearing as a refuge.', filled: 'The distance is an example, for flames of 12 m. The first text is for a clearing of 30 m, on gentle ground in light wind. The second is for a clearing of 120 m, on a 15° slope in 30 km/h of wind.', src: 'As for numbers 5 and 6.', ask: `The app calls a clearing “less exposed” from 2 times the distance on a slope of more than ${P.safety.doublingSlopeDeg}° or in wind of more than ${P.safety.doublingWindKmh} km/h. Is that enough?` },
  { group: 'Slopes, gullies and saddles' },
  { n: 8, ...card('upslope-run', { says: [['', 'Watch for flames']] }), when: `The fire is running up a slope of ${P.upslope.minSlopeDeg}° or more.`, src: `${G}, pages 5 and 6: avoid places upslope of the fire, and steep uphill escape routes.` },
  { n: 9, where: 'Help, word list, “ROS” (rate of spread); map layer “Rate of spread”, the (i) button', texts: [glossary('ROS', 'Walking uphill').texts[0], layer('ros').why], when: 'The user looks up the word, or asks what the layer shows.', src: 'Walking speeds from a formula for hikers (Tobler 1993). Not measured on firefighters with their gear.', ask: 'Do these walking speeds match what you see with a crew in full gear?' },
  { n: 10, ...card('gully-chimney', { variants: ['wind', 'anabatic'] }), when: `Fire is burning low in a steep gully or within ${P.gully.baseDistM} m of its foot, and wind or sun-warmed air is going up it.`, src: `${G}, pages 5 to 7: avoid chimneys and narrow canyons, and put no fireline in or beside a chimney.` },
  { n: 11, ...card('eruptive-slope'), when: `The fire is climbing ground so steep (about ${P.eruptive.attachCentreDeg}° or more) that flames can lie down along the slope.`, src: `${NONE} ${G}, page 35, lists slopes over about 24° as a danger sign.`, ask: 'The card says where not to be. Should it also say where to go?' },
  { n: 12, ...card('downslope-backing', { variants: ['', 'S43'], says: [['', 'Watch for burning bark']] }), when: `The fire is backing down a slope of ${-P.downslope.maxSlopeDeg}° or more. Also when it nears the floor of a narrow gully.`, src: `${G}, page 35, warns that a backing fire can become a head fire on the other side of a narrow canyon. The advice is worded by FireSim.`, ask: 'The card shows the words about the gully even when no gully is near. Is that confusing?' },
  { n: 13, ...card('downslope-backing', { variants: ['S10'] }), when: `Wind of ${P.downslope.s10MinWindKmh} km/h or more is blowing down a slope with dry leaf litter.`, src: `${NONE} ${G}, pages 40 and 41, lists downslope winds among the critical winds.` },
  { n: 14, ...card('saddle-channelling', { says: [['', 'Saddles look like']] }), when: `A saddle lies ahead of the fire, within ${P.saddle.distM / 1000} km, with wind of ${P.saddle.minURidgeKmh} km/h or more there.`, src: `${G}, pages 5 and 6: do not use a saddle as a safety zone.` },
  { n: 15, ...card('vorticity-lateral-spread', { variants: ['', 'pre'] }), when: 'Strong wind crosses a ridge onto a steep slope on the sheltered side. The fire is there, or is heading there.', src: `${NONE} The behaviour is from research papers (Sharples 2012, Simpson 2013).` },
  { n: 16, ...card('rolling-debris'), when: 'Burning material has rolled down and stopped below the fire edge.', src: `US “Watch Out” list, number 13: a hillside where rolling material can light fuel below. ${G}, page 87: do not work downhill where rolling material could reach you.`, ask: 'The card sends a person below the line and also warns about being there. Is it clear enough where to stand?' },
  { group: 'Embers, and fires that join' },
  { n: 17, ...card('spotting', { variants: ['', 'bark'] }), when: `Embers that can light a fire are landing ${P.spotting.aheadM} m or more ahead. Also when loose bark is burning in strong wind.`, src: `${NONE} The distances are from research (Storey 2020).` },
  { n: 18, ...card('mass-spotting'), when: `${spots.minCount} or more spot fires have started within ${spots.windowS / 60} minutes and within ${spots.radiusM / 1000} km of each other.`, src: NONE },
  { n: 19, ...card('junction-zone'), when: `Two fire edges face each other at a sharp angle, less than ${P.junction.maxGapM} m apart.`, src: `${NONE} The behaviour is from research (Viegas 2012, Raposo 2018).` },
  { n: 20, ...glossary('Junction zone', 'Stay out'), when: 'The user looks up the word.', src: 'As for number 19.' },
  { group: 'When a fire can be attacked' },
  { n: 21, ...card('crown-fire'), when: `The fire is reaching the treetops: ${P.crown.iCrown.toLocaleString('en-AU')} kW/m or more, or from ${P.crown.iGate.toLocaleString('en-AU')} kW/m with flames two thirds as tall as the trees.`, src: 'NSW RFS table of 2014, as copied in a national report of 2019: indirect attack is recommended when the fire crowns.' },
  { n: 22, ...glossary('Intensity', 'Under about 500', 'Above that', 'Above 10,000'), when: 'The user looks up the word.', src: 'NSW RFS table of 2014 for forest, as copied in a national report of 2019. We have not seen the original. The last sentence is from the readiness levels of the CFA (Victoria), in the same report.', ask: 'We follow this table. Is it what NSW RFS teaches today? The report also has looser limits from other agencies (direct attack up to 4,000 kW/m); we do not use them.' },
  { n: 23, where: 'Map key “Fireline intensity”, and the (i) button of that layer', texts: [...keyClasses('intensity'), layer('intensity').why], list: true, when: 'The user colours the map by the heat of the fire.', src: 'As for number 22. “Uncontrollable” is our word: the CFA level says “blow-up”.', ask: 'The same question as for number 22. The table is for forest, but the app shows the same words for grass and heath. Is that right?' },
  { n: 24, ...layerWhy('flames'), when: 'The user asks what the drawn flames show.', src: NONE, ask: 'Should the app link the flame height to how close a person can go?' },
  { group: 'The smoke column' },
  { n: 25, ...card('plume-dominated'), when: 'The heat of the fire is stronger than the wind, and the smoke column stands up.', src: `${NONE} ${G}, page 37, lists the signs of such a column.` },
  { n: 26, ...card('pyroconvection-risk', { variants: ['ch', 'plume', 'synthetic'], says: [['ch', 'Watch the smoke column'], ['synthetic', 'On a day this hot']] }), when: `The air is unstable and dry on a day of high fire danger. The last sentence is for a day with no upper-air data.`, filled: `“${EXAMPLE.ffdi}” is an example of the fire danger index (FFDI) of the day.`, src: `${NONE} ${G}, pages 37 and 41, gives the signs and the wind speeds. In December 2019 extreme wind overturned an RFS truck near Jingellic; the cause of that wind is not confirmed.`, ask: 'Could a reader take this as advice to leave a vehicle during a burnover?' },
  { n: 27, ...glossary('PyroCb', 'Watch for a capped'), when: 'The user looks up the word.', src: `${G}, page 37.` },
  { group: 'Burnt ground, damp gullies and roads' },
  { n: 28, ...card('recent-burn'), when: `The fire is within ${P.recentBurn.distM} m of ground that burnt in the last ${P.recentBurn.maxYears} years.`, src: `${NONE} ${G}, pages 20 and 21, covers dangerous trees on burnt ground.` },
  { n: 29, where: 'Help, word list, “Time since fire”; map layer “Wildfire or planned burn”, its (i) button and its key', texts: [glossary('Time since fire', 'Recently burnt ground').texts[0], layer('fireHistoryKind').why, legendNote('fireHistoryKind', 'A recent planned burn')], when: 'The user looks up the word, or asks what the layer shows.', src: NONE, ask: 'How many years after a burn would you still use the ground as an anchor?' },
  { n: 30, ...card('moist-gully', { variants: ['', 'drought'], says: [['drought', 'Don\'t expect it']] }), when: `The fire is within ${P.moistGully.fireDistM} m of a damp, shaded gully. The second sentence is for a drought.`, src: `${NONE} The effect of drought is from the national fire danger guide of 2022.` },
  { n: 31, where: 'Map layers “Roads” and “Fire trails”, the (i) buttons; map key “Distance to nearest road or trail”', texts: [layer('roads').why, layer('fireTrails').why, legendNote('roadAccess', 'Roads and fire trails')], when: 'The user asks what the layer shows.', src: NONE, ask: `The research notes that a road half way up a slope can be a trap with fire below (${G}, pages 4 and 85). The app has no sentence about that. Should it?` },
  // New sentences stand at the end of their part, so that the numbers above keep their place too.
  { group: 'Time, cliffs and one more map key' },
  { n: 65, where: 'The page “How sure are we?”, the known faults', texts: [fault('Do not use this app to judge')], when: 'The user reads how far to trust the app. It is the end of a text that says that a new fire here is too slow.', src: 'Worded by FireSim. The slow start was found by a comparison with 120 measured grass fires (CSIRO, 1986).', ask: 'The map still shows when the fire arrives at each place. Is this one sentence enough, or should the warning stand on the map too?' },
  { n: 66, where: 'The page “How sure are we?”, the known faults', texts: [fault('A plateau that stays unburnt')], when: 'As for number 65. It is the end of a text that says that in the app a fire on the ground cannot climb a cliff, and that only embers cross it.', src: 'Worded by FireSim. In the app the cliff is a wall by our own assumption.', ask: 'On a hot, windy day, does a fire on the ground get up the escarpments that you know?' },
  { n: 67, where: 'Map key “Time since fire”, only on the plain map that replaces the 3-D view when a device cannot show it', texts: [cut(keyFor('timeSinceFire').about, 'Recently burnt ground')], when: 'The user colours that map by the years since the last fire.', src: 'As for number 29.', ask: 'The same question as for number 29.' },
];

/** Part B: what the fire will do next, and what to keep an eye on. */
const PART_B = [
  { group: 'Ridges and the sheltered side' },
  { n: 32, ...card('ridge-crest'), when: `The fire is within ${P.ridgeCrest.distM} m of a ridge top, with wind of ${P.ridgeCrest.minURidgeKmh} km/h or more across it.`, src: NONE },
  { n: 33, ...card('lee-slope-eddy'), when: `The fire is on, or within ${P.leeEddy.aheadM} m of, a steep slope on the sheltered side of a ridge.`, src: NONE },
  { n: 34, ...card('ridge-speed-up'), when: `The fire is within ${P.ridgeSpeedUp.fireDistM / 1000} km of a crest where the wind is at least ${pct(P.ridgeSpeedUp.minSpeedUp)} stronger.`, src: NONE },
  { n: 35, ...card('general', { variants: ['mountain-wave'] }), when: 'Strong wind crosses the range in steady, layered air.', src: NONE },
  { n: 36, ...card('general', { variants: ['foehn'] }), when: 'A strong westerly comes over the Great Dividing Range and down the eastern side.', src: `${NONE} ${G}, pages 40 and 41, lists such winds among the critical winds.` },
  { group: 'Time of day' },
  { n: 37, ...card('inversion-break', { variants: ['', 'now', 'smoke'], says: [['now', 'Stronger, drier wind']] }), when: 'In the morning, when the layer of cold air that held the fire and smoke down is about to break, or is breaking. Also at night, when smoke is trapped.', src: `${G}, pages 35 and 38, describes the sudden increase. The advice is worded by FireSim.` },
  { n: 38, ...card('afternoon-peak'), when: 'In the early to late afternoon, near the driest hour of the day.', src: `${G}, page 3: stop at about 2 pm to look again at terrain, weather and fuel.` },
  { n: 39, ...card('afternoon-peak', { variants: ['S13'] }), when: `Wind from the west to north-west of ${P.afternoon.s13MinKmh} km/h or more, ${P.afternoon.s13MinT} °C or more, and humidity of ${P.afternoon.s13MaxRh} % or less. Also on any day rated Extreme.`, src: NONE },
  { n: 40, ...card('aspect-dry-fuel', { variants: ['S38'] }), when: 'Wind, slope and sun all push the fire the same way.', src: `${G}, page 3: when wind and terrain line up in the afternoon, think again about tactics.` },
  { n: 41, ...card('katabatic-wind', { variants: ['', 'S17'] }), when: 'In the evening, when the air starts to drain down the slopes.', src: NONE },
  { n: 42, ...card('night-slowdown'), when: `At night, when the front has slowed to ${pct(P.nightSlow.rosRatio)} or less of the fastest speed of the day.`, src: NONE, ask: 'Numbers 43 and 44 say that a fire can stay active all night. Does this one make the night sound too quiet?' },
  { n: 43, ...card('thermal-belt'), when: 'At night, when fire burns in the warmer band half way up a slope.', src: `${G}, page 35: allow for this warm band in night work.` },
  { n: 44, ...card('thermal-belt', { variants: ['ridge'] }), when: 'At night, when fire burns on a windy ridge above the cold air.', src: NONE },
  { group: 'Sun, drought and the wind near the fire' },
  { n: 45, ...card('aspect-dry-fuel'), when: 'The fire moves onto a slope that the sun has dried.', src: NONE },
  { n: 46, ...card('anabatic-wind', { says: [['', 'Watch for smoke']] }), when: 'By day, in light wind, when sun-warmed air moves up the slope near the fire.', src: NONE },
  { n: 47, ...card('high-drought'), when: `Once a day in deep drought (drought factor ${P.drought.df} or more, or a soil dryness index of ${P.drought.kbdi} mm or more).`, src: NONE },
  { n: 48, ...card('valley-channelling'), when: 'The wind on the valley floor blows from another direction than the wind on the ridges.', src: `${G}, page 42: the wind measured at the fire can differ a lot from the forecast.` },
  { n: 49, ...card('fire-induced-wind'), when: 'The fire draws in enough air to change the wind at its edge.', src: NONE },
  { n: 50, ...card('general', { variants: ['wind-driven'] }), when: `The wind drives the fire (${P.general.windDrivenMinKmh} km/h or more).`, src: NONE },
  { n: 51, ...card('general', { variants: ['light-wind'] }), when: `The wind at the front is below ${P.general.lightWindMaxKmh} km/h.`, src: NONE },
  { group: 'Spot fires, breaks and backburns' },
  { n: 52, ...card('spot-fire'), when: `An ember has started a new fire ${P.spotFire.minDistM} m or more from the main front.`, src: `${NONE} US “Watch Out” list, number 16, names frequent spot fires as a danger.` },
  { n: 53, ...card('fuel-break-breached', { variants: ['', 'spot'], says: [['spot', 'Breaks slow the front']] }), when: 'The fire, or an ember, has crossed a road or a break.', src: `${NONE} The chance of crossing is from tests in grass (Wilson 1988).` },
  { n: 54, ...glossary('Back burn', 'Needs the right weather'), when: 'The user looks up the word.', src: `Recorded as widely taught, with no NSW RFS document read. ${G}, page 85: allow enough time to finish before the worst conditions.` },
  { group: 'Where the app is less sure' },
  { n: 55, ...card('general', { variants: ['steep'] }), when: `Part of the fire is on slopes over ${P.general.steepSlopeDeg}°, where the formulas are less tested.`, src: `${NONE} The limit of the formulas is from research (Cruz 2021).` },
  { n: 56, ...card('general', { variants: ['narrow-gully'] }), when: 'Fire burns in a gully that is too narrow for the app to work out its wind.', src: NONE },
  { n: 57, ...card('general', { variants: ['embers-exit'] }), when: 'Embers fly past the edge of the map.', src: NONE },
];

const SHEET_FILE = 'src/ui/screens/sim/sheet.ts';
/** Part C: the notices. */
const PART_C = [
  { group: 'Notices' },
  { n: 58, where: 'Every card', texts: [DOCTRINE], when: 'It is the end of the safety line of every card. We left it out of the sentences above.', src: 'Worded by FireSim. LACES is used by all Australian and New Zealand fire services, says AFAC, their joint council.' },
  { n: 59, where: 'The safety notice', texts: [SAFETY_NOTICE.points[0]], when: 'When the app starts for the first time. The person must accept it.', src: 'Worded by FireSim.' },
  { n: 60, where: 'The safety notice', texts: [SAFETY_NOTICE.points[1]], when: 'As above.', src: 'Worded by FireSim.' },
  { n: 61, where: 'The safety notice', texts: [SAFETY_NOTICE.points[2]], when: 'As above.', src: 'Worded by FireSim from research on the limits of fire models.' },
  { n: 62, where: 'The safety notice', texts: [SAFETY_NOTICE.points[3]], when: 'As above.', src: 'NSW RFS protocol for prescribed burning, the LACES text.' },
  { n: 63, where: 'Top of the Help page', texts: [cut(inCode(SHEET_FILE, 'Training aid only, not'), 'LACES first')], when: 'The user opens Help.', src: 'AFAC, the joint council of the fire services, uses “Safety Zones” in the title of its LACES document.', ask: 'Number 62 says “Safety refuges”, this one says “Safety zones”. Which is right for NSW?' },
  { n: 64, where: 'The page “How sure are we?”', texts: [cut(inCode('src/ui/modelInfo.ts', 'Use the results to understand'), 'Use the results')], when: 'The user reads how far to trust the app.', src: 'Worded by FireSim.' },
];

const PARTS = [PART_A, PART_B, PART_C];
const items = PARTS.flat().filter((x) => x.n !== undefined);

// ───────────────────────────── the checks ─────────────────────────────

/** Texts of the app with a word of the list below that are not on the sheet, and why. The key is the start of the sentence. */
const LEFT_OUT = [
  ['Classic cause of burnovers', 'explains a word; gives no advice'],
  ['A wind change was the main factor', 'history; gives no advice'],
  ['Lookouts, Awareness', 'the same list as number 62'],
  ['No instructor has reviewed', 'says what nobody has checked; gives no advice'],
  ['On these lee slopes fire can sweep', 'explains the behaviour of number 15; gives no advice'],
];
/** Words that mark a sentence as advice. Wide on purpose: a new text that has one must be placed on the sheet or left out by name. */
const ADVICE = /^(Watch (?!out)|Never|Always|Don['’]t|Do not|Keep (?!this)|Stay|Get |Go |Move |Avoid|Treat|Expect|Report|Post |Patrol|Check|Know |Work |Leave|Wait|Needs? )|\b(safe|safer|safely|safety|refuges?|outrun|anchor|retreat|crews?|lookouts?|burnovers?|entrapments?|hand tools|direct attack|indirect attack|get out|treat a|(?<!Dead )(?<!to )expect a)\b/i;

/** Numbers of sentences that were taken out of the app. They are never used again. */
const RETIRED = [];
const numbers = [...items.map((i) => i.n), ...RETIRED].sort((a, b) => a - b);
if (numbers.some((n, i) => n !== i + 1)) stop('a number is used twice or is missing (a number taken out goes to RETIRED)');
for (const i of items) if (i.varies && !i.filled) stop(`number ${i.n} changes with the run: say what the app fills in`);

const VARIANTS = {
  'downslope-backing': ['', 'S43', 'S10'], 'gully-chimney': ['wind', 'anabatic'], 'vorticity-lateral-spread': ['', 'pre'], spotting: ['', 'bark'],
  'pyroconvection-risk': ['ch', 'plume', 'synthetic'], 'katabatic-wind': ['', 'S17'], 'thermal-belt': ['', 'ridge'], 'inversion-break': ['', 'now', 'smoke'],
  'aspect-dry-fuel': ['', 'S38'], 'moist-gully': ['', 'drought'], 'afternoon-peak': ['', 'S13'], 'fuel-break-breached': ['', 'spot'], general: GENERAL_SUBS,
};
for (const [, v] of source('src/explain/text.ts').matchAll(/(?:'variant'\)|(?<!typeof )\bv) === '(\w+)'/g)) if (!Object.values(VARIANTS).some((l) => l.includes(v))) stop(`the card version "${v}" is not in VARIANTS`);
const covered = new Set(items.flatMap((i) => i.cover ?? []));
const cases = Object.keys(CARD_TEXT).flatMap((k) => (VARIANTS[k] ?? ['']).map((v) => [k, v]));
for (const [k, v] of cases) if (!covered.has(`${k}/${v}`)) stop(`the card ${k}/${v} has no number`);

const onSheet = items.flatMap((i) => i.texts);
const scanned = [
  ...cases.map(([k, v]) => [`card ${k}/${v}`, render(k, v).body]),
  ...GLOSSARY.map((g) => [`word list ${g.term}`, g.body]),
  ...HELP_STEPS.map((s) => [`help ${s.label}`, s.text]),
  ...LAYER_CATALOG.flatMap((l) => [[`layer ${l.id}`, l.what], [`layer ${l.id}`, l.why], [`key ${l.id}`, (l.heat && legendFor(l.heat.overlay)?.note) || '']]),
  ...LAYER_CATALOG.flatMap((l) => ((l.heat && legendFor(l.heat.overlay)?.entries) || []).map((e) => [`key ${l.id}`, [e.label, e.words].filter(Boolean).join(' ')])).filter(([where]) => where !== 'key intensity'),
  ...FAULTS.map((t) => ['known faults of card.json', t]),
  ...OVERLAY_OPTIONS.flatMap(({ id }) => {
    const k = keyFor(id);
    return k ? [k.about, ...(k.classes ?? k.stops).map((c) => [c.words, c.note].filter(Boolean).join(' '))].map((t) => [`map key ${id}`, t]) : [];
  }),
];
const advice = scanned.flatMap(([where, text]) => sentencesOf(text).filter((s) => ADVICE.test(s) && !onSheet.some((t) => t.includes(s))).map((s) => [where, s]));
const unused = LEFT_OUT.filter(([start]) => !advice.some(([, s]) => s.startsWith(start)));
if (unused.length) stop(`LEFT_OUT names texts that the app does not have: ${unused.map(([start]) => start).join('; ')}`);
const unplaced = advice.filter(([, s]) => !LEFT_OUT.some(([start]) => s.startsWith(start))).map(([where, s]) => `${where}: ${s}`);
if (unplaced.length) stop(`these texts give advice and are neither on the sheet nor left out by name:\n  ${unplaced.join('\n  ')}`);

// ───────────────────────────── the sheet ─────────────────────────────

const LINE = '_'.repeat(48);
const itemMd = (i) => {
  const quote = i.list ? i.texts.map((t) => `> - ${t.replace(/^([<>])/, '\\$1')}`).join('\n') : i.texts.map((t) => `> ${t}`).join('\n>\n');
  const facts = [
    `- **Where:** ${i.where}`,
    `- **When:** ${i.when}`,
    ...(i.filled ? [`- **Filled in by the app:** ${i.filled}`] : []),
    `- **Source:** ${i.src}${i.named ? ` Named on the card: ${i.named}.` : ''}`,
    ...(i.ask ? [`- **Please check:** ${i.ask}`] : []),
  ];
  return `#### ${i.n}\n\n${quote}\n\n${facts.join('\n')}\n\n☐ Correct   ☐ Remove   ☐ Change to: ${LINE.slice(0, 30)}\n\n\\${LINE}\n\nRemarks: ${LINE.slice(9)}\n`;
};
const partMd = (part) => part.map((x) => (x.group ? `### ${x.group}\n` : itemMd(x))).join('\n');
const count = (part) => part.filter((x) => x.n !== undefined).length;

const round5 = (m) => Math.round(m / 5) * 5;
const minutes = (n) => `${round5(n * 0.5)} to ${round5(n)} minutes`;

/** The vegetation of spec section 16 item 5: [what the state map calls it, its group on that map, plain words]. */
const VEGETATION = [
  ['Sydney Montane Heaths', 'Heathlands', 'Heath on the Blue Mountains tops'],
  ['Sydney Coastal Heaths', 'Heathlands', 'Tall coastal heath'],
  ['Coastal Heath Swamps', 'Freshwater Wetlands', 'Hanging swamps and wet heath'],
  ['Montane Bogs and Fens', 'Freshwater Wetlands', 'Mountain bogs and fens'],
  ['Subtropical Rainforests', 'Rainforests', 'Rainforest, all kinds'],
  ['', 'Wet Sclerophyll Forests (Grassy sub-formation)', 'Tall wet forest with a grassy floor'],
  ['Temperate Montane Grasslands', 'Grasslands', 'Grassland'],
  ['Eastern Riverine Forests', 'Forested Wetlands', 'River and floodplain forest, coast side'],
  ['Inland Riverine Forests', 'Forested Wetlands', 'River forest, inland'],
  ['', 'Semi-arid Woodlands (Shrubby sub-formation)', 'Dry inland woodland'],
  ['', 'Arid Shrublands (Acacia sub-formation)', 'Dry inland shrubland'],
  ['', 'Saline Wetlands', 'Salt marsh'],
];
const vegetationRow = ([cls, form, words]) => {
  const id = svtmToClass(form, cls, 500);
  if (id === 255) stop(`the vegetation "${cls || form}" has no fuel`);
  const c = resolveClass(id);
  const like = c.grassStateFixed === 'eatenOut' ? 'Very short grass' : FUEL_TYPES[c.id].name;
  return `| ${words} | ${like} | ${Math.round(c.totalFineLoad)} | |`;
};
const swamp = resolveClass(svtmToClass('Freshwater Wetlands', 'Coastal Heath Swamps', 500)).moistureOffsetIfKbdiBelow;
const wind = SCENARIO_PARAMS.beltWindRatio;
const nextN = numbers.length;
const code = createHash('sha256').update(JSON.stringify(items.map((i) => [i.n, i.texts]))).digest('hex').slice(0, 8);

const sheet = `<!-- Made by "npm run safety:sheet" from the texts of the app. Do not edit by hand: change scripts/safety-wording-sheet.mjs. -->

# FireSim: please check our safety sentences

**For an NSW RFS instructor.** Sheet code: ${code}

## What this is

FireSim is an app that shows how a bushfire moves in the mountains of NSW. It is a training aid for volunteer firefighters. It is **not for operations**, and it says so on the screen.

While a simulated fire runs, the app shows short cards. Each card explains what the fire is doing and ends with a line of safety advice. The Help page and the map also give some advice.

**No instructor has checked these sentences yet.** We could not read the NSW RFS manuals on bush fires and on safety refuges. Much of the advice comes from an American pocket guide, or was worded by us. That is why we ask you.

## What we ask

Read each sentence as a new volunteer would. Then mark one box:

- **Correct**: it agrees with what NSW RFS teaches.
- **Change to**: write the words you would use.
- **Remove**: a new volunteer should not read this.

Add a remark if you want to. A blank means that you did not judge the sentence, and we will not count it as correct. Sentences in one box go together: if only one of them is wrong, say which.

## How long it takes

There are **${items.length} numbers** to mark and two other questions. At half a minute to a minute each, the numbers take about ${minutes(items.length)}. This is our guess: nobody has timed it.

**Short of time? Do Part A only** (${count(PART_A)} numbers, about ${minutes(count(PART_A))}).

## The order

The sentences where a mistake is most dangerous come first. The order is our own judgement.

- **Part A** (${count(PART_A)}): where to be, how to get out, how big a refuge must be, when a fire can be attacked. A person who follows a wrong sentence here could end up in the path of the fire. The wind change comes first, because the Australian accidents that we studied point to it.
- **Part B** (${count(PART_B)}): what the fire may do next. A wrong sentence here could leave a person unprepared.
- **Part C** (${count(PART_C)}): the general notices.

The numbers stay the same if we print the sheet again.

## The sources

“No source recorded” means that we found no document that gives this advice. “Named on the card” is what the app shows as its source. It is mostly research about how fire behaves, not about what a crew should do.

- **US pocket guide**: *Incident Response Pocket Guide*, January 2025. American, not Australian.
- **NSW RFS protocol for prescribed burning**: we have seen only an extract, its LACES text.
- **NSW RFS table of 2014**: which attack suits which fire, as copied in the national fire danger report of 2019.
- **Fire danger report 2019** and **fire danger guide 2022**: they describe the national fire danger rating system.

## How to send it back

Give the marked sheet, on paper or as a file or photos, to the person who gave it to you.

What we publish is your role and the date. **Your name is published only if you agree.**

Your role (for example, instructor): ${LINE.slice(18)}

Date: ${LINE.slice(28)}

☐ Do not publish my name   ☐ You may publish my name, written like this: ${LINE.slice(28)}

## Part A: where to be, how to get out, when to attack

${partMd(PART_A)}
## Part B: what the fire may do next

${partMd(PART_B)}
## Part C: the notices

${partMd(PART_C)}
## Two other questions

These are about what you have seen in the field. They are not about wording.

### Question 1: how does this vegetation burn?

The app reads the state vegetation map. For each kind of vegetation, it picks a kind of fuel. For the kinds below, the choice is ours and nobody has checked it.

“Fine fuel” is the leaves, twigs, grass and shrubs that burn in the flames, in tonnes per hectare, many years after the last fire.

In the last column, write **R** (about right), **M** (burns more fiercely than that), **L** (burns less than that) or **?** (do not know).

| Vegetation | In the app it burns like | Fine fuel (t/ha) | R, M, L or ? |
|---|---|---:|---|
${VEGETATION.map(vegetationRow).join('\n')}

**1a.** The app keeps hanging swamps damper than the bush around them until a drought sets in (a soil dryness index, KBDI, of ${swamp.kbdi} mm). After that they burn like other heath. Have you seen a swamp burn? How dry was the season?

\\${LINE}

\\${LINE}

**1b.** Which vegetation in your area would the app get most wrong?

\\${LINE}

\\${LINE}

### Question 2: where do you stand when you measure the wind?

A person can type in a reading from a belt weather kit. The app does not ask where the reading was taken. It takes it as made **in the open**, at about head height, and works out the wind 10 m above open ground from it.

Trees slow the wind near the ground. So a reading of 10 km/h can mean very different winds above:

| Where the reading was taken | Wind at 10 m |
|---|---|
| In the open (what the app assumes) | about ${Math.round(10 * wind.open)} km/h |
| In open woodland | about ${Math.round(10 * wind.woodland)} km/h |
| In forest | about ${Math.round(10 * wind.forest)} km/h |

If a person stood in forest, the app now uses a wind that is about half of the right one, and the fire in the app is too slow.

**2a.** Where do crews mostly take the reading?

☐ In a clearing or a paddock   ☐ On a road or trail between trees   ☐ Under the trees   ☐ It varies

**2b.** What should the app do?

☐ Assume the open, as now   ☐ Assume trees   ☐ Ask each time

Remarks: ${LINE.slice(9)}

**Thank you.**
`;

const file = join(ROOT, SHEET);
const args = process.argv.slice(2);
const current = existsSync(file) ? readFileSync(file, 'utf8').replace(/\r\n/g, '\n') : '';
if (args.includes('--json')) {
  process.stdout.write(JSON.stringify({ items: items.map(({ n, texts, src, when, varies = false, filled = null }) => ({ n, texts, src, when, varies, filled })), sheet, upToDate: current === sheet, last: nextN }));
} else if (args.includes('--check')) {
  if (current !== sheet) stop(`${SHEET} is out of date: run "npm run safety:sheet" and commit the result`);
  console.log(`${SHEET} is up to date (${items.length} numbers).`);
} else {
  mkdirSync(dirname(file), { recursive: true });
  writeFileSync(file, sheet);
  console.log(`${SHEET}: ${items.length} numbers (A ${count(PART_A)}, B ${count(PART_B)}, C ${count(PART_C)}). The next free number is ${nextN + 1}.`);
}
