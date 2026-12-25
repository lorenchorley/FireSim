import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SceneViewApi } from '../../../../src/render/api';
import { buildCliffDrawing } from '../../../../src/render/cliffDrawing';
import { decimateGrid, lightTerrain } from '../../../../src/render/fields';
import { TerrainLayer } from '../../../../src/render/terrainLayer';
import { flatGrid, terrainOf } from '../../../../src/render/testing/cliffs';
import { attachCliff, type CliffArrays } from './cliffLayer';

const grid = flatGrid(60, 60);
const heights = terrainOf(grid, (i) => 600 - Math.min(150, Math.max(0, i - 20) * 25));
const terrain = lightTerrain({ grid, elevation: heights, ratio: 1 }, 'test');

const bytes = (a: Float32Array | Uint32Array): Uint8Array => new Uint8Array(a.buffer);

/** One replaced square, (20, 30), as two triangles with all four corners on the rim. */
function square(): CliffArrays {
  const x = grid.x0 + 200;
  const y = grid.y0 + 300;
  const z = (i: number): number => heights[30 * 60 + i]!;
  const positions = new Float32Array([x, y, z(20), x + 10, y, z(21), x + 10, y + 10, z(21), x, y + 10, z(20)]);
  return {
    grid: { nx: 60, ny: 60, cellSize: 10, x0: grid.x0, y0: grid.y0 },
    cells: bytes(new Uint32Array([30 * 60 + 20])),
    positions: bytes(positions),
    sure: new Uint8Array(4),
    kind: new Uint8Array(4),
    rim: new Uint8Array([255, 255, 255, 255]),
    triangles: bytes(new Uint32Array([0, 1, 2, 0, 2, 3])),
    base: bytes(new Float32Array([z(20), z(21), z(21), z(20)])),
  };
}

/** The real ground layer of the application in a scene, with the parts of the view that the cliff layer uses. */
function stage(withCliffDrawing: boolean) {
  const u: Record<string, THREE.IUniform> = { uVex: { value: 1 } };
  const scene = new THREE.Scene();
  const cover = { grid, canopyCover: new Float32Array(grid.nx * grid.ny) };
  const cliff = withCliffDrawing ? buildCliffDrawing({ hi: { grid, elevation: heights }, fuel: cover, meshN: 30, tier: 'high', source: 'test' }) : null;
  const layer = new TerrainLayer(
    cliff ? cliff.mesh : decimateGrid(grid, heights, 30),
    terrain,
    u,
    4,
    cliff ? { gradient: cliff.gradient, meshSlope: cliff.meshSlope, mask: cliff.mask, detail: 'high' } : undefined,
  );
  scene.add(layer.group);
  const view = { scene, u, dirty: false, setScenario: (): void => undefined };
  const handle = attachCliff(view as unknown as SceneViewApi, true, null);
  return { scene, layer, view, handle };
}

describe('attachCliff', () => {
  /** What:  the shader changes are made on the ground's real shader, with and without the cliff drawing.
   *  Why:   when src/render changes its shader, the layer would fail only on a user's screen.
   *  ELI18: The test uses the real shader of the ground. It fails if the lines that we change are gone. */
  it.each([true, false])('attachCliff draws the surface with the ground shader when the cliff drawing is %s (same light)', (withCliffDrawing) => {
    // Arrange
    const { scene, layer, handle } = stage(withCliffDrawing);
    // Act
    handle.set(square(), ['words']);
    // Assert
    const surface = (scene.getObjectByName('cliff') as THREE.Mesh).material as THREE.ShaderMaterial;
    expect([layer.material.fragmentShader.includes('discard;'), surface.uniforms.uSunDir === layer.uniforms.uSunDir]).toEqual([true, true]);
  });

  /** What:  the switch empties the mask and hides the surface.
   *  Why:   the user could not see the terrain again.
   *  ELI18: When the switch is off, the ground is as before. */
  it('attachCliff draws the ground again when the layer is switched off (layer switch)', () => {
    // Arrange
    const { scene, layer, handle } = stage(true);
    handle.set(square(), ['words']);
    // Act
    handle.shown(false);
    // Assert
    expect([layer.uniforms.uFsCliffOn!.value, scene.getObjectByName('cliff')!.visible]).toEqual([0, false]);
  });

  /** What:  a new scenario removes the surface and gives the ground its own shader back.
   *  Why:   the walls of one area would stay on another area.
   *  ELI18: When the area changes, the wall goes away. */
  it('attachCliff takes everything away when the scenario changes (area change)', () => {
    // Arrange
    const { scene, layer, view, handle } = stage(true);
    const before = layer.material.fragmentShader;
    handle.set(square(), ['words']);
    // Act
    (view.setScenario as unknown as () => void)();
    // Assert
    expect([scene.getObjectByName('cliff'), layer.material.fragmentShader === before, 'uFsCliffOn' in layer.uniforms, handle.state()]).toEqual([undefined, true, false, null]);
  });
});
