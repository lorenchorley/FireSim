/**
 * H18 [wind in grass and trees] and, with it, G18 [wind you can see]. The plants bend in their own shaders (plantWind.ts); here are the waves
 * of bent grass on open ground, the leaves and the dust, and the ribbons of G18. All follow the simulated wind near the ground.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import { GROUND_READ } from '../fieldsGlsl';
import { fuelOf, groundOf } from '../ground/groundInside';
import type { ComposePiece, Look, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import { FlyingLeaves } from './flyingLeaves';
import { lightOf } from './landInside';
import { WIND_READ, type PlantWind } from './plantWind';
import { windPlaces } from './windPlaces';
import { WindRibbons } from './windRibbons';

const LEAVES = { high: 900, medium: 500, low: 250 } as const;
const RIBBONS = { high: 56, medium: 36, low: 20 } as const;

/** Bent stalks show their pale side: a gust is a pale wave, the grass between two gusts is darker. Only on the ground itself, not on what stands there. */
const WAVES = /* glsl */ `
uniform float h18Waves;
uniform sampler2D h18Places;
uniform vec4 h18PlacesAt;
vec3 h18Grass(vec3 c, vec3 p, float dist) {
  if (h18Waves <= 0.0) return c;
  float grass = textureLod(h18Places, (p.xy - h18PlacesAt.xy) / h18PlacesAt.zw, 0.0).r * (1.0 - smoothstep(0.8, 2.0, p.z - groundAt(p.xy))) * (1.0 - smoothstep(1500.0, 4000.0, dist));
  if (grass <= 0.01) return c;
  float much = grass * smoothstep(1.5, 12.0, length(windAt(p.xy))) * h18Waves;
  return c * mix(vec3(1.0), mix(vec3(0.76, 0.79, 0.77), vec3(1.28, 1.23, 1.12), gustAt(p.xy)), much);
}
`;

export class WindLook implements Look {
  readonly ids: readonly LookId[] = ['h18', 'g18'];
  readonly group = new THREE.Group();
  readonly compose: ComposePiece;
  private on: ReadonlySet<LookId> = new Set();
  private state: 'no' | 'compiling' | 'done' = 'no';
  private leaves: FlyingLeaves | null = null;
  private ribbons: WindRibbons | null = null;
  private camera: THREE.Camera | null = null;
  private last = 0;
  private places: THREE.DataTexture;
  private placesOf: { fuel: unknown; fire: unknown; time: number } | null = null;
  private readonly u: Record<string, THREE.IUniform> = {};

  constructor(private readonly inside: SceneInside, private readonly view: Record<string, THREE.IUniform>, private readonly wind: PlantWind, private readonly tier: 'low' | 'medium' | 'high' = 'high') {
    this.group.name = 'look-wind';
    this.group.visible = false;
    this.places = bytes(new Uint8Array(4), 1, 1);
    this.compose = {
      glsl: [GROUND_READ, WIND_READ, WAVES],
      uniforms: { ...wind.u, h18Waves: { value: 0 }, h18Places: { value: this.places }, h18PlacesAt: { value: new THREE.Vector4(0, 0, 1, 1) } },
      surface: 'h18Grass',
    };
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = on;
    this.wind.setOn(on.has('h18'));
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    const { inside } = this;
    // G18 is a part of H18: alone it draws nothing, and is nothing to wait for.
    if (!this.on.has('h18')) return true;
    if (!inside.vegetation || !inside.hf || !inside.sampler) return false;
    const light = lightOf(inside);
    if (!light) return false;
    this.camera = camera;
    // A new scenario brings new uniforms.
    for (const k of Object.keys(light)) (this.u[k] ??= { value: null }).value = light[k]!.value;
    (this.u.uPxPerRad ??= { value: 1000 }).value = inside.vegetation.uniforms.uPxPerRad!.value;
    if (this.state === 'no') {
      this.state = 'compiling';
      const shared = { ...this.u, ...this.wind.u, uGround: this.view.uGround!, uGroundPlace: this.view.uGroundPlace!, uWindPlaces: this.compose.uniforms.h18Places!, uWindPlacesAt: this.compose.uniforms.h18PlacesAt! };
      this.leaves = new FlyingLeaves(shared, LEAVES[this.tier]);
      this.ribbons = new WindRibbons(shared, RIBBONS[this.tier]);
      this.group.add(this.leaves.mesh, this.ribbons.mesh);
      this.group.visible = true;
      const ready = prepareShaders(renderer, new THREE.Scene().add(this.group), camera);
      this.group.visible = false;
      void ready.then(() => (this.state = 'done'));
    }
    return this.state === 'done';
  }

  light(): void {
    const { inside, wind } = this;
    const waves = this.compose.uniforms.h18Waves!;
    waves.value = 0;
    this.group.visible = false;
    if (!this.on.has('h18')) return;
    const { hf, sampler } = inside;
    const now = performance.now();
    const calm = !!inside.motionQuery?.matches;
    const dt = this.last && !inside.heldStill ? Math.min(0.1, (now - this.last) / 1000) : 0;
    this.last = now;
    wind.step(sampler, dt, calm, !inside.measuring);
    const fuel = fuelOf(inside);
    // A coloured layer shows values: no light, leaf or ribbon lies over its colours (rule 3).
    if (!hf || !sampler || !fuel || !inside.snap || this.layerShown) return;
    this.fillPlaces(fuel);
    waves.value = 1;
    if (this.group.parent !== inside.scene) inside.scene.add(this.group);
    this.group.visible = true;
    const at = this.camera!.position;
    const vex = this.u.uVex!.value as number;
    const eye = [at.x, -at.z, at.y / vex - hf.heightAt(at.x, -at.z)] as const;
    const here = [0, 0];
    sampler.surfaceWind(eye[0], eye[1], here);
    this.leaves!.step(eye, here, calm ? 0 : dt);
    this.leaves!.mesh.visible &&= !calm;
    if (!this.on.has('g18')) this.ribbons!.mesh.visible = false;
    else {
      const m = this.camera!.matrixWorld.elements;
      const long = Math.hypot(m[8]!, m[10]!) || 1;
      this.ribbons!.step(wind.u.uWindClock!.value as number, wind.serial, calm || dt === 0, eye, [-m[8]! / long, m[10]! / long], (x, y, out) => sampler.surfaceWind(x, y, out), (x, y) => hf.heightAt(x, y));
    }
  }

  march(): void {
    this.group.visible = false;
  }

  private get layerShown(): boolean {
    const u = groundOf(this.inside)?.uniforms;
    return ((u?.uOverlayScale?.value as THREE.Vector4 | undefined)?.z ?? 0) >= 0.5 || ((u?.uPlainBase?.value as number | undefined) ?? 0) >= 0.5;
  }

  private fillPlaces(fuel: NonNullable<SceneInside['fuel']>): void {
    const { fire, time } = this.inside.snap!;
    const p = this.placesOf;
    if (p && p.fuel === fuel && p.fire === fire && p.time === time) return;
    this.placesOf = { fuel, fire, time };
    const g = fuel.grid;
    const data = windPlaces(fuel, fire, time);
    const image = this.places.image as unknown as { data: Uint8Array; width: number; height: number };
    if (image.width === g.nx && image.height === g.ny) {
      image.data = data;
      this.places.needsUpdate = true;
    } else {
      this.places.dispose();
      this.places = this.compose.uniforms.h18Places!.value = bytes(data, g.nx, g.ny);
    }
    (this.compose.uniforms.h18PlacesAt!.value as THREE.Vector4).set(g.x0 - g.cellSize / 2, g.y0 - g.cellSize / 2, g.nx * g.cellSize, g.ny * g.cellSize);
  }

  get moving(): boolean {
    return this.on.has('h18') && this.wind.moving;
  }

  dispose(): void {
    this.group.removeFromParent();
    this.leaves?.dispose();
    this.ribbons?.dispose();
    this.places.dispose();
  }
}

function bytes(data: Uint8Array<ArrayBuffer>, w: number, h: number): THREE.DataTexture {
  const t = new THREE.DataTexture(data, w, h, THREE.RGBAFormat, THREE.UnsignedByteType);
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}
