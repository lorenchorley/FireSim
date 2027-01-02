/**
 * G19 [real sky], H9 [the day turned to night by smoke] and J6 [copper light]: one sky with the right light.
 * G19 takes the height of the sun, the clouds and the humidity from the simulation, and computes from them the sky, the sunlight on
 * ground, trees and smoke, and the haze before far ground. H9 and J6 take the simulated smoke: H9 leaves on each place only the light that
 * comes through it, J6 gives that light its colour. What is decoration is listed in LOOKS.md.
 * J16 [cliff country at sunset] is G19 while the sun is low, for a computer that does without it in the day. G10 [inside the smoke]
 * adds the smoke around the eye, H8 [sunbeams] breaks the sunlight in the smoke at ridges, J3 [the range at night] gives smoke and
 * cloud the red light of the fire.
 *
 * The materials of src/render get the light of G19 for the one drawing of the scene; `march`, which follows it, puts today's values back.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { LookFields } from '../fields';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import type { ComposePiece, FieldName, Look, TodayPart } from '../lookTypes';
import type { SmokeField } from '../volume/smokeField';
import { luminance, SKY_H, SKY_W, type Rgb } from './airLight';
import { DaylightMaker, hazeOf, SUN_STEP, SUN_STEP_HIGH, underClouds, type Daylight } from './daylight';
import { DOME_FRAG, DOME_VERT, SKY_BLOCKS } from './skyGlsl';
import { fireLight, nearestFire, type FireLight } from './fireLight';
import { eyeLoss, groundLoss, lossAt, LOST, SMOKE_TINT } from './smokeShade';
import { sunTop } from './sunTop';
import { DARKNESS } from '../volume/smokeField';

/** Light of a clear night without a moon on the sky, and on the ground (today's night light). */
const NIGHT_SKY: Rgb = [0.0045, 0.0075, 0.0175];
const NIGHT_LIGHT: Rgb = [0.034, 0.062, 0.160];
/** The eye gets used to a change of light in about this many seconds. */
const USED_TO_S = 0.8;
/** Under smoke the eye opens, but never so far that night becomes day. */
const OPENS = 0.38;
const OPENS_MOST = 1.5;
/** J16 alone draws the sky of G19 with the sun between these heights (degrees). */
const LOW_SUN = [-6, 14] as const;
/** Smoke at the eye, as a part of the simulated thickness 1, from which on G10 begins and is complete. */
const IN_SMOKE = [0.02, 0.12] as const;
/** G10 is for a person on the ground. Between these heights of the eye over the ground (m) it thins to this part: from above, its pale banks hid the flames. */
const FROM_ABOVE = [10, 50] as const;
const LEFT_ABOVE = 0.25;
/** Power of a fire (MW) that lights smoke and cloud as strongly as they are ever lit. */
const GREAT_FIRE = 3000;

export class SkyLook implements Look {
  readonly ids: readonly LookId[] = ['g19', 'h9', 'j6', 'g10', 'h8', 'j3', 'j16'];
  readonly compose: ComposePiece;
  private always = false;
  private lowSun = false;
  /** The sky of the look is drawn in this frame: G19, or J16 with a low sun. */
  private skyOn = false;
  private inside = false;
  private beams = false;
  private red = false;
  private inSmoke = 0;
  private fire: { of: unknown; light: FireLight | null; eye: THREE.Vector2; near: [number, number] } = { of: null, light: null, eye: new THREE.Vector2(Infinity, 0), near: [0, 0] };
  private top: { of: unknown; key: string; texture: THREE.DataTexture | null } = { of: null, key: '', texture: null };
  private dark = false;
  private copper = false;
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private readonly dome: THREE.Mesh;
  private readonly material: THREE.RawShaderMaterial;
  private readonly table: THREE.DataTexture;
  private readonly u: Record<string, THREE.IUniform>;
  private readonly maker = new DaylightMaker();
  private day: Daylight | null = null;
  private dayKey = '';
  private lossOf: { smoke: SmokeField | null; key: string } = { smoke: null, key: '' };
  private loss: THREE.DataTexture;
  private eye = { sun: 0, sky: 0 };
  private lastMs = 0;
  private settling = false;
  private readonly kept: (() => void)[] = [];
  /** Time on the processor for the last sky, the last shade and the last shadow of the land (ms). */
  readonly times = { sky: 0, shade: 0, beams: 0 };

  constructor(view: Record<string, THREE.IUniform>, private readonly fields: LookFields) {
    const v = (value: unknown): THREE.IUniform => ({ value });
    this.table = floats(new Float32Array(SKY_W * 2 * SKY_H * 4), SKY_W * 2, SKY_H);
    this.loss = floats(new Float32Array(4), 1, 1);
    this.u = {
      uSkyTable: v(this.table), uSkySun: v(new THREE.Vector3(0, 0, 1)), uSkyGain: v(new THREE.Vector3(1, 1, 1)), uSkyNight: v(new THREE.Vector3()),
      uCover: v(0), uCloudSun: v(new THREE.Vector3()), uCloudSky: v(new THREE.Vector3()), uFarGround: v(new THREE.Vector3()), uHazeLoss: v(new THREE.Vector3()), uEyeHigh: v(1),
      uSkyAir: v(false), uSkyDay: v(false), uSkyDisc: v(new THREE.Vector4()), uSkyLoss: v(this.loss), uSkySunPart: v(new THREE.Vector3(1, 1, 1)), uSkySkyPart: v(new THREE.Vector3(1, 1, 1)), uInside: v(0), uInsideSun: v(new THREE.Vector3()), uInsideSky: v(new THREE.Vector3()), uInsideFire: v(new THREE.Vector4()), uCloudFire: v(new THREE.Vector4()), uSkyOpen: v(1), uSkyTint: v(new THREE.Vector4(1, 1, 1, 1)),
    }; // prettier-ignore
    this.u.uSkyHaze = this.u.uHazeLoss!;
    this.material = new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: DOME_VERT, fragmentShader: DOME_FRAG, uniforms: { ...view, ...this.u }, side: THREE.BackSide, depthWrite: false });
    this.dome = new THREE.Mesh(new THREE.SphereGeometry(1000, 32, 16), this.material);
    this.dome.frustumCulled = false;
    this.dome.renderOrder = -10;
    this.dome.name = 'look-sky';
    this.compose = { glsl: SKY_BLOCKS, uniforms: this.u, surface: 'skyGround', over: 'skyDisc' };
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.always = on.has('g19');
    this.lowSun = on.has('j16');
    this.skyOn = this.always;
    this.inside = on.has('g10');
    this.beams = on.has('h8');
    this.red = on.has('j3');
    this.dark = on.has('h9');
    this.copper = on.has('j6');
    const [r, g, b] = this.copper ? SMOKE_TINT : [1, 1, 1];
    (this.u.uSkyTint!.value as THREE.Vector4).set(r!, g!, b!, this.dark ? 1 : 0);
  }

  needs(): readonly FieldName[] {
    // Also for the sky alone: smoke hides the sun.
    return ['smoke'];
  }

  /** Asked after `light`. */
  replaces(): readonly TodayPart[] {
    return this.skyOn ? ['sky'] : [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      const scene = new THREE.Scene();
      scene.add(new THREE.Mesh(this.dome.geometry, this.material));
      void prepareShaders(renderer, scene, camera).then(() => (this.compiling = 'done'));
    }
    return this.fields.noiseReady() && this.compiling === 'done';
  }

  light(view: Record<string, THREE.IUniform>, inside: SceneInside): void {
    this.putBack();
    const now = performance.now();
    const dt = Math.min(0.25, (now - this.lastMs) / 1000);
    this.lastMs = now;
    const night = view.uNight!.value as number;
    const toSun = this.toSun(view.uToSun!.value as THREE.Vector3, night);
    set(this.u.uSkySun!, toSun);
    const height = (Math.asin(Math.min(1, Math.max(-1, toSun[2]))) * 180) / Math.PI;
    this.skyOn = this.always || (this.lowSun && height > LOW_SUN[0] && height < LOW_SUN[1]);
    const smoke = inside.layers.smoke ? this.fields.smoke : null;
    this.shade(smoke, toSun, view.uCameraPlace!.value as THREE.Vector3, dt);
    // The coloured layers keep the colours of their keys: while one is shown the ground stays as today draws it.
    const coloured = inside.layers.overlay !== 'none' || inside.layers.zones || (inside.layers.vegetation && inside.layers.canopyStyle === 'coded');
    // The setting "Night lighting" lights the map from a sun of its own after dark: then only that part of the light is left to the sky.
    const own = coloured ? 0 : ((inside.u.uShadowGain?.value as number | undefined) ?? 1);

    let sun = rgb(view.uSunLight!.value as THREE.Color);
    let sky = rgb(view.uSkyLight!.value as THREE.Color);
    if (this.skyOn) {
      const day = this.daylight(inside, toSun);
      sun = day.sun;
      sky = day.sky.map((x, c) => x + NIGHT_LIGHT[c]! * night) as Rgb;
      this.lightScene(inside, sun, sky, day.ground, own, coloured);
      const cover = Math.min(1, Math.max(0, (inside.snap?.stats?.weather?.cloudCover ?? 0) / 100));
      this.u.uCover!.value = cover;
      set(this.u.uCloudSun!, sun.map((x) => x * 0.75));
      set(this.u.uCloudSky!, sky.map((x) => x * 1.25));
      set(this.u.uFarGround!, day.far.map((x, c) => x + NIGHT_SKY[c]! * 0.25 * night));
      const hf = inside.hf;
      this.u.uEyeHigh!.value = Math.max(0.15, ((view.uCameraPlace!.value as THREE.Vector3).z - (hf ? lowest(hf.elevation as Float32Array) : 0)) / 1000);
      set(this.u.uSkyNight!, NIGHT_SKY.map((x) => x * night));
      const h = this.maker.haze;
      set(this.u.uHazeLoss!, h);
      // The smoke knows one colour and one thickness of haze (fogPart in viewGlsl.ts): the same loss as here at 8 km.
      (view.uFogColour!.value as THREE.Color).setRGB(...(day.horizon.map((x, c) => (x + NIGHT_SKY[c]! * night) / (view.uLightExposure!.value as number)) as Rgb));
      view.uFogDensity!.value = Math.sqrt(8 * h[1]) / 8000;
      const seen = this.eye.sun;
      const clear = 1 - 0.97 * smoothstep(0.35, 0.95, cover);
      const d = this.u.uSkyDisc!.value as THREE.Vector4;
      const disc = day.table.sun.map((x, c) => 1 - Math.exp(-x * 300 * clear * Math.exp(-seen * SMOKE_TINT[c]!)));
      d.set(disc[0]!, disc[1]!, disc[2]!, toSun[2] > -0.02 ? 1 : 0);
      this.dome.visible = true;
      if (this.dome.parent !== inside.scene) inside.scene.add(this.dome);
    } else (this.u.uSkyDisc!.value as THREE.Vector4).set(0, 0, 0, 0);

    // Light under the smoke at the eye: everything seen from here is brighter for an eye that is used to the dark.
    // `night` ends at 12 degrees under the horizon: the last glow is gone there, or it would stay all night.
    const dusk = 1 - smoothstep(0.6, 1, night);
    const day = this.dark || this.copper;
    const bySun = this.left(this.eye.sun);
    const bySky = this.left(this.eye.sky);
    const at = (c: number): number => (sun[c]! * 0.7 * bySun[c]! + sky[c]! * bySky[c]!) / Math.max(1e-6, sun[c]! * 0.7 + sky[c]!);
    const dim: Rgb = smoke && day ? [at(0), at(1), at(2)] : [1, 1, 1];
    const open = !this.dark ? 1 : Math.min(OPENS_MOST, Math.pow(Math.max(luminance(dim), 1e-3), -OPENS));
    this.u.uSkyOpen!.value = open;
    this.u.uSkyDay!.value = smoke !== null && day && !coloured;
    this.u.uSkyAir!.value = this.skyOn && !coloured;
    set(this.u.uSkySunPart!, sun.map((x) => x * 0.7 + 1e-5));
    set(this.u.uSkySkyPart!, sky.map((x) => x + 1e-5));
    if (smoke && day) {
      const near = this.left(this.eye.sky * 0.6).map((x) => x * open);
      (view.uSkyLight!.value as THREE.Color).setRGB(sky[0] * near[0]!, sky[1] * near[1]!, sky[2] * near[2]!);
      (view.uSunLight!.value as THREE.Color).setRGB(sun[0] * open, sun[1] * open, sun[2] * open);
      if (this.copper) set(view.uSmokeRed!, SMOKE_TINT.map((t) => LOST * t));
      view.uSmokeShade!.value = coloured || !this.dark ? 1 : 0;
      const fog = view.uFogColour!.value as THREE.Color;
      fog.setRGB(fog.r * near[0]!, fog.g * near[1]!, fog.b * near[2]!);
      if (this.skyOn && this.day) set(this.u.uSkyGain!, near.map((x) => x * this.day!.gain * dusk));
    } else {
      (view.uSkyLight!.value as THREE.Color).setRGB(...sky);
      (view.uSunLight!.value as THREE.Color).setRGB(...sun);
      if (this.day) set(this.u.uSkyGain!, [1, 1, 1].map((x) => x * this.day!.gain * dusk));
    }
    this.extras(view, inside, smoke, toSun, sun, sky, night, coloured, dt);
  }

  /** The scene is drawn: today's light goes back into the materials, and the dome out of the way of today's frame. */
  march(): void {
    this.putBack();
  }

  private putBack(): void {
    // Last change first: two layers may share one uniform.
    while (this.kept.length > 0) this.kept.pop()!();
    this.dome.visible = false;
  }

  /** Light that comes through smoke, in the three colours: skyLeft of skyGlsl.ts. */
  private left(loss: number): Rgb {
    const t = this.u.uSkyTint!.value as THREE.Vector4;
    const l = [t.x, t.y, t.z].map((x) => Math.exp(-LOST * loss * x)) as Rgb;
    return this.dark ? l : (l.map((x) => x / luminance(l)) as Rgb);
  }

  /** Direction of the sun with its real height: the view stops at 2 degrees under the horizon, `night` goes on from there to 12 degrees. */
  private toSun(shown: THREE.Vector3, night: number): Rgb {
    if (night <= 0) return [shown.x, shown.y, shown.z];
    const el = ((-2 - 10 * night) * Math.PI) / 180;
    const flat = Math.hypot(shown.x, shown.y) || 1;
    return [(shown.x / flat) * Math.cos(el), (shown.y / flat) * Math.cos(el), Math.sin(el)];
  }

  private daylight(inside: SceneInside, toSun: Rgb): Daylight {
    const w = inside.snap?.stats?.weather;
    const el = (Math.asin(Math.min(1, Math.max(-1, toSun[2]))) * 180) / Math.PI;
    // The sky changes fast near the horizon only.
    const step = Math.abs(el) < 12 ? SUN_STEP : SUN_STEP_HIGH;
    const at = Math.round(el / step) * step;
    const haze = hazeOf(w?.relativeHumidity);
    const key = `${at} ${haze} ${Math.round(w?.cloudCover ?? 0)}`;
    if (key !== this.dayKey || !this.day) {
      const t0 = performance.now();
      this.dayKey = key;
      this.day = underClouds(this.maker.at(at, haze), w?.cloudCover);
      (this.table.image as { data: Float32Array }).data.set(this.day.table.data);
      this.table.needsUpdate = true;
      this.times.sky = performance.now() - t0;
    }
    return this.day;
  }

  /** Today's materials draw the scene in this light, for this one drawing. */
  private lightScene(inside: SceneInside, sun: Rgb, sky: Rgb, ground: Rgb, own: number, coloured: boolean): void {
    const put = (u: THREE.IUniform | undefined, value: Rgb | number): void => {
      if (!u) return;
      if (typeof value === 'number') {
        const was = u.value as number;
        u.value = value;
        this.kept.push(() => (u.value = was));
      } else {
        const c = u.value as THREE.Color;
        const was = c.clone();
        c.setRGB(...value);
        this.kept.push(() => c.copy(was));
      }
    };
    if (coloured) return;
    const u = inside.u;
    // Colour times strength is what the materials use. The strength of the sky light stays today's: the cut edge of the ground adds a
    // constant times it, and would be bright at night. The strength of the sun is 0 at night: it becomes 1.
    const blend = (colour: THREE.IUniform | undefined, strength: THREE.IUniform | undefined, mine: Rgb): Rgb => {
      if (!colour || !strength) return mine;
      const c = colour.value as THREE.Color;
      const i = strength.value as number;
      return [mine[0] * own + c.r * i * (1 - own), mine[1] * own + c.g * i * (1 - own), mine[2] * own + c.b * i * (1 - own)];
    };
    const sunNow = blend(u.uSunColour, u.uSunI, sun);
    const skyNow = blend(u.uSkyAmb, u.uAmbI, sky);
    const groundNow = blend(u.uGroundAmb, u.uAmbI, ground);
    put(u.uSunColour, sunNow);
    put(u.uSunI, 1);
    const over = (c: Rgb, strength: THREE.IUniform | undefined): Rgb => c.map((x) => x / Math.max(1e-3, (strength?.value as number | undefined) ?? 1)) as Rgb;
    put(u.uSkyAmb, over(skyNow, u.uAmbI));
    put(u.uGroundAmb, over(groundNow, u.uAmbI));
    put(u.uFogDensity, 0);
    const s = inside.smoke.uniforms;
    put(s.uSunColour, sun);
    put(s.uSunI, 1);
    put(s.uSkyAmb, over(sky, s.uAmbI));
  }

  /** What G10, H8 and J3 read. Each costs something only where there is something to see. */
  private extras(view: Record<string, THREE.IUniform>, inside: SceneInside, smoke: SmokeField | null, toSun: Rgb, sun: Rgb, sky: Rgb, night: number, coloured: boolean, dt: number): void {
    const eye = view.uCameraPlace!.value as THREE.Vector3;
    const snap = inside.snap;
    if ((this.inside || this.red) && this.fire.of !== (snap?.fire ?? null)) {
      this.fire = { of: snap?.fire ?? null, light: snap?.fire ? fireLight(snap.fire, snap.time) : null, eye: new THREE.Vector2(Infinity, 0), near: [0, 0] };
    }
    const fire = this.fire.light;

    // G10. Smoke over a coloured layer would change the colours of its key: then it stays as G9 draws it.
    const high = eye.z - (inside.hf?.heightAt(eye.x, eye.y) ?? eye.z);
    const thin = 1 - (1 - LEFT_ABOVE) * smoothstep(FROM_ABOVE[0], FROM_ABOVE[1], high);
    const around = this.inside && smoke && !coloured ? smoothstep(IN_SMOKE[0], IN_SMOKE[1], lossAt(smoke, eye.x, eye.y, eye.z) / DARKNESS) * thin : 0;
    this.inSmoke = Math.abs(around - this.inSmoke) < 0.01 ? around : this.inSmoke + (around - this.inSmoke) * (1 - Math.exp(-dt / USED_TO_S));
    if (this.inSmoke !== around) this.settling = true;
    this.u.uInside!.value = this.inSmoke;
    if (this.inSmoke > 0) {
      set(this.u.uInsideSun!, sun.map((x, c) => x * Math.exp(-LOST * this.eye.sun * SMOKE_TINT[c]!)));
      set(this.u.uInsideSky!, sky.map((x, c) => x * Math.exp(-LOST * this.eye.sky * SMOKE_TINT[c]!)));
      const near = this.u.uInsideFire!.value as THREE.Vector4;
      if (fire && inside.hf) {
        if (Math.hypot(eye.x - this.fire.eye.x, eye.y - this.fire.eye.y) > 15) {
          this.fire.eye.set(eye.x, eye.y);
          this.fire.near = nearestFire(fire, eye.x, eye.y);
        }
        const [x, y] = this.fire.near;
        near.set(x, y, inside.hf.heightAt(x, y) + 4, (0.25 + 0.75 * night) * Math.min(1, 0.3 + fire.power / 1000));
      } else near.set(0, 0, 0, 0);
    }

    // H8. A sun at the horizon would throw the shadow of one ridge over the whole land: the beams end there.
    const beams = this.beams && smoke && inside.hf ? smoothstep(0.02, 0.06, toSun[2]) : 0;
    view.uBeams!.value = beams;
    if (beams > 0) {
      const key = toSun.map((x) => x.toFixed(2)).join(' ');
      if (this.top.of !== inside.hf || this.top.key !== key) {
        const t0 = performance.now();
        const t = sunTop(inside.hf!, toSun);
        this.top.texture?.dispose();
        const texture = new THREE.DataTexture(t.data, t.nx, t.ny, THREE.RedFormat, THREE.FloatType);
        texture.minFilter = texture.magFilter = THREE.LinearFilter;
        texture.needsUpdate = true;
        this.top = { of: inside.hf, key, texture };
        view.uSunTop!.value = texture;
        (view.uSunTopPlace!.value as THREE.Vector4).set(...t.place);
        const flat = Math.hypot(toSun[0], toSun[1]) || 1;
        const east = view.uBeamEast!.value as THREE.Vector3;
        east.set(toSun[1] / flat, -toSun[0] / flat, 0);
        (view.uBeamUp!.value as THREE.Vector3).crossVectors(east, new THREE.Vector3(...toSun));
        this.times.beams = performance.now() - t0;
      }
    }

    // J3.
    const strength = this.red && fire ? Math.min(1, Math.sqrt(fire.power / GREAT_FIRE)) * smoothstep(0.15, 0.7, night) : 0;
    view.uFireRed!.value = strength * 1.1;
    const cloud = this.u.uCloudFire!.value as THREE.Vector4;
    if (strength > 0) cloud.set((fire!.x - eye.x) / 1000, (fire!.y - eye.y) / 1000, Math.max(0.6, 1.9 - (eye.z - (inside.hf?.heightAt(fire!.x, fire!.y) ?? 0)) / 1000), strength * 0.45);
    else cloud.set(0, 0, 1, 0);
  }

  /** The picture of the light under the smoke, and the smoke between the eye and the light. */
  private shade(smoke: SmokeField | null, toSun: Rgb, place: THREE.Vector3, dt: number): void {
    if (!smoke) {
      this.lossOf = { smoke: null, key: '' };
      this.eye = { sun: 0, sky: 0 };
      this.settling = false;
      return;
    }
    const key = toSun.map((v) => v.toFixed(2)).join(' ');
    if (this.lossOf.smoke !== smoke || this.lossOf.key !== key) {
      const t0 = performance.now();
      const now = groundLoss(smoke, toSun);
      const old = this.loss.image as { data: Float32Array; width: number; height: number };
      const same = old.width === smoke.nx && old.height === smoke.ny;
      // A new snapshot fades in from the one before; another sun for the same smoke does not.
      const from = !same ? null : this.lossOf.smoke !== smoke ? 0 : 2;
      const data = new Float32Array(smoke.nx * smoke.ny * 4);
      for (let c = 0; c < smoke.nx * smoke.ny; c++) {
        data[c * 4] = now[c * 2]!;
        data[c * 4 + 1] = now[c * 2 + 1]!;
        data[c * 4 + 2] = from === null ? now[c * 2]! : old.data[c * 4 + from]!;
        data[c * 4 + 3] = from === null ? now[c * 2 + 1]! : old.data[c * 4 + from + 1]!;
      }
      if (same) {
        old.data = data;
        this.loss.needsUpdate = true;
      } else {
        this.loss.dispose();
        this.loss = floats(data, smoke.nx, smoke.ny);
        this.u.uSkyLoss!.value = this.loss;
      }
      this.times.shade = performance.now() - t0;
    }
    const first = this.lossOf.smoke === null;
    this.lossOf = { smoke, key };
    const want = eyeLoss(smoke, [place.x, place.y, place.z], toSun);
    const k = first ? 1 : 1 - Math.exp(-dt / USED_TO_S);
    this.eye = { sun: this.eye.sun + (want.sun - this.eye.sun) * k, sky: this.eye.sky + (want.sky - this.eye.sky) * k };
    this.settling = Math.abs(want.sun - this.eye.sun) + Math.abs(want.sky - this.eye.sky) > 0.02;
  }

  get moving(): boolean {
    // Banks of smoke drift past the eye.
    return this.settling || this.inSmoke > 0 || (this.lossOf.smoke !== null && (this.fields.u.uSmokeMix!.value as number) < 1);
  }

  dispose(): void {
    this.putBack();
    this.dome.removeFromParent();
    this.dome.geometry.dispose();
    this.material.dispose();
    this.table.dispose();
    this.loss.dispose();
    this.top.texture?.dispose();
  }
}

const rgb = (c: THREE.Color): Rgb => [c.r, c.g, c.b];
const smoothstep = (a: number, b: number, x: number): number => {
  const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
  return t * t * (3 - 2 * t);
};

function set(u: THREE.IUniform, v: readonly number[]): void {
  (u.value as THREE.Vector3).set(v[0]!, v[1]!, v[2]!);
}

const lows = new WeakMap<Float32Array, number>();
function lowest(a: Float32Array): number {
  let v = lows.get(a);
  if (v === undefined) lows.set(a, (v = a.reduce((x, y) => Math.min(x, y), Infinity)));
  return v;
}

function floats(data: Float32Array<ArrayBuffer>, w: number, h: number): THREE.DataTexture {
  const t = new THREE.DataTexture(data, w, h, THREE.RGBAFormat, THREE.FloatType);
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.needsUpdate = true;
  return t;
}
