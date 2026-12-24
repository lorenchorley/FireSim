/**
 * Thousands of weightless particles carried by the simulated wind. Pure: no Three.js, no DOM; the layer draws the buffers.
 *
 * WHAT IS SIMULATED: the wind that carries a particle, east, north and up (airField.ts).
 * WHAT IS ONLY DRAWING: the particles themselves. They have no weight, are not smoke and are not embers. Where they start
 * is chosen so that the picture is easy to read (more near the ground and in the smoke): their number says nothing about
 * the amount of air. Their life is a few seconds of the watcher's time.
 *
 * HOW THEY MOVE. Each step follows the wind at the particle's own place and time (midpoint rule: the wind half a step
 * further decides). Between two snapshots the wind itself is interpolated, see airField.ts. Two clocks are kept apart:
 *  - the shown time moves: the particles use that same time, so one second of the fire is one second of the air. When the
 *    fire clock runs faster than MAX_RATE they are held to MAX_RATE and follow the wind of the moment shown (`slower`);
 *  - the shown time stands still: the air is held as it is and the particles flow through it at PAUSED_RATE.
 */
import { AIR_VALUES, type AirPair } from './airField';

export type HeightBand = 'all' | 'ground' | 'smoke' | 'ridges';
export const HEIGHT_BANDS: readonly HeightBand[] = ['all', 'ground', 'smoke', 'ridges'];

/** Top of the band "at the ground": metres above the model's ground. */
export const GROUND_TOP_M = 100;
/** Thickness of the layer above the highest ground that the band "above the ridges" is filled in. */
export const RIDGES_DEPTH_M = 1500;
/** A cell is in the smoke column when it holds at least this share of the largest smoke value; a particle leaves it at half of that. */
export const SMOKE_SHARE = 0.03;
/** Seconds of simulated air for each second of the watcher: at most, and while the shown time stands still. */
export const MAX_RATE = 60;
export const PAUSED_RATE = 30;
/** Points of one trail, and the simulated seconds it covers. */
export const TRAIL_POINTS = 8;
export const TRAIL_S = 21;
/** The longest single step of the movement (simulated s): 2 s is 40 m in a wind of 20 m/s, less than half a cell of the air. */
const MAX_STEP_S = 2;
/** A jump of the shown time longer than this is a new picture, not a movement (simulated s). */
const JUMP_S = 900;
/** Particles start this far above the ground at least, and are drawn at least this far above the drawn ground (m). */
const CLEAR_M = 3;

const NO_SMOKE: ReturnType<AirPair['smokyCells']> = { peak: 0, cells: new Int32Array(0), upTo: new Float64Array(0) };

/** Small repeatable random generator, so that two runs of a test draw the same particles. */
class Draw {
  constructor(private s: number) {}
  next(): number {
    this.s = (Math.imul(this.s, 1664525) + 1013904223) >>> 0;
    return this.s / 4294967296;
  }
}

export interface ParticleStats {
  count: number;
  band: HeightBand;
  /** Simulated seconds for each second of the watcher in the last step. */
  rate: number;
  /** The fire clock runs faster than the particles. */
  slower: boolean;
}

export class AirParticles {
  /** Trail points, newest row `head`: [x, height above sea level, -y, upward speed], TRAIL_POINTS rows of `capacity` points. */
  readonly trail: Float32Array;
  /** For each particle: strength 0 to 1, and how many trail points behind the newest are its own. */
  readonly now: Float32Array;
  head = 0;
  count = 0;
  band: HeightBand = 'all';
  readonly stats: ParticleStats = { count: 0, band: 'all', rate: 0, slower: false };

  private readonly x: Float64Array;
  private readonly y: Float64Array;
  private readonly z: Float64Array;
  private readonly age: Float32Array;
  private readonly life: Float32Array;
  /** 1: at the edge of the air; it stands still and fades. */
  private readonly still: Uint8Array;
  private readonly k1 = new Float64Array(AIR_VALUES);
  private readonly k2 = new Float64Array(AIR_VALUES);
  private readonly rng: Draw;
  private air: AirPair | null = null;
  private smoke = NO_SMOKE;
  private ridge = 0;
  private drawnGround: (x: number, y: number) => number = () => -Infinity;
  private shown = NaN;
  private sinceRecord = 0;

  constructor(readonly capacity: number, seed = 20251224) {
    this.trail = new Float32Array(capacity * TRAIL_POINTS * 4);
    this.now = new Float32Array(capacity * 2);
    this.x = new Float64Array(capacity);
    this.y = new Float64Array(capacity);
    this.z = new Float64Array(capacity);
    this.age = new Float32Array(capacity);
    this.life = new Float32Array(capacity);
    this.still = new Uint8Array(capacity);
    this.rng = new Draw(seed);
  }

  /** The ground that is drawn (m above sea level) and its highest point. */
  setGround(heightAt: (x: number, y: number) => number, highest: number): void {
    this.drawnGround = heightAt;
    this.ridge = highest;
  }

  /** New air. The particles keep their places. */
  setAir(air: AirPair | null): void {
    this.air = air;
    this.smoke = air && air.hasSmoke ? air.smokyCells(SMOKE_SHARE) : NO_SMOKE;
  }

  /** The bands this air can fill: no smoke column without calculated smoke. */
  available(band: HeightBand): boolean {
    if (!this.air) return false;
    return band !== 'smoke' || this.smoke.cells.length > 0;
  }

  setBand(band: HeightBand, count: number): void {
    this.band = band;
    this.count = Math.max(0, Math.min(this.capacity, Math.floor(count)));
    this.scatter();
  }

  /** New places for all, at different ages, so that they do not fade together. */
  scatter(): void {
    this.sinceRecord = 0;
    for (let i = 0; i < this.count; i++) {
      this.seed(i);
      this.age[i] = this.rng.next() * this.life[i]!;
    }
  }

  position(i: number): [number, number, number] {
    return [this.x[i]!, this.y[i]!, this.z[i]!];
  }

  /** Put particle i at a place (tests). */
  place(i: number, x: number, y: number, z: number): void {
    this.put(i, x, y, z);
    this.life[i] = 1e9;
  }

  private put(i: number, x: number, y: number, z: number): void {
    this.x[i] = x;
    this.y[i] = y;
    this.z[i] = z;
    this.age[i] = 0;
    this.still[i] = 0;
    this.now[i * 2] = 0;
    this.now[i * 2 + 1] = -1; // no trail point written yet: the rows still hold the way of the particle before it
  }

  private seed(i: number): void {
    const a = this.air;
    const r = this.rng;
    this.life[i] = 4 + 4 * r.next();
    if (!a) return this.put(i, 0, 0, 0);
    let band = this.band;
    if (band === 'all') {
      const p = r.next();
      band = p < 0.5 ? 'ground' : p < 0.75 && this.smoke.cells.length > 0 ? 'smoke' : 'ridges';
    }
    if (band === 'smoke' && this.smoke.cells.length > 0) {
      // Twice the smoke, twice the starts: the column itself fills, not the thin haze around it.
      const at01 = r.next();
      let pick = 0;
      for (let hi = this.smoke.upTo.length - 1; pick < hi; ) {
        const mid = (pick + hi) >> 1;
        if (this.smoke.upTo[mid]! < at01) pick = mid + 1;
        else hi = mid;
      }
      const c = this.smoke.cells[pick * 2]!;
      const l = this.smoke.cells[pick * 2 + 1]!;
      const x = Math.min(a.xMax, Math.max(a.xMin, a.xMin + ((c % a.nx) + r.next() - 0.5) * a.cell));
      const y = Math.min(a.yMax, Math.max(a.yMin, a.yMin + (((c / a.nx) | 0) + r.next() - 0.5) * a.cell));
      const at = a.levelHeight(c, l);
      const below = l > 0 ? (at + a.levelHeight(c, l - 1)) / 2 : at;
      const above = l < a.nz - 1 ? (at + a.levelHeight(c, l + 1)) / 2 : at;
      return this.put(i, x, y, Math.max(a.groundAt(x, y) + CLEAR_M, below + r.next() * (above - below)));
    }
    const x = a.xMin + r.next() * (a.xMax - a.xMin);
    const y = a.yMin + r.next() * (a.yMax - a.yMin);
    const ground = a.groundAt(x, y);
    if (band === 'ground') return this.put(i, x, y, ground + CLEAR_M + r.next() * (GROUND_TOP_M - CLEAR_M));
    // Above the ridges; for "all" the whole height from the ground up, thinner towards the top.
    const low = this.band === 'all' ? ground + GROUND_TOP_M : Math.max(ground + CLEAR_M, this.ridge);
    const high = Math.min(a.top, this.ridge + RIDGES_DEPTH_M);
    const up = r.next();
    this.put(i, x, y, low + (this.band === 'all' ? up * up : up) * Math.max(0, high - low));
  }

  private inBand(z: number, smoke: number, agl: number): boolean {
    switch (this.band) {
      case 'all':
        return true;
      case 'ground':
        return agl <= GROUND_TOP_M;
      case 'smoke':
        return smoke >= 0.5 * SMOKE_SHARE * this.smoke.peak;
      case 'ridges':
        return z >= this.ridge;
    }
  }

  /** One simulated step of `dt` seconds that ends at time `t`; `frozen` holds the air at `t`. */
  private move(i: number, dt: number, t: number, frozen: boolean): void {
    const a = this.air!;
    const k1 = this.k1;
    const k2 = this.k2;
    const x = this.x[i]!;
    const y = this.y[i]!;
    const z = this.z[i]!;
    a.at(x, y, z, frozen ? t : t - dt, k1);
    a.at(x + k1[0]! * dt * 0.5, y + k1[1]! * dt * 0.5, z + k1[2]! * dt * 0.5, frozen ? t : t - dt * 0.5, k2);
    const nx = x + k2[0]! * dt;
    const ny = y + k2[1]! * dt;
    const nz = z + k2[2]! * dt;
    if (nx < a.xMin || nx > a.xMax || ny < a.yMin || ny > a.yMax || nz > a.top || nz < a.groundAt(nx, ny)) {
      this.still[i] = 1;
      return;
    }
    this.x[i] = nx;
    this.y[i] = ny;
    this.z[i] = nz;
  }

  private write(i: number, w: number): void {
    const k = (this.head * this.capacity + i) * 4;
    const x = this.x[i]!;
    const y = this.y[i]!;
    this.trail[k] = x;
    // The model's ground is smoother than the drawn one: a particle under a drawn spur is lifted onto it (drawing only).
    this.trail[k + 1] = Math.max(this.z[i]!, this.drawnGround(x, y) + CLEAR_M);
    this.trail[k + 2] = -y;
    this.trail[k + 3] = w;
  }

  /** Move everything by `wall` seconds of the watcher, to the shown time `shown` (simulated s). */
  step(wall: number, shown: number): void {
    const a = this.air;
    this.stats.count = a ? this.count : 0;
    this.stats.band = this.band;
    if (!a || this.count === 0 || !(wall >= 0)) return;
    const passed = shown - this.shown;
    this.shown = shown;
    if (Number.isNaN(passed) || passed < 0 || passed > JUMP_S) this.scatter();
    const moving = passed > 0 && passed <= JUMP_S;
    const cap = MAX_RATE * wall;
    this.stats.slower = moving && passed > cap * 1.05;
    const dt = moving ? Math.min(passed, cap) : PAUSED_RATE * wall;
    this.stats.rate = wall > 0 ? dt / wall : 0;
    this.run(dt, shown, !moving || this.stats.slower, wall);
  }

  /** The still picture for people who asked their computer for less movement: whole trails through the air held at `shown`. */
  trace(shown: number): void {
    if (!this.air) return;
    this.shown = shown;
    this.scatter();
    for (let p = 0; p < TRAIL_POINTS; p++) this.run(TRAIL_S / (TRAIL_POINTS - 1), shown, true, 0);
    for (let i = 0; i < this.count; i++) {
      this.air.at(this.x[i]!, this.y[i]!, this.z[i]!, shown, this.k1);
      this.now[i * 2] = this.inBand(this.z[i]!, this.k1[3]!, this.k1[4]!) ? 1 : 0;
    }
    this.stats.count = this.count;
    this.stats.band = this.band;
    this.stats.rate = 0;
    this.stats.slower = false;
  }

  private run(dt: number, t: number, frozen: boolean, wall: number): void {
    const steps = Math.max(1, Math.ceil(dt / MAX_STEP_S));
    const h = dt / steps;
    this.sinceRecord += dt;
    const record = this.sinceRecord >= TRAIL_S / (TRAIL_POINTS - 1) - 1e-9;
    if (record) {
      this.sinceRecord = 0;
      this.head = (this.head + 1) % TRAIL_POINTS;
    }
    const k = this.k1;
    for (let i = 0; i < this.count; i++) {
      if (!this.still[i]) for (let s = 1; s <= steps && !this.still[i]; s++) this.move(i, h, t - (steps - s) * h, frozen);
      this.air!.at(this.x[i]!, this.y[i]!, this.z[i]!, t, k);
      const age = (this.age[i] = this.age[i]! + wall);
      // Out of the band or of the air: it fades in half a second, then starts again somewhere else.
      if (this.still[i] || !this.inBand(this.z[i]!, k[3]!, k[4]!)) this.life[i] = Math.min(this.life[i]!, age + 0.5);
      if (age > this.life[i]!) {
        this.seed(i);
        this.now[i * 2 + 1] = 0;
        this.air!.at(this.x[i]!, this.y[i]!, this.z[i]!, t, k);
      } else {
        this.now[i * 2] = Math.min(1, this.age[i]! / 0.6) * Math.min(1, (this.life[i]! - this.age[i]!) / 0.5);
        const own = this.now[i * 2 + 1]!;
        if (record || own < 0) this.now[i * 2 + 1] = Math.min(TRAIL_POINTS - 1, own + 1);
      }
      this.write(i, k[2]!);
    }
  }
}
