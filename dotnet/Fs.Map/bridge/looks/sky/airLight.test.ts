import { describe, expect, it } from 'vitest';
import { AirLight, airPhase, hazePhase, SKY_H, SKY_W, type Rgb, type SkyTable } from './airLight';
import { DaylightMaker, hazeOf, SUN_STEP, underClouds } from './daylight';

const clear = new AirLight(0.06);

/** The light of one place of the table: `side` 0 towards the sun and 1 away from it, `high` 0 at the horizon and 1 straight up. */
function look(t: SkyTable, sunEl: number, side: number, high: number): Rgb {
  const i = Math.round(side * (SKY_W - 1));
  const j = Math.round(high * (SKY_H - 1));
  const o = (j * SKY_W * 2 + i) * 4;
  const el = high ** 2 * (Math.PI / 2);
  const s = (sunEl * Math.PI) / 180;
  const mu = Math.sin(el) * Math.sin(s) + Math.cos(el) * Math.cos(s) * Math.cos(side * Math.PI);
  return [0, 1, 2].map((c) => t.data[o + c]! * airPhase(mu) + t.data[o + SKY_W * 4 + c]! * hazePhase(mu)) as Rgb;
}

describe('AirLight', () => {
  /** What:  straight up at midday the sky has more blue than green and more green than red.
   *  Why:   a mistake in the scattering would give a grey or green sky that nobody can explain.
   *  ELI18: The sun is high. The sky above you must be blue. */
  it('AirLight gives a blue sky overhead when the sun is high', () => {
    // Arrange
    const t = clear.table(60);
    // Act
    const [r, g, b] = look(t, 60, 0.5, 1);
    // Assert
    expect(b > 1.6 * g && g > 1.3 * r).toBe(true);
  });

  /** What:  low towards a setting sun the sky has more red than blue.
   *  Why:   dusk would look like a dark midday.
   *  ELI18: The sun is low. The sky near the sun must be orange. */
  it('AirLight gives an orange sky near the sun when the sun is one degree high', () => {
    // Arrange
    const t = clear.table(1);
    // Act
    const [r, , b] = look(t, 1, 0, 0.25);
    // Assert
    expect(r).toBeGreaterThan(2 * b);
  });

  /** What:  the light of the sky falls at each step from midday to night.
   *  Why:   a jump would show as a flash while a run is played.
   *  ELI18: The sun goes down. The sky must get darker and darker, and never brighter. */
  it('AirLight gives less light at each step when the sun goes down', () => {
    // Arrange
    const heights = [60, 30, 10, 4, 1, 0, -2, -4, -6, -9, -12];
    // Act
    const light = heights.map((h) => clear.table(h).sky[1]);
    // Assert
    expect(light.every((v, i) => i === 0 || v < light[i - 1]!)).toBe(true);
  });

  /** What:  the sunlight at the ground is red when the sun is low.
   *  Why:   cliffs would stay white at sunset.
   *  ELI18: Low sunlight goes through much air. The air takes the blue out. Red light stays. */
  it('AirLight leaves red sunlight when the sun is two degrees high', () => {
    // Arrange
    const t = clear.table(2);
    // Act
    const [r, , b] = t.sun;
    // Assert
    expect(r).toBeGreaterThan(4 * b);
  });

  /** What:  no sunlight is left when the sun is well under the horizon.
   *  Why:   the ground would be lit from below at night.
   *  ELI18: The sun is gone. It must not light the ground. */
  it('AirLight gives no sunlight when the sun is five degrees under the horizon', () => {
    // Arrange
    // Act
    const t = clear.table(-5);
    // Assert
    expect(t.sun).toEqual([0, 0, 0]);
  });

  /** What:  every number of the table is finite and not negative, for all heights of the sun.
   *  Why:   one broken number makes a black or white hole in the sky.
   *  ELI18: The table must hold only good numbers. */
  it('AirLight gives finite light everywhere when the sun stands at any height', () => {
    // Arrange
    const heights = [-40, -12, -1, 0, 0.25, 45, 89.9, 90];
    // Act
    const bad = heights.filter((h) => clear.table(h).data.some((v) => !(v >= 0 && v < 1e6)));
    // Assert
    expect(bad).toEqual([]);
  });
});

describe('DaylightMaker', () => {
  /** What:  at midday the light on the ground is as strong as today's (0.2 more or less).
   *  Why:   the photo of the ground would be too dark or burnt out as soon as the look is switched on.
   *  ELI18: At midday the new light and the old light must be about equally strong. */
  it('DaylightMaker gives about the sunlight of today when the sun is high', () => {
    // Arrange
    const maker = new DaylightMaker();
    // Act
    const d = maker.at(60, 0.06);
    // Assert
    expect(Math.abs(d.sun[1] - 1.3)).toBeLessThan(0.2);
  });

  /** What:  the shown horizon changes by less than 0.05 at each step that the look takes with the sun.
   *  Why:   the sky would jump visibly while a run is played through the evening.
   *  ELI18: The sun moves one small step. The colour of the sky must also move only one small step. */
  it('DaylightMaker changes the horizon in small steps when the sun sets', () => {
    // Arrange
    const maker = new DaylightMaker();
    const shown = Array.from({ length: Math.round(20 / SUN_STEP) }, (_, i) => maker.at(8 - i * SUN_STEP, 0.06).horizon);
    // Act
    const most = Math.max(...shown.slice(1).flatMap((h, i) => h.map((v, c) => Math.abs(v - shown[i]![c]!))));
    // Assert
    expect(most).toBeLessThan(0.05);
  });

  /** What:  damp air holds more haze than dry air.
   *  Why:   the humidity of the simulated weather would have no effect on the view.
   *  ELI18: Damp air is milky. Dry air is clear. */
  it('hazeOf gives more haze when the air is damp', () => {
    // Arrange
    // Act
    const [dry, damp] = [hazeOf(10), hazeOf(95)];
    // Assert
    expect(damp).toBeGreaterThan(3 * dry);
  });

  /** What:  a sky full of cloud leaves a quarter of the sunlight, as in src/render/sky.ts.
   *  Why:   an overcast day would have hard sunshine.
   *  ELI18: Clouds cover the sky. Only a little sunlight comes through. */
  it('underClouds takes three quarters of the sunlight when clouds cover the whole sky', () => {
    // Arrange
    const d = new DaylightMaker().at(40, 0.06);
    // Act
    const under = underClouds(d, 100);
    // Assert
    expect(under.sun[1] / d.sun[1]).toBeCloseTo(0.25, 5);
  });
});
