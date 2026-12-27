/**
 * The depth of the ground alone, drawn before everything else while a look is on. Colours are then worked out only for what is seen:
 * no plant behind a hill, and no ground behind a hill or a plant. The picture stays the same.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { GroundInside } from '../ground/groundInside';
import { prepareShaders } from '../prepare';

/** After the sky (-10), before the plants (treesLook.ts), which come before the ground (0). */
const FIRST = -3;
export const PLANTS_FIRST = -2;

export class GroundFirst {
  private mesh: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial> | null = null;
  private of: THREE.Mesh | null = null;
  private ready = false;

  /** Puts it into the scene for this frame, when its small program is there. */
  before(inside: SceneInside, camera: THREE.Camera): void {
    // It only saves work: a ground that is not as expected is drawn without it.
    const { mesh, material } = (inside.terrainLayer ?? {}) as Partial<GroundInside>;
    if (!mesh?.parent || !material?.vertexShader) return;
    if (this.of !== mesh) this.make(mesh, material, inside.renderer, camera);
    if (this.ready && mesh.visible) mesh.parent.add(this.mesh!);
  }

  after(): void {
    this.mesh?.removeFromParent();
  }

  private make(of: THREE.Mesh, today: THREE.ShaderMaterial, renderer: THREE.WebGLRenderer, camera: THREE.Camera): void {
    this.dispose();
    this.of = of;
    this.ready = false;
    // The same text for the place of a point as the ground. The offset puts this depth a little behind the ground, so that small
    // differences between the two programs cannot hide it.
    const material = new THREE.ShaderMaterial({
      vertexShader: today.vertexShader, fragmentShader: 'void main() {}', defines: { ...today.defines }, uniforms: { uVex: today.uniforms.uVex! },
      side: today.side, colorWrite: false, polygonOffset: true, polygonOffsetFactor: 1, polygonOffsetUnits: 4, toneMapped: false,
    }); // prettier-ignore
    const mesh = new THREE.Mesh(of.geometry, material);
    mesh.name = 'look-ground-depth';
    mesh.frustumCulled = false;
    mesh.renderOrder = FIRST;
    this.mesh = mesh;
    void prepareShaders(renderer, new THREE.Scene().add(new THREE.Mesh(of.geometry, material)), camera).then(() => {
      if (this.mesh === mesh) this.ready = true;
    });
  }

  dispose(): void {
    this.after();
    this.mesh?.material.dispose();
    this.mesh = null;
    this.of = null;
  }
}
