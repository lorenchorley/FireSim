/**
 * J17 [the wind change]: where the simulated wind has turned, and how much dust it lifts there. Pure: no drawing, nothing is written
 * to the snapshot. What is simulated and what is decoration is in LOOKS.md.
 *
 * In the simulation a change has no line that moves over the map: the weather of the run turns within about an hour, at every
 * place and every height together. So there is no line here either. A place gets dust from the moment that its own wind has turned.
 */
import { weatherAtMs } from '../../../../../src/explain/forecast';
import { FIRE_WIND_QUANTUM } from '../../../../../src/core/fireWind';
import { FuelType, type FuelMap, type SimSnapshot, type WeatherSeries } from '../../../../../src/core/types';

/** The wind now is compared with the wind this long ago (s): a change is "new" for about that time. */
export const LOOK_BACK_S = 3600;
/** Turn of the whole wind (degrees) from which on it counts as a change, and with which the dust is complete. */
export const TURN = [15, 45] as const;
/** The same for the wind at one place, seen from the wind before the change. */
const TURN_HERE = [20, 50] as const;
/** Gusts (m/s) that lift no dust yet, and that lift all of it. */
const GUST = [11, 17] as const;
/** Moisture of the dead fuel (%) up to which the ground is dry, and from which on it holds its dust. */
const DAMP = [12, 20] as const;
/** So long after the fire has come (s) its ash is loose. */
const ASH_AFTER_S = 600;
/** Dust drifts so far with the wind and thins out on the way (m, in steps). */
const DRIFT_M = 360;
const DRIFT_STEPS = 6;

/** Ground that gives dust, 0 to 1, when nothing has burnt there. Trees over it hold it back (canopyCover). */
const LOOSE: Partial<Record<FuelType, number>> = {
  [FuelType.NonFuel]: 0.6, [FuelType.Grassland]: 0.7, [FuelType.GrassyWoodland]: 0.5, [FuelType.AlpineHeathGrass]: 0.4, [FuelType.Heath]: 0.25,
  [FuelType.DryForestGrassy]: 0.25, [FuelType.DryForestShrubby]: 0.15, [FuelType.SnowGumWoodland]: 0.2, [FuelType.PinePlantation]: 0.15,
}; // prettier-ignore

export interface Wind {
  /** Speed (m/s), and the direction it comes from (degrees). */
  readonly speed: number;
  readonly from: number;
}

/** From one direction to another, -180 to 180 degrees; positive with the clock. */
export const turnOf = (a: number, b: number): number => ((((b - a) % 360) + 540) % 360) - 180;
const smoothstep = ([a, b]: readonly [number, number], x: number): number => {
  const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
  return t * t * (3 - 2 * t);
};

/** The wind of the run at earlier times: as it was shown, else as the weather of the scenario says. */
export class WindBefore {
  private seen: { t: number; wind: Wind }[] = [];
  private of: unknown = null;

  /** `series` starts at `start` (unix ms) when the run is at 0 s. */
  constructor(private readonly weather: () => { series: WeatherSeries; start: number } | null = () => null) {}

  note(snap: SimSnapshot): void {
    const w = snap.stats?.weather;
    const now = this.weather()?.series ?? null;
    if (now !== this.of) this.seen = [];
    this.of = now;
    if (!w) return;
    const wind = { speed: w.windSpeed10, from: w.windDir10 };
    const i = this.seen.findIndex((s) => s.t >= snap.time);
    const old = i >= 0 && this.seen[i]!.t === snap.time ? this.seen[i]!.wind : null;
    if (old && old.speed === wind.speed && old.from === wind.from) return;
    // Another wind at a time that was already shown: the run was changed, and what was seen after it is no longer true.
    if (old) this.seen.length = i;
    this.seen.splice(i < 0 || old ? this.seen.length : i, 0, { t: snap.time, wind });
  }

  /** Null: nothing is known about that time. */
  at(t: number): Wind | null {
    const after = this.seen.findIndex((s) => s.t >= t);
    const b = this.seen[after];
    const a = b && b.t === t ? b : this.seen[after - 1];
    if (a && b && b.t - a.t <= 900) {
      const p = b.t === a.t ? 0 : (t - a.t) / (b.t - a.t);
      return { speed: a.wind.speed + (b.wind.speed - a.wind.speed) * p, from: (a.wind.from + turnOf(a.wind.from, b.wind.from) * p + 360) % 360 };
    }
    const w = this.weather();
    const h = w && weatherAtMs(w.series, w.start + t * 1000);
    return h ? { speed: h.windSpeed10, from: h.windDir10 } : null;
  }
}

export interface DustField {
  readonly nx: number;
  readonly ny: number;
  /** West edge, south edge, width, height (m). */
  readonly place: [number, number, number, number];
  /** Two numbers for each cell from the south-west: dust 0 to 1, and room for the dust of the snapshot before. */
  readonly data: Float32Array;
  readonly most: number;
}

/** Null: the wind has not turned, or there is no simulated wind at the ground. */
export function dustOf(snap: SimSnapshot, fuel: FuelMap | null, before: Wind | null): DustField | null {
  const w = snap.stats?.weather;
  if (!w || !before || !fuel) return null;
  const turned = turnOf(before.from, w.windDir10);
  const change = smoothstep(TURN, Math.abs(turned));
  if (change <= 0 || (w.precipitation ?? 0) > 0) return null;
  const air = snap.atmosphere;
  const felt = snap.fireWind;
  const g = felt?.grid ?? air?.grid;
  const u = felt?.u ?? air?.surfaceU;
  const v = felt?.v ?? air?.surfaceV;
  if (!g || !u || !v || u.length !== g.nx * g.ny) return null;
  const unit = felt ? FIRE_WIND_QUANTUM : 1;
  const gusts = Math.max(1, (w.windGust10 ?? w.windSpeed10) / Math.max(0.1, w.windSpeed10));
  const { nx, ny, cellSize: h } = g;
  const sign = Math.sign(turned);
  const lifted = new Float32Array(nx * ny);
  for (let c = 0; c < nx * ny; c++) {
    const a = u[c]! * unit;
    const b = v[c]! * unit;
    const here = smoothstep(TURN_HERE, sign * turnOf(before.from, (Math.atan2(-a, -b) * 180) / Math.PI));
    if (here <= 0) continue;
    lifted[c] = change * here * smoothstep(GUST, Math.hypot(a, b) * gusts) * loose(snap, fuel, g.x0 + (c % nx) * h, g.y0 + ((c / nx) | 0) * h);
  }
  // Each place gets what was lifted up the wind of it. The wind there must have turned as well: `lifted` is 0 elsewhere.
  const data = new Float32Array(nx * ny * 2);
  const step = DRIFT_M / DRIFT_STEPS / h;
  let most = 0;
  for (let c = 0; c < nx * ny; c++) {
    const a = u[c]! * unit;
    const b = v[c]! * unit;
    const speed = Math.hypot(a, b);
    if (speed < 0.1 || sign * turnOf(before.from, (Math.atan2(-a, -b) * 180) / Math.PI) <= TURN_HERE[0]) continue;
    let sum = 0;
    let all = 0;
    for (let k = 0; k <= DRIFT_STEPS; k++) {
      const i = Math.round((c % nx) - (a / speed) * step * k);
      const j = Math.round(((c / nx) | 0) - (b / speed) * step * k);
      const part = 1 - k / (DRIFT_STEPS + 1);
      all += part;
      if (i >= 0 && j >= 0 && i < nx && j < ny) sum += part * lifted[j * nx + i]!;
    }
    data[c * 2] = sum / all;
    most = Math.max(most, sum / all);
  }
  return most > 0.01 ? { nx, ny, place: [g.x0 - h / 2, g.y0 - h / 2, nx * h, ny * h], data, most } : null;
}

/** How loose the ground is at a place: ash where the fire has passed, else what grows there. */
function loose(snap: SimSnapshot, fuel: FuelMap, x: number, y: number): number {
  const g = snap.fire.grid;
  const i = Math.min(g.nx - 1, Math.max(0, Math.round((x - g.x0) / g.cellSize)));
  const j = Math.min(g.ny - 1, Math.max(0, Math.round((y - g.y0) / g.cellSize)));
  const k = j * g.nx + i;
  if (snap.time - snap.fire.arrivalTime[k]! >= ASH_AFTER_S) return 1;
  const dry = 1 - smoothstep(DAMP, snap.moisture[k] ?? 0);
  return (LOOSE[fuel.type[k] as FuelType] ?? 0) * (1 - 0.7 * Math.min(1, fuel.canopyCover[k] ?? 0)) * dry;
}
