import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { BurnState, type FireField } from '../../../../src/core/types';
import type { SceneInside } from '../air/sceneInside';
import { NEVER } from '../looks/land/plantFire';
import { PLANT_FRAG, PLANT_VERT } from '../looks/land/plantsGlsl';
import { makeShrubs } from './cliffShrubs';

// The places of the two shrubs, on a grid of 10 m cells.
const grid = { nx: 10, ny: 10, cellSize: 10, x0: 0, y0: 0 };
const WEST = 2 * 10 + 2;

/** A fire that has reached one cell, at 100 s. */
function fire(cell: number): FireField {
  const n = grid.nx * grid.ny;
  const burnState = new Uint8Array(n).fill(BurnState.Unburnt);
  const arrivalTime = new Float32Array(n).fill(Infinity);
  burnState[cell] = BurnState.Burning;
  arrivalTime[cell] = 100;
  const all = (v: number): Float32Array => new Float32Array(n).fill(v);
  return { grid, burnState, arrivalTime, spreadDir: all(0), ros: all(0.5), intensity: all(2000), flameHeight: all(2) } as unknown as FireField;
}

/** Two shrubs far apart: one in the cell (2, 2), one in the cell (7, 7). */
function shrubs() {
  const inside = { u: { uVex: { value: 1 } }, snap: null, fuel: null } as unknown as { u: Record<string, THREE.IUniform>; snap: unknown };
  const made = makeShrubs(new Float32Array([20, 20, 500, 2, 70, 70, 500, 2]), inside as unknown as SceneInside);
  const meshes = made.group.children as THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>[];
  const material = meshes[0]!.material;
  /** As before a drawn frame; returns the arrival time at each shrub. */
  const draw = (): number[] => {
    for (const m of meshes) (m.onBeforeRender as () => void)();
    const data = (material.uniforms.uPlantFire!.value as THREE.DataTexture).image.data as Float32Array;
    return [data[0]!, data[4]!];
  };
  return { inside, material, draw };
}

describe('makeShrubs', () => {
  /** What:  the shrubs are drawn with the shader of the land's plants.
   *  Why:   a shader of their own would not burn or blacken as the other plants do.
   *  ELI18: A shrub on the wall is drawn in the same way as a plant on the ground. */
  it('makeShrubs draws with the plant shader of the land when shrubs are made (one rule of the fire)', () => {
    // Arrange
    const made = shrubs();
    // Act
    const { vertexShader, fragmentShader } = made.material;
    // Assert
    expect([vertexShader === PLANT_VERT, fragmentShader === PLANT_FRAG]).toEqual([true, true]);
  });

  /** What:  a shrub in a cell that the fire has reached gets the time of arrival.
   *  Why:   the shrubs would stay green in the middle of a burnt wall.
   *  ELI18: The fire comes to the shrub. The shrub knows when. */
  it('makeShrubs gives a shrub the arrival time when the simulated fire reaches its cell (same fields)', () => {
    // Arrange
    const made = shrubs();
    made.draw();
    made.inside.snap = { fire: fire(WEST) };
    // Act
    const [reached] = made.draw();
    // Assert
    expect(reached).toBeCloseTo(100, 0);
  });

  /** What:  a shrub in a cell without fire gets no time of arrival.
   *  Why:   the drawing would show fire where the simulation has none.
   *  ELI18: No fire comes to the shrub. It stays green. */
  it('makeShrubs leaves a shrub green when the simulation has no fire at its cell (honest drawing)', () => {
    // Arrange
    const made = shrubs();
    made.inside.snap = { fire: fire(WEST) };
    // Act
    const [, away] = made.draw();
    // Assert
    expect(away).toBe(NEVER);
  });

  /** What:  the number of triangles that one shrub costs is within a limit.
   *  Why:   thousands of shrubs of a heavy mesh would make each frame slow.
   *  ELI18: One bush is made of few pieces. The picture stays fast. */
  it('makeShrubs draws each shrub with few triangles when the light mesh is used (cheap picture)', () => {
    // Arrange
    const made = makeShrubs(new Float32Array([20, 20, 500, 2, 30, 20, 500, 2, 40, 20, 500, 2]), { u: {}, snap: null, fuel: null } as unknown as SceneInside);
    // Act
    const each = (made.group.children as THREE.Mesh[]).map((m) => m.geometry.getIndex()!.count / 3);
    console.log(`triangles of one shrub of each model: ${each.join(', ')}`);
    // Assert
    expect(Math.max(...each)).toBeLessThanOrEqual(400);
  });
});
