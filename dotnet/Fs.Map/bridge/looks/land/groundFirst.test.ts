import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SceneInside } from '../../air/sceneInside';
import { GroundFirst } from './groundFirst';

/** A small ground with the parts of today's that are read. */
function scene() {
  const material = new THREE.ShaderMaterial({ vertexShader: 'void main() { gl_Position = vec4(0.0); }', fragmentShader: 'void main() {}', uniforms: { uVex: { value: 1 } } });
  const mesh = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), material);
  const group = new THREE.Group().add(mesh);
  const renderer = { getContext: () => ({ getExtension: () => null }), compile: () => undefined };
  const inside = { terrainLayer: { mesh, material, group, uniforms: { uVex: material.uniforms.uVex, uFireAux: { value: null }, uFireXf: { value: null } } }, renderer } as unknown as SceneInside;
  return { inside, group, mesh };
}

describe('GroundFirst', () => {
  /** What:  the depth of the ground is drawn before the ground and after the sky.
   *  Why:   in another order it saves no work, or it hides the sky.
   *  ELI18: The program draws the shape of the land first. Then it paints only the parts that you can see. */
  it('GroundFirst puts the depth of the ground before the ground when a look is drawn (G17)', async () => {
    // Arrange
    const { inside, group, mesh } = scene();
    const first = new GroundFirst();
    first.before(inside, new THREE.Camera());
    await Promise.resolve();
    // Act
    first.before(inside, new THREE.Camera());
    // Assert
    const depth = group.children.find((c) => c !== mesh)!;
    expect([depth.renderOrder < mesh.renderOrder, depth.renderOrder > -10]).toEqual([true, true]);
  });

  /** What:  after the scene is drawn, today's ground is alone again.
   *  Why:   the map without looks would be drawn with an extra part.
   *  ELI18: The program removes its help object. The old map stays as it was. */
  it('GroundFirst leaves only the ground of today when the scene has been drawn (rule 1)', async () => {
    // Arrange
    const { inside, group, mesh } = scene();
    const first = new GroundFirst();
    first.before(inside, new THREE.Camera());
    await Promise.resolve();
    first.before(inside, new THREE.Camera());
    // Act
    first.after();
    // Assert
    expect(group.children).toEqual([mesh]);
  });
});
