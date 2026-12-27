import { describe, expect, it } from 'vitest';
import { BurnState, type FireField, type FuelMap } from '../../../../../src/core/types';
import { flameSites } from '../../../../../src/render/fields';
import { fingerprint, lineFire } from '../testRun';
import { flameField, freeSpace, inCrowns, type FlameField } from './flameField';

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

  /** What:  at the side of the fire the outermost points have a low edge value.
   *  Why:   the flames of a flank would end in a straight hard wall along the border of the squares.
   *  ELI18: The fire goes east. Its north side does not move. The flames must get thin before the north border. */
  it('flameField lets flames thin out towards the side when the fire does not move there (J1)', () => {
    // Arrange
    const fire = lineFire({ cell: 20 });
    // Act
    const f = flameField(fire, NOW, NOW);
    // Assert
    const per = f.width / (f.place[2] / 20);
    const north = f.height - 2 * per - 1; // the last row of points inside the burning cells
    expect(f.time[(north * f.width + 6 * per) * 4 + 3]!).toBeLessThan(0.4);
  });

  /** What:  at the head, where the front has not reached the border of its cell yet, the edge value is full.
   *  Why:   the highest flames of the fire would get thin each time that the front comes near the next square.
   *  ELI18: The front goes to the next square now. Its flames must stay high at the border. */
  it('flameField keeps flames full at the border when the front has not reached it yet (J1)', () => {
    // Arrange
    const fire = lineFire({ cell: 20 });
    // Act
    const f = flameField(fire, NOW, NOW);
    // Assert
    const per = f.width / (f.place[2] / 20);
    const east = f.width - 2 * per - 1; // the last column of points inside the burning cells
    expect(f.time[((f.height >> 1) * f.width + east) * 4 + 3]!).toBe(1);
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

  /** What:  a fire is in the crowns only where there are trees and the simulated flame reaches them (rule 2).
   *  Why:   a wall of flame through the tree tops could stand over a fire that stays on the ground.
   *  ELI18: The fire is in the tree tops only when the flames are high enough. Low flames under high trees do not count. */
  it.each([
    ['high flames in trees', 3, 12, 15, true],
    ['low flames under high trees in the crown phase', 3, 1, 15, false],
    ['flames higher than the trees in another phase', 2, 20, 15, true],
    ['flames half as high as the trees in another phase', 2, 8, 15, false],
    ['high flames without trees', 3, 12, 0, false],
  ])('inCrowns says what the simulated values say when there are %s (rule 2)', (_, phase, flame, trees, expected) => {
    // Arrange
    const fire = { phase: [phase], flameHeight: [flame] } as unknown as FireField;
    const fuel = { canopyHeight: [trees], canopyCover: [trees > 0 ? 0.8 : 0] } as unknown as FuelMap;
    // Act
    const crowns = inCrowns(fire, 0, fuel);
    // Assert
    expect(crowns).toBe(expected);
  });

  /** What:  also between the centres of the cells the free distance is never too long.
   *  Why:   the walk along a ray would jump over flames, and a part of the fire would be missing.
   *  ELI18: The card mixes the four nearest numbers. The mix must not be larger than the real distance to the fire. */
  it('freeSpace never says more than the true distance when the card blends four neighbours', () => {
    // Arrange
    const w = 24;
    const burning = [5 * w + 7, 17 * w + 15, 18 * w + 15];
    const on = new Uint8Array(w * w);
    for (const k of burning) on[k] = 1;
    // Act
    const free = freeSpace(on, w, w, 1);
    // Assert: x and y in cells from the first centre.
    let most = -Infinity;
    for (let y = 0; y < w - 1.01; y += 0.125) {
      for (let x = 0; x < w - 1.01; x += 0.125) {
        const [a, b] = [x | 0, y | 0];
        const [u, v] = [x - a, y - b];
        const at = (i: number, j: number): number => free[j * w + i]!;
        const blend = (at(a, b) * (1 - u) + at(a + 1, b) * u) * (1 - v) + (at(a, b + 1) * (1 - u) + at(a + 1, b + 1) * u) * v;
        const real = Math.min(...burning.map((k) => Math.hypot(Math.max(0, Math.abs(x - (k % w)) - 0.5), Math.max(0, Math.abs(y - ((k / w) | 0)) - 0.5))));
        most = Math.max(most, blend - real);
      }
    }
    expect(most).toBeLessThanOrEqual(0.001);
  });

  /** What:  each cell knows the highest flame of the cells around it.
   *  Why:   the walk along a ray would leap over a high flame beside low ones, and dark dots would show in the front.
   *  ELI18: A high flame stands beside empty ground. The empty ground must know that the high flame is near. */
  it('flameField gives the highest flame near by when one cell has a higher flame than its neighbours', () => {
    // Arrange
    const fire = lineFire();
    const g = fire.grid;
    const k = [...fire.arrivalTime.keys()].find((c) => fire.arrivalTime[c]! <= NOW && NOW - fire.arrivalTime[c]! < 60)!;
    fire.flameHeight[k] = 77;
    // Act
    const f = flameField(fire, NOW, NOW);
    // Assert
    const x = Math.round((g.x0 + (k % g.nx) * g.cellSize - f.place[0]) / g.cellSize - 0.5);
    const y = Math.round((g.y0 + Math.floor(k / g.nx) * g.cellSize - f.place[1]) / g.cellSize - 0.5);
    const side = [-2, -1, 0, 1, 2].filter((d) => x + d >= 0 && x + d < f.nearW);
    expect(side.map((d) => f.near[y * f.nearW + x + d])).toEqual(side.map(() => 77));
  });

  /** What:  a point just outside the burning cells has the values of the flame beside it.
   *  Why:   the card blends neighbours: with zeros there, flames at the border of the fire shrink and break into specks.
   *  ELI18: The card mixes two points that lie side by side. The point outside the fire must not be zero. Then the flame at the border keeps its height. */
  it('flameField carries the flame height one texel out when a cell lies at the border of the fire', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const f = flameField(fire, NOW, NOW);
    // Assert
    const empty: number[] = [];
    for (let j = 0; j < f.height; j++) {
      for (let i = 1; i < f.width; i++) {
        const o = (j * f.width + i) * 4;
        if (f.time[o + 3] === 0 && f.time[o - 1]! > 0 && !(f.body[o]! > 0)) empty.push(o);
      }
    }
    expect(empty).toEqual([]);
  });
});
