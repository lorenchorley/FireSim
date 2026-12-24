import { describe, expect, it } from 'vitest';
import { AirPair } from './airField';
import { GROUND_TOP_M, MAX_RATE, PAUSED_RATE, SMOKE_SHARE, AirParticles } from './particles';
import { BASE, makeAir, type AirSpec } from './testAir';

const FRAME = 1 / 60;

function particlesIn(before: AirSpec | null, after: AirSpec, t0 = 0, t1 = 0): AirParticles {
  const p = new AirParticles(4000);
  p.setGround(() => BASE, BASE + 200);
  p.setAir(AirPair.of(before && makeAir(before), t0, makeAir(after), t1, 0));
  return p;
}

/** One particle at a place, with the shown time already at `t`. */
function one(p: AirParticles, x: number, y: number, z: number, t: number): void {
  p.setBand('all', 1);
  p.step(0, t);
  p.place(0, x, y, z);
}

describe('AirParticles', () => {
  /** What:  the path of a particle while the shown time runs from one snapshot to the next and the wind grows from 2 to 10 m/s.
   *  Why:   particles would drift by a fixed wind and not by the simulated one, and nobody would see it.
   *  ELI18: The wind grows evenly from 2 to 10 during one minute. The mean is 6. A particle must go 6 times 60 metres. */
  it('AirParticles move a particle by the integral of the wind when the shown time runs between two snapshots', () => {
    // Arrange
    const p = particlesIn({ wind: () => [2, 0, 0] }, { wind: () => [10, 0, 0] }, 0, 60);
    one(p, -300, 0, BASE + 200, 0);

    // Act
    for (let f = 1; f <= 120; f++) p.step(1 / 30, f / 2); // 60 simulated s, at 15 times the real speed

    // Assert
    expect(p.position(0)[0]).toBeCloseTo(-300 + 360, 6);
  });

  /** What:  a particle in air that turns like a wheel, after one whole turn.
   *  Why:   a poor step would push particles outwards and show an eddy as a spiral.
   *  ELI18: In air that turns in a circle, the particle must come back to its start. */
  it('AirParticles bring a particle back to its start when the air turns in a circle', () => {
    // Arrange
    const turn = 0.05; // rad/s: 10 m/s at 200 m
    const p = particlesIn(null, { wind: (x, y) => [-turn * y, turn * x, 0] });
    one(p, 200, 0, BASE + 200, 0);
    const frames = Math.round((2 * Math.PI) / turn / (PAUSED_RATE * FRAME));

    // Act
    for (let f = 0; f < frames; f++) p.step(FRAME, 0); // the shown time stands still: the air is held

    // Assert
    const [x, y] = p.position(0);
    expect(Math.hypot(x - 200, y)).toBeLessThan(2);
  });

  /** What:  rising air.
   *  Why:   the smoke column is the main thing this picture must show.
   *  ELI18: Air that goes up takes the particle up. */
  it('AirParticles lift a particle when the air rises', () => {
    // Arrange
    const p = particlesIn(null, { wind: () => [0, 0, 5] });
    one(p, 0, 0, BASE + 100, 0);

    // Act
    for (let f = 0; f < 60; f++) p.step(FRAME, 0);

    // Assert
    expect(p.position(0)[2]).toBeCloseTo(BASE + 100 + 5 * PAUSED_RATE, 6);
  });

  /** What:  a playback at 600 times the real speed.
   *  Why:   particles would jump across the map, or the screen would not say that they are slower than the fire.
   *  ELI18: When the fire film runs very fast, the particles stay at a speed that eyes can follow. */
  it('AirParticles hold their own speed when the shown time runs faster than it', () => {
    // Arrange
    const p = particlesIn({ wind: () => [1, 0, 0] }, { wind: () => [1, 0, 0] }, 0, 600);
    one(p, 0, 0, BASE + 200, 0);

    // Act
    for (let f = 1; f <= 60; f++) p.step(FRAME, f * 10);

    // Assert
    expect({ x: Math.round(p.position(0)[0]), slower: p.stats.slower }).toEqual({ x: MAX_RATE, slower: true });
  });

  /** What:  where the particles are that can be seen, after ten seconds in air that rises at 3 m/s.
   *  Why:   "At the ground" would slowly fill with air from high above.
   *  ELI18: If you choose the air at the ground, you must see only particles near the ground. */
  it('AirParticles show no particle above the band when the choice is the air at the ground', () => {
    // Arrange
    const p = particlesIn(null, { wind: () => [4, 0, 3] });
    p.setBand('ground', 1000);

    // Act
    for (let f = 0; f < 600; f++) p.step(FRAME, 0);

    // Assert
    const high = Array.from({ length: 1000 }, (_, i) => i).filter((i) => p.now[i * 2]! > 0 && p.position(i)[2] - BASE > GROUND_TOP_M + 0.6 * 3 * PAUSED_RATE);
    expect(high).toEqual([]);
  });

  /** What:  where new particles start for the band of the smoke column.
   *  Why:   the band would show clear air and call it smoke.
   *  ELI18: If you choose the smoke, the particles start inside the smoke. */
  it('AirParticles start in the smoke when the choice is the smoke column', () => {
    // Arrange
    const smoke = (x: number, y: number): number => Math.max(0, 1 - Math.hypot(x, y) / 250);
    const p = particlesIn(null, { wind: () => [0, 0, 0], smoke });
    p.setBand('smoke', 500);

    // Act
    p.step(0, 0);

    // Assert
    const outside = Array.from({ length: 500 }, (_, i) => p.position(i)).filter(([x, y]) => Math.hypot(x, y) > 250 * (1 - SMOKE_SHARE) + 71); // half the diagonal of a cell
    expect(outside).toEqual([]);
  });

  /** What:  the share of particles that start in the thick half of a smoke column, which holds nine tenths of the smoke.
   *  Why:   the thin haze around a column takes much more room than the column: the picture would show the haze.
   *  ELI18: Where the smoke is thick, more particles start. */
  it('AirParticles start mostly in the thick smoke when thin smoke lies beside it', () => {
    // Arrange
    const p = particlesIn(null, { wind: () => [0, 0, 0], smoke: (x) => (x < 0 ? 0.9 : x > 0 ? 0.1 : 0) });
    p.setBand('smoke', 4000);

    // Act
    p.step(0, 0);

    // Assert
    const thick = Array.from({ length: 4000 }, (_, i) => p.position(i)[0]).filter((x) => x < 0).length / 4000;
    expect(thick).toBeCloseTo(0.9, 1);
  });

  /** What:  the trail points of a particle right after another choice of air, when the first step is long enough for a new trail point.
   *  Why:   on a slow computer each particle would drag a line from its old place to its new one, a wind that does not exist.
   *  ELI18: A new particle has no way behind it yet. */
  it('AirParticles give a new particle no trail when the first step after a new choice is long', () => {
    // Arrange
    const p = particlesIn(null, { wind: () => [5, 0, 0] });
    p.setBand('all', 100);
    for (let f = 0; f < 20; f++) p.step(0.1, 0);
    p.setBand('ground', 100);

    // Act
    p.step(0.1, 0);

    // Assert
    expect(Math.max(...Array.from({ length: 100 }, (_, i) => p.now[i * 2 + 1]!))).toBe(0);
  });

  /** What:  the lowest particle of the band above the ridges.
   *  Why:   the band would mix valley air with the free wind above.
   *  ELI18: Above the ridges means higher than the highest ground. */
  it('AirParticles start above the highest ground when the choice is the air above the ridges', () => {
    // Arrange
    const p = particlesIn(null, { wind: () => [5, 0, 0] });
    p.setBand('ridges', 500);

    // Act
    p.step(0, 0);

    // Assert
    expect(Math.min(...Array.from({ length: 500 }, (_, i) => p.position(i)[2]))).toBeGreaterThanOrEqual(BASE + 200);
  });

  /** What:  the choices for air without calculated smoke (the fast detail level).
   *  Why:   the button would show an empty picture without a reason.
   *  ELI18: No calculated smoke means that you cannot choose the smoke. */
  it('AirParticles do not offer the smoke column when the air holds no smoke', () => {
    // Arrange
    const p = particlesIn(null, { wind: () => [5, 0, 0] });

    // Act
    const offered = (['all', 'ground', 'smoke', 'ridges'] as const).filter((b) => p.available(b));

    // Assert
    expect(offered).toEqual(['all', 'ground', 'ridges']);
  });

  /** What:  the still picture: every trail is complete and follows the wind.
   *  Why:   people who asked for less movement would see dots without a direction.
   *  ELI18: Some people do not want moving pictures. They get lines that stand still and show where the air goes. */
  it('AirParticles draw whole trails without movement when the picture must stand still', () => {
    // Arrange
    const p = particlesIn(null, { wind: () => [8, 0, 0] });
    p.setBand('ridges', 1);
    p.setAir(AirPair.of(null, 0, makeAir({ wind: () => [8, 0, 0] }), 0, 0));

    // Act
    p.trace(0);

    // Assert
    expect(p.now[1]).toBe(7);
  });
});
