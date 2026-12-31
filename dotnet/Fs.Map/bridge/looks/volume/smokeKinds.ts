/**
 * What the smoke is made of (H6 [smoke that shows the fuel]), as one number for each place of the air: 0 black, 0.5 grey, 1 white.
 * It starts where it burns now: black over the hottest flames, grey from grass, white from damp fuel. From each place with smoke
 * the way is followed back along the simulated wind to the fires that it came from. The simulation moves only one kind of
 * smoke, so the amount is simulated and the colour is worked out here. Pure: nothing is written to fire, fuel or air.
 */
import { FuelType, type AtmosphereView, type FireField, type FuelMap } from '../../../../../src/core/types';
import { airLayout } from '../../../../../src/core/airView';
import { heatOf } from './flameField';

const clamp = (v: number, lo: number, hi: number): number => (v < lo ? lo : v > hi ? hi : v);
const step = (a: number, b: number, v: number): number => {
  const t = clamp((v - a) / (b - a), 0, 1);
  return t * t * (3 - 2 * t);
};

/** A place that burnt longer ago than this gives no more colour (s), and half of it after about a third of the time. */
const SMOKES_FOR_S = 900;
/** Fuel moisture (% of the dry weight, as SimSnapshot.moisture) between dry and damp: white smoke is mostly water that condenses. Assumed. */
const DRY = 9;
const DAMP = 20;
/** Smoke that has cooled is mixed with air and looks paler. */
export const AGED = 0.6;

/** The colour of the smoke of one burning cell. */
export function toneOf(type: number, intensity: number, moisture: number): number {
  const grass = type === FuelType.Grassland || type === FuelType.GrassyWoodland || type === FuelType.AlpineHeathGrass;
  const hot = step(0.55, 1, heatOf(intensity));
  const damp = step(DRY, DAMP, moisture) * (1 - hot);
  const dry = (grass ? 0.55 : 0.42) * (1 - hot) + (grass ? 0.25 : 0.04) * hot;
  return dry + (1 - dry) * damp;
}

export interface SmokeSources {
  /** For each column of the air: how much burns there now, and that times the colour. */
  weight: Float32Array;
  tone: Float32Array;
  /** The mean colour of all of it. */
  mean: number;
}

export function smokeSources(fire: FireField, fuel: FuelMap | null, moisture: Float32Array | undefined, atm: AtmosphereView, now: number): SmokeSources | null {
  const g = fire.grid;
  const a = atm.grid;
  const weight = new Float32Array(a.nx * a.ny);
  const tone = new Float32Array(a.nx * a.ny);
  let all = 0;
  let sum = 0;
  for (let k = 0; k < g.nx * g.ny; k++) {
    const age = now - fire.arrivalTime[k]!;
    if (!(age >= 0 && age < SMOKES_FOR_S)) continue;
    const i = Math.round((g.x0 + (k % g.nx) * g.cellSize - a.x0) / a.cellSize);
    const j = Math.round((g.y0 + ((k / g.nx) | 0) * g.cellSize - a.y0) / a.cellSize);
    if (i < 0 || j < 0 || i >= a.nx || j >= a.ny) continue;
    const w = fire.intensity[k]! * Math.exp((-3 * age) / SMOKES_FOR_S);
    const t = toneOf(fuel?.type[k] ?? FuelType.DryForestShrubby, fire.intensity[k]!, moisture?.[k] ?? 0);
    weight[j * a.nx + i] = weight[j * a.nx + i]! + w;
    tone[j * a.nx + i] = tone[j * a.nx + i]! + w * t;
    all += w;
    sum += w * t;
  }
  return all > 0 ? { weight, tone, mean: sum / all } : null;
}

/** Steps along the way back, each half a cell long: enough for a plume over the whole area. */
const STEPS = 48;

/** The colour of the smoke at each cell of the air with more smoke than `trace`; elsewhere the mean colour. */
export function smokeTones(atm: AtmosphereView, from: SmokeSources, trace: number): Float32Array {
  const { nx, ny, cellSize: h } = atm.grid;
  const plane = nx * ny;
  const flat = airLayout(atm) === 'flat';
  const out = new Float32Array(plane * atm.nz).fill(from.mean);
  for (let l0 = 0; l0 < atm.nz; l0++) {
    for (let c0 = 0; c0 < plane; c0++) {
      const start = l0 * plane + c0;
      if (atm.smoke[start]! <= trace) continue;
      let x = c0 % nx;
      let y = (c0 / nx) | 0;
      let l = l0;
      let z = atm.levels[l0]!;
      let w = 0;
      let t = 0;
      for (let s = 0; s < STEPS; s++) {
        const c = Math.round(y) * nx + Math.round(x);
        const above = Math.max(0, flat ? z - atm.terrainHeight[c]! : z);
        // The nearer to the ground the way passes over a fire, the more of the smoke is from there.
        const f = from.weight[c]! > 0 ? Math.exp(-above / 150) : 0;
        w += from.weight[c]! * f;
        t += from.tone[c]! * f;
        const o = l * plane + c;
        const u = atm.u[o]!;
        const v = atm.v[o]!;
        const speed = Math.max(Math.hypot(u, v), Math.abs(atm.w[o]!), 0.5);
        const dt = (0.5 * h) / speed;
        x -= (u * dt) / h;
        y -= (v * dt) / h;
        z = Math.max(atm.levels[0]!, z - atm.w[o]! * dt);
        if (x < -0.49 || y < -0.49 || x > nx - 0.51 || y > ny - 0.51) break;
        while (l > 0 && atm.levels[l - 1]! >= z) l--;
        while (l < atm.nz - 1 && atm.levels[l + 1]! <= z) l++;
      }
      if (w > 0) out[start] = t / w;
    }
  }
  return out;
}

/** Colour with cooling: `warm` 1 over the flames, 0 where the air has the temperature of its surroundings. */
export const agedTone = (tone: number, warm: number): number => (tone < AGED ? tone + (AGED - tone) * 0.8 * (1 - warm) : tone);
