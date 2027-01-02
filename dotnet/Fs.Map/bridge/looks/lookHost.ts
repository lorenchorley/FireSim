/**
 * The seam between today's map (src/render, frozen) and the chosen looks. It stands around one call of the view,
 * `renderer.render(scene, camera)`: with no look on, that call goes through untouched; with a look on, the same scene is drawn
 * into a picture with its depth, the looks work on it, and embers, arrows, names and icons are drawn over the result.
 * src/render is not changed and knows nothing of this. See LOOKS.md.
 */
import * as THREE from 'three';
import type { SceneInside } from '../air/sceneInside';
import { FilmLook } from './camera/filmLook';
import { HeatLook } from './camera/heatLook';
import { HelicopterLook } from './camera/helicopterLook';
import { HotAirLook } from './camera/hotAirLook';
import { LinesLook } from './camera/linesLook';
import { composeMaterial } from './composePass';
import { EdgeLook } from './edge/edgeLook';
import { EmberLook } from './embers/emberLook';
import { AshLook } from './embers/ashLook';
import { FineLook } from './embers/fineLook';
import { LookFields } from './fields';
import { GpuTimer } from './gpuTimer';
import { GroundLook } from './ground/groundLook';
import type { FieldName, Look, LookFrame, TodayPart } from './lookTypes';
import { cleanLooks, hasStyle, VIEWS, type LookId } from './looks';
import { PlantFlamesLook } from './land/plantFlames';
import { PlantStore } from './land/plantStore';
import { PlantWind } from './land/plantWind';
import { WindInPlantsLook } from './land/windInPlantsLook';
import { GroundFirst } from './land/groundFirst';
import { DryLook } from './land/dryLook';
import { TreesLook } from './land/treesLook';
import { DampMap } from './land/country';
import { UndergrowthLook } from './land/undergrowthLook';
import { prepareShaders } from './prepare';
import { DetailControl } from './stepDown';
import { SkyLook } from './sky/skyLook';
import { WindChangeLook } from './sky/windChangeLook';
import type { WeatherSeries } from '../../../../src/core/types';
import { VolumeLook } from './volume/volumeLook';

/** From this drawing order on, things lie over the smoke: arrows, names, icons (renderOrder in src/render). */
const OVER_ORDER = 9;
const BEHIND = 1;
const FRONT = 2;
/** With less motion asked for, decoration moves this much slower. */
const CALM = 0.15;
const FRAME_MS = 31;
/** Part of the smoke that is drawn right at the eye: with all of it a person inside the smoke would not see the fire. A look can change it (Look.light). */
const SMOKE_NEAR = 0.06;

/** The prepared pass for one set of looks: in one piece, or in two around `develop`. */
interface Compose {
  readonly key: string;
  readonly looks: readonly Look[];
  /** Null: every look is `plain`, the scene goes straight to the screen. */
  readonly material: THREE.RawShaderMaterial | null;
  readonly finish: THREE.RawShaderMaterial | null;
  ready: boolean;
}

export interface LookReport {
  /** Why no look can be drawn on this device, or null. */
  unavailable: string | null;
  on: LookId[];
  /** Looks that are on and really drawn: the others are still being prepared, and today's look stands in for them. */
  drawn: LookId[];
  fps: number | null;
  /** Time on the graphics card (ms) of today's scene, of the reduced pictures and of putting it all together; null when it cannot be measured. */
  sceneMs: number | null;
  marchMs: number | null;
  composeMs: number | null;
  /** 0 is the finest detail. */
  detail: number;
  drops: number;
  /** The coarsest detail is still below 30 pictures per second. */
  tooSlow: boolean;
  volume: ReturnType<VolumeLook['facts']> | null;
}

/** One line of the measurement: what was on, and the time of one frame (ms). */
export interface LookCost {
  looks: LookId[];
  /** Median time from the start of a frame until the graphics card has finished it. */
  frameMs: number;
  p95Ms: number;
  /** Median time that the processor needs to give the frame to the graphics card. */
  cpuMs: number;
  /** Median of the time on the graphics card alone, where the browser gives it. */
  gpuMs: number | null;
  /** Of it: today's scene, the smaller pictures, putting it together. */
  sceneMs: number | null;
  marchMs: number | null;
  composeMs: number | null;
}

export class LookHost {
  private on: ReadonlySet<LookId> = new Set();
  private readonly looks: Look[] = [];
  private readonly volume: VolumeLook;
  private readonly timer: GpuTimer;
  readonly control: DetailControl;
  private readonly view: Record<string, THREE.IUniform>;
  private readonly today: THREE.WebGLRenderer['render'];
  private readonly fields = new LookFields();
  private readonly plants = new PlantStore();
  private readonly damp = new DampMap();
  private readonly wind = new PlantWind();
  private readonly groundFirst = new GroundFirst();
  private picture: THREE.WebGLRenderTarget | null = null;
  private joined: THREE.WebGLRenderTarget | null = null;
  private readonly size = new THREE.Vector2();
  private readonly quad: THREE.Mesh;
  private readonly quadScene = new THREE.Scene();
  private readonly quadCamera = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  private compose: Compose | null = null;
  private composeNext: Compose | null = null;
  private seen: { snap: unknown; hf: unknown; from: number; needs: string } | null = null;
  private clock = 0;
  private last = 0;
  private wasMoving = false;
  private split = false;
  private frameMs = FRAME_MS;
  private drawn: readonly Look[] = [];
  private nudge: ReturnType<typeof setTimeout> | null = null;
  private readonly unavailable: string | null;
  private disposed = false;
  /** While measuring only the measured frames are drawn: a frame of the map's own loop in between would be waited for as well. */
  private turn: 'all' | 'none' | 'mine' = 'all';

  constructor(private readonly inside: SceneInside, tier: 'low' | 'medium' | 'high' = 'high', weather: () => { series: WeatherSeries; start: number } | null = () => null) {
    const r = inside.renderer;
    const gl = r.getContext() as WebGL2RenderingContext;
    this.unavailable = !gl.getExtension('EXT_color_buffer_float') && !gl.getExtension('EXT_color_buffer_half_float') ? 'The graphics card cannot draw into a picture with fine steps.'
      : !gl.getExtension('OES_texture_float_linear') ? 'The graphics card cannot blend pictures with fine steps.' : null; // prettier-ignore
    this.timer = new GpuTimer(gl);
    this.control = new DetailControl(tier === 'high' ? 0 : tier === 'medium' ? 1 : 2);
    const v = (value: unknown): THREE.IUniform => ({ value });
    const { u } = inside;
    this.view = {
      uPicture: v(null), uDepth: v(null), uInvProjection: v(new THREE.Matrix4()), uCameraWorld: v(new THREE.Matrix4()), uCameraPlace: v(new THREE.Vector3()),
      uVex: u.uVex!, uClock: v(0), uTime: u.uTime!, uNight: u.uNight!, uToSun: v(new THREE.Vector3(0, 0, 1)), uSunLight: v(new THREE.Color()), uSkyLight: v(new THREE.Color()),
      uLightExposure: v(1), uFogColour: v(new THREE.Color()), uFogDensity: v(0), uSmokeNear: v(SMOKE_NEAR), uStill: v(new THREE.Vector2()), uSmokeRed: v(new THREE.Vector3()), uSmokeShade: v(1), uBeams: v(0), uFireRed: v(0), uSunTop: v(null), uSunTopPlace: v(new THREE.Vector4(0, 0, 1, 1)), uBeamEast: v(new THREE.Vector3(1, 0, 0)), uBeamUp: v(new THREE.Vector3(0, 1, 0)), uJoined: v(null), ...this.fields.u,
    }; // prettier-ignore
    this.volume = new VolumeLook(this.view, this.fields);
    this.add(this.volume);
    this.add(new GroundLook(inside, this.view, this.damp));
    this.add(new TreesLook(inside, this.plants, this.damp, this.wind, tier));
    this.add(new UndergrowthLook(inside, this.damp, this.wind, tier));
    this.add(new PlantFlamesLook(inside, this.plants, this.view, this.fields, this.wind, tier));
    this.add(new WindInPlantsLook(inside, this.view, this.wind, tier));
    this.add(new EmberLook(this.view));
    this.add(new FineLook(this.view));
    this.add(new DryLook());
    this.add(new AshLook(this.view));
    // Before the sky: its haze and the shade of the smoke lie over the dust as well.
    this.add(new WindChangeLook(this.fields, weather));
    this.add(new SkyLook(this.view, this.fields));
    this.add(new HotAirLook(this.view, this.fields));
    this.add(new FilmLook());
    // After the camera has set the brightness: a drawn line must show, and the colours of the training lines and of the heat have a key.
    this.add(new EdgeLook(this.view));
    this.add(new LinesLook());
    // Last: an orange line on the picture of the heat would read as "hot".
    this.add(new HeatLook(inside, this.view, this.fields));
    this.add(new HelicopterLook(inside));
    const triangle = new THREE.BufferGeometry();
    triangle.setAttribute('position', new THREE.Float32BufferAttribute([-1, -1, 0, 3, -1, 0, -1, 3, 0], 3));
    this.quad = new THREE.Mesh(triangle);
    this.quad.frustumCulled = false;
    this.quadScene.add(this.quad);
    this.quadScene.matrixWorldAutoUpdate = false;
    this.today = r.render;
    r.render = (scene, camera) => {
      if (scene === inside.scene && this.turn === 'none') return;
      if (scene === inside.scene && this.on.size > 0 && !this.unavailable && r.getRenderTarget() === null) this.draw(camera as THREE.PerspectiveCamera);
      else {
        if (scene === inside.scene) this.whole();
        this.today.call(r, scene, camera);
      }
    };
  }

  /** One more look: its pieces come after those of the looks before it. */
  add(look: Look): void {
    this.looks.push(look);
    look.setOn(this.on);
  }

  get chosen(): LookId[] {
    return cleanLooks([...this.on]);
  }

  setLooks(ids: readonly unknown[]): LookId[] {
    this.on = new Set(cleanLooks(ids));
    for (const l of this.looks) l.setOn(this.on);
    this.timer.reset();
    this.control.forget();
    if (this.on.size === 0) this.drawn = [];
    this.inside.dirty = true;
    return this.chosen;
  }

  /** A fixed level of detail (0 is the finest), or null for the automatic one. */
  setDetail(level: number | null): void {
    this.control.fixed = level;
    this.inside.dirty = true;
  }

  /** At most so many pictures per second from now on (picture.ts); null: as the view does by itself. */
  pace(cap: number | null): void {
    this.frameMs = cap !== null && cap > 30 ? 1000 / cap - 2 : FRAME_MS;
    this.control.expect(cap);
  }

  private draw(camera: THREE.PerspectiveCamera): void {
    const { inside } = this;
    const r = inside.renderer;
    const now = performance.now();
    const ms = this.last ? now - this.last : 0;
    this.last = now;
    if (camera.parent === null) camera.updateMatrixWorld();

    // A look is drawn when it is prepared; until then the frame is today's.
    const wanted = this.looks.filter((l) => !l.broken && l.ids.some((id) => this.on.has(id)));
    const ready = wanted.filter((l) => l.prepare(r, camera));
    if (ready.length < wanted.length && wanted.some((l) => !l.broken && !ready.includes(l))) this.again(16);
    const compose = ready.length > 0 ? this.composeFor(ready, camera) : null;
    this.drawn = compose?.looks ?? [];
    if (!compose) {
      this.whole();
      return this.today.call(r, inside.scene, camera);
    }

    const drawn = compose.looks;

    const needs = new Set<FieldName>(drawn.flatMap((l) => l.needs?.() ?? []));
    const asked = [...needs].sort().join();
    const s = this.seen;
    if (this.fields.busy && s?.hf === inside.hf) this.fields.next();
    else if (inside.snap && (s?.snap !== inside.snap || s.hf !== inside.hf || s.from !== inside.timeFrom || s.needs !== asked)) {
      this.seen = { snap: inside.snap, hf: inside.hf, from: inside.timeFrom, needs: asked };
      this.fields.data(inside, inside.snap, needs);
    }
    // A picture drawn out of turn (a test, a saved picture) shows everything.
    while (!inside.measuring && this.fields.busy) this.fields.next();
    if (this.fields.busy) this.again(0);

    this.timer.collect();
    if (inside.measuring && this.wasMoving && this.control.sample(ms, this.gpuMs())) this.timer.reset();
    const dt = Math.min(0.1, ms / 1000) * (inside.heldStill ? 0 : inside.motionQuery?.matches ? CALM : 1);
    this.clock += dt;

    r.getDrawingBufferSize(this.size);
    const picture = this.pictureOf(this.size.x, this.size.y);
    this.fillView(camera, picture);
    this.fields.step(inside, this.clock, Math.min(0.1, ms / 1000));
    for (const l of drawn) l.light?.(this.view, inside);
    const parts = new Set(drawn.flatMap((l) => l.replaces(this.on)));
    const info = r.info;
    const autoReset = info.autoReset;
    const autoClear = r.autoClear;
    const before = inside.scene.onBeforeRender;
    info.autoReset = false;
    info.reset();
    this.groundFirst.before(inside, camera);
    this.layer();
    const hidden = this.hide(parts);
    try {
      camera.layers.mask = BEHIND;
      r.setRenderTarget(compose.material ? picture : null);
      this.timer.time('scene', () => this.today.call(r, inside.scene, camera));
      this.groundFirst.after();
      const frame: LookFrame = {
        inside, camera, clock: this.clock, dt: Math.min(0.1, ms / 1000), width: this.size.x, height: this.size.y, scene: { picture: picture.texture, depth: picture.depthTexture! },
        view: this.view, fields: this.fields, detail: this.control.detail, drawn: new Set(drawn.flatMap((l) => l.ids.filter((id) => this.on.has(id)))), pass: (material, target) => this.pass(material, target),
      }; // prettier-ignore
      this.timer.time('march', () => {
        const covered = drawn.some((l) => l.covers?.(inside));
        for (const l of drawn) if (!covered || l !== this.volume) l.march?.(frame);
      });
      this.timer.time('compose', () => {
        if (!compose.material) return;
        if (!compose.finish) return this.pass(compose.material, null);
        const joined = this.joinedOf(this.size.x, this.size.y);
        this.pass(compose.material, joined);
        this.view.uJoined!.value = joined.texture;
        for (const l of drawn) l.develop?.(frame, joined.texture);
        this.pass(compose.finish, null);
      });
      // Over it all: the parts that lie over the smoke. The air views step their particles at the start of a scene: only once.
      inside.scene.onBeforeRender = () => undefined;
      camera.layers.mask = FRONT;
      r.setRenderTarget(null);
      r.autoClear = false;
      this.today.call(r, inside.scene, camera);
    } finally {
      this.groundFirst.after();
      r.setRenderTarget(null);
      r.autoClear = autoClear;
      info.autoReset = autoReset;
      inside.scene.onBeforeRender = before;
      camera.layers.mask = BEHIND;
      for (const o of hidden) o.visible = true;
    }

    // Today's loop draws by itself while there are flames. Smoke alone moves too: ask for the next picture, at the same pace.
    const moving = !inside.heldStill && !inside.motionQuery?.matches && drawn.some((l) => l.moving);
    const loops = inside.flames.mesh.visible && inside.flames.count > 0;
    this.wasMoving = !inside.heldStill && (moving || loops);
    if (moving && !loops) this.again(this.frameMs);
  }

  /** One more frame after a short while. */
  private again(ms: number): void {
    if (this.nudge !== null || this.disposed) return;
    this.nudge = setTimeout(() => {
      this.nudge = null;
      this.inside.dirty = true;
    }, ms);
  }

  /** The pass for these looks. While it is being prepared, the pass before goes on when all its looks are still on; null: today's frame. */
  private composeFor(ready: readonly Look[], camera: THREE.Camera): Compose | null {
    const key = ready.map((l) => l.ids.join('+')).join(' ');
    if (this.compose?.key === key) return this.compose;
    if (ready.every((l) => l.plain)) {
      if (this.compose) this.drop(this.compose);
      return (this.compose = { key, looks: ready, material: null, finish: null, ready: true });
    }
    if (this.composeNext?.key !== key) {
      if (this.composeNext) this.drop(this.composeNext);
      const pieces = ready.flatMap((l) => l.compose ?? []);
      const develops = ready.some((l) => l.develop);
      const next: Compose = { key, looks: ready, material: composeMaterial(pieces, this.view, develops ? 'join' : 'all'), finish: develops ? composeMaterial(pieces, this.view, 'finish') : null, ready: false };
      this.composeNext = next;
      const scene = new THREE.Scene();
      scene.add(new THREE.Mesh(this.quad.geometry, next.material!));
      if (next.finish) scene.add(new THREE.Mesh(this.quad.geometry, next.finish));
      void prepareShaders(this.inside.renderer, scene, camera).then(() => (next.ready = true));
    }
    if (!this.composeNext.ready) {
      this.again(16);
      return this.compose?.looks.every((l) => ready.includes(l)) ? this.compose : null;
    }
    if (this.compose) this.drop(this.compose);
    this.compose = this.composeNext;
    this.composeNext = null;
    return this.compose;
  }

  private drop(c: Compose): void {
    c.material?.dispose();
    c.finish?.dispose();
  }

  private joinedOf(w: number, h: number): THREE.WebGLRenderTarget {
    this.joined ??= new THREE.WebGLRenderTarget(w, h, { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter, depthBuffer: false });
    this.joined.setSize(w, h);
    return this.joined;
  }

  private pictureOf(w: number, h: number): THREE.WebGLRenderTarget {
    if (!this.picture) {
      const depthTexture = new THREE.DepthTexture(w, h, THREE.UnsignedIntType);
      this.picture = new THREE.WebGLRenderTarget(w, h, { samples: 4, depthTexture, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter });
      // The materials of src/render write colours ready for the screen. With this mark three.js lets them do the same here: the
      // same programs run (nothing is prepared again) and the picture is the one that today's look puts on the screen.
      (this.picture as unknown as { isXRRenderTarget: boolean }).isXRRenderTarget = true;
      this.picture.texture.colorSpace = THREE.SRGBColorSpace;
      this.picture.texture.internalFormat = 'RGBA8';
    } else if (this.picture.width !== w || this.picture.height !== h) {
      this.picture.setSize(w, h);
      this.control.forget();
    }
    return this.picture;
  }

  private fillView(camera: THREE.PerspectiveCamera, picture: THREE.WebGLRenderTarget): void {
    const { view, inside } = this;
    const vex = inside.u.uVex!.value as number;
    const light = inside.smoke.uniforms;
    view.uPicture!.value = picture.texture;
    view.uDepth!.value = picture.depthTexture;
    (view.uInvProjection!.value as THREE.Matrix4).copy(camera.projectionMatrixInverse);
    (view.uCameraWorld!.value as THREE.Matrix4).copy(camera.matrixWorld);
    (view.uCameraPlace!.value as THREE.Vector3).set(camera.position.x, -camera.position.z, camera.position.y / vex);
    view.uClock!.value = this.clock;
    view.uLightExposure!.value = light.uExposure!.value;
    (view.uFogColour!.value as THREE.Color).copy(inside.u.uFogColour!.value as THREE.Color);
    view.uFogDensity!.value = inside.u.uFogDensity!.value;
    view.uSmokeNear!.value = SMOKE_NEAR;
    (view.uSmokeRed!.value as THREE.Vector3).set(0, 0, 0);
    view.uSmokeShade!.value = 1;
    view.uBeams!.value = 0;
    view.uFireRed!.value = 0;
    const s = inside.sky.uniforms.uSunDir!.value as THREE.Vector3;
    (view.uToSun!.value as THREE.Vector3).set(s.x, -s.z, s.y);
    (view.uSunLight!.value as THREE.Color).copy(light.uSunColour!.value as THREE.Color).multiplyScalar(light.uSunI!.value as number);
    (view.uSkyLight!.value as THREE.Color).copy(light.uSkyAmb!.value as THREE.Color).multiplyScalar(light.uAmbI!.value as number);
  }

  /** Marks what lies behind the smoke and what lies over it. three.js draws an object when its layer is one of the camera's. */
  private layer(): void {
    this.split = true;
    const embers = this.inside.embers.group;
    this.inside.scene.traverse((o) => {
      let front = o.renderOrder >= OVER_ORDER;
      for (let p: THREE.Object3D | null = o; p && !front; p = p.parent) front = p === embers;
      o.layers.mask = front ? FRONT : BEHIND;
    });
  }

  /** Back to one drawing of everything, as src/render expects. */
  private whole(): void {
    if (!this.split) return;
    this.split = false;
    this.inside.scene.traverse((o) => (o.layers.mask = BEHIND));
  }

  private hide(parts: ReadonlySet<TodayPart>): THREE.Object3D[] {
    const { flames, smoke, embers, sky, vegetation, terrainLayer } = this.inside;
    const of: Record<TodayPart, THREE.Object3D | undefined> = { flames: flames.mesh, smoke: smoke.mesh, embers: embers.group, sky: sky.mesh, trees: vegetation?.group, ground: terrainLayer?.group };
    const hidden = [...parts].flatMap((p) => of[p] ?? []).filter((o) => o.visible);
    for (const o of hidden) o.visible = false;
    return hidden;
  }

  private pass(material: THREE.Material, target: THREE.WebGLRenderTarget | null): void {
    const r = this.inside.renderer;
    this.quad.material = material;
    r.setRenderTarget(target);
    this.today.call(r, this.quadScene, this.quadCamera);
  }

  private gpuMs(): number | null {
    const parts = ['scene', 'march', 'compose'].map((p) => this.timer.ms(p));
    return parts.some((p) => p === null) ? null : parts.reduce<number>((a, b) => a + b!, 0);
  }

  report(): LookReport {
    const c = this.control;
    return {
      unavailable: this.unavailable,
      on: this.chosen,
      drawn: this.chosen.filter((id) => this.drawn.some((l) => l.ids.includes(id))),
      fps: this.on.size > 0 && c.fps > 0 ? c.fps : null,
      sceneMs: this.timer.ms('scene'),
      marchMs: this.timer.ms('march'),
      composeMs: this.timer.ms('compose'),
      detail: c.index,
      drops: c.drops,
      tooSlow: c.tooSlow || (c.fixed !== null && c.slow),
      volume: hasStyle(this.on, 'flames') || hasStyle(this.on, 'smoke') ? this.volume.facts() : null,
    };
  }

  /**
   * The cost of each look alone, of today's drawing and of all together: `frames` frames each, one after the other, each waited
   * for until the graphics card has finished it. The choice of the user is put back. `drawFrame` draws one frame now.
   * `detail`: the level of detail for all of it. `maxMs`: go on to the next one after this time, with 5 frames at least.
   * `onStep` hears how many are done; `stop` ends it, with an empty answer.
   */
  async measure(drawFrame: () => void, frames = 40, sets?: LookId[][], more: { detail?: number; maxMs?: number; onStep?: (done: number, of: number) => void; stop?: () => boolean } = {}): Promise<LookCost[]> {
    if (this.unavailable) return [];
    const chosen = this.chosen;
    const fixed = this.control.fixed;
    if (more.detail !== undefined) this.control.fixed = more.detail;
    const all = cleanLooks(this.looks.flatMap((l) => l.ids)).filter((id) => !VIEWS.has(id));
    const gl = this.inside.renderer.getContext() as WebGL2RenderingContext;
    const pixel = new Uint8Array(4);
    const out: LookCost[] = [];
    const draw = (): void => {
      this.turn = 'mine';
      try {
        drawFrame();
      } finally {
        this.turn = 'none';
      }
    };
    this.turn = 'none';
    try {
      const todo = sets ?? [[], ...all.map((id) => [id]), all];
      for (const [n, asked] of todo.entries()) {
        more.onStep?.(n, todo.length);
        const set = this.setLooks(asked);
        const until = performance.now() + 120_000;
        while (!set.every((id) => this.drawn.some((l) => l.ids.includes(id)) || this.looks.some((l) => l.broken && l.ids.includes(id))) || this.looks.some((l) => l.making && !l.broken)) {
          if (this.disposed || more.stop?.()) return [];
          if (performance.now() > until) throw new Error(`The look ${set.join(', ')} was not ready after two minutes.`);
          draw();
          await new Promise((done) => setTimeout(done, 20));
        }
        const times: number[] = [];
        const cpu: number[] = [];
        const from = performance.now();
        for (let i = 0; i < frames + 5 && !(i >= 10 && performance.now() - from > (more.maxMs ?? Infinity)); i++) {
          if (this.disposed || more.stop?.()) return [];
          const t0 = performance.now();
          draw();
          const given = performance.now() - t0;
          gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
          if (i >= 5) {
            times.push(performance.now() - t0);
            cpu.push(given);
          }
          await new Promise((done) => setTimeout(done, 0));
        }
        times.sort((a, b) => a - b);
        cpu.sort((a, b) => a - b);
        out.push({ looks: set, frameMs: times[times.length >> 1]!, p95Ms: times[Math.floor(times.length * 0.95)]!, cpuMs: cpu[cpu.length >> 1]!, gpuMs: set.length > 0 ? this.gpuMs() : null, sceneMs: this.timer.ms('scene'), marchMs: this.timer.ms('march'), composeMs: this.timer.ms('compose') });
      }
    } finally {
      this.turn = 'all';
      this.control.fixed = fixed;
      this.setLooks(chosen);
    }
    return out;
  }

  dispose(): void {
    if (this.disposed) return;
    this.disposed = true;
    if (this.nudge !== null) clearTimeout(this.nudge);
    this.inside.renderer.render = this.today;
    this.whole();
    for (const l of this.looks) l.dispose();
    this.fields.dispose();
    this.plants.dispose();
    this.wind.dispose();
    this.groundFirst.dispose();
    if (this.compose) this.drop(this.compose);
    if (this.composeNext) this.drop(this.composeNext);
    this.joined?.dispose();
    this.picture?.depthTexture?.dispose();
    this.picture?.dispose();
    this.quad.geometry.dispose();
    this.timer.dispose();
  }
}
