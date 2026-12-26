/**
 * From the air to what the screen shows: how much the eye opens at each height of the sun, and the light on ground, trees and smoke
 * in the units of src/render. By day it meets today's brightness, at night it goes over into today's night light. Pure.
 */
import { AirLight, luminance, type Rgb, type SkyTable } from './airLight';

export interface Daylight {
  table: SkyTable;
  /** The sky of the table is shown as 1 - exp(-light * gain). */
  gain: number;
  /** Colour times strength, as uSunColour * uSunI and uSkyAmb * uAmbI in src/render. */
  sun: Rgb;
  sky: Rgb;
  /** Light that comes back up from the ground, as uGroundAmb * uAmbI in src/render. */
  ground: Rgb;
  /** Wooded country far away, as the screen would show it without haze (linear). */
  far: Rgb;
  /** The sky just over the horizon as the screen shows it (linear). */
  horizon: Rgb;
}

/** Optical depth of the haze from the humidity of the simulated weather: dry air is clear, damp air is milky. */
export function hazeOf(humidity: number | undefined): number {
  const h = Math.min(100, Math.max(0, humidity ?? 40)) / 100;
  return Math.round((0.05 + 0.27 * h ** 3) * 50) / 50;
}

/** With the sun at 60 degrees in clear air the picture is as bright as today's. */
const NOON = 60;
const NOON_GAIN = 15;
const NOON_SUN = 1.36;
const NOON_SKY = 0.27;
/** Steps of the sun (degrees) near the horizon, where the sky changes fast, and higher up. */
export const SUN_STEP = 0.2;
export const SUN_STEP_HIGH = 1;
/** The eye never opens further than this: then it is night. */
const WIDEST = 110;

export class DaylightMaker {
  private air: AirLight | null = null;
  /** Loss of light per km along the ground, in the three colours, for the haze of the last call. */
  haze: Rgb = [0, 0, 0];
  private noon: { sky: number; sun: number } | null = null;

  at(elevation: number, haze: number): Daylight {
    if (this.air?.hazeDepth !== haze) this.air = new AirLight(haze);
    this.haze = this.air.nearGround();
    if (!this.noon) {
      const t = new AirLight(0.06).table(NOON);
      this.noon = { sky: luminance(t.sky), sun: luminance(t.sun) };
    }
    const table = this.air.table(elevation);
    const open = Math.min(WIDEST, Math.pow(this.noon.sky / Math.max(luminance(table.sky), 1e-9), 0.82));
    const gain = NOON_GAIN * open;
    // Sunlight: the eye opens less for it, so that a low sun is weaker than a high one but still draws light and shade.
    const strength = (NOON_SUN / this.noon.sun) * Math.min(open, 2.4) ** 0.75;
    const part = (NOON_SKY / this.noon.sky) * open;
    const sun = table.sun.map((v) => v * strength) as Rgb;
    const sky = table.sky.map((v) => v * part) as Rgb;
    const up = Math.max(0, Math.sin((elevation * Math.PI) / 180));
    const onGround = (part: Rgb): Rgb => part.map((a, c) => a * (sky[c]! + sun[c]! * up)) as Rgb;
    const ground = onGround([0.040, 0.034, 0.024]);
    const far = onGround([0.056, 0.054, 0.028]);
    return { table, gain, sun, sky, ground, far, horizon: table.horizon.map((v) => 1 - Math.exp(-v * gain)) as Rgb };
  }
}

/** Clouds of the simulated weather (cover in per cent) take sunlight and give grey light: today's rule (src/render/sky.ts). */
export function underClouds(d: Daylight, cover: number | undefined): Daylight {
  const c = Math.min(100, Math.max(0, cover ?? 0)) / 100;
  if (c === 0) return d;
  const grey = (v: Rgb): Rgb => {
    const l = luminance(v) * (1 + 0.35 * c);
    return v.map((x, i) => x + (l * [0.96, 1, 1.05][i]! - x) * c * 0.85) as Rgb;
  };
  return { ...d, sun: d.sun.map((v) => v * (1 - 0.75 * c ** 1.5)) as Rgb, sky: grey(d.sky), horizon: grey(d.horizon) };
}
