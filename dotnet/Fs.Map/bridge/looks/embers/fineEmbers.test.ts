import { describe, expect, it } from 'vitest';
import type { EmberParticles } from '../../../../../src/core/types';
import { fingerprint, lineFire } from '../testRun';
import type { Wind } from './emberPaths';
import { coarse, edgeSeeds, groundSeeds, MOST_STORM, type Seeds, stormSeeds } from './fineEmbers';

const NOW = 3600;
const flat = (): number => 100;
const blows = (speed: number, up = 0): Wind => (_x, _y, _z, _a, out) => void (out[0] = speed, out[1] = 0, out[2] = up); // prettier-ignore
/** Embers in the air over the front of lineFire: its newest column is at 380 m east. */
const over = (n: number): EmberParticles => ({ count: n, data: Float32Array.from({ length: n * 4 }, (_, i) => [380, -60, 160, 0.7][i % 4]!) });
const none = over(0);
/** The ground falls 80 m at `edge` m east. */
const cliff = (edge: number) => (x: number): number => (x < edge ? 180 : 100);
const eye = [380, -60] as const;
const easts = (s: Seeds): number[] => Array.from({ length: s.count }, (_, e) => s.data[e * 4]!);
/** Embers have landed on one cell of the fire grid. */
const landed = (k: number): Float32Array => Float32Array.from({ length: 24 * 24 }, (_, i) => (i === k ? 1e-4 : 0));

describe('stormSeeds', () => {
  /** What:  there is no ember storm when the simulation has no ember in the air.
   *  Why:   the picture would show embers over a fire that throws none (rule 2).
   *  ELI18: The simulation has no embers. The picture must not add any. */
  it('stormSeeds is empty when no simulated ember is in the air', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const s = stormSeeds(fire, none, NOW - 60, NOW, eye, flat);
    // Assert
    expect(s.count).toBe(0);
  });

  /** What:  more simulated embers give more fine embers.
   *  Why:   the storm would look the same in a calm fire and in a dangerous one.
   *  ELI18: A fire that throws many embers must look worse than a fire that throws few. */
  it('stormSeeds has more fine embers when the simulation has more embers there', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const [few, many] = [2, 200].map((n) => stormSeeds(fire, over(n), NOW - 60, NOW, eye, flat, 1e6).count);
    // Assert
    expect(many! > 2 * few!).toBe(true);
  });

  /** What:  fine embers start only in cells that the simulated fire has reached.
   *  Why:   sparks would come out of a forest that does not burn.
   *  ELI18: Embers come from flames. They cannot start where there is no fire. */
  it('stormSeeds starts every ember at the fire when the front has cells ahead of it', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const s = stormSeeds(fire, over(50), NOW - 60, NOW, eye, flat);
    // Assert
    expect(Math.max(...easts(s))).toBeLessThanOrEqual(100 + 14.5 * 20);
  });

  /** What:  the number of fine embers has a limit.
   *  Why:   a very large fire would stop the graphics card.
   *  ELI18: The computer can draw only so many embers. The picture must not ask for more. */
  it('stormSeeds stays at its limit when the fire is very strong', () => {
    // Arrange
    const fire = lineFire();
    fire.intensity.fill(150_000);
    // Act
    const s = stormSeeds(fire, over(500), NOW - 60, NOW, eye, flat);
    // Assert
    expect(s.count).toBe(MOST_STORM);
  });

  /** What:  no fine ember is drawn for an eye that is far away.
   *  Why:   thousands of points too small to see would cost time.
   *  ELI18: From far away nobody sees the small embers. Then they are not drawn. */
  it('stormSeeds is empty when the eye is more than 900 metres away', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const s = stormSeeds(fire, over(50), NOW - 60, NOW, [3000, 0], flat);
    // Assert
    expect(s.count).toBe(0);
  });
});

describe('groundSeeds', () => {
  /** What:  nothing rolls over the ground in weak wind, on ground where no ember lands, or without that information.
   *  Why:   a trainee would believe in a strong wind, or in embers, that are not there (rule 2).
   *  ELI18: Embers roll only when the wind is strong and embers have landed. Otherwise the ground stays dark. */
  it.each([
    ['the wind is weak', landed(300), blows(5)],
    ['no ember lands', new Float32Array(24 * 24), blows(15)],
    ['the simulation does not say where embers land', undefined, blows(15)],
    ['the air is not known', landed(300), null],
  ])('groundSeeds is empty when %s', (_why, landing, wind) => {
    // Arrange
    const fire = lineFire();
    // Act
    const s = groundSeeds(landing, fire, wind, eye, flat);
    // Assert
    expect(s.count).toBe(0);
  });

  /** What:  embers roll at the place where simulated embers land when the wind is strong.
   *  Why:   they would show danger at the wrong place.
   *  ELI18: The simulation says where embers land. They roll there and not elsewhere. */
  it('groundSeeds places embers at the landing cell when the wind is strong', () => {
    // Arrange
    const k = 12 * 24 + 18;
    // Act
    const s = groundSeeds(landed(k), lineFire(), blows(15), eye, flat);
    // Assert
    expect(s.count > 0 && easts(s).every((x) => Math.abs(x - (100 + 18 * 20)) <= 12)).toBe(true);
  });
});

describe('edgeSeeds', () => {
  /** What:  no ember falls over an edge where the ground is flat, or where the edge is upwind of the fire.
   *  Why:   the picture would invent a cliff, or a wind that blows the other way (rule 2).
   *  ELI18: Embers fall over a cliff only if there is a cliff and the wind blows towards it. */
  it.each([
    ['the ground is flat', flat, blows(12)],
    ['the wind blows away from the cliff', cliff(400), blows(-12)],
  ])('edgeSeeds is empty when %s', (_why, ground, wind) => {
    // Arrange
    const fire = lineFire();
    // Act
    const s = edgeSeeds(fire, over(50), wind, NOW - 60, NOW, eye, ground);
    // Assert
    expect(s.count).toBe(0);
  });

  /** What:  embers start at the edge when the fire is just before a cliff and the wind blows over it.
   *  Why:   they would come out of the rock wall, or out of the air behind it.
   *  ELI18: The embers leave the ground at the top of the cliff. */
  it('edgeSeeds starts at the edge when the wind blows from the fire over a cliff', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const s = edgeSeeds(fire, over(50), blows(12), NOW - 60, NOW, eye, cliff(400));
    // Assert
    expect(s.count > 0 && easts(s).every((x) => x > 375 && x < 420)).toBe(true);
  });

  /** What:  no ember is lifted again when the simulated air does not rise at the wall.
   *  Why:   a trainee would believe in rising air that the simulation does not have (rule 2).
   *  ELI18: Embers go up again only where the wind goes up. */
  it('edgeSeeds lifts no ember when the air does not rise', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const s = edgeSeeds(fire, over(50), blows(12), NOW - 60, NOW, eye, cliff(400));
    // Assert
    expect(Math.max(...s.lift)).toBeLessThanOrEqual(0);
  });
});

describe('the fine embers', () => {
  /** What:  choosing the fine embers leaves the snapshot as it was (rule 1).
   *  Why:   the picture could change the fire.
   *  ELI18: The picture reads the fire, the embers and the landings. It must not write in them. */
  it('the fine embers leave the snapshot untouched when all three kinds are chosen', () => {
    // Arrange
    const parts = [lineFire(), over(50), landed(300)] as const;
    const before = fingerprint(parts);
    // Act
    stormSeeds(parts[0], parts[1], NOW - 60, NOW, eye, flat);
    groundSeeds(parts[2], parts[0], blows(15), eye, flat);
    edgeSeeds(parts[0], parts[1], blows(12), NOW - 60, NOW, eye, cliff(400));
    // Assert
    expect(fingerprint(parts)).toBe(before);
  });

  /** What:  the wind is read once for places close together.
   *  Why:   thousands of reads for each snapshot would make the map stop for a moment.
   *  ELI18: Two embers near each other have the same wind. One question is enough. */
  it('coarse reads the wind once when two places are close together', () => {
    // Arrange
    let reads = 0;
    const wind = coarse((_x, _y, _z, _a, out) => void (reads++, out.fill(3))); // prettier-ignore
    const out = new Float32Array(3);
    // Act
    wind(108, 104, 697, 5, out);
    wind(112, 110, 700, 5, out);
    // Assert
    expect(reads).toBe(1);
  });
});
