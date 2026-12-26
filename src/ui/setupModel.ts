/**
 * Setup-form model (pure, unit-tested): defaults, validation and conversion to a {@link ScenarioRequest}.
 */
import type { LatLon } from '../core/geo';
import { formatBytes, isSubstitute, type DatasetRecord } from '../core/datasets';
import { DEMO_SITES } from '../data/demoSites';
import type { ScenarioRequest, WeatherMode } from '../scenario/request';
import { manualSeries } from './weatherSeries';
import { pressureAtElevation, relativeHumidityFromWetBulb } from './weatherCalc';
import { parseLocationText, rememberableText } from './mapsLink';
import { REPLAYS, WEATHER_PRESETS } from './content';
import { isPresetId, WEATHER_PRESETS as SCENARIO_PRESETS } from '../scenario/presets';
import type { BeltKitInput } from '../scenario/beltKit';
import { builtFireCell, SCENARIO_PARAMS } from '../scenario/params';
import type { DesktopDetailLevel } from '../core/types';
import { applyDetail, chosenDetail, chosenDetailRefusal } from './desktopDetailChoice';
import type { PerformanceMode, ScenarioSettings } from './settings';
import { performanceProfile } from './settings';

export type WhereMode = 'demo' | 'gps' | 'manual';
export type Detail = 'fast' | 'normal' | 'detailed';
export type WeatherChoice = 'now' | 'past' | 'forecast' | 'preset' | 'replay' | 'belt' | 'manual';

/**
 * The fire cell each detail option asks for. The builder only makes 30 m or 20 m cells (scenario/params.ts
 * `builtFireCell`; the engine is calibrated at 20-30 m), so 'Fast' is 30 m cells with the simple (2-D) wind model,
 * i.e. the fast tier, not a coarser grid; 'Detailed' gives 20 m only for areas up to 6 km.
 */
export const DETAIL_CELL: Record<Detail, number> = { fast: 30, normal: 30, detailed: 20 };

/** Labels of the detail picker: exactly what each option builds. */
export const DETAIL_OPTIONS: Record<Detail, { label: string; sub: string }> = {
  fast: { label: 'Fast', sub: '30 m · 2-D' },
  normal: { label: 'Normal', sub: '30 m' },
  detailed: { label: 'Detailed', sub: '20 m' },
};
export const EXTENTS_KM = [3, 6, 9] as const;
export type ExtentKm = (typeof EXTENTS_KM)[number];

export interface BeltKit {
  dry: number;
  wet: number;
  windKmh: number;
  windDir: number;
  /** Local time of the reading (unix ms). */
  time: number;
  droughtFactor: number;
}

export interface ManualWeather {
  temperature: number;
  rh: number;
  windKmh: number;
  windDir: number;
  start: number;
  droughtFactor: number;
  change: { enabled: boolean; afterHours: number; windKmh: number; windDir: number; temperature: number; rh: number };
}

export interface SetupState {
  where: WhereMode;
  demoSiteId: string;
  /** GPS fix (not persisted). */
  gps: { position: LatLon; accuracy: number } | null;
  /**
   * The place of the "paste a Google Maps link or coordinates" box, as text that holds nothing but coordinates: what was typed
   * when it was coordinates, else the normalised "lat, lon" of the pasted link (the link itself, which carries a place id, is
   * never kept here or remembered).
   */
  manualText: string;
  /** The place name of a pasted link or share text ("Mount Tomah Botanic Garden"); '' for typed coordinates. Not remembered. */
  manualName: string;
  extentKm: ExtentKm;
  detail: Detail;
  weather: WeatherChoice;
  pastTime: number;
  forecastTime: number;
  presetId: string;
  presetStart: number;
  replayId: string;
  belt: BeltKit;
  manual: ManualWeather;
  durationH: number;
  online: boolean;
}

/** Round to the next 10 minutes. */
const roundTo10 = (ms: number): number => Math.ceil(ms / 600_000) * 600_000;

export function defaultSetup(now = Date.now()): SetupState {
  return {
    where: 'demo',
    demoSiteId: 'katoomba',
    gps: null,
    manualText: '',
    manualName: '',
    extentKm: 6,
    detail: 'normal',
    weather: 'preset',
    pastTime: roundTo10(now - 24 * 3600_000),
    forecastTime: roundTo10(now + 3 * 3600_000),
    presetId: WEATHER_PRESETS[0]!.id,
    presetStart: roundTo10(now),
    replayId: REPLAYS[0]!.id,
    belt: { dry: 32, wet: 19, windKmh: 25, windDir: 315, time: roundTo10(now), droughtFactor: 8 },
    manual: {
      temperature: 34,
      rh: 15,
      windKmh: 30,
      windDir: 315,
      start: roundTo10(now),
      droughtFactor: 9,
      change: { enabled: true, afterHours: 3, windKmh: 40, windDir: 225, temperature: 25, rh: 40 },
    },
    durationH: 6,
    online: true,
  };
}

/** Fields that are persisted between sessions (not the GPS fix; times are refreshed). */
export function persistable(s: SetupState): Partial<SetupState> {
  const { gps: _gps, pastTime: _p, forecastTime: _f, presetStart: _ps, ...rest } = s;
  // The remembered place is coordinates only: a pasted link or share text (a place id and a name) is never stored.
  return { ...rest, manualText: rememberableText(s.manualText), manualName: '', belt: { ...s.belt, time: 0 }, manual: { ...s.manual, start: 0 } };
}

/** Merge a persisted partial state over the defaults (ignoring invalid values). */
export function restoreSetup(saved: Partial<SetupState> | null, now = Date.now()): SetupState {
  const d = defaultSetup(now);
  if (!saved || typeof saved !== 'object') return d;
  const s: SetupState = { ...d, ...saved, gps: null, pastTime: d.pastTime, forecastTime: d.forecastTime, presetStart: d.presetStart };
  s.belt = { ...d.belt, ...(saved.belt ?? {}), time: d.belt.time };
  s.manual = { ...d.manual, ...(saved.manual ?? {}), start: d.manual.start, change: { ...d.manual.change, ...(saved.manual?.change ?? {}) } };
  if (!DEMO_SITES.some((x) => x.id === s.demoSiteId)) s.demoSiteId = d.demoSiteId;
  if (!EXTENTS_KM.includes(s.extentKm)) s.extentKm = d.extentKm;
  if (!(s.detail in DETAIL_CELL)) s.detail = d.detail;
  if (s.where === 'gps') s.where = 'demo'; // a fix is needed again
  s.manualText = rememberableText(typeof s.manualText === 'string' ? s.manualText : '');
  s.manualName = '';
  // "Where: the box" with nothing usable in it (a short link not yet looked up, a message, junk) would come back with NOTHING chosen.
  if (s.where === 'manual' && s.manualText === '') s.where = 'demo';
  if (!WEATHER_PRESETS.some((p) => p.id === s.presetId)) s.presetId = d.presetId;
  if (!REPLAYS.some((r) => r.id === s.replayId)) s.replayId = d.replayId;
  s.durationH = Math.min(12, Math.max(1, Math.round(Number(s.durationH) || d.durationH)));
  // A form saved by 0.9.0 or before can hold the day of another area: the area is what the person chose, so the day follows it.
  return { ...s, ...dayOfPlace(s) };
}

/** Said when the weather is a historic day and the place chosen has none. */
export const NO_DAY_HERE = 'There is no historic fire day for this place. Pick a day from the list, which moves the area to that fire, or another weather source.';

/**
 * Whether the historic day chosen belongs to the place chosen. A run of a historic day is always built where that fire was, so the
 * day of another place opens that other place (0.8.0 and 0.9.0 did: every area opened Katoomba, the first day of the list).
 */
export function replayFitsPlace(s: Pick<SetupState, 'where' | 'demoSiteId' | 'replayId'>): boolean {
  return s.where === 'demo' && REPLAYS.some((r) => r.id === s.replayId && r.siteId === s.demoSiteId);
}

/**
 * With historic weather in a demo area: the change to a day of that area, when it has one (else none, and validateSetup refuses).
 * The form applies it after every change, so the area shown is the area that is built.
 */
export function dayOfPlace(s: Pick<SetupState, 'where' | 'demoSiteId' | 'weather' | 'replayId'>): Partial<SetupState> {
  if (s.weather !== 'replay' || s.where !== 'demo' || replayFitsPlace(s)) return {};
  const day = REPLAYS.find((r) => r.siteId === s.demoSiteId);
  return day ? { replayId: day.id } : {};
}

/** The change to the form when a historic day is chosen: the place becomes the area where that fire was. */
export function chooseReplay(id: string): Partial<SetupState> {
  const r = REPLAYS.find((x) => x.id === id);
  return r ? { replayId: id, where: 'demo', demoSiteId: r.siteId } : {};
}

/** Approximate ground elevation (m) of the demo sites, for the psychrometer pressure correction. */
const DEMO_ELEVATION: Record<string, number> = {
  katoomba: 950,
  grose: 900,
  tomah: 800,
  kanangra: 1150,
  thredbo: 1450,
  gospers: 550,
  budawangs: 450,
  barrington: 1250,
  warrumbungles: 650,
};

/** Rough site elevation for the setup (the terrain is not loaded yet); 600 m for places away from the demo sites. */
export function approxElevation(s: Pick<SetupState, 'where' | 'demoSiteId'>): number {
  return s.where === 'demo' ? (DEMO_ELEVATION[s.demoSiteId] ?? 600) : 600;
}

/** Belt-kit RH from the dry/wet bulb, corrected for site elevation (NaN if the readings are inconsistent). */
export function beltRh(b: Pick<BeltKit, 'dry' | 'wet'>, elevationM = 0): number {
  return relativeHumidityFromWetBulb(b.dry, b.wet, pressureAtElevation(elevationM));
}

/** Where the scenario is centred, and the demo site to use for bundled data. */
export function resolveCentre(s: SetupState): { centre: LatLon; demoSiteId?: string; name: string } | { error: string } {
  if (s.where === 'demo') {
    const site = DEMO_SITES.find((x) => x.id === s.demoSiteId);
    if (!site) return { error: 'Pick a demo site.' };
    return { centre: site.centre, demoSiteId: site.id, name: site.name };
  }
  if (s.where === 'gps') {
    if (!s.gps) return { error: 'No location yet — tap “Use my location”.' };
    return { centre: s.gps.position, name: 'My location' };
  }
  const p = parseLocationText(s.manualText);
  if (!p.ok) return { error: p.reason === 'empty' || p.reason === 'not-recognised' ? 'Paste a Google Maps link or enter coordinates such as -33.715, 150.285.' : p.message };
  return { centre: p.position, name: s.manualName.trim() || 'Your location' };
}

/** Validation messages for the current form (empty = OK to build). */
export function validateSetup(s: SetupState, now = Date.now()): string[] {
  const errs: string[] = [];
  const c = resolveCentre(s);
  if ('error' in c) errs.push(c.error);
  // The Desktop detail (0.9.0): a finer level this page cannot keep the pictures of is refused here, before anything is built.
  const detailRefused = chosenDetailRefusal(s.extentKm);
  if (detailRefused) errs.push(detailRefused);
  if (s.weather === 'replay' && !replayFitsPlace(s)) errs.push(NO_DAY_HERE);
  if (s.weather === 'past' && s.pastTime > now) errs.push('A past date must be before now.');
  if (s.weather === 'forecast' && (s.forecastTime < now - 3600_000 || s.forecastTime > now + 16 * 24 * 3600_000)) errs.push('Forecast start must be within the next 16 days.');
  if (s.weather === 'belt') {
    if (!Number.isFinite(beltRh(s.belt))) errs.push('Wet bulb must not read warmer than the dry bulb.');
    if (!(s.belt.windKmh >= 0)) errs.push('Enter the wind speed.');
  }
  if (s.weather === 'manual') {
    const m = s.manual;
    if (!(m.rh >= 1 && m.rh <= 100)) errs.push('Humidity must be 1–100 %.');
    if (!Number.isFinite(m.temperature)) errs.push('Enter the temperature.');
    if (!(m.windKmh >= 0)) errs.push('Enter the wind speed.');
  }
  return errs;
}

/** Start (unix ms) of a preset's canonical day and hour in the year of `now`, at longitude `lon` (null if unknown). */
export function presetStart(presetId: string, lon: number, now = Date.now()): number | null {
  if (!isPresetId(presetId)) return null;
  // Rounded to 10 min so the clock starts on a round local time (11:00 LMST at Katoomba is 11:59 AEDT → 12:00).
  return Math.round(SCENARIO_PRESETS[presetId].canonicalStart(lon, new Date(now).getUTCFullYear()) / 600_000) * 600_000;
}

/**
 * Convert the form to a scenario request (call {@link validateSetup} first). `settings` is a performance mode or the
 * user's settings: their display step (`timeStep`) becomes the engine's snapshotInterval and their solver step limit
 * (`solverStep`, 0 = automatic) its maxStepS; a bare mode leaves both at the engine defaults (60 s, automatic).
 */
export function buildRequest(s: SetupState, settings: PerformanceMode | ScenarioSettings = 'auto', now = Date.now()): ScenarioRequest {
  const perf: PerformanceMode = typeof settings === 'string' ? settings : settings.performance;
  const c = resolveCentre(s);
  if ('error' in c) throw new Error(c.error);
  const hours = s.durationH;
  let weather: WeatherMode;
  switch (s.weather) {
    case 'now':
      weather = { kind: 'now' };
      break;
    case 'past':
      weather = { kind: 'past', start: s.pastTime };
      break;
    case 'forecast':
      weather = { kind: 'forecast', start: s.forecastTime };
      break;
    case 'preset': {
      // Presets start on their canonical day and teaching hour (spec §11.3: e.g. 20 Dec 11:00 LMST for the NW-wind
      // day) in the current year, so the sun angle, curing and the rating chip match what the preset was designed for.
      const start = presetStart(s.presetId, c.centre.lon, now) ?? (s.presetStart || roundTo10(now));
      weather = { kind: 'preset', presetId: s.presetId, start };
      break;
    }
    case 'replay':
      weather = { kind: 'replay', replayId: s.replayId };
      break;
    case 'belt': {
      const b = s.belt;
      const rh = beltRh(b, approxElevation(s));
      weather = {
        kind: 'manual',
        series: manualSeries({
          location: c.centre,
          start: b.time || roundTo10(now),
          hours,
          temperature: b.dry,
          relativeHumidity: rh,
          windKmh: b.windKmh,
          windDir: b.windDir,
          droughtFactor: b.droughtFactor,
          kind: 'belt-kit',
        }),
      };
      break;
    }
    case 'manual': {
      const m = s.manual;
      const start = m.start || roundTo10(now);
      weather = {
        kind: 'manual',
        series: manualSeries({
          location: c.centre,
          start,
          hours,
          temperature: m.temperature,
          relativeHumidity: m.rh,
          windKmh: m.windKmh,
          windDir: m.windDir,
          droughtFactor: m.droughtFactor,
          change: m.change.enabled
            ? { time: start + m.change.afterHours * 3600_000, windKmh: m.change.windKmh, windDir: m.change.windDir, temperature: m.change.temperature, relativeHumidity: m.change.rh }
            : null,
        }),
      };
      break;
    }
  }
  const prof = performanceProfile(perf);
  // Belt kit: the builder converts the readings itself (psychrometer at the site's station pressure from the real
  // terrain, kit wind at ~2 m → 10 m open wind, spec §11.5); the manual series above supplies the drought inputs.
  const beltKit: BeltKitInput[] | undefined =
    s.weather === 'belt' ? [{ dryBulb: s.belt.dry, wetBulb: s.belt.wet, windKmh: s.belt.windKmh, windDir: s.belt.windDir, time: s.belt.time || roundTo10(now) }] : undefined;
  const req: ScenarioRequest = {
    name: c.name,
    centre: c.centre,
    extent: s.extentKm * 1000,
    weather,
    duration: hours * 3600,
    online: s.online,
    options: {
      fireCellSize: DETAIL_CELL[s.detail],
      maxEmbers: prof.maxEmbers,
      // 'Fast' = the fast tier (2-D wind, no 3-D atmosphere): the quick option the engine really has.
      tier: s.detail === 'fast' ? 'fast' : prof.tier,
      ...(typeof settings === 'string' ? {} : { snapshotInterval: settings.timeStep, maxStepS: settings.solverStep }),
    },
  };
  if (c.demoSiteId) req.demoSiteId = c.demoSiteId;
  if (beltKit) req.beltKit = beltKit;
  // Desktop detail (0.9.0): only while the desktop is the engine chosen; with none the request is exactly what 0.8.0 made.
  return applyDetail(req, chosenDetail());
}

/**
 * The cells the builder will really make for this choice (scenario/params.ts `builtFireCell`), for the detail picker.
 * `tier` is the performance profile's tier ('high' with the Quality setting also gives 20 m up to 6 km).
 */
export function detailHint(extentKm: number, detail: Detail, tier?: string): string {
  const extentM = extentKm * 1000;
  const t = detail === 'fast' ? 'fast' : tier;
  const built = builtFireCell(extentM, DETAIL_CELL[detail], t);
  const n = Math.round(extentM / built.cellM);
  const cells = n * n;
  const count = cells >= 1e5 ? `${Math.round(cells / 1000)}k` : cells.toLocaleString('en-AU');
  const why = built.coarsened ? ` (20 m needs an area of ${SCENARIO_PARAMS.highDetailMaxExtentM / 1000} km or less)` : detail === 'fast' ? ', simple 2-D wind' : '';
  return `${built.cellM} m cells · ${count} cells${why}`;
}

/**
 * The fire grid the builder will really make for an area, a detail option and the performance profile's tier (the same
 * rule buildRequest + scenario/build.ts resolveRequest apply): cell size, cells per side and in all, whether 20 m was asked
 * for but the area is too large, and whether the wind is the simple 2-D surface model ('Fast' = the fast tier).
 */
export function detailCell(extentKm: number, detail: Detail, tier?: string, desktop?: DesktopDetailLevel | null): { cellM: number; n: number; cells: number; coarsened: boolean; twoD: boolean; windAuto: boolean } {
  const extentM = extentKm * 1000;
  const t = detail === 'fast' ? 'fast' : tier;
  const built = builtFireCell(extentM, DETAIL_CELL[detail], t, desktop ?? undefined);
  const n = Math.round(extentM / built.cellM);
  // 'Auto' (the default performance setting) decides when the run starts: it times the 3-D air on this phone and keeps it
  // unless a whole run would take far too long (about 10 minutes of computing for 6 hours of fire), so 3-D is the usual outcome.
  return { cellM: built.cellM, n, cells: n * n, coarsened: built.coarsened, twoD: t === 'fast', windAuto: t === undefined || t === 'auto' };
}

/** The wind the Setup hint names for a detail choice: certain ('simple 2-D surface wind', '3-D wind') or, under Auto, both. */
export function windHint(c: Pick<ReturnType<typeof detailCell>, 'twoD' | 'windAuto'>): string {
  if (c.twoD) return 'simple 2-D surface wind';
  if (c.windAuto) return 'a 3-D wind, or a simple 2-D surface wind if this phone is far too slow for it (decided when the run starts)';
  return '3-D wind';
}

/** Chip labels of the detail picker for an area and tier: each names the cell size that option really builds ("Normal · 20 m"). */
export function detailChoices(extentKm: number, tier?: string, desktop?: DesktopDetailLevel | null): { value: Detail; label: string }[] {
  return (['fast', 'normal', 'detailed'] as const).map((value) => {
    const c = detailCell(extentKm, value, tier, desktop);
    return { value, label: `${DETAIL_OPTIONS[value].label} · ${c.cellM} m${c.twoD ? ' 2-D' : ''}` };
  });
}

/** Simulated durations offered as chips (h). A saved value that is not one of them (any whole hour 1-12) is offered too. */
export const DURATION_CHOICES_H: readonly number[] = [1, 2, 3, 6, 9, 12];

export function durationChoices(current: number): number[] {
  return [...new Set([...DURATION_CHOICES_H, current])].filter((h) => Number.isInteger(h) && h >= 1 && h <= 12).sort((a, b) => a - b);
}

// ───────────── planned data ("Data for this run") ─────────────

/** How a planned data set will be had: a provenance chip (origin-chip) or a neutral / warning badge. */
export type PlanBadge =
  | { kind: 'origin'; origin: 'live' | 'saved' | 'bundled' | 'synthetic' | 'user'; label: string }
  | { kind: 'badge'; tone: 'neutral' | 'watch'; label: string };

export interface PlanRow {
  id: string;
  role: DatasetRecord['role'];
  title: string;
  /** Provider without the parenthetical part ("NSW Spatial Services"). */
  provider: string;
  badge: PlanBadge;
  /** '≈ 1.8 MB' (estimate, uncompressed), '1.4 MB' (exact: bundled files and saved packs), '' when nothing is needed. */
  size: string;
  /** What stands in when the data set cannot be had (offline, not covered), in the planner's words. */
  note?: string;
}

/** Plain provider name: the part before a parenthesis ("NSW Spatial Services (Department of Customer Service)" -> "NSW Spatial Services"). */
export const shortProvider = (name: string): string => name.replace(/\s*\(.*$/, '').trim() || name;

/** A substitute planned because there is no signal (the planner's reason says so), not because the data do not exist here. */
const offlineSubstitute = (r: DatasetRecord): boolean => isSubstitute(r) && r.origin !== 'bundled' && /offline/i.test(r.fallbackReason ?? '');

/** One row of the Setup's data preview from a planned record (scenario/estimate.ts). */
export function planRow(r: DatasetRecord, online: boolean): PlanRow {
  const p = r.plan;
  const exact = !!p && p.lowBytes === p.highBytes;
  const net = p?.networkBytes ?? 0;
  const bytes = net > 0 ? net : r.sizes.transferredBytes;
  const size = bytes > 0 ? `${exact && net === 0 ? '' : '≈ '}${formatBytes(bytes)}` : '';
  let badge: PlanBadge;
  if (!online && offlineSubstitute(r)) badge = { kind: 'badge', tone: 'watch', label: 'Not available offline' };
  else if (r.status === 'unavailable') badge = { kind: 'badge', tone: 'neutral', label: 'Not available here' };
  else if (r.status === 'fallback') badge = { kind: 'origin', origin: 'synthetic', label: 'Estimated instead' };
  else
    switch (r.origin) {
      case 'bundled':
        badge = { kind: 'origin', origin: 'bundled', label: 'Bundled' };
        break;
      case 'cache':
      case 'area-pack':
        badge = { kind: 'origin', origin: 'saved', label: 'Saved on device' };
        break;
      case 'live':
        badge = { kind: 'origin', origin: 'live', label: 'Live' };
        break;
      case 'user':
        badge = { kind: 'origin', origin: 'user', label: 'Entered by you' };
        break;
      case 'preset':
      case 'synthetic':
        badge = { kind: 'origin', origin: 'synthetic', label: r.origin === 'preset' ? 'Designed' : 'Made up' };
        break;
      default:
        badge = { kind: 'badge', tone: 'neutral', label: r.origin === 'derived' ? 'Worked out' : 'Not needed' };
    }
  const row: PlanRow = { id: r.id, role: r.role, title: r.title, provider: shortProvider(r.provider.name), badge, size };
  const note = isSubstitute(r) ? r.fallbackReason : undefined;
  if (note) row.note = note;
  return row;
}

/** Provenance badge, provider and measured size of a BUILT record (ScenarioData.datasets), for the Building screen's final list. */
export function builtRow(r: DatasetRecord): { provider: string; badge: PlanBadge; size: string } {
  const z = r.sizes;
  const size = z.transferredBytes > 0 ? `${(z.networkUnmeasuredBytes ?? 0) > 0 ? 'up to ' : ''}${formatBytes(z.transferredBytes)}` : '';
  let badge: PlanBadge;
  if (r.status === 'unavailable' || r.status === 'skipped') badge = { kind: 'badge', tone: 'neutral', label: r.status === 'skipped' ? 'Not used' : 'Not available' };
  else if (r.status === 'fallback') badge = { kind: 'origin', origin: 'synthetic', label: 'Estimated instead' };
  else
    switch (r.origin) {
      case 'live':
        badge = { kind: 'origin', origin: 'live', label: 'Live' };
        break;
      case 'cache':
      case 'area-pack':
        badge = { kind: 'origin', origin: 'saved', label: 'Saved on device' };
        break;
      case 'bundled':
        badge = { kind: 'origin', origin: 'bundled', label: 'Bundled' };
        break;
      case 'user':
        badge = { kind: 'origin', origin: 'user', label: 'Entered by you' };
        break;
      case 'preset':
      case 'synthetic':
        badge = { kind: 'origin', origin: 'synthetic', label: r.origin === 'preset' ? 'Designed' : 'Made up' };
        break;
      default:
        badge = { kind: 'badge', tone: 'neutral', label: r.origin === 'derived' ? 'Worked out' : 'Not obtained' };
    }
  return { provider: shortProvider(r.provider.name), badge, size };
}

/**
 * Totals line and offline warnings of a plan. Download sizes are the uncompressed answers (an upper bound: services
 * compress). With "Use the network" off, the line says whether the run has all its data or uses estimates for some.
 * The five places layers (one query / one file) are named together.
 */
export function planSummary(records: readonly DatasetRecord[], online: boolean): { download: string; offline: string; offlineOk: boolean; warnings: string[] } {
  let net = 0;
  let onDevice = 0;
  const needSignal: string[] = [];
  const substitutes: string[] = [];
  const name = (r: DatasetRecord): string => (r.role === 'context' ? 'roads, homes and place names' : r.title);
  const addOnce = (xs: string[], x: string): void => void (xs.includes(x) || xs.push(x));
  for (const r of records) {
    const p = r.plan;
    if (!p) continue;
    net += p.networkBytes;
    if (p.networkBytes === 0) onDevice += r.sizes.transferredBytes;
    if (!p.offlineOk && !(!online && offlineSubstitute(r))) addOnce(needSignal, name(r));
    if (!online && offlineSubstitute(r)) addOnce(substitutes, name(r));
  }
  const offlineOk = needSignal.length === 0 && substitutes.length === 0;
  const download = net > 0 ? `≈ ${formatBytes(net)} to download` : 'Nothing to download';
  const warnings: string[] = [];
  if (!online && substitutes.length) warnings.push(`Offline: no data for ${listWords(substitutes)}; the app uses estimates instead. Save the area while you have a signal to use the real data.`);
  if (online && needSignal.length) warnings.push(`Needs a signal for ${listWords(needSignal)}. Save the area for offline use first if you will have no coverage.`);
  const offline = online ? `Works offline: ${offlineOk ? 'yes' : 'no'}` : substitutes.length ? 'Offline, with estimates' : 'Works offline: yes';
  return { download: onDevice > 0 && net > 0 ? `${download} · ${formatBytes(onDevice)} on the phone` : download, offline, offlineOk, warnings };
}

function listWords(xs: readonly string[]): string {
  const lower = xs.map((x) => x.charAt(0).toLowerCase() + x.slice(1));
  return lower.length <= 1 ? (lower[0] ?? '') : `${lower.slice(0, -1).join(', ')} and ${lower[lower.length - 1]}`;
}
