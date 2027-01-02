import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import type { EmberParticles, SpotFire } from '../../../../../src/core/types';
import { smokeFrag } from '../volume/marchGlsl';
import { fingerprint, lineFire } from '../testRun';
import { SMOKE_THICK } from '../fieldsGlsl';
import { EMBER_VERT, FINE_VERT } from './emberGlsl';
import { EmberLook } from './emberLook';
import { AHEAD_S, EmberPaths, flightStart, STRIDE, type Wind } from './emberPaths';
import { FLIGHT_STRIDE, flights, LANDED, LIGHT, MARK_STRIDE, marks, NEW_FOR_S, patchOf, rise } from './smallFires';

const cloud = (n: number, east = 0): EmberParticles => ({ count: n, data: Float32Array.from({ length: n * 4 }, (_, i) => [east + i, 20, 160, 0.7][i % 4]!) });
const west: Wind = (_x, _y, _z, _a, out) => void (out[0] = 10, out[1] = 0, out[2] = 2); // prettier-ignore
const flat = (): number => 100;
const spot = (o: Partial<SpotFire> = {}): SpotFire => ({ id: 1, x: 500, y: 0, time: 3000, distance: 200, travel: 400, emberClass: 'twig', maxHeightAGL: 120, flightTime: 40, sourceX: 100, sourceY: 0, ...o });
/** A spot fire of its own, four cells large, far from any other fire. */
const lonely = () => {
  const fire = lineFire({ reached: 3, out: 1 });
  const k = 12 * 24 + 18;
  for (const m of [k, k + 1, k + 24, k + 25]) {
    fire.arrivalTime[m] = 3000;
    fire.burnState[m] = 1;
    fire.ros[m] = 0.1;
  }
  return { fire, spot: spot({ x: 100 + 18 * 20, y: -300 + 12 * 20 }) };
};

describe('EmberPaths', () => {
  /** What:  each simulated ember is drawn once, at its simulated place and with its simulated temperature.
   *  Why:   the picture could show embers that the simulation does not have, or lose some.
   *  ELI18: The simulation gives a list of embers. The picture must show this list, no more and no less. */
  it('EmberPaths keeps the simulated places and temperatures when a snapshot is loaded', () => {
    // Arrange
    const p = cloud(3);
    const paths = new EmberPaths();
    // Act
    paths.set(p, west, flat, 0, true);
    // Assert
    const got = Array.from({ length: paths.count }, (_, e) => [...paths.data.subarray(e * STRIDE, e * STRIDE + 4)]);
    expect(got).toEqual([0, 1, 2].map((e) => [...p.data.subarray(e * 4, e * 4 + 4)]));
  });

  /** What:  the drawn way of an ember follows the simulated wind and today's fall.
   *  Why:   embers could fly against the wind, and a trainee would look for new fires on the wrong side.
   *  ELI18: The wind carries the ember. The picture must show it move the same way. */
  it('EmberPaths moves an ember with the wind when the air has one', () => {
    // Arrange
    const paths = new EmberPaths();
    // Act
    paths.set(cloud(1), west, flat, 0, true);
    // Assert
    expect([...paths.data.subarray(4, 7)]).toEqual([10, 0, -3]);
  });

  /** What:  an ember does not jump when a new snapshot arrives during its drawn flight.
   *  Why:   the whole cloud would jump at each new snapshot.
   *  ELI18: An ember finishes its flight first. Then it starts at the new place. */
  it('EmberPaths keeps the place of the flight that is drawn when a new snapshot arrives', () => {
    // Arrange
    const paths = new EmberPaths();
    paths.set(cloud(1), west, flat, 0, true);
    // Act
    paths.set(cloud(1, 900), west, flat, 50, false);
    // Assert
    expect([paths.data[10], paths.data[0], paths.switchAt]).toEqual([0, 900, 50]);
  });

  /** What:  the flight that is drawn stays the old one when two snapshots arrive during the same flight.
   *  Why:   with a fast simulation every ember would jump, because snapshots come faster than flights end.
   *  ELI18: Two new lists arrive quickly. The ember still finishes the flight that it began. */
  it('EmberPaths keeps the drawn flight when two snapshots arrive within it', () => {
    // Arrange
    const paths = new EmberPaths();
    paths.set(cloud(1), west, flat, 0, true);
    const begun = flightStart(50, paths.data[20]!, paths.data[21]!);
    const [a, b] = [begun + 0.1, begun + 0.2];
    // Act
    paths.set(cloud(1, 900), west, flat, a, false);
    paths.set(cloud(1, 1800), west, flat, b, false);
    // Assert
    expect([paths.data[10], paths.data[0]]).toEqual([0, 1800]);
  });

  /** What:  embers that the new snapshot does not have leave the picture.
   *  Why:   embers would stay in the air for ever after the fire has died.
   *  ELI18: The simulation has no ember any more. After the last flight the picture has none either. */
  it('EmberPaths draws nothing when two snapshots without embers have followed', () => {
    // Arrange
    const paths = new EmberPaths();
    paths.set(cloud(5), west, flat, 0, true);
    // Act
    paths.set(cloud(0), west, flat, 50, false);
    paths.set(cloud(0), west, flat, 100, false);
    // Assert
    expect(paths.count).toBe(0);
  });

  /** What:  reading the embers leaves the snapshot as it was (rule 1).
   *  Why:   the picture could change the fire.
   *  ELI18: The picture reads the list of embers. It must not write in it. */
  it('EmberPaths leaves the embers of the snapshot untouched when it loads them', () => {
    // Arrange
    const p = cloud(50);
    const before = fingerprint(p);
    // Act
    new EmberPaths().set(p, west, flat, 0, true);
    // Assert
    expect(fingerprint(p)).toBe(before);
  });

  /** What:  the wind is read a moderate time ahead, within the time that embers really fly.
   *  Why:   the drawn way could leave the area that the simulation knows.
   *  ELI18: The picture follows the wind for a short time only. */
  it('EmberPaths ends the change of wind at the wind ahead when the wind differs there', () => {
    // Arrange
    const turning: Wind = (x, _y, _z, _a, out) => void (out[0] = x > 100 ? 4 : 10, out[1] = 0, out[2] = 5); // prettier-ignore
    const paths = new EmberPaths();
    // Act
    paths.set(cloud(1), turning, flat, 0, true);
    // Assert
    expect(paths.data[4]! + paths.data[7]! * AHEAD_S).toBeCloseTo(4, 4);
  });
});

describe('flights', () => {
  /** What:  the larger ember lands exactly where the simulation lit the fire.
   *  Why:   a trainee would look at the wrong place for the new fire.
   *  ELI18: The large ember flies to the new fire. It must end at that place. */
  it('flights ends at the simulated place when an ember lit a fire', () => {
    // Arrange
    const s = spot();
    // Act
    const f = flights([s], 3100, flat);
    // Assert
    expect([...f.subarray(4, 7)]).toEqual([s.x, s.y, 100]);
  });

  /** What:  no larger ember is drawn for a fire that no ember lit, a fire that is old, or a fire that has not begun.
   *  Why:   it would be an ember that the simulation does not have (rule 2).
   *  ELI18: A burning log can also start a fire. Then the picture shows no ember. */
  it.each([
    ['came from a burning log', spot({ sourceX: undefined, flightTime: undefined })],
    ['is old', spot({ time: 3100 - NEW_FOR_S - 1 })],
    ['has not begun', spot({ time: 3200 })],
  ])('flights is empty when the fire %s', (_why, s) => {
    // Arrange
    const to = 3100;
    // Act
    const f = flights([s], to, flat);
    // Assert
    expect(f.length).toBe(0);
  });

  /** What:  the way of the ember stays over a ridge between its two ends.
   *  Why:   the ember would vanish into the ground on its way.
   *  ELI18: A hill stands between the two places. The ember must fly over the hill. */
  it('flights stays over the ground when a ridge lies between the two ends', () => {
    // Arrange
    const ridge = (x: number): number => (Math.abs(x - 300) < 60 ? 400 : 100);
    // Act
    const f = flights([spot()], 3100, ridge);
    // Assert
    const middle = 115 + (100 - 115) * 0.5 + f[3]! * rise(0.5);
    expect(f.length / FLIGHT_STRIDE === 1 && middle >= 400).toBe(true);
  });
});

describe('patchOf', () => {
  /** What:  the small fire has the size of the cells that the simulation has burnt.
   *  Why:   the picture could show a larger fire than the simulated one (rule 2).
   *  ELI18: Four cells have burnt. The drawn fire must be as large as four cells. */
  it('patchOf has the area of the burnt cells when a small fire stands alone', () => {
    // Arrange
    const { fire, spot: s } = lonely();
    // Act
    const p = patchOf(s, fire, 3060);
    // Assert
    expect(Math.PI * p.radius ** 2).toBeCloseTo(4 * 20 * 20, 6);
  });

  /** What:  a small fire that touches an older fire no longer shines by itself.
   *  Why:   two lights would stand in one fire, and the small fires would never join.
   *  ELI18: The small fire meets the large fire. From then on they are one fire. */
  it('patchOf does not shine when the small fire has met an older one', () => {
    // Arrange
    const fire = lineFire();
    const s = spot({ x: 100 + 14 * 20, y: -300 + 12 * 20, time: 3590 });
    // Act
    const p = patchOf(s, fire, 3600);
    // Assert
    expect(p.shine).toBe(0);
  });
});

describe('marks', () => {
  /** What:  a new fire that stands alone gets two marks: the landing place and its light.
   *  Why:   without them nobody sees a small fire from far away.
   *  ELI18: An ember lit a new fire. The place glows, and the fire lights the ground. */
  it('marks gives a landing place and a light when a new fire stands alone', () => {
    // Arrange
    const { fire, spot: s } = lonely();
    // Act
    const m = marks([s], fire, 3000, 3060, flat);
    // Assert
    expect(Array.from({ length: m.length / MARK_STRIDE }, (_, i) => m[i * MARK_STRIDE + 11])).toEqual([LANDED, LIGHT]);
  });

  /** What:  nothing glows on the ground when no ember has lit a fire.
   *  Why:   a glowing place without a fire would send a crew to nothing (rule 2).
   *  ELI18: There is no new fire. No place may glow. */
  it('marks is empty when the simulation has no fire from an ember', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const m = marks([], fire, 3540, 3600, flat);
    // Assert
    expect(m.length).toBe(0);
  });

  /** What:  reading the fires leaves the snapshot as it was (rule 1).
   *  Why:   the picture could change the fire.
   *  ELI18: The picture reads the fire. It must not write in it. */
  it('marks leaves the fire untouched when it reads it', () => {
    // Arrange
    const { fire, spot: s } = lonely();
    const before = fingerprint([fire, s]);
    // Act
    marks([s], fire, 3000, 3060, flat);
    // Assert
    expect(fingerprint([fire, s])).toBe(before);
  });
});

describe('EmberLook', () => {
  /** What:  today's embers are left out only when G12 draws the simulated ones itself.
   *  Why:   with H11 or J9 alone all embers in the air would vanish, or with G12 each one would be there twice.
   *  ELI18: One switch draws all embers in a new way. The other switches keep the old embers. */
  it.each([
    ['g12', ['embers']],
    ['h11', []],
    ['j9', []],
  ] as const)('EmberLook replaces the right part of today when only %s is on', (id, parts) => {
    // Arrange
    const look = new EmberLook({});
    // Act
    const left = look.replaces(new Set([id]));
    // Assert
    expect(left).toEqual(parts);
  });
});

describe('the ember shaders', () => {
  /** What:  embers are hidden by the same thickness of smoke that the smoke look draws.
   *  Why:   after a change of the smoke, embers would shine through thick smoke or vanish in clear air.
   *  ELI18: These shaders use the same rule for smoke. This test finds the rule in each text. */
  it('the ember shaders use the thickness of the drawn smoke when smoke hides embers', () => {
    // Arrange
    const texts = [smokeFrag('g9'), smokeFrag('h10'), smokeFrag('g8'), EMBER_VERT, FINE_VERT];
    // Act
    const found = texts.map((t) => t.includes(SMOKE_THICK));
    // Assert
    expect(found).toEqual(texts.map(() => true));
  });

  /** What:  no ember shader reads a texture with an automatic level.
   *  Why:   Windows then needs many seconds to prepare the shader.
   *  ELI18: One way to read a picture is slow to prepare on Windows. The shaders must not use it. */
  it('the ember shaders read textures with an explicit level when they read one', () => {
    // Arrange
    const text = readFileSync(new URL('./emberGlsl.ts', import.meta.url), 'utf8');
    // Act
    const automatic = text.match(/\btexture\s*\(/g);
    // Assert
    expect(automatic).toBeNull();
  });
});
