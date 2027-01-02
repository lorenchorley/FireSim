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
import { EDGE_GLSL, LINE_FRAG, LINE_VERT, REACH } from './edgeGlsl';
import { ARC, EdgeLine } from './edgeLine';

/** An arc is laid on the ground in at most this many parts (LINE_VERT takes fewer far away). */
const PARTS = 4;
/** The heights of so many ends are looked up at most to know which part of the picture holds the line, and the room (m) left round them. */
const LOOKED_UP = 500;
const ROOM = 10;
/** A line smaller than this in the picture (points of the screen, both ways) gets a ring; it comes in little by little. The markers are about 30 points wide. */
const RING_BELOW = 120;
const RING_FULL = 90;
/** The ring stands so far outside the line, and is never smaller than this (points). */
const RING_ROOM = 24;
const RING_LEAST = 58;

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
  private readonly mesh: THREE.Mesh;
  private arcs: THREE.InstancedInterleavedBuffer | null = null;
  /** The line lies inside: local metres. */
  private readonly room = new THREE.Box3();
  private readonly clear = new THREE.Color();
  private readonly corner = new THREE.Vector4();

  constructor(view: Record<string, THREE.IUniform>) {
    const own = { uK1Clip: { value: new THREE.Matrix4() }, uK1Size: { value: new THREE.Vector2(1, 1) }, uK1Point: { value: 1 }, uK1Cell: { value: 1 }, uK1Lens: { value: 1 } };
    this.material = new THREE.RawShaderMaterial({
      glslVersion: THREE.GLSL3, vertexShader: LINE_VERT, fragmentShader: LINE_FRAG, uniforms: { ...view, ...own }, depthTest: false, depthWrite: false, side: THREE.DoubleSide,
      transparent: true, blending: THREE.CustomBlending, blendEquation: THREE.MaxEquation, blendSrc: THREE.OneFactor, blendDst: THREE.OneFactor,
    }); // prettier-ignore
    this.mesh = new THREE.Mesh(this.geometryFor(), this.material);
    this.mesh.frustumCulled = false;
    this.scene.add(this.mesh);
    this.scene.matrixWorldAutoUpdate = false;
    this.compose = { glsl: EDGE_GLSL, uniforms: { uK1On: { value: false }, uK1Layers: { value: false }, uK1Line: { value: this.target.texture }, uK1Box: { value: new THREE.Vector4() }, uK1Ring: { value: new THREE.Vector4() }, uK1Dot: { value: 1 } }, surface: 'k1Ground', finish: 'k1Finish' };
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
    m.uK1Cell!.value = inside.snap!.fire.grid.cellSize;
    m.uK1Lens!.value = (frame.camera.projectionMatrix.elements[5]! * frame.height) / 2;
    this.box(u.uK1Box!.value as THREE.Vector4, m.uK1Clip!.value as THREE.Matrix4, inside.u.uVex!.value as number, frame.width, frame.height, m.uK1Point!.value as number);
    this.ring(u.uK1Ring!.value as THREE.Vector4, u.uK1Box!.value as THREE.Vector4, m.uK1Point!.value as number, u.uK1Layers!.value as boolean);
    u.uK1Dot!.value = m.uK1Point!.value;
    this.target.setSize(frame.width, frame.height);
    const r = inside.renderer;
    r.getClearColor(this.clear);
    const alpha = r.getClearAlpha();
    r.setClearColor(0, 0);
    r.setRenderTarget(this.target);
    r.render(this.scene, this.camera);
    r.setClearColor(this.clear, alpha);
  }

  /** The part of the picture (pixels: left, bottom, right, top) in which the line can lie; all of it when the line reaches behind the eye. */
  private box(out: THREE.Vector4, clip: THREE.Matrix4, vex: number, w: number, h: number, point: number): void {
    const { min, max } = this.room;
    const c = this.corner;
    out.set(w, h, 0, 0);
    for (let i = 0; i < 8; i++) {
      c.set(i & 1 ? max.x : min.x, (i & 2 ? max.z : min.z) * vex, -(i & 4 ? max.y : min.y), 1).applyMatrix4(clip);
      if (c.w < 0.5) return void out.set(0, 0, w, h);
      const x = (c.x / c.w / 2 + 0.5) * w;
      const y = (c.y / c.w / 2 + 0.5) * h;
      out.set(Math.min(out.x, x), Math.min(out.y, y), Math.max(out.z, x), Math.max(out.w, y));
    }
    const more = REACH * point + 1;
    out.set(out.x - more, out.y - more, out.z + more, out.w + more);
  }

  /** The ring round a fire that is small in the picture. None over a coloured layer: its colours must not change (rule 3). */
  private ring(out: THREE.Vector4, box: THREE.Vector4, point: number, layers: boolean): void {
    const wide = (box.z - box.x) / point - 2 * REACH;
    const high = (box.w - box.y) / point - 2 * REACH;
    const shows = layers ? 0 : 1 - THREE.MathUtils.smoothstep(Math.max(wide, high), RING_FULL, RING_BELOW);
    out.set((box.x + box.z) / 2, (box.y + box.w) / 2, Math.max(RING_LEAST, Math.hypot(wide, high) / 2 + RING_ROOM) * point, shows);
  }

  /** Where the line lies, with the height of the ground under it. */
  private measureRoom(inside: SceneInside): void {
    const { data, count } = this.line;
    const { min, max } = this.room.makeEmpty();
    for (let o = 0; o < count * ARC; o += ARC) {
      min.x = Math.min(min.x, data[o + 2]!);
      max.x = Math.max(max.x, data[o + 2]!);
      min.y = Math.min(min.y, data[o + 3]!);
      max.y = Math.max(max.y, data[o + 3]!);
    }
    const { hf } = inside;
    const step = Math.ceil(count / LOOKED_UP);
    for (let i = 0; hf && i < count; i += step) {
      const z = hf.heightAt(data[i * ARC + 2]!, data[i * ARC + 3]!);
      min.z = Math.min(min.z, z - ROOM * step);
      max.z = Math.max(max.z, z + ROOM * step);
    }
  }

  /** The line at the shown time: worked out again only when the time or the snapshot is another one. */
  private follow(inside: SceneInside): void {
    const { snap, timeFrom, timeTo, displayTime } = inside;
    const s = this.seen;
    if (s?.snap !== snap || s.from !== timeFrom) this.line.take(snap?.fire ?? null, arrivalOf(inside), Math.min(timeFrom, timeTo), timeTo);
    else if (s.time === displayTime) return;
    this.seen = { snap, from: timeFrom, time: displayTime };
    this.line.at(displayTime);
    this.measureRoom(inside);
    const { data, count } = this.line;
    if (this.arcs?.array !== data) {
      this.mesh.geometry.dispose();
      this.mesh.geometry = this.geometryFor();
    }
    this.arcs!.clearUpdateRanges();
    this.arcs!.addUpdateRange(0, count * ARC);
    this.arcs!.needsUpdate = true;
    (this.mesh.geometry as THREE.InstancedBufferGeometry).instanceCount = count;
  }

  /** A strip of rectangles for each arc, over the numbers of the line. */
  private geometryFor(): THREE.InstancedBufferGeometry {
    const g = new THREE.InstancedBufferGeometry();
    const corners: number[] = [];
    const index: number[] = [];
    for (let part = 0; part < PARTS; part++) {
      corners.push(part, 0, -1, part, 1, -1, part, 1, 1, part, 0, 1);
      index.push(...[0, 1, 2, 0, 2, 3].map((i) => part * 4 + i));
    }
    g.setAttribute('position', new THREE.Float32BufferAttribute(corners, 3));
    g.setIndex(index);
    this.arcs = new THREE.InstancedInterleavedBuffer(this.line.data, ARC).setUsage(THREE.DynamicDrawUsage);
    g.setAttribute('aFrom', new THREE.InterleavedBufferAttribute(this.arcs, 4, 0));
    g.setAttribute('aTo', new THREE.InterleavedBufferAttribute(this.arcs, 2, 4));
    g.setAttribute('aLive', new THREE.InterleavedBufferAttribute(this.arcs, 3, 6));
    g.instanceCount = 0;
    return g;
  }

  dispose(): void {
    this.target.dispose();
    this.material.dispose();
    this.mesh.geometry.dispose();
  }
}
