import { describe, expect, it } from 'vitest';
import { FuelType, type FuelMap } from '../../../../../src/core/types';
import { TerrainLayer } from '../../../../../src/render/terrainLayer';
import { burntGroundText } from '../ground/groundGlsl';
import { fingerprint, lineFire } from '../testRun';
import { cliffFire, landKinds } from './realGround';
import { realGroundText } from './realGroundGlsl';

const NOW = 3600;
/** Ground that rises 60 m in one step, east of the column that the fire has reached. */
const wall = (x: number): number => (x > 100 + 14.5 * 20 ? 660 : 600);

/** Today's ground as src/render makes it, without a graphics card. */
function todaysText(): string {
  const n = 24;
  const grid = lineFire().grid;
  const flat = (): Float32Array => new Float32Array(n * n);
  return new TerrainLayer({ grid, elevation: flat() } as never, { grid, elevation: flat(), dzdx: flat(), dzdy: flat(), minElevation: 0, maxElevation: 1 } as never, {}).material.fragmentShader;
}

describe('realGroundText', () => {
  /** What:  the soil and rock come before the coloured layers of the map in the text of the shader.
   *  Why:   the rock would lie over a layer, and its colours would not agree with the key.
   *  ELI18: The program paints the rock first and the coloured layers after it. The layers stay on top. */
  it('realGroundText puts the rock before the coloured layers when it gets the text of the burnt ground (rule 3)', () => {
    // Arrange
    const burnt = burntGroundText(todaysText());
    // Act
    const text = realGroundText(burnt);
    // Assert
    const rock = text.indexOf('= rgRock(p, vZ');
    expect([rock > 0, rock < text.indexOf('vec4 ov = overlayColour(')]).toEqual([true, true]);
  });

  /** What:  a shader without the expected places gives a clear error.
   *  Why:   the look would be missing, and nobody would know it.
   *  ELI18: The program stops with a message when it does not know the shader. */
  it('realGroundText gives an error when the shader of the ground is another one (G17)', () => {
    // Arrange
    const other = 'void main() {}';
    // Act
    const act = (): string => realGroundText(other);
    // Assert
    expect(act).toThrow('The shader of the ground has changed');
  });
});

describe('landKinds', () => {
  /** What:  a cell of grass gets grass and no forest floor.
   *  Why:   the ground would show leaves where the fuel map has a meadow.
   *  ELI18: The map says that grass grows here. The picture must show grass. */
  it('landKinds gives grass without forest floor when the fuel is grassland (G17)', () => {
    // Arrange
    const fuel = { grid: { nx: 1, ny: 1 }, type: Uint8Array.of(FuelType.Grassland), curing: Float32Array.of(100) } as unknown as FuelMap;
    // Act
    const land = landKinds(fuel);
    // Assert
    expect([...land]).toEqual([0, 255, 255, 0]);
  });
});

describe('cliffFire', () => {
  /** What:  rock far from every burnt cell gets no fire.
   *  Why:   soot and light would be on a wall that no simulated fire has touched.
   *  ELI18: Soot comes from a fire below. Without a fire near, the rock stays clean. */
  it('cliffFire gives no fire when no burnt cell is within two cells (rule 2)', () => {
    // Arrange
    const fire = lineFire({ reached: 14 });
    // Act
    const c = cliffFire(fire, NOW, wall);
    // Assert
    expect(c[(10 * fire.grid.nx + 17) * 4 + 3]).toBe(0);
  });

  /** What:  the wall beside a burnt cell gets the arrival time of that cell.
   *  Why:   the light on the rock would come before or after the fire.
   *  ELI18: The fire comes to the foot of the wall at a known time. The rock becomes bright at that time. */
  it('cliffFire gives the simulated arrival at the foot when a wall stands beside the front (rule 2)', () => {
    // Arrange
    const fire = lineFire({ reached: 14 });
    // Act
    const c = cliffFire(fire, NOW, wall);
    // Assert
    expect(c[(10 * fire.grid.nx + 15) * 4 + 2]).toBeCloseTo(fire.arrivalTime[10 * fire.grid.nx + 14]!, 0);
  });

  /** What:  a fire on top of a wall does not mark the ground at its foot.
   *  Why:   soot would go down, and flames never do that.
   *  ELI18: Hot smoke goes up. The rock below a fire stays clean. */
  it('cliffFire gives no fire when the only burnt cells lie higher (H16)', () => {
    // Arrange
    const fire = lineFire({ reached: 14 });
    // Act
    const c = cliffFire(fire, NOW, (x) => 1260 - wall(x));
    // Assert
    expect(c[(10 * fire.grid.nx + 15) * 4 + 3]).toBe(0);
  });

  /** What:  the fire has the same bytes before and after.
   *  Why:   a picture could change the fire.
   *  ELI18: The function reads the fire. It must not write in it. */
  it('cliffFire leaves the fire untouched when it reads it (rule 1)', () => {
    // Arrange
    const fire = lineFire();
    const before = fingerprint([fire]);
    // Act
    cliffFire(fire, NOW, wall);
    // Assert
    expect(fingerprint([fire])).toBe(before);
  });
});
