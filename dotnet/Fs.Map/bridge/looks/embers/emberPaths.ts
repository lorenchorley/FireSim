/**
 * The short way that each simulated ember is drawn along, for the ember shader (emberGlsl.ts). A snapshot gives the place and the
 * temperature of every ember in the air, not which one it was in the snapshot before. So, as today (src/render/emberLayer.ts),
 * each one flies a few seconds with the simulated wind through its simulated place, fades, and starts again; after a new snapshot
 * it takes its new place when it starts again. The processor works once for each snapshot, the graphics card moves the embers.
 * Pure: no drawing, no write to the snapshot.
 */
import type { EmberParticles } from '../../../../../src/core/types';
import { hash01 } from '../../../../../src/render/fields';

/** The wind at a place: x, y, height above sea level, height above the ground -> out (east, north, up) in m/s. */
export type Wind = (x: number, y: number, z: number, above: number, out: Float32Array) => void;

/** Numbers for each ember: place and temperature (4), speed (3), change of speed (3); the same ten of the snapshot before; life, offset. */
export const STRIDE = 22;
const OLD = 10;
/** The wind is read at the simulated place and where the ember is this much later (s of the simulation). */
export const AHEAD_S = 24;
/** Today's fall of an ember through the air (m/s), and the height under which it falls more slowly (m). */
const FALL = 5;
const SLOW_UNDER = 30;
/** Drawn seconds of one flight: between these two. */
const LIFE_MIN = 2.2;
const LIFE_MAX = 3.6;

/** The clock at which the flight that is drawn at `clock` began. The shader uses the same rule. */
export function flightStart(clock: number, life: number, offset: number): number {
  return Math.floor((clock + offset) / life) * life - offset;
}

export class EmberPaths {
  data: Float32Array<ArrayBuffer> = new Float32Array(0);
  /** Embers to draw; those that the newest snapshot no longer has are at temperature 0 and end with their flight. */
  count = 0;
  /** Embers of the newest snapshot. */
  simulated = 0;
  /** Flights that begin from this clock on use the newest snapshot. */
  switchAt = 0;

  /** `fall`: fall through the air (m/s). `liftFor`: a lift of its own is used up after this time (s of the simulation); 0: it stays. */
  constructor(private readonly fall = FALL, private readonly liftFor = 0) {} // prettier-ignore

  /** `reset`: the embers of the snapshot before are dropped at once (a jump in time). `lift`: speed upwards of each one that the wind does not have (m/s). */
  set(p: EmberParticles, wind: Wind | null, heightAt: (x: number, y: number) => number, clock: number, reset: boolean, lift?: Float32Array): void {
    const n = Math.min(p.count, Math.floor(p.data.length / 4));
    const old = reset ? 0 : this.count;
    const all = Math.max(n, old);
    if (this.data.length < all * STRIDE) {
      const more = new Float32Array(Math.ceil(all * 1.25) * STRIDE);
      more.set(this.data.subarray(0, this.count * STRIDE));
      this.data = more;
    }
    const d = this.data;
    const w = new Float32Array(3);
    let last = 0;
    for (let e = 0; e < all; e++) {
      const o = e * STRIDE;
      d[o + 20] = LIFE_MIN + (LIFE_MAX - LIFE_MIN) * hash01(e, 7);
      d[o + 21] = LIFE_MAX * hash01(e, 11);
      // The flight that is drawn now goes on: it becomes the old one.
      if (e < old && flightStart(clock, d[o + 20]!, d[o + 21]!) >= this.switchAt) d.copyWithin(o + OLD, o, o + OLD);
      if (e < n) {
        const x = p.data[e * 4]!;
        const y = p.data[e * 4 + 1]!;
        const z = p.data[e * 4 + 2]!;
        const ground = heightAt(x, y);
        velocity(wind, x, y, z, z - ground, this.fall, w);
        const [u, v, up] = [w[0]!, w[1]!, w[2]!];
        const x2 = x + u * AHEAD_S;
        const y2 = y + v * AHEAD_S;
        const g2 = heightAt(x2, y2);
        const z2 = Math.max(g2 + 1, z + up * AHEAD_S);
        velocity(wind, x2, y2, z2, z2 - g2, this.fall, w);
        const own = lift?.[e] ?? 0;
        d.set([x, y, z, p.data[e * 4 + 3]!, u, v, up + own, (w[0]! - u) / AHEAD_S, (w[1]! - v) / AHEAD_S, (w[2]! - up) / AHEAD_S - (this.liftFor > 0 ? own / this.liftFor : 0)], o);
      } else d[o + 3] = 0;
      if (e >= old) d.copyWithin(o + OLD, o, o + OLD);
      if (d[o + 3]! > 0 || d[o + OLD + 3]! > 0) last = e + 1;
    }
    this.count = last;
    this.simulated = n;
    this.switchAt = clock;
  }
}

function velocity(wind: Wind | null, x: number, y: number, z: number, above: number, fall: number, out: Float32Array): void {
  const a = Math.max(1, above);
  if (wind) wind(x, y, z, a, out);
  else out.fill(0);
  out[2] = out[2]! - fall * Math.min(1, a / SLOW_UNDER);
}
