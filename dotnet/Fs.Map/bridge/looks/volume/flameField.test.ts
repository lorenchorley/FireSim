import { describe, expect, it } from 'vitest';
import { BurnState } from '../../../../../src/core/types';
import { flameSites } from '../../../../../src/render/fields';
import { fingerprint, lineFire } from '../testRun';
import { flameField, freeSpace, type FlameField } from './flameField';

const NOW = 3600;

/** The fire cell under the middle of a texel. */
function cellUnder(f: FlameField, fire: ReturnType<typeof lineFire>, i: number, j: number): number {
  const x = f.place[0] + ((i + 0.5) / f.width) * f.place[2];
  const y = f.place[1] + ((j + 0.5) / f.height) * f.place[3];
  const g = fire.grid;
  return Math.round((y - g.y0) / g.cellSize) * g.nx + Math.round((x - g.x0) / g.cellSize);
}

describe('flameField', () => {
  /** What:  every point that can hold a flame lies in a cell that the simulated fire has reached.
   *  Why:   flames could stand in front of the fire, and the picture would show a fire that is not there.
   *  ELI18: The fire has reached some squares. This test looks at each point of the flame picture. A point with a flame must be in a square that the fire has reached. */
  it('flameField puts a flame only into reached cells when the fire has a front (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const f = flameField(fire, NOW - 60, NOW);
    // Assert
    const wrong: number[] = [];
    for (let j = 0; j < f.height; j++) for (let i = 0; i < f.width; i++) if (f.time[(j * f.width + i) * 4 + 3]! > 0 && !(fire.arrivalTime[cellUnder(f, fire, i, j)]! <= NOW)) wrong.push(j * f.width + i);
    expect(wrong).toEqual([]);
  });

  /** What:  the cells with flames are the same cells as in today's flames.
   *  Why:   the new look could leave out burning cells, or keep flames that today's look has put out.
   *  ELI18: Today's drawing has a list of burning squares. The new drawing must use the same list. */
  it('flameField takes the same cells as today when some cells have burnt out (rule 2)', () => {
    // Arrange
    const fire = lineFire({ ros: 0.02, out: 13 });
    const g = fire.grid;
    // Act
    const f = flameField(fire, NOW, NOW);
    // Assert
    const today = new Set(flameSites(fire, NOW, NOW, { maxLife: 1800 * 1.35, minLife: 180 }).map((s) => Math.round((s.y - g.y0) / g.cellSize) * g.nx + Math.round((s.x - g.x0) / g.cellSize)));
    const mine = new Set<number>();
    for (let j = 0; j < f.height; j++) for (let i = 0; i < f.width; i++) if (f.time[(j * f.width + i) * 4 + 3]! > 0) mine.add(cellUnder(f, fire, i, j));
    expect([...today].filter((k) => !mine.has(k))).toEqual([]);
  });

  /** What:  a fire field without a burnt cell gives no flame.
   *  Why:   an empty picture would keep the flames of the scenario before.
   *  ELI18: No fire in the simulation means no flame in the picture. */
  it('flameField holds no flame when nothing has burnt (rule 2)', () => {
    // Arrange
    const fire = lineFire({ reached: 0 });
    // Act
    const f = flameField(fire, 0, NOW);
    // Assert
    expect(f.cells).toBe(0);
  });

  /** What:  the height of the flames is the simulated height.
   *  Why:   flames could be drawn higher or lower than the model says, and people judge a fire by its flames.
   *  ELI18: The model says six metres. The picture must say six metres. */
  it('flameField keeps the simulated flame height when all cells have the same one', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const f = flameField(fire, NOW, NOW);
    // Assert
    const heights = new Set<number>();
    for (let o = 0; o < f.body.length; o += 4) if (f.time[o + 3]! > 0) heights.add(Math.round(f.body[o]! * 100) / 100);
    expect([...heights]).toEqual([6]);
  });

  /** What:  inside one cell the arrival time grows in the direction of the spread, by the time that the front needs.
   *  Why:   the front would jump from cell to cell in squares.
   *  ELI18: The fire crosses a square from west to east. The west side burns first. The east side burns later. */
  it('flameField lets the front move through a cell when the fire spreads to the east', () => {
    // Arrange
    const fire = lineFire({ ros: 0.2, cell: 20 });
    // Act
    const f = flameField(fire, NOW, NOW);
    // Assert
    const j = f.height >> 1;
    const per = f.width / (f.place[2] / 20);
    const first = 10 * per; // the west side of a cell in the middle of the burning part
    const step = f.time[(j * f.width + first + per - 1) * 4]! - f.time[(j * f.width + first) * 4]!;
    expect(step).toBeCloseTo((((per - 1) / per) * 20) / 0.2, 0);
  });

  /** What:  the fire field has the same bytes before and after.
   *  Why:   drawing could change the arrival times that the explanations and the records read.
   *  ELI18: The drawing reads the fire. It must not write to the fire. */
  it('flameField leaves the fire as it was when it reads it (rule 1)', () => {
    // Arrange
    const fire = lineFire();
    const before = fingerprint(fire);
    // Act
    flameField(fire, NOW - 300, NOW);
    // Assert
    expect(fingerprint(fire)).toBe(before);
  });

  /** What:  the free distance is never longer than the real one.
   *  Why:   the walk along a ray would jump over flames, and holes would show in the front.
   *  ELI18: The drawing takes long steps where there is no fire. A step must not go past a fire. */
  it('freeSpace never says more than the true distance when two cells burn', () => {
    // Arrange
    const w = 40;
    const on = new Uint8Array(w * w);
    const burning = [5 * w + 7, 30 * w + 28];
    for (const k of burning) on[k] = 1;
    // Act
    const free = freeSpace(on, w, w, 10);
    // Assert
    let most = -Infinity;
    for (let k = 0; k < w * w; k++) {
      const real = Math.min(...burning.map((b) => Math.hypot(Math.max(0, Math.abs((k % w) - (b % w)) - 1), Math.max(0, Math.abs(((k / w) | 0) - ((b / w) | 0)) - 1)) * 10));
      most = Math.max(most, free[k]! - real);
    }
    expect(most).toBeLessThanOrEqual(0.001);
  });

  /** What:  a burning cell shows flames however long ago the fire arrived.
   *  Why:   slow fires in heavy fuel would lose their flames in the picture while the model still burns.
   *  ELI18: The model says that the square burns. So the picture shows a flame there. */
  it('flameField keeps the flames of an old cell when the model says that it still burns', () => {
    // Arrange
    const fire = lineFire({ reached: 1, now: 100 });
    fire.burnState.fill(BurnState.Burning, 5 * 24 + 1, 5 * 24 + 2);
    // Act
    const f = flameField(fire, 20_000, 20_000);
    // Assert
    expect(f.cells).toBeGreaterThan(0);
  });
});
