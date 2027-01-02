import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SceneViewApi } from '../../../../src/render/api';
import { buildCliffDrawing } from '../../../../src/render/cliffDrawing';
import { decimateGrid, lightTerrain } from '../../../../src/render/fields';
import { TerrainLayer } from '../../../../src/render/terrainLayer';
import { flatGrid, terrainOf } from '../../../../src/render/testing/cliffs';
import { attachCliff, type CliffPaint } from './cliffLayer';

const grid = flatGrid(60, 60);
const heights = terrainOf(grid, (i) => 600 - Math.min(150, Math.max(0, i - 20) * 25));
const terrain = lightTerrain({ grid, elevation: heights, ratio: 1 }, 'test');

/** A small picture with one dark pixel, seen by a camera that looks north. */
function paint(): CliffPaint {
  const marks = new Uint8Array(4 * 4 * 4);
  marks[0] = 255;
  return {
    camera: [0, -500, 700, 1, 0, 0, 0, 0, -1, 0, 1, 0],
    focalPx: 4,
    width: 4,
    height: 4,
    marks,
    depth: new Uint8Array(new Float32Array([500, 500, 500, 500]).buffer),
    depthWidth: 2,
    depthHeight: 2,
    relief: new Uint8Array(4 * 4).fill(128),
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
  const geometry = layer.mesh.geometry;
  return { scene, layer, view, handle, geometry };
}

describe('attachCliff', () => {
  /** What:  the shader change is made on the ground's real shader, with and without the cliff drawing.
   *  Why:   when src/render changes its shader, the layer would fail only on a user's screen.
   *  ELI18: The test uses the real shader of the ground. It fails if the lines that we change are gone. */
  it.each([true, false])('attachCliff marks the ground shader when the cliff drawing is %s (photo marks)', (withCliffDrawing) => {
    // Arrange
    const { layer, handle } = stage(withCliffDrawing);
    // Act
    handle.set(paint(), ['words']);
    // Assert
    expect(layer.material.fragmentShader).toContain('textureLod(uFsMarks');
  });

  /** What:  the ground keeps its own mesh and gets no second one.
   *  Why:   a replaced mesh would give a worse wall than the map's own, with other rims and trees in the air.
   *  ELI18: The photo adds lines on the wall. It does not make a new wall. */
  it('attachCliff keeps the ground geometry when it marks the walls (same rim and foot)', () => {
    // Arrange
    const { scene, layer, handle, geometry } = stage(true);
    const before = scene.children.length;
    // Act
    handle.set(paint(), ['words']);
    // Assert
    expect([layer.mesh.geometry === geometry, scene.children.length]).toEqual([true, before]);
  });

  /** What:  the switch turns the marks off.
   *  Why:   the user could not see the map's own wall again.
   *  ELI18: When the switch is off, the ground is as before. */
  it('attachCliff turns the marks off when the layer is switched off (layer switch)', () => {
    // Arrange
    const { layer, handle } = stage(true);
    handle.set(paint(), ['words']);
    // Act
    handle.shown(false);
    // Assert
    expect(layer.uniforms.uFsShown!.value).toBe(0);
  });

  /** What:  a new scenario gives the ground its own shader back.
   *  Why:   the marks of one area would stay on another area.
   *  ELI18: When the area changes, the lines go away. */
  it('attachCliff takes everything away when the scenario changes (area change)', () => {
    // Arrange
    const { layer, view, handle } = stage(true);
    const before = layer.material.fragmentShader;
    handle.set(paint(), ['words']);
    // Act
    (view.setScenario as unknown as () => void)();
    // Assert
    expect([layer.material.fragmentShader === before, 'uFsMarks' in layer.uniforms, handle.state()]).toEqual([true, false, null]);
  });

  /** What:  with a relief, the ground leaves out its cut triangles.
   *  Why:   the old flat wall would show through the moved one.
   *  ELI18: The new wall takes the place of the old one. */
  it('attachCliff draws the ground without the cut triangles when the photo has a ledge (real shape)', () => {
    // Arrange
    const { handle, geometry } = stage(true);
    const whole = geometry.getIndex()!.count;
    // Act
    handle.set(ledgeOnTheWall(geometry), ['words']);
    // Assert
    expect(geometry.getIndex()!.count).toBeLessThan(whole);
  });

  /** What:  the switch gives the ground all its triangles back.
   *  Why:   the ground would have holes where the fine wall was.
   *  ELI18: When the switch is off, the old wall is whole again. */
  it('attachCliff gives the ground its whole index back when the layer is switched off (layer switch)', () => {
    // Arrange
    const { handle, geometry } = stage(true);
    const whole = geometry.getIndex();
    handle.set(ledgeOnTheWall(geometry), ['words']);
    // Act
    handle.shown(false);
    // Assert
    expect(geometry.getIndex()).toBe(whole);
  });

  /** What:  a new scenario removes the fine wall from the scene.
   *  Why:   the wall of one area would stand in another area.
   *  ELI18: When the area changes, the new wall goes away. */
  it('attachCliff removes the moved wall when the scenario changes (area change)', () => {
    // Arrange
    const { scene, view, handle, geometry } = stage(true);
    handle.set(ledgeOnTheWall(geometry), ['words']);
    // Act
    (view.setScenario as unknown as () => void)();
    // Assert
    expect(scene.getObjectByName('cliff-relief')).toBeUndefined();
  });
});

/** A camera 500 m east of the steepest part of the drawn ground, looking west, and a relief that stands out everywhere. */
function ledgeOnTheWall(geometry: THREE.BufferGeometry): CliffPaint {
  const at = geometry.getAttribute('position');
  const slope = geometry.getAttribute('aSlope');
  const middle = [0, 0, 0];
  let n = 0;
  for (let k = 0; k < at.count; k++) {
    if (slope.getX(k) < 1.2) continue;
    middle[0]! += at.getX(k);
    middle[1]! += at.getY(k);
    middle[2]! += at.getZ(k);
    n++;
  }
  const [x, y, z] = middle.map((v) => v / n) as [number, number, number];
  const size = 64;
  return {
    camera: [x + 500, y, z, 0, 1, 0, 0, 0, -1, -1, 0, 0],
    focalPx: 40,
    width: size,
    height: size,
    marks: new Uint8Array(4 * size * size),
    depth: new Uint8Array(new Float32Array(size * size).fill(500).buffer),
    depthWidth: size,
    depthHeight: size,
    relief: new Uint8Array(size * size).fill(178),
  };
}
