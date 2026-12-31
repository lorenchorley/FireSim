/** How the embers get into the scene: one drawing of many small rectangles, and the numbers of the frame that their shaders read. */
import * as THREE from 'three';
import type { LookFrame } from '../lookTypes';

type Uniforms = Record<string, THREE.IUniform>;

/** Over the smoke, under arrows and names (OVER_ORDER in lookHost.ts). */
export const ORDER = 9;
/** Numbers of one ember of EmberPaths. */
export const PATH_PARTS: readonly [string, number][] = [['aNow', 4], ['aNowWay', 3], ['aNowTurn', 3], ['aOld', 4], ['aOldWay', 3], ['aOldTurn', 3], ['aLife', 2]]; // prettier-ignore

export const screenUniforms = (): Uniforms => ({ uScreen: { value: new THREE.Vector2(1, 1) }, uPxPerRad: { value: 1000 }, uDot: { value: 1 }, uSmokeHides: { value: false } });

/** `smokeOn`: the smoke with volume is on, and hides what flies behind it. */
export function fillScreen(u: Uniforms, frame: LookFrame, smokeOn: boolean): void {
  const { inside, camera } = frame;
  (u.uScreen!.value as THREE.Vector2).set(frame.width, frame.height);
  u.uPxPerRad!.value = 0.5 * frame.height * camera.projectionMatrix.elements[5]!;
  u.uDot!.value = (inside.u.uDpr?.value as number | undefined) ?? 1;
  u.uSmokeHides!.value = smokeOn && inside.layers.smoke !== false && frame.fields.smoke !== null;
}

/** One drawing of many small rectangles, with some numbers for each of them. */
export class Batch {
  readonly mesh: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.RawShaderMaterial>;
  count = 0;
  private buffer: THREE.InstancedInterleavedBuffer | null = null;

  constructor(name: string, vert: string, frag: string, uniforms: Record<string, THREE.IUniform>, private readonly stride: number, private readonly parts: readonly [string, number][], depthTest: boolean, order: number) {
    const geometry = new THREE.InstancedBufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0], 3));
    geometry.setIndex([0, 1, 2, 0, 2, 3]);
    geometry.instanceCount = 0;
    const material = new THREE.RawShaderMaterial({
      glslVersion: THREE.GLSL3, vertexShader: vert, fragmentShader: frag, uniforms, transparent: true, depthTest, depthWrite: false, side: THREE.DoubleSide,
      blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor,
    }); // prettier-ignore
    this.mesh = new THREE.Mesh(geometry, material);
    this.mesh.name = name;
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = order;
    this.mesh.visible = false;
    // The host marks what lies over the smoke at the start of a frame; this one can come into the scene later in it.
    this.mesh.layers.mask = 2;
    // Shown for one drawn frame at a time: a frame of today (another look is being prepared) must not have both.
    this.mesh.onAfterRender = () => void (this.mesh.visible = false);
  }

  load(data: Float32Array<ArrayBuffer>, count: number): void {
    this.count = count;
    const g = this.mesh.geometry;
    g.instanceCount = count;
    if (count === 0) return;
    if (this.buffer?.array !== data) {
      // The old buffer is given back with the geometry; the new one gets the same names.
      g.dispose();
      const buffer = new THREE.InstancedInterleavedBuffer(data, this.stride, 1);
      buffer.setUsage(THREE.DynamicDrawUsage);
      let at = 0;
      for (const [name, size] of this.parts) {
        g.setAttribute(name, new THREE.InterleavedBufferAttribute(buffer, size, at));
        at += size;
      }
      this.buffer = buffer;
    } else {
      this.buffer.clearUpdateRanges();
      this.buffer.addUpdateRange(0, count * this.stride);
      this.buffer.needsUpdate = true;
    }
  }

  /** `share`: the part of them that is drawn, 0 to 1. */
  show(on: boolean, share = 1): void {
    this.mesh.geometry.instanceCount = Math.ceil(this.count * share);
    this.mesh.visible = on && this.count > 0;
  }

  dispose(): void {
    this.mesh.removeFromParent();
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}
