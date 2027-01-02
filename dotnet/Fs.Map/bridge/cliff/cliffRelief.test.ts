import { describe, expect, it } from 'vitest';
import { buildRelief, MOST_M, type ReliefInput } from './cliffRelief';

// A wall that faces south: flat ground, a face of 100 m that climbs 200 m over 20 m, flat ground above. x runs along the wall.
const XS = [-60, -30, 0, 30, 60];
const ROWS: [number, number][] = [[-40, 0], [0, 0], [10, 100], [20, 200], [60, 200]];

function wall(relief: number, plants = 0): ReliefInput {
  const position = ROWS.flatMap(([y, z]) => XS.flatMap((x) => [x, y, z]));
  const index: number[] = [];
  for (let j = 0; j < ROWS.length - 1; j++) {
    for (let i = 0; i < XS.length - 1; i++) {
      const a = j * XS.length + i;
      index.push(a, a + 1, a + XS.length, a + 1, a + XS.length + 1, a + XS.length);
    }
  }
  // The camera stands 500 m south at half height and looks north: every point of the face is in the picture.
  const marks = new Uint8Array(4 * 100 * 100);
  for (let k = 0; k < 100 * 100; k++) marks[4 * k + 2] = plants;
  return {
    position, index, slope: null,
    camera: [0, -500, 100, 1, 0, 0, 0, 0, -1, 0, 1, 0],
    focalPx: 150, width: 100, height: 100,
    marks, relief: new Uint8Array(100 * 100).fill(relief),
    depth: new Float32Array(100 * 100).fill(505), depthWidth: 100, depthHeight: 100,
  };
}

const key = (p: ArrayLike<number>, k: number): string => [0, 1, 2].map((d) => p[3 * k + d]!.toFixed(3)).join(',');

describe('buildRelief', () => {
  /** What:  a ledge of the photo moves points of the wall towards the camera.
   *  Why:   without it the photo changes the colour only, and the outline stays flat.
   *  ELI18: The wall sticks out where the photo has a ledge. */
  it('buildRelief moves wall points outward when the relief is positive (real shape)', () => {
    // Arrange
    const input = wall(128 + 50);
    // Act
    const made = buildRelief(input);
    // Assert
    expect(Math.max(...made.moved)).toBeCloseTo(2.5, 1);
  });

  /** What:  no point moves more than the limit.
   *  Why:   a bad byte would pull a wall far from the ground's own.
   *  ELI18: The wall moves a few metres and no more. */
  it('buildRelief keeps every move within the limit when the byte asks for more (a few metres)', () => {
    // Arrange
    const input = wall(255);
    // Act
    const made = buildRelief(input);
    // Assert
    expect(Math.max(...made.moved)).toBeLessThanOrEqual(MOST_M);
  });

  /** What:  each corner of the ground that stays stands at its old place in the fine mesh.
   *  Why:   a moved corner would open a gap beside the uncut ground, at the rim or at the foot.
   *  ELI18: Where the new wall meets the old ground, there is no hole. */
  it('buildRelief leaves the shared corners in place when it moves the wall (no gaps, rim and foot)', () => {
    // Arrange
    const input = wall(128 + 50);
    // Act
    const made = buildRelief(input);
    // Assert
    const fine = new Set(Array.from(made.moved.keys(), (v) => key(made.position, v)));
    const stays = new Set(made.kept);
    const shared = Array.from(input.index as number[]).filter((k) => stays.has(k));
    const moved = shared.filter((k) => {
      const onFace = input.position[3 * k + 2]! === 0 || input.position[3 * k + 2]! === 200;
      return onFace && !fine.has(key(input.position, k)) && Math.abs(input.position[3 * k + 1]! - 10) <= 10;
    });
    expect(moved).toEqual([]);
  });

  /** What:  flat ground is not cut.
   *  Why:   cliff detail of a photo would bend the ground above and below the wall.
   *  ELI18: Only the wall changes. */
  it('buildRelief keeps the flat triangles when the photo has a ledge (walls only)', () => {
    // Arrange
    const input = wall(128 + 50);
    // Act
    const made = buildRelief(input);
    // Assert
    expect(made.kept.length / 3).toBe(16);
  });

  /** What:  with no plant patch in the photo there is no shrub.
   *  Why:   invented bushes would be read as what the photo shows.
   *  ELI18: Bushes come only where the photo has plants. */
  it('buildRelief places no shrub when the photo has no plants (evidence)', () => {
    // Arrange
    const input = wall(128 + 50, 0);
    // Act
    const made = buildRelief(input);
    // Assert
    expect(made.shrubs.length).toBe(0);
  });

  /** What:  inside a plant patch there are shrubs.
   *  Why:   the walls would keep flat blocks of paint for bush.
   *  ELI18: Where the photo has plants, small bushes stand. */
  it('buildRelief places shrubs when the photo has plants (real bushes)', () => {
    // Arrange
    const input = wall(128 + 50, 200);
    // Act
    const made = buildRelief(input);
    // Assert
    expect(made.shrubs.length).toBeGreaterThan(0);
  });
});
