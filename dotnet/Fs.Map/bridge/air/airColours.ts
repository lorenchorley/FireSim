/**
 * The colours of the air views and of the comparison of two runs. Pure. Fs.App/Analysis/AirColours.cs holds the same
 * values for the keys on the screen, and a C# test compares the two files. airColours.test.ts proves that they stay apart
 * for colour-blind people and from the key of the fire intensity.
 */
import { hexToRgb, srgbToLinear, type Rgb } from '../../../../src/render/palette';

/** Lines on the map: sinking, level and rising air. */
export const STREAK = { sinking: '#8f5bff', level: '#dfe7ee', rising: '#12d6b8' } as const;
/** Upward speed (m/s) at which the full colour is reached. */
export const STREAK_FULL_MS = { sinking: 2, rising: 3 } as const;

/** The section: strong sinking, sinking, level, rising, strong rising. */
export const SECTION = ['#5b2a9d', '#a98fd6', '#eef1f4', '#6fc4bb', '#00695f'] as const;

/** Two runs: run B much earlier, earlier, the same, later, much later. For wind: much stronger to much weaker in run B. */
export const DIFFERENCE = ['#12467f', '#6fa3d0', '#f3f3ef', '#b99a6b', '#5f3d10'] as const;
/** Ground burnt in both runs, on the map of the burnt ground. */
export const BOTH = '#6fa3d0';
/** Ground burnt in one run only is a pattern, never a colour of the scale: light with dark stripes (A), dark with light dots (B). */
export const ONLY = { light: '#ffffff', dark: '#2b3036' } as const;

/** Colour of a diverging list of five at position p from -1 (first) to 1 (last), sRGB 0 to 1. */
export function diverging(stops: readonly string[], p: number): Rgb {
  const at = (Math.max(-1, Math.min(1, p)) + 1) * 0.5 * (stops.length - 1);
  const i = Math.min(stops.length - 2, Math.floor(at));
  const a = hexToRgb(stops[i]!);
  const b = hexToRgb(stops[i + 1]!);
  const f = at - i;
  return [a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f, a[2] + (b[2] - a[2]) * f];
}

export function linear(hex: string): Rgb {
  const c = hexToRgb(hex);
  return [srgbToLinear(c[0]), srgbToLinear(c[1]), srgbToLinear(c[2])];
}
