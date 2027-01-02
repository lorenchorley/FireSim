/**
 * K2 [local trees and shrubs]: which of the 20 species (species/) stands for a plant of today's placement. The place of the map gives
 * the list of species, from the facts of studies/plants; the group, the damp ground, the height above sea level and the height of the
 * plant choose from it. Where no species fits, today's model stands (country.ts). Which species it is, is decoration: the fire is
 * computed from the fuel type. Pure.
 */
import { VegGroup } from '../../../../../src/render/vegetationPlacement';
import type { LatLon } from '../../../../../src/core/types';
import { SPECIES_FACTS, type SpeciesFacts } from './species/speciesFacts';

/** The named places of dotnet/Fs.Scenario/Data/DemoSites.cs, with the names that the facts use. */
export const AREAS: readonly (LatLon & { name: string })[] = [
  { name: 'Katoomba', lat: -33.715, lon: 150.285 },
  { name: 'Blackheath', lat: -33.62, lon: 150.33 },
  { name: 'Mount Tomah', lat: -33.53, lon: 150.425 },
  { name: 'Kanangra Walls', lat: -33.99, lon: 150.12 },
  { name: 'Thredbo Valley', lat: -36.5, lon: 148.3 },
  { name: 'Gospers Mountain', lat: -32.98, lon: 150.6 },
  { name: 'Pigeon House Mountain', lat: -35.35, lon: 150.27 },
  { name: 'Barrington Tops', lat: -32.06, lon: 151.47 },
  { name: 'Warrumbungle Range', lat: -31.28, lon: 149.02 },
];
/** A map farther than this from every named place has today's plants: no source says what grows there (km). */
export const REGION_KM = 40;

/** The nearest named place, or null when none is near. */
export function areaOf(at: LatLon | null | undefined): string | null {
  if (!at) return null;
  let best: string | null = null;
  let least = REGION_KM;
  for (const a of AREAS) {
    const km = Math.hypot((a.lat - at.lat) * 111.2, (a.lon - at.lon) * 111.2 * Math.cos((at.lat * Math.PI) / 180));
    if (km < least) [best, least] = [a.name, km];
  }
  return best;
}

interface Stand {
  group: VegGroup;
  share: number;
  /** Stands among other trees and never makes the forest alone. */
  among?: boolean;
}
interface Rule {
  stands: readonly Stand[];
  /** Ground of a gully or a wet forest (true), any other ground (false). Not named: both. */
  damp?: boolean;
  /** Height above sea level (m). */
  from?: number;
  to?: number;
  /** Named places where the height above sea level does not count. */
  anyHeight?: string;
}
const at = (group: VegGroup, share: number, among = false): Stand => ({ group, share, among });
const { Stringybark, Ribbonbark, SmoothGum, TallWetGum, Rainforest, SnowGum, Heath, Understorey } = VegGroup;

/** From "where" and the heights of species.json; the shares are decoration, after the small forests of studies/plants/places.ts. */
const RULES: Record<string, Rule> = {
  T1: { stands: [at(Ribbonbark, 3), at(TallWetGum, 1.5)], from: 600, to: 1200 },
  T2: { stands: [at(Ribbonbark, 3)] },
  T3: { stands: [at(Ribbonbark, 2), at(Stringybark, 1)], damp: false },
  T4: { stands: [at(SmoothGum, 3)] },
  T5: { stands: [at(SmoothGum, 2)], to: 900 },
  T6: { stands: [at(Stringybark, 2)], damp: false, to: 800 },
  T7: { stands: [at(Stringybark, 3)] },
  T8: { stands: [at(Ribbonbark, 2), at(TallWetGum, 2)], damp: true },
  T9: { stands: [at(TallWetGum, 4)], to: 500 },
  T10: { stands: [at(SnowGum, 1)] },
  T11: { stands: [at(Rainforest, 1)] },
  T12: { stands: [at(Stringybark, 2), at(Ribbonbark, 1, true), at(SmoothGum, 1, true)], damp: false },
  T13: { stands: [at(Stringybark, 3)], damp: false, to: 500, anyHeight: 'Warrumbungle Range' },
  T14: { stands: [at(Stringybark, 0.4, true), at(Ribbonbark, 0.4, true), at(SmoothGum, 0.4, true), at(Understorey, 0.6)], damp: false },
  T15: { stands: [at(Understorey, 0.8), at(Heath, 0.4)], damp: false },
  T16: { stands: [at(Understorey, 3)], damp: true },
  T17: { stands: [at(Understorey, 2), at(Heath, 1)], damp: false },
  T18: { stands: [at(Understorey, 1)], damp: false },
  T19: { stands: [at(Heath, 1.5)] },
  T20: { stands: [at(Heath, 1.5), at(Understorey, 0.4)] },
}; // prettier-ignore
/** Share of today's model: among low plants always, among trees where no species makes the forest. */
const TODAY_LOW = 1;
const TODAY_TREES = 1.5;
/** A plant may be this much lower than the usual height of its species: a young one. */
const YOUNG = 0.4;

export interface PlantSpot {
  group: VegGroup;
  damp: boolean;
  /** Height of the ground above sea level and of the plant (m). */
  ground: number;
  high: number;
}

/** What may stand in a named place, in the order of the facts. */
export const speciesIn = (area: string | null): SpeciesFacts[] => (area === null ? [] : SPECIES_FACTS.filter((s) => s.areas.includes(area)));

/** The species for one plant, or null: today's model. `chance` from 0 to 1 is the plant's own number, so it keeps its species. */
export function speciesAt(area: string | null, list: readonly SpeciesFacts[], spot: PlantSpot, chance: number): string | null {
  const fit: [string, number][] = [];
  let sum = 0;
  let alone = spot.group !== Heath && spot.group !== Understorey;
  for (const s of list) {
    const r = RULES[s.id]!;
    const stand = r.stands.find((x) => x.group === spot.group);
    if (!stand || (r.damp !== undefined && r.damp !== spot.damp) || spot.high > s.most || spot.high < YOUNG * s.least) continue;
    if (r.anyHeight !== area && (spot.ground < (r.from ?? -Infinity) || spot.ground > (r.to ?? Infinity))) continue;
    fit.push([s.id, stand.share]);
    sum += stand.share;
  }
  if (fit.length === 0) return null;
  alone &&= fit.some(([id]) => !RULES[id]!.stands.find((x) => x.group === spot.group)!.among);
  let left = chance * (sum + (alone ? 0 : spot.group === Heath || spot.group === Understorey ? TODAY_LOW : TODAY_TREES));
  for (const [id, share] of fit) if ((left -= share) < 0) return id;
  return null;
}
