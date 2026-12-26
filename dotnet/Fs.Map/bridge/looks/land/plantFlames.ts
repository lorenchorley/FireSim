/**
 * H3 [flames that fit the plants]: low quick flames in grass, thicker ones in shrubs, thin ones that climb the bark, and flames in the
 * crown of a tree when the simulated fire is a crown fire. They stand only at plants that the simulated fire has reached
 * (plantFire.ts), and are never higher than it says. Pictures of flames are not used: the shape comes from the shared noise.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, TodayPart } from '../lookTypes';
import type { LookFields } from '../fields';
import type { LookId } from '../looks';
import { VegGroup } from '../../../../../src/render/vegetationPlacement';
import { NEVER } from './plantFire';
import { lightOf } from './landInside';
import { isLow, type PlantStore } from './plantStore';
import { FLAMES_FRAG, FLAMES_VERT } from './plantFlamesGlsl';

export const FlameKind = { Grass: 0, Shrub: 1, Bark: 2, Crown: 3 } as const;
/** How long each kind stands at one plant (s of the simulation). Decoration; the start is simulated. */
export const LASTS = [50, 100, 90, 95] as const;
const MOST = { high: 2600, medium: 1400, low: 600 } as const;
/** Flames smaller than this on the screen (pixels) are left to the flames of the front. */
const LEAST_PX = 5;

/**
 * The flames of the plants that burn at some moment between two times: four numbers each (plant, kind, number of the flame, 0), the
 * nearest plants first, at most `most`.
 */
export function flamesOf(store: Pick<PlantStore, 'count' | 'places' | 'kinds' | 'fire'>, from: number, to: number, camera: readonly [number, number, number], pxPerRad: number, most: number): number[] {
  const burning: { i: number; d: number }[] = [];
  for (let i = 0; i < store.count; i++) {
    const a = store.fire[i * 4]!;
    if (a === NEVER || a > to || a < from - LASTS[1]) continue;
    const d = Math.hypot(store.places[i * 4]! - camera[0], store.places[i * 4 + 1]! - camera[1], store.places[i * 4 + 2]! - camera[2]);
    if ((store.places[i * 4 + 3]! / Math.max(d, 1)) * pxPerRad >= LEAST_PX) burning.push({ i, d });
  }
  burning.sort((a, b) => a.d - b.d);
  const out: number[] = [];
  for (const { i, d } of burning) {
    const group = store.kinds[i]! as VegGroup;
    const px = (store.places[i * 4 + 3]! / Math.max(d, 1)) * pxPerRad;
    const put = (kind: number, n: number): void => {
      for (let k = 0; k < n; k++) out.push(i, kind, k, 0);
    };
    if (group === VegGroup.Grass) put(FlameKind.Grass, 1);
    else if (isLow(group)) put(FlameKind.Shrub, px > 60 ? 3 : 1);
    else {
      put(FlameKind.Bark, px > 60 ? 2 : 1);
      if (store.fire[i * 4 + 2]! >= 3) put(FlameKind.Crown, px > 150 ? 9 : px > 40 ? 5 : 2);
    }
    if (out.length >= most * 4) break;
  }
  return out.slice(0, most * 4);
}

export class PlantFlamesLook implements Look {
  readonly ids: readonly LookId[] = ['h3'];
  readonly group = new THREE.Group();
  private on = false;
  private state: 'no' | 'compiling' | 'done' = 'no';
  private readonly geometry = new THREE.InstancedBufferGeometry();
  private readonly materials: THREE.ShaderMaterial[];
  private readonly u: Record<string, THREE.IUniform> = {};
  private made: { fire: number; serial: number; from: number; to: number; at: THREE.Vector3 } | null = null;
  private camera: THREE.Camera | null = null;
  flames = 0;

  constructor(private readonly inside: SceneInside, private readonly store: PlantStore, view: Record<string, THREE.IUniform>, private readonly fields: LookFields, private readonly tier: 'low' | 'medium' | 'high' = 'high') {
    this.group.name = 'look-plant-flames';
    this.group.visible = false;
    const card = new THREE.PlaneGeometry(2, 1);
    card.translate(0, 0.5, 0);
    this.geometry.setIndex(card.getIndex());
    this.geometry.setAttribute('position', card.getAttribute('position'));
    this.geometry.setAttribute('aFlame', new THREE.InstancedBufferAttribute(new Float32Array(MOST[tier] * 4), 4));
    this.geometry.instanceCount = 0;
    const uniforms = { ...this.u, ...store.u, uNoise: view.uNoise!, uLean: view.uLean!, uLookClock: view.uClock!, uLasts: { value: [...LASTS] } };
    // Light first; then only the depth of the thick part, so that smoke behind a burning tree is not drawn over its flames.
    this.materials = [false, true].map((depth) => {
      const m = new THREE.ShaderMaterial({
        vertexShader: FLAMES_VERT, fragmentShader: FLAMES_FRAG, uniforms: { ...uniforms, uCore: { value: depth } }, toneMapped: false, side: THREE.DoubleSide, transparent: true, depthWrite: depth, colorWrite: !depth,
        blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor,
      }); // prettier-ignore
      const mesh = new THREE.Mesh(this.geometry, m);
      mesh.frustumCulled = false;
      mesh.renderOrder = depth ? 5.2 : 5.1;
      this.group.add(mesh);
      return m;
    });
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = on.has('h3');
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    const { inside } = this;
    if (!this.on || !inside.vegetation || !this.store.update(inside)) return false;
    const light = lightOf(inside);
    if (!light) return false;
    this.camera = camera;
    for (const from of [light, inside.vegetation.uniforms]) {
      for (const k of ['uVex', 'uTime', 'uExposure', 'uFogColour', 'uFogDensity', 'uTopFade', 'uSway', 'uWindDir', 'uSwayAmp', 'uClock', 'uPxPerRad']) {
        if (!from[k]) continue;
        for (const m of this.materials) (m.uniforms[k] ??= { value: null }).value = from[k]!.value;
      }
    }
    if (this.state === 'no') {
      this.state = 'compiling';
      this.group.visible = true;
      const ready = renderer.compileAsync(this.group, camera, inside.scene);
      this.group.visible = false;
      void ready.then(() => (this.state = 'done'));
    }
    return this.fields.noiseReady() && this.state === 'done';
  }

  light(): void {
    const { inside, store } = this;
    if (this.group.parent !== inside.scene) inside.scene.add(this.group);
    this.group.visible = inside.layers.flames && inside.vegetation!.group.visible;
    if (!this.group.visible) return;
    const from = Math.min(inside.timeFrom, inside.timeTo);
    const to = inside.timeTo;
    const cam = this.camera!.position;
    const m = this.made;
    if (!m || m.fire !== store.fireSerial || m.serial !== store.serial || m.from !== from || m.to !== to || m.at.distanceTo(cam) > 25) {
      this.made = { fire: store.fireSerial, serial: store.serial, from, to, at: cam.clone() };
      const vex = this.materials[0]!.uniforms.uVex!.value as number;
      const list = flamesOf(store, from, to, [cam.x, -cam.z, cam.y / vex], inside.vegetation!.uniforms.uPxPerRad!.value as number, MOST[this.tier]);
      const a = this.geometry.getAttribute('aFlame') as THREE.InstancedBufferAttribute;
      a.array.set(list);
      a.needsUpdate = true;
      this.flames = this.geometry.instanceCount = list.length / 4;
    }
    this.group.visible = this.flames > 0;
  }

  march(): void {
    this.group.visible = false;
  }

  get moving(): boolean {
    return this.on && this.flames > 0;
  }

  dispose(): void {
    this.group.removeFromParent();
    this.geometry.dispose();
    for (const m of this.materials) m.dispose();
  }
}
