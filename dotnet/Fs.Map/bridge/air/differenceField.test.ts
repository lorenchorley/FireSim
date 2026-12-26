import { describe, expect, it } from 'vitest';
import { VERDICT, differenceField, differenceScale, type DifferenceMap } from './differenceField';

const map = (verdict: number[], values: number[], kind: DifferenceMap['kind'] = 'arrival'): DifferenceMap => ({
  grid: { nx: verdict.length, ny: 1, cellSize: 30, x0: 0, y0: 0, origin: { lat: 0, lon: 0 } },
  kind, verdict: Uint8Array.from(verdict), values: Float32Array.from(values), full: 10,
});
const codesOf = (m: DifferenceMap, cell: number): number[] => {
  const f = differenceField(m);
  return [...f.values].filter((_, k) => Math.floor((k % f.grid.nx) / 3) === cell);
};

describe('differenceField', () => {
  /** What:  the colour codes of ground that burnt in one run only.
   *  Why:   such ground would get a colour of the scale and be read as a number of minutes.
   *  ELI18: Ground that burned in one run only has no time difference. It gets a pattern and not a colour of the key. */
  it('differenceField draws a pattern outside the scale when a cell burnt in one run only (section 6)', () => {
    // Arrange
    const m = map([VERDICT.onlyA, VERDICT.onlyB], [NaN, NaN]);

    // Act
    const codes = [...codesOf(m, 0), ...codesOf(m, 1)];

    // Assert
    expect(codes.every((c) => c === 201 || c === 202)).toBe(true);
  });

  /** What:  the codes of a difference of 0, of the full scale and of more than that.
   *  Why:   the map and its key would not agree.
   *  ELI18: No difference is the middle colour. A very large difference is the last colour. */
  it('differenceField puts a difference on the scale of the key when both runs burnt the cell', () => {
    // Arrange
    const m = map([VERDICT.both, VERDICT.both, VERDICT.both], [0, 10, -99]);

    // Act
    const codes = [0, 1, 2].map((c) => codesOf(m, c)[0]);

    // Assert
    expect(codes).toEqual([100, 200, 0]);
  });

  /** What:  the place of the fine raster on the ground.
   *  Why:   the map would be shifted by a part of a cell against the fire.
   *  ELI18: The picture must lie exactly on its ground. */
  it('differenceField covers the same ground when it cuts the cells into points', () => {
    // Arrange
    const m = map([VERDICT.both, VERDICT.both], [0, 0]);

    // Act
    const g = differenceField(m).grid;

    // Assert
    expect([g.x0 - g.cellSize / 2, g.nx * g.cellSize]).toEqual([-15, 60]);
  });

  /** What:  the first colour for the arrival time and for the wind.
   *  Why:   "stronger" and "weaker" wind would be swapped on the map.
   *  ELI18: Blue means that run B is earlier, or has more wind. */
  it('differenceScale turns the colours round when the map shows the wind', () => {
    // Arrange
    const first = (kind: DifferenceMap['kind']): number[] => [...differenceScale(kind).lut.slice(0, 3)];

    // Act
    const [arrival, wind] = [first('arrival'), first('wind')];

    // Assert
    expect([arrival, wind]).toEqual([[0x12, 0x46, 0x7f], [0x5f, 0x3d, 0x10]]);
  });
});
