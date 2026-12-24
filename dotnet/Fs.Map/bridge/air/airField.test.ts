import { describe, expect, it } from 'vitest';
import { AtmosphereSampler } from '../../../../src/render/atmosphereSampler';
import { AIR_VALUES, AirPair } from './airField';
import { BASE, makeAir, type WindOf } from './testAir';

const hills = (x: number, y: number): number => 150 + 100 * Math.sin(x / 170) * Math.cos(y / 230);
const rough: WindOf = (x, y, z) => [Math.sin(x / 90) * 9, Math.cos(y / 70 + z / 200) * 7, Math.sin((x + y + z) / 110) * 4];

describe('AirPair', () => {
  /** What:  one snapshot read by AirPair and by the sampler of the map, at 400 places, for both layouts of the levels.
   *  Why:   the particles would follow another wind than the air slice and the arrows show.
   *  ELI18: Two parts of the program read the same wind. They must get the same numbers. */
  it.each(['terrain-following', 'flat'] as const)('AirPair gives the wind of the map sampler when the levels are %s', (layout) => {
    // Arrange
    const air = makeAir({ wind: rough, ground: hills, layout });
    const pair = AirPair.of(null, 0, air, 0, 0)!;
    const sampler = new AtmosphereSampler(air, BASE, null);
    const mine = new Float64Array(AIR_VALUES);
    const theirs = new Float32Array(3);
    let worst = 0;

    // Act
    for (let i = 0; i < 400; i++) {
      const p = [-600 + ((i * 37) % 1200), -600 + ((i * 91) % 1200), BASE + ((i * 53) % 1100)] as const;
      pair.at(...p, 0, mine);
      sampler.windP(Float64Array.from(p), theirs);
      for (let k = 0; k < 3; k++) worst = Math.max(worst, Math.abs(mine[k]! - theirs[k]!));
    }

    // Assert
    expect(worst).toBeLessThan(1e-5);
  });

  /** What:  the wind a quarter of the way from the first snapshot to the second.
   *  Why:   the picture would jump from snapshot to snapshot, or show the wrong moment.
   *  ELI18: Between two saved pictures the wind changes in a straight line. */
  it('AirPair gives a value on the straight line when the time is between two snapshots', () => {
    // Arrange
    const pair = AirPair.of(makeAir({ wind: () => [4, 0, 0] }), 60, makeAir({ wind: () => [12, -8, 2] }), 120, 0)!;
    const out = new Float64Array(AIR_VALUES);

    // Act
    pair.at(10, 20, BASE + 100, 75, out);

    // Assert
    expect([...out.slice(0, 3)].map((v) => +v.toFixed(12))).toEqual([6, -2, 0.5]);
  });

  /** What:  two snapshots made on different cells.
   *  Why:   the values of one grid would be read at the places of the other.
   *  ELI18: Two saved pictures with other squares cannot be mixed. The program then uses the last one. */
  it('AirPair uses the later snapshot alone when the cells of the two differ', () => {
    // Arrange
    const before = makeAir({ wind: () => [4, 0, 0], nx: 9 });
    const after = makeAir({ wind: () => [12, 0, 0] });

    // Act
    const pair = AirPair.of(before, 0, after, 60, 0)!;

    // Assert
    expect(pair.moves).toBe(false);
  });

  /** What:  a snapshot without three-dimensional air.
   *  Why:   the screen could not say that there is nothing to show, and would draw particles in an invented wind.
   *  ELI18: No calculated air means no particles. */
  it('AirPair is null when the snapshot holds no three-dimensional wind', () => {
    // Arrange
    const air = { ...makeAir({ wind: () => [1, 0, 0] }), nz: 0 };

    // Act
    const pair = AirPair.of(null, 0, air, 0, 0);

    // Assert
    expect(pair).toBeNull();
  });
});
