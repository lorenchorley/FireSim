import { describe, expect, it } from 'vitest';
import { FuelType, type FuelMap } from '../../../../../src/core/types';
import { fingerprint, lineFire, smokyAir } from '../testRun';
import { smokeSources, smokeTones, toneOf } from './smokeKinds';

/** A fire of 24 x 24 cells of 20 m from x 100 to 380 m; the west half of its fuel is one type, the east half another. */
function twoFuels() {
  const fire = lineFire({ ros: 5 });
  fire.grid.y0 = 200;
  const n = fire.grid.nx;
  const fuel = { type: Uint8Array.from({ length: n * n }, (_, k) => (k % n < 7 ? FuelType.Grassland : FuelType.DryForestShrubby)) } as unknown as FuelMap;
  const moisture = new Float32Array(n * n).fill(5);
  return { fire, fuel, moisture };
}

describe('smokeKinds', () => {
  /** What:  the hottest flames in forest make the darkest smoke.
   *  Why:   black smoke is the sign of a very hot fire: another colour would teach the wrong thing.
   *  ELI18: Very hot fire makes black smoke. A weak fire makes paler smoke. */
  it('toneOf gives darker smoke when the fire is hotter', () => {
    // Arrange
    const of = (intensity: number): number => toneOf(FuelType.DryForestShrubby, intensity, 5);
    // Act
    const [weak, hot] = [of(500), of(60_000)];
    // Assert
    expect([hot! < 0.1, weak! > 0.35]).toEqual([true, true]);
  });

  /** What:  damp fuel makes white smoke.
   *  Why:   white smoke tells that the fuel is damp: it could be drawn grey for every fuel.
   *  ELI18: Damp leaves give off water. The smoke is white. */
  it('toneOf gives white smoke when the fuel is damp and the fire weak', () => {
    // Arrange
    const moisture = 25;
    // Act
    const tone = toneOf(FuelType.WetForest, 300, moisture);
    // Assert
    expect(tone).toBeGreaterThan(0.95);
  });

  /** What:  the smoke has the colour of the fire that it came from, found by going back along the wind.
   *  Why:   smoke far down the wind could get the colour of a fire on another side.
   *  ELI18: The wind blows from the west. The smoke comes from the fire in the west. It has the colour of that fire. */
  it('smokeTones gives the colour of the fire up the wind when the wind blows from it', () => {
    // Arrange: grass burns in the west, forest does not burn (its intensity is 0).
    const { fire, fuel, moisture } = twoFuels();
    for (let k = 0; k < fire.intensity.length; k++) if (fuel.type[k] !== FuelType.Grassland) fire.intensity[k] = 0;
    const air = smokyAir();
    air.u.fill(5);
    const from = smokeSources(fire, fuel, moisture, air, 3600)!;
    // Act
    const tones = smokeTones(air, { ...from, mean: 0 }, 0);
    // Assert: a place in the smoke block, east of the fire.
    expect(tones[1 * 120 + 4 * 12 + 6]).toBeCloseTo(toneOf(FuelType.Grassland, 4000, 5), 2);
  });

  /** What:  working out the colour writes nothing (rule 1).
   *  Why:   the picture could change the fire, its fuel or the air.
   *  ELI18: The drawing reads the fire, the fuel and the air. It must not write to them. */
  it('smokeTones leaves fire, fuel and air as they were when it reads them (rule 1)', () => {
    // Arrange
    const all = { ...twoFuels(), air: smokyAir() };
    const before = fingerprint(all);
    // Act
    smokeTones(all.air, smokeSources(all.fire, all.fuel, all.moisture, all.air, 3600)!, 0);
    // Assert
    expect(fingerprint(all)).toBe(before);
  });
});
