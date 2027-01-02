/**
 * What the simulation says, as pictures that every look can read in its shaders: ground, flames, smoke with its sunlight, and the
 * shared noise. One copy for all looks, filled only with what a look that is on asks for (Look.needs). The shader text to read
 * them is in fieldsGlsl.ts. The snapshot is read and never written.
 */
import * as THREE from 'three';
import { airHas } from '../../../../src/core/airView';
import { fireCentroid } from '../../../../src/render/fields';
import { plumeColumn } from '../../../../src/render/smokeLayer';
import type { FireField, FuelMap, SimSnapshot } from '../../../../src/core/types';
import type { SceneInside } from '../air/sceneInside';
import type { FieldName } from './lookTypes';
import { flameField, NEAR_CELLS } from './volume/flameField';
import { leanField, withLean } from './volume/flameLean';
import { NoiseMaker } from './volume/noise3d';
import { carryOver, LEVELS, lightSmoke, REFERENCE, smokeFromAir, smokeFromPuffs, TRACE, type SmokeField } from './volume/smokeField';
import { smokeSources, smokeTones } from './volume/smokeKinds';

/** The new smoke comes in over this many seconds, as today's puffs do. */
const FADE_S = 1.2;

export class LookFields {
  /** Cells with flames now; 0 when nothing burns or no look asked. */
  flames = 0;
  /** The smoke now, or null. */
  smoke: SmokeField | null = null;
  /** The longest single piece of work on the processor for the last snapshot (ms): one frame waits that long. */
  dataMs = 0;
  /** What is still to do for the last snapshot, one piece for each frame. */
  private pieces: (() => void)[] = [];
  private readonly noise = new NoiseMaker();
  private noiseState: 'no' | 'yes' | 'done' = 'no';
  private readonly noiseTex: THREE.Data3DTexture;
  private ground: THREE.DataTexture | null = null;
  private groundOf: object | null = null;
  private time: THREE.DataTexture;
  private body: THREE.DataTexture;
  private free: THREE.DataTexture;
  private near: THREE.DataTexture;
  private leanMost: number | null = null;
  private smokeTex: THREE.Data3DTexture;
  private smokeGround: THREE.DataTexture;
  private mix = 1;
  private sunKey = '';
  private gone = false;
  private readonly toSun = new THREE.Vector3(0, 0, 1);
  readonly u: Record<string, THREE.IUniform>;

  constructor() {
    this.noiseTex = new THREE.Data3DTexture(this.noise.data, this.noise.size, this.noise.size, this.noise.size);
    this.noiseTex.format = THREE.RGBAFormat;
    this.noiseTex.minFilter = this.noiseTex.magFilter = THREE.LinearFilter;
    this.noiseTex.wrapS = this.noiseTex.wrapT = this.noiseTex.wrapR = THREE.RepeatWrapping;
    this.noiseTex.unpackAlignment = 1;
    this.time = floats(new Float32Array(4), 1, 1, THREE.RGBAFormat);
    this.body = floats(new Float32Array(4), 1, 1, THREE.RGBAFormat);
    this.free = floats(new Float32Array([1e6, 0, 0, 0]), 1, 1, THREE.RGBAFormat);
    this.near = floats(new Float32Array(1), 1, 1, THREE.RedFormat, THREE.NearestFilter);
    this.smokeGround = floats(new Float32Array(4), 1, 1, THREE.RGBAFormat);
    this.smokeTex = bytes3d(new Uint8Array(4), 1, 1, 1);
    const v = (value: unknown): THREE.IUniform => ({ value });
    this.u = {
      uNoise: v(this.noiseTex), uGround: v(null), uGroundPlace: v(new THREE.Vector4(0, 0, 1, 1)),
      uFlameTime: v(this.time), uFlameBody: v(this.body), uFree: v(this.free), uNear: v(this.near), uNearReach: v(1), uFlamePlace: v(new THREE.Vector4(0, 0, 1, 1)),
      uFlameZero: v(0), uTallest: v(0), uFlameHeat: v(0), uLeastAngle: v(0), uLean: v(new THREE.Vector2()), uLeanOn: v(false), uLeanMost: v(0),
      uSmoke: v(this.smokeTex), uSmokeGround: v(this.smokeGround), uSmokePlace: v(new THREE.Vector4(0, 0, 1, 1)), uSmokeTop: v(1), uSmokeMix: v(1),
      uBoxLow: v(new THREE.Vector3()), uBoxHigh: v(new THREE.Vector3()), uDrift: v(new THREE.Vector3()),
    }; // prettier-ignore
  }

  /** The noise, made a few milliseconds at a time between the frames: a slow map does not make a look wait longer. True when it can be read. */
  noiseReady(): boolean {
    if (this.noiseState === 'no') {
      this.noiseState = 'yes';
      this.makeNoise();
    }
    return this.noiseState === 'done';
  }

  private makeNoise(): void {
    if (this.gone) return;
    if (this.noise.step(4)) {
      this.noiseState = 'done';
      this.noiseTex.needsUpdate = true;
    } else setTimeout(() => this.makeNoise(), 0);
  }

  /** A new snapshot, a new scenario, or other needs. The flames are there at once; call `next` once a frame for the rest while `busy`. */
  data(inside: SceneInside, snap: SimSnapshot, needs: ReadonlySet<FieldName>): void {
    this.dataMs = 0;
    this.pieces = [() => this.groundAndFlames(inside, snap, needs)];
    if (needs.has('smoke')) {
      let f: SmokeField | null = null;
      this.pieces.push(() => (f = this.smokeOf(inside, snap, needs.has('smokeKinds'))), () => this.setSmoke(inside, f));
    } else this.smoke = null;
    this.next();
  }

  get busy(): boolean {
    return this.pieces.length > 0;
  }

  next(): void {
    const t0 = performance.now();
    this.pieces.shift()?.();
    this.dataMs = Math.max(this.dataMs, performance.now() - t0);
  }

  private groundAndFlames(inside: SceneInside, snap: SimSnapshot, needs: ReadonlySet<FieldName>): void {
    if (inside.hf && this.groundOf !== inside.hf) {
      this.groundOf = inside.hf;
      this.ground?.dispose();
      const g = inside.hf.grid;
      this.ground = floats(inside.hf.elevation as Float32Array<ArrayBuffer>, g.nx, g.ny, THREE.RedFormat);
      this.u.uGround!.value = this.ground;
      (this.u.uGroundPlace!.value as THREE.Vector4).set(g.x0 - g.cellSize / 2, g.y0 - g.cellSize / 2, g.nx * g.cellSize, g.ny * g.cellSize);
      this.smoke = null;
    }
    if (needs.has('flames')) this.setFlames(snap.fire, inside.fuel, inside.timeFrom, inside.timeTo);
    else this.flames = 0;
    this.setLean(inside, snap, needs.has('leanWind'), needs.has('leanSlope'));
  }

  /** Before each drawn frame. */
  step(inside: SceneInside, clock: number, dt: number): void {
    this.u.uLeastAngle!.value = inside.flames.uniforms.uMinAngle!.value;
    (this.u.uLean!.value as THREE.Vector2).copy(inside.flames.uniforms.uLean!.value as THREE.Vector2);
    this.u.uLeanMost!.value = this.leanMost ?? (this.u.uLean!.value as THREE.Vector2).length();
    this.mix = Math.min(1, this.mix + dt / FADE_S);
    this.u.uSmokeMix!.value = this.mix;
    if (!this.smoke) return;
    const [ua, va] = inside.sampler?.ambient ?? [0, 0];
    (this.u.uDrift!.value as THREE.Vector3).set(ua * clock, va * clock, 5 * clock);
    if (this.readSun(inside)) {
      lightSmoke(this.smoke, [this.toSun.x, this.toSun.y, this.toSun.z]);
      this.smokeTex.needsUpdate = true;
    }
  }

  private setFlames(fire: FireField, fuel: FuelMap | null, from: number, to: number): void {
    const f = flameField(fire, Math.min(from, to), to, fuel);
    this.flames = f.cells;
    this.u.uTallest!.value = f.tallest;
    this.u.uFlameHeat!.value = f.cells > 0 ? 0.35 + 0.65 * f.heat : 0;
    if (f.cells === 0) return;
    this.time = this.swap('uFlameTime', this.time, f.time, f.width, f.height, THREE.RGBAFormat);
    this.body = this.swap('uFlameBody', this.body, f.body, f.width, f.height, THREE.RGBAFormat);
    this.free = this.swap('uFree', this.free, withLean(f.free, f.freeW, f.freeH, null), f.freeW, f.freeH, THREE.RGBAFormat);
    this.near = this.swap('uNear', this.near, f.near, f.nearW, f.nearH, THREE.RedFormat, THREE.NearestFilter);
    this.u.uNearReach!.value = NEAR_CELLS * fire.grid.cellSize;
    this.u.uFlameZero!.value = f.zero;
    (this.u.uFlamePlace!.value as THREE.Vector4).set(...f.place);
  }

  private setLean(inside: SceneInside, snap: SimSnapshot, local: boolean, gully: boolean): void {
    const { hf, sampler } = inside;
    const on = (local || gully) && this.flames > 0 && hf !== null && sampler !== null;
    this.u.uLeanOn!.value = on;
    this.leanMost = null;
    if (!on) return;
    const place = (this.u.uFlamePlace!.value as THREE.Vector4).toArray() as [number, number, number, number];
    const f = leanField(snap.fire, snap.layers, place, { local, gully }, sampler.ambient, (x, y, out) => sampler.surfaceWind(x, y, out), (x, y) => hf.heightAt(x, y));
    const image = this.free.image as unknown as { data: Float32Array<ArrayBuffer>; width: number; height: number };
    image.data = withLean(image.data, image.width, image.height, f, 1 + (f.most * 0.85 * 1.6 * (this.u.uTallest!.value as number) * image.width) / place[2]);
    this.free.needsUpdate = true;
    this.leanMost = f.most;
  }

  private smokeOf(inside: SceneInside, snap: SimSnapshot, kinds: boolean): SmokeField | null {
    const air = snap.atmosphere;
    const sources = kinds && air && airHas(air, 'smoke') ? smokeSources(snap.fire, inside.fuel, snap.moisture, air, snap.time) : null;
    let f = air ? smokeFromAir(air, inside.atmBase, sources && smokeTones(air, sources, TRACE * REFERENCE)) : null;
    if (!f && inside.hf && inside.sampler) {
      const c = fireCentroid(snap.fire, snap.time);
      const hf = inside.hf;
      const groundAt = (x: number, y: number): number => hf.heightAt(x, y);
      if (c) f = smokeFromPuffs(plumeColumn({ x: c.x, y: c.y, ground: hf.heightAt(c.x, c.y) }, c.maxIntensity, inside.sampler), groundAt);
    }
    return f;
  }

  private setSmoke(inside: SceneInside, f: SmokeField | null): void {
    if (!f || f.nx === 0) {
      this.smoke = null;
      return;
    }
    this.mix = carryOver(f, this.smoke, this.mix) ? 0 : 1;
    this.smoke = f;
    this.readSun(inside);
    lightSmoke(f, [this.toSun.x, this.toSun.y, this.toSun.z]);
    this.smokeTex.dispose();
    this.smokeTex = bytes3d(f.data, f.nx, f.ny, LEVELS);
    this.u.uSmoke!.value = this.smokeTex;
    const columns = new Float32Array(f.nx * f.ny * 4);
    for (let c = 0; c < f.ground.length; c++) columns.set([f.ground[c]!, f.calm[c]!], c * 4);
    this.smokeGround = this.swap('uSmokeGround', this.smokeGround, columns, f.nx, f.ny, THREE.RGBAFormat);
    (this.u.uSmokePlace!.value as THREE.Vector4).set(...f.place);
    this.u.uSmokeTop!.value = f.top;
    let low = Infinity;
    let high = -Infinity;
    for (const g of f.ground) {
      low = Math.min(low, g);
      high = Math.max(high, g);
    }
    (this.u.uBoxLow!.value as THREE.Vector3).set(f.box[0], f.box[2], low - 60);
    (this.u.uBoxHigh!.value as THREE.Vector3).set(f.box[1], f.box[3], high + f.box[5]);
  }

  private readSun(inside: SceneInside): boolean {
    const s = inside.sky.uniforms.uSunDir!.value as THREE.Vector3;
    this.toSun.set(s.x, -s.z, s.y);
    const key = `${s.x.toFixed(2)} ${s.y.toFixed(2)} ${s.z.toFixed(2)}`;
    const changed = key !== this.sunKey;
    this.sunKey = key;
    return changed;
  }

  private swap(name: string, old: THREE.DataTexture, data: Float32Array<ArrayBuffer>, w: number, h: number, format: THREE.PixelFormat, filter: THREE.MagnificationTextureFilter = THREE.LinearFilter): THREE.DataTexture {
    const image = old.image as { data: Float32Array; width: number; height: number };
    if (image.width === w && image.height === h) {
      image.data = data;
      old.needsUpdate = true;
      return old;
    }
    old.dispose();
    const t = floats(data, w, h, format, filter);
    this.u[name]!.value = t;
    return t;
  }

  dispose(): void {
    this.gone = true;
    for (const t of [this.noiseTex, this.ground, this.time, this.body, this.free, this.near, this.smokeTex, this.smokeGround]) t?.dispose();
  }
}

function floats(data: Float32Array<ArrayBuffer>, w: number, h: number, format: THREE.PixelFormat, filter: THREE.MagnificationTextureFilter = THREE.LinearFilter): THREE.DataTexture {
  const t = new THREE.DataTexture(data, w, h, format, THREE.FloatType);
  t.minFilter = t.magFilter = filter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}

function bytes3d(data: Uint8Array<ArrayBuffer>, w: number, h: number, d: number): THREE.Data3DTexture {
  const t = new THREE.Data3DTexture(data, w, h, d);
  t.format = THREE.RGBAFormat;
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}
