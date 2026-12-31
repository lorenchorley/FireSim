/**
 * Light of a clear sky: what the air scatters towards the eye, and what is left of the sun, for one height of the sun and one amount
 * of haze. Single scattering with the approximation for all further scattering of Hillaire 2020 ("A Scalable and Production Ready Sky
 * and Atmosphere Rendering Technique"). Lengths in km. The light of the sun above the air counts as 1. Pure: no drawing.
 */
export type Rgb = [number, number, number];

const GROUND = 6360;
const TOP = 6420;
/** Scattering of air at sea level (1/km) in red, green, blue; it halves every 5.5 km. */
const AIR: Rgb = [5.802e-3, 13.558e-3, 33.1e-3];
const AIR_HEIGHT = 8;
/** Haze: how much stronger in blue than in red, its height, and the part of the light that it does not swallow. */
const HAZE_TINT: Rgb = [0.78, 1, 1.3];
const HAZE_HEIGHT = 1.2;
const HAZE_WHITE = 0.93;
/** Ozone swallows green and red: it keeps the dusk blue. */
const OZONE: Rgb = [0.65e-3, 1.881e-3, 0.085e-3];
/** Ground colour under the air (light that comes back up). */
const GROUND_WHITE = 0.12;
/** The eye stands this high (km above sea level): the plateau. */
const EYE = 0.9;

/** Columns: angle from the sun, seen from above, 0 to 180 degrees. Rows: height over the horizon, close together near it. */
export const SKY_W = 24;
export const SKY_H = 48;
const HEIGHTS = 24;
const ANGLES = 64;

export const luminance = (c: Readonly<Rgb>): number => 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
export const airPhase = (mu: number): number => 0.0596831 * (1 + mu * mu);
/** Haze throws light mostly forward (Cornette and Shanks, g = 0.76). The shader has the same formula. */
export const hazePhase = (mu: number): number => (0.1193662 * (1 - 0.5776) * (1 + mu * mu)) / (2.5776 * Math.pow(1.5776 - 1.52 * mu, 1.5));

export interface SkyTable {
  /** Four numbers for each place, two halves side by side: left the light that takes the phase of air, right the light that takes the phase of haze. */
  data: Float32Array<ArrayBuffer>;
  /** What is left of the sun at the eye. */
  sun: Rgb;
  /** Light of the whole sky on level ground. */
  sky: Rgb;
  /** Mean light of the sky just over the horizon. */
  horizon: Rgb;
}

/** The air with one amount of haze (its optical depth in green, seen straight up). */
export class AirLight {
  private readonly through = new Float32Array(HEIGHTS * ANGLES * 3);
  private readonly again = new Float32Array(HEIGHTS * ANGLES * 3);
  private readonly haze: Rgb;

  constructor(readonly hazeDepth: number) {
    this.haze = HAZE_TINT.map((t) => (t * hazeDepth) / HAZE_HEIGHT) as Rgb;
    this.fillThrough();
    this.fillAgain();
  }

  /** Part of the light that crosses the air from height h (km) to space, at the sine `mu` over the level. */
  sunAt(h: number, mu: number, out: Rgb = [0, 0, 0]): Rgb {
    return this.read(this.through, h, mu, out);
  }

  /** Loss per km at the height of the eye. */
  nearGround(): Rgb {
    return this.loss(EYE, [0, 0, 0]);
  }

  private static lowest(h: number): number {
    const q = GROUND / (GROUND + h);
    return -Math.sqrt(Math.max(0, 1 - q * q));
  }

  private read(table: Float32Array, h: number, mu: number, out: Rgb): Rgb {
    const low = AirLight.lowest(h);
    // The sun is half a degree wide: it goes down over that way, not at once.
    const seen = table === this.again ? 1 : Math.min(1, Math.max(0, (mu - low + 0.0047) / 0.0094));
    if (seen <= 0) return (out[0] = out[1] = out[2] = 0), out;
    const x = (table === this.again ? (mu + 1) / 2 : Math.sqrt(Math.max(0, (mu - low) / (1 - low)))) * (ANGLES - 1);
    const y = Math.sqrt(Math.min(1, h / (TOP - GROUND))) * (HEIGHTS - 1);
    const i = Math.min(ANGLES - 2, Math.max(0, x | 0));
    const j = Math.min(HEIGHTS - 2, y | 0);
    const u = Math.min(1, x - i);
    const v = y - j;
    const a = (j * ANGLES + i) * 3;
    const b = a + ANGLES * 3;
    for (let c = 0; c < 3; c++) out[c] = seen * ((table[a + c]! * (1 - u) + table[a + 3 + c]! * u) * (1 - v) + (table[b + c]! * (1 - u) + table[b + 3 + c]! * u) * v);
    return out;
  }

  /** Loss per km at height h, in the three colours. */
  private loss(h: number, out: Rgb): Rgb {
    const a = Math.exp(-h / AIR_HEIGHT);
    const m = Math.exp(-h / HAZE_HEIGHT);
    const o = Math.max(0, 1 - Math.abs(h - 25) / 15);
    for (let c = 0; c < 3; c++) out[c] = AIR[c]! * a + this.haze[c]! * m + OZONE[c]! * o;
    return out;
  }

  private fillThrough(): void {
    const e: Rgb = [0, 0, 0];
    for (let j = 0; j < HEIGHTS; j++) {
      const h = (j / (HEIGHTS - 1)) ** 2 * (TOP - GROUND);
      const low = AirLight.lowest(h);
      for (let i = 0; i < ANGLES; i++) {
        const mu = low + (1 - low) * (i / (ANGLES - 1)) ** 2;
        const sum: Rgb = [0, 0, 0];
        walk(h, mu, 32, (height, ds) => {
          this.loss(height, e);
          for (let c = 0; c < 3; c++) sum[c]! += e[c]! * ds;
        });
        for (let c = 0; c < 3; c++) this.through[(j * ANGLES + i) * 3 + c] = Math.exp(-sum[c]!);
      }
    }
  }

  /** Light that was scattered twice or more, for each height and each height of the sun. */
  private fillAgain(): void {
    const e: Rgb = [0, 0, 0];
    const s: Rgb = [0, 0, 0];
    const RINGS = 8;
    for (let j = 0; j < HEIGHTS; j += 1) {
      const h = Math.min((j / (HEIGHTS - 1)) ** 2 * (TOP - GROUND), TOP - GROUND - 0.01);
      for (let i = 0; i < ANGLES; i += 3) {
        const sunMu = (i / (ANGLES - 1)) * 2 - 1;
        const second: Rgb = [0, 0, 0];
        const back: Rgb = [0, 0, 0];
        for (let r = 0; r < RINGS; r++) {
          const mu = ((r + 0.5) / RINGS) * 2 - 1;
          const T: Rgb = [1, 1, 1];
          const hit = walk(h, mu, 10, (height, ds, radius, up) => {
            this.loss(height, e);
            // The mean over all sides: the sun stands as high over the level there as over the mean way.
            const muThere = Math.min(1, Math.max(-1, (sunMu * ((GROUND + h) + up * mu)) / radius));
            this.read(this.through, height, muThere, s);
            const a = Math.exp(-height / AIR_HEIGHT);
            const m = Math.exp(-height / HAZE_HEIGHT);
            for (let c = 0; c < 3; c++) {
              const scatter = AIR[c]! * a + this.haze[c]! * m * HAZE_WHITE;
              const step = Math.exp(-e[c]! * ds);
              const gain = (T[c]! * (1 - step)) / Math.max(e[c]!, 1e-9);
              second[c]! += (gain * scatter * s[c]!) / (4 * Math.PI) / RINGS;
              back[c]! += (gain * scatter) / RINGS;
              T[c]! *= step;
            }
          });
          if (hit) {
            this.read(this.through, 0, sunMu, s);
            for (let c = 0; c < 3; c++) second[c]! += (T[c]! * s[c]! * Math.max(sunMu, 0) * GROUND_WHITE) / Math.PI / RINGS;
          }
        }
        for (let c = 0; c < 3; c++) this.again[(j * ANGLES + i) * 3 + c] = second[c]! / (1 - Math.min(back[c]!, 0.95));
      }
      for (let i = 0; i < ANGLES; i++) {
        const q = i % 3;
        if (q === 0) continue;
        const a = (j * ANGLES + i - q) * 3;
        const b = (j * ANGLES + Math.min(ANGLES - 1, i - q + 3)) * 3;
        for (let c = 0; c < 3; c++) this.again[(j * ANGLES + i) * 3 + c] = this.again[a + c]! * (1 - q / 3) + this.again[b + c]! * (q / 3);
      }
    }
  }

  /** The sky when the sun stands `elevation` degrees over the horizon (below 0: under it). */
  table(elevation: number): SkyTable {
    const el = (elevation * Math.PI) / 180;
    const sunUp = Math.sin(el);
    const sunFlat = Math.cos(el);
    const data = new Float32Array(SKY_W * 2 * SKY_H * 4);
    const sky: Rgb = [0, 0, 0];
    const horizon: Rgb = [0, 0, 0];
    const e: Rgb = [0, 0, 0];
    const s: Rgb = [0, 0, 0];
    const again: Rgb = [0, 0, 0];
    let whole = 0;
    for (let j = 0; j < SKY_H; j++) {
      const viewEl = (j / (SKY_H - 1)) ** 2 * (Math.PI / 2);
      const up = Math.max(Math.sin(viewEl), 0.002);
      const flat = Math.cos(viewEl);
      const wide = flat * up * Math.max((2 * j) / (SKY_H - 1) ** 2, 0.0002);
      for (let i = 0; i < SKY_W; i++) {
        const side = Math.cos((i / (SKY_W - 1)) * Math.PI);
        const mu = up * sunUp + flat * sunFlat * side;
        const air: Rgb = [0, 0, 0];
        const haze: Rgb = [0, 0, 0];
        const T: Rgb = [1, 1, 1];
        const own = 1 / airPhase(mu);
        walk(EYE, up, 24, (height, ds, radius, way) => {
          this.loss(height, e);
          const muThere = ((GROUND + EYE) * sunUp + way * mu) / radius;
          this.read(this.through, height, muThere, s);
          this.read(this.again, height, Math.max(-1, Math.min(1, muThere)), again);
          const a = Math.exp(-height / AIR_HEIGHT);
          const m = Math.exp(-height / HAZE_HEIGHT);
          for (let c = 0; c < 3; c++) {
            const step = Math.exp(-e[c]! * ds);
            const gain = (T[c]! * (1 - step)) / Math.max(e[c]!, 1e-9);
            const byAir = AIR[c]! * a;
            const byHaze = this.haze[c]! * m * HAZE_WHITE;
            air[c]! += gain * (byAir * s[c]! + (byAir + byHaze) * again[c]! * own);
            haze[c]! += gain * byHaze * s[c]!;
            T[c]! *= step;
          }
        });
        const o = (j * SKY_W * 2 + i) * 4;
        const w = wide * (i === 0 || i === SKY_W - 1 ? 0.5 : 1);
        whole += w;
        for (let c = 0; c < 3; c++) {
          data[o + c] = air[c]!;
          data[o + SKY_W * 4 + c] = haze[c]!;
          const light = air[c]! * airPhase(mu) + haze[c]! * hazePhase(mu);
          sky[c]! += light * w;
          if (j === 6) horizon[c]! += light / SKY_W;
        }
      }
    }
    for (let c = 0; c < 3; c++) sky[c]! *= Math.PI / whole;
    return { data, sun: this.sunAt(EYE, sunUp), sky, horizon };
  }
}

/** Walks from height h (km) at the sine `mu` to the ground or to the top of the air: short steps first. True when it hits the ground. */
function walk(h: number, mu: number, steps: number, at: (height: number, ds: number, radius: number, way: number) => void): boolean {
  const r = GROUND + h;
  const b = r * mu;
  const down = b * b - (r * r - GROUND * GROUND);
  const hit = mu < 0 && down >= 0;
  const len = Math.max(0, hit ? -b - Math.sqrt(down) : -b + Math.sqrt(Math.max(0, b * b - (r * r - TOP * TOP))));
  let t0 = 0;
  for (let i = 0; i < steps; i++) {
    const t1 = len * ((i + 1) / steps) ** 2;
    const t = (t0 + t1) / 2;
    const radius = Math.sqrt(r * r + t * t + 2 * b * t);
    at(Math.max(0, radius - GROUND), t1 - t0, radius, t);
    t0 = t1;
  }
  return hit;
}
