/**
 * K1 [the fire edge through smoke]: a thin warm line where the edge of the simulated fire is now, bright where the fire is active
 * and dark where it is out. Smoke, flames and trees make it weaker but never hide it; only ground before it does. It is a drawn
 * aid for finding and reading the fire, and not a flame.
 */
import * as THREE from 'three';
import { coloursShown } from '../camera/cameraInside';
import type { SceneInside } from '../../air/sceneInside';
import type { ComposePiece, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import { FULL_SCREEN_VERT } from '../viewGlsl';
import { EDGE_GLSL, LINE_FRAG, LINE_VERT } from './edgeGlsl';
import { EdgeLine, PIECE } from './edgeLine';

/** A piece is laid on the ground in at most this many parts, and in fewer when the edge is long: then it is seen from far away. */
const PARTS = 4;
const partsFor = (pieces: number): number => (pieces < 1500 ? PARTS : pieces < 4000 ? 2 : 1);

/** The arrival times that today's ground has now (private in src/render, frozen), or null when nothing has burnt. */
function arrivalOf(inside: SceneInside): ArrayLike<number> | null {
  const u = (inside.terrainLayer as unknown as { uniforms?: Record<string, THREE.IUniform> } | null)?.uniforms;
  if (!u) return null;
  if (!u.uArrival || !u.uHasFire) throw new Error('The ground of the 3-D view has changed: its arrival times were not found.');
  return u.uHasFire.value > 0.5 ? (u.uArrival.value as THREE.DataTexture).image.data as unknown as ArrayLike<number> : null;
}

export class EdgeLook implements Look {
  readonly ids: readonly LookId[] = ['k1'];
  readonly compose: ComposePiece;
  readonly moving = false;
  readonly line = new EdgeLine();
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private seen: { snap: unknown; from: number; time: number } | null = null;
  private readonly target = new THREE.WebGLRenderTarget(1, 1, { minFilter: THREE.NearestFilter, magFilter: THREE.NearestFilter, depthBuffer: false });
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.Camera();
  private readonly material: THREE.RawShaderMaterial;
  private readonly empty: THREE.RawShaderMaterial;
  private readonly mesh: THREE.Mesh;
  private pieces: THREE.InstancedInterleavedBuffer | null = null;

  constructor(view: Record<string, THREE.IUniform>) {
    const own = { uK1Clip: { value: new THREE.Matrix4() }, uK1Size: { value: new THREE.Vector2(1, 1) }, uK1Point: { value: 1 }, uK1Parts: { value: PARTS } };
    this.material = new THREE.RawShaderMaterial({
      glslVersion: THREE.GLSL3, vertexShader: LINE_VERT, fragmentShader: LINE_FRAG, uniforms: { ...view, ...own }, depthTest: false, depthWrite: false, side: THREE.DoubleSide,
      transparent: true, blending: THREE.CustomBlending, blendEquation: THREE.MaxEquation, blendSrc: THREE.OneFactor, blendDst: THREE.OneFactor,
    }); // prettier-ignore
    // The picture of the line starts empty in each frame, whatever colour the map clears its own picture with.
    this.empty = new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader: 'precision highp float; out vec4 result; void main() { result = vec4(0.0); }', depthTest: false, depthWrite: false });
    const first = new THREE.BufferGeometry();
    first.setAttribute('position', new THREE.Float32BufferAttribute([-1, -1, 0, 3, -1, 0, -1, 3, 0], 3));
    const back = new THREE.Mesh(first, this.empty);
    back.renderOrder = -1;
    this.mesh = new THREE.Mesh(this.geometryFor(), this.material);
    for (const m of [back, this.mesh]) {
      m.frustumCulled = false;
      this.scene.add(m);
    }
    this.scene.matrixWorldAutoUpdate = false;
    this.compose = { glsl: EDGE_GLSL, uniforms: { uK1On: { value: false }, uK1Layers: { value: false }, uK1Line: { value: this.target.texture } }, surface: 'k1Ground', finish: 'k1Finish' };
  }

  setOn(): void {
    this.seen = null;
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      void prepareShaders(renderer, this.scene, camera, this.target).then(() => (this.compiling = 'done'));
    }
    return this.compiling === 'done';
  }

  march(frame: LookFrame): void {
    const { inside } = frame;
    const u = this.compose.uniforms;
    this.follow(inside);
    u.uK1Layers!.value = coloursShown(inside);
    u.uK1On!.value = this.line.count > 0;
    if (this.line.count === 0) return;
    const m = this.material.uniforms;
    (m.uK1Clip!.value as THREE.Matrix4).multiplyMatrices(frame.camera.projectionMatrix, frame.camera.matrixWorldInverse);
    (m.uK1Size!.value as THREE.Vector2).set(frame.width, frame.height);
    m.uK1Point!.value = inside.renderer.getPixelRatio();
    m.uK1Parts!.value = partsFor(this.line.count);
    this.target.setSize(frame.width, frame.height);
    inside.renderer.setRenderTarget(this.target);
    inside.renderer.render(this.scene, this.camera);
  }

  /** The line at the shown time: worked out again only when the time or the snapshot is another one. */
  private follow(inside: SceneInside): void {
    const { snap, timeFrom, timeTo, displayTime } = inside;
    const s = this.seen;
    if (s?.snap !== snap || s.from !== timeFrom) this.line.take(snap?.fire ?? null, arrivalOf(inside), Math.min(timeFrom, timeTo), timeTo);
    else if (s.time === displayTime) return;
    this.seen = { snap, from: timeFrom, time: displayTime };
    this.line.at(displayTime);
    const { data, count } = this.line;
    if (this.pieces?.array !== data) {
      this.mesh.geometry.dispose();
      this.mesh.geometry = this.geometryFor();
    }
    this.pieces!.clearUpdateRanges();
    this.pieces!.addUpdateRange(0, count * PIECE);
    this.pieces!.needsUpdate = true;
    (this.mesh.geometry as THREE.InstancedBufferGeometry).instanceCount = count;
  }

  /** A strip of rectangles for each piece, over the numbers of the line. */
  private geometryFor(): THREE.InstancedBufferGeometry {
    const g = new THREE.InstancedBufferGeometry();
    const corners: number[] = [];
    for (let part = 0; part < PARTS; part++) for (const [end, side] of [[0, -1], [1, -1], [1, 1], [0, -1], [1, 1], [0, 1]] as const) corners.push(part, end, side); // prettier-ignore
    g.setAttribute('position', new THREE.Float32BufferAttribute(corners, 3));
    this.pieces = new THREE.InstancedInterleavedBuffer(this.line.data, PIECE).setUsage(THREE.DynamicDrawUsage);
    g.setAttribute('aEnds', new THREE.InterleavedBufferAttribute(this.pieces, 4, 0));
    g.setAttribute('aLive', new THREE.InterleavedBufferAttribute(this.pieces, 2, 4));
    g.instanceCount = 0;
    return g;
  }

  dispose(): void {
    this.target.dispose();
    this.material.dispose();
    this.empty.dispose();
    for (const m of this.scene.children) (m as THREE.Mesh).geometry.dispose();
  }
}
