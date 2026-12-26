import { describe, expect, it } from 'vitest';
import { fireLight, nearestFire } from './fireLight';
import { sunTop } from './sunTop';

/** Flat ground at 100 m with a wall of 200 m more along the line x = 10 cells; cells of 10 m. */
function wall() {
  const nx = 40;
  const ny = 20;
  const elevation = new Float32Array(nx * ny).fill(100);
  for (let j = 0; j < ny; j++) elevation[j * nx + 10] = 300;
  return { grid: { nx, ny, cellSize: 10, x0: 0, y0: 0 }, elevation } as unknown as Parameters<typeof sunTop>[0];
}

describe('sunTop', () => {
  /** What:  behind a wall the sun is first seen from the height that the slope of the light gives (45 degrees: 10 m lower for each cell).
   *  Why:   beams would start at the wrong height and miss the ridge that makes them.
   *  ELI18: A wall stands before the sun. Near the wall you must climb high to see the sun. Far from it, less high. */
  it('sunTop falls away from the wall at the angle of the light when the sun is 45 degrees high in the west', () => {
    // Arrange
    const s = Math.SQRT1_2;
    // Act
    const t = sunTop(wall(), [-s, 0, s]);
    // Assert
    expect([12, 20, 35].map((i) => Math.round(t.data[10 * t.nx + i]!))).toEqual([280, 200, 100]);
  });

  /** What:  on the side of the sun there is no shadow.
   *  Why:   a sign turned round would put the shadow before the wall.
   *  ELI18: The side of the wall that looks at the sun is bright. */
  it('sunTop is the ground itself when nothing stands between it and the sun', () => {
    // Arrange
    const s = Math.SQRT1_2;
    // Act
    const t = sunTop(wall(), [-s, 0, s]);
    // Assert
    expect(t.data[10 * t.nx + 5]).toBe(100);
  });
});

describe('fireLight', () => {
  const fire = { grid: { nx: 4, ny: 1, cellSize: 100, x0: 0, y0: 0 }, arrivalTime: new Float32Array([-5000, 1000, 1000, 9000]), intensity: new Float32Array([1e6, 1e4, 1e4, 1e6]) } as unknown as Parameters<typeof fireLight>[0];

  /** What:  only cells that burn now count: not the ones burnt long ago, not the ones that will burn.
   *  Why:   the night would be red over ground that is cold, or before the fire has come.
   *  ELI18: Only fire that burns now gives light. */
  it('fireLight counts only the cells that burn when some are burnt out or not reached yet', () => {
    // Arrange
    // Act
    const f = fireLight(fire, 1000)!;
    // Assert
    expect([f.x, f.power]).toEqual([150, 2000]);
  });

  /** What:  the nearest burning cell is found.
   *  Why:   the glow in the smoke would come from the wrong side.
   *  ELI18: Two places burn. The glow comes from the near one. */
  it('nearestFire gives the closest burning cell when several burn', () => {
    // Arrange
    const f = fireLight(fire, 1000)!;
    // Act
    const at = nearestFire(f, 500, 0);
    // Assert
    expect(at).toEqual([200, 0]);
  });
});
