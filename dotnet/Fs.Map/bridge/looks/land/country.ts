/**
 * J11 [four kinds of country] and J15 [green creeks]: which country a cell of the map is, how damp it is, and which plant model stands
 * for a plant there. The country comes from the fuel map, the damp from the fuel map and from the moisture of the dead leaves that the
 * fire itself is computed with. Which plant stands for which country is decoration. Pure.
 */
import { FuelFlag, FuelType, type FuelMap } from '../../../../../src/core/types';
import { VegGroup, VEG_GROUP_COUNT } from '../../../../../src/render/vegetationPlacement';
import { modelIndex, MODELS } from './plantModels';

export const Country = { Dry: 0, Wet: 1, Heath: 2, Grass: 3, Other: 4 } as const;
export type Country = (typeof Country)[keyof typeof Country];

const COUNTRY: Record<FuelType, Country> = {
  [FuelType.NonFuel]: Country.Other, [FuelType.Water]: Country.Other, [FuelType.Urban]: Country.Other, [FuelType.PinePlantation]: Country.Other,
  [FuelType.Grassland]: Country.Grass, [FuelType.GrassyWoodland]: Country.Dry, [FuelType.DryForestShrubby]: Country.Dry, [FuelType.DryForestGrassy]: Country.Dry,
  [FuelType.WetForest]: Country.Wet, [FuelType.Rainforest]: Country.Wet, [FuelType.Heath]: Country.Heath, [FuelType.AlpineHeathGrass]: Country.Heath, [FuelType.SnowGumWoodland]: Country.Dry,
}; // prettier-ignore
export const countryOf = (type: number): Country => COUNTRY[type as FuelType] ?? Country.Other;

/** Moisture of dead leaves and twigs (% of dry weight) at which a place begins to look damp, and is as green as it gets. */
export const DAMP_FROM = 10;
export const DAMP_FULL = 24;
/** From this damp on the plants of a creek stand there (J15). */
export const DAMP_PLANTS = 0.3;

/**
 * How damp a cell looks, 0 to 1. Wet forest and wet gullies are marked in the fuel map: their plants stand there on every day, but
 * half as green when the dead leaves are dry, as the simulation has them. Any other place is damp by its moisture alone.
 */
export function dampOf(fuel: FuelMap, k: number, moisture: ArrayLike<number> | null): number {
  const type = fuel.type[k]! as FuelType;
  if (countryOf(type) === Country.Other) return 0;
  const kind = type === FuelType.Rainforest ? 1 : type === FuelType.WetForest || (fuel.flags?.[k] ?? 0) & FuelFlag.WetGullyMinority ? 0.75 : 0;
  const wet = Math.min(1, Math.max(0, ((moisture?.[k] ?? 0) - DAMP_FROM) / (DAMP_FULL - DAMP_FROM)));
  return Math.max(kind * (0.5 + 0.5 * wet), wet);
}

/** The damp of every cell, kept until the simulated moisture has changed enough to be seen. */
export class DampMap {
  cells: Float32Array = new Float32Array(0);
  /** Counts the changes. */
  serial = 0;
  private fuel: FuelMap | null = null;
  private moisture: ArrayLike<number> | null = null;

  update(fuel: FuelMap, moisture: ArrayLike<number> | null): void {
    if (fuel === this.fuel && moisture === this.moisture) return;
    this.moisture = moisture;
    const n = fuel.grid.nx * fuel.grid.ny;
    const next = new Float32Array(n);
    let most = fuel === this.fuel ? 0 : 1;
    for (let k = 0; k < n; k++) {
      next[k] = dampOf(fuel, k, moisture && moisture.length === n ? moisture : null);
      if (most < 1) most = Math.max(most, Math.abs(next[k]! - this.cells[k]!));
    }
    if (most < 0.08) return;
    this.fuel = fuel;
    this.cells = next;
    this.serial++;
  }
}

/** Number of the cell of the map under a place, or -1 beside the map. */
export function cellAt(fuel: FuelMap, x: number, y: number): number {
  const g = fuel.grid;
  const i = Math.floor((x - g.x0) / g.cellSize + 0.5);
  const j = Math.floor((y - g.y0) / g.cellSize + 0.5);
  return i < 0 || j < 0 || i >= g.nx || j >= g.ny ? -1 : j * g.nx + i;
}

/** Models that stand for a group, each with its share. Where a country or "damp" is not named, the usual ones stand. */
type Shares = readonly (readonly [model: string, share: number])[];
interface Stand {
  usual: Shares;
  in?: Partial<Record<Country, Shares>>;
  /** J15, from this damp on, in every country. */
  damp?: Shares;
}

/**
 * The one place that says which plant stands for which group. A group that is not named keeps its own model (the first ten of
 * plantModels.ts have the order of the groups). A model that is chosen later goes in here, for a group or for one country of it.
 */
export const STANDS: Partial<Record<VegGroup, Stand>> = {
  [VegGroup.Understorey]: {
    usual: [['understorey', 1]],
    in: { [Country.Dry]: [['dryShrub', 0.65], ['understorey', 0.35]], [Country.Wet]: [['treeFern', 0.55], ['understorey', 0.45]], [Country.Heath]: [['twigShrub', 0.6], ['understorey', 0.4]] },
    damp: [['treeFern', 0.7], ['understorey', 0.3]],
  },
  [VegGroup.Heath]: { usual: [['heath', 0.55], ['twigShrub', 0.45]] },
  [VegGroup.Grass]: { usual: [['tussock', 1]] },
}; // prettier-ignore

/** For each group, each country and "damp": where the shares end, and the number of the model. */
const TABLE: { to: number; model: number }[][][] = Array.from({ length: VEG_GROUP_COUNT }, (_, g) => {
  const stand = STANDS[g as VegGroup] ?? { usual: [[MODELS[g]!.id, 1]] as Shares };
  return [Country.Dry, Country.Wet, Country.Heath, Country.Grass, Country.Other, -1].map((c) => {
    const shares = (c === -1 ? stand.damp : stand.in?.[c as Country]) ?? (c === -1 ? [] : stand.usual);
    const all = shares.reduce((n, [, s]) => n + s, 0);
    let to = 0;
    return shares.map(([id, s]) => ({ to: (to += s / all), model: modelIndex(id) }));
  });
});

/** The model for one plant. `chance` from 0 to 1 is the plant's own number, so it keeps its model. */
export function modelOf(group: VegGroup, country: Country, damp: number, chance: number): number {
  const wet = damp >= DAMP_PLANTS ? TABLE[group]![5]! : [];
  const row = wet.length > 0 ? wet : TABLE[group]![country]!;
  return (row.find((r) => chance < r.to) ?? row[row.length - 1]!).model;
}

/** Colour of leaves (sRGB, 0 to 255) at a damp place: deeper and greener, straw goes green. Changes `out` from `at` on. */
export function greener(out: Uint8Array, at: number, damp: number): void {
  const w = 0.85 * damp;
  const light = 0.6 + 0.4 * ((out[at]! + out[at + 1]! + out[at + 2]!) / 330);
  [58, 92, 40].forEach((c, k) => (out[at + k] = Math.round(out[at + k]! * (1 - w) + Math.min(255, c * light) * w)));
}
