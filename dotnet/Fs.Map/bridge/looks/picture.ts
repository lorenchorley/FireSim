/**
 * How the map draws, from Settings (Graphics on a computer, Performance on a phone): pictures per second, sharpness, detail of
 * the looks, whether it lowers them by itself, and a calm picture. It changes the picture only, never the fire.
 *
 * src/render is frozen, so this stands around three calls of the view, as lookHost.ts does around the drawing: `frame` (a
 * picture is left out to keep to the chosen number), `dpr.sample` (the view's own lowering of the sharpness, which has to know
 * that number) and `motionQuery` (what the system says about motion). The private parts it needs are named once, below.
 */
import type * as THREE from 'three';
import type { LookHost } from './lookHost';

/** The same as MapPicture in MapLooks.cs. */
export interface PictureRequest {
  detail: number;
  lower: boolean;
  calm: boolean;
  maxFps: number | null;
  restFps: number | null;
  sharpness: number;
}

/** What was lowered: the detail of the looks, the sharpness, or nothing more is left to lower. */
export type Lowered = 'detail' | 'sharpness' | 'tooSlow';

/** The map draws a running fire at 30 pictures per second when nobody says otherwise (SceneView.frame). */
export const USUAL_FPS = 30;
/** After a touch the map follows the hand for this long: it glides on after the finger has left. */
export const HAND_MS = 1500;
/** Nobody has touched the map and the fire has not moved on for this long: the smaller number of pictures holds. A person watches a playing fire without touching it. */
export const REST_MS = 10_000;
/** The screen's own pictures do not come at exact times: one that is this much early still counts. */
const EARLY_MS = 3;

/**
 * Most pictures per second now, or null: as the view does by itself. While a hand moves the map there may be twice as many, so
 * that the map follows it. Pure.
 */
export function pictureCap(r: Pick<PictureRequest, 'maxFps' | 'restFps'>, sinceTouchMs: number, sinceFireMs = Infinity): number | null {
  const max = r.maxFps;
  if (sinceTouchMs < HAND_MS) return max !== null && max * 2 <= USUAL_FPS ? max * 2 : null;
  if (r.restFps !== null && Math.min(sinceTouchMs, sinceFireMs) >= REST_MS && r.restFps < (max ?? USUAL_FPS)) return r.restFps;
  return max === USUAL_FPS ? null : max;
}

interface ViewParts {
  frame(now: number): void;
  readonly renderer: THREE.WebGLRenderer;
  readonly u: Record<string, THREE.IUniform>;
  readonly dpr: { dpr: number; maxDpr: number; minDpr: number; sample(dtMs: number, fps: number, capFps?: number): number | null };
  readonly meter: { clearHistory(): void };
  readonly wind: { setDpr(d: number): void };
  readonly glyphs: { setDpr(d: number): void };
  readonly layers: { crossSection: { enabled: boolean } };
  updateViewport(): void;
  drawSection(): void;
  onMotion(): void;
  motionQuery: Pick<MediaQueryList, 'matches' | 'addEventListener' | 'removeEventListener'> | null;
  readonly measuring: boolean;
  lastRender: number;
  dirty: boolean;
  /** The time of the fire that is drawn (s). */
  readonly displayTime: number;
}

const NEEDED = ['frame', 'renderer', 'u', 'dpr', 'meter', 'wind', 'glyphs', 'layers', 'updateViewport', 'drawSection', 'onMotion', 'motionQuery', 'measuring', 'lastRender', 'dirty', 'displayTime'];
const TOUCHES = ['pointerdown', 'pointermove', 'wheel', 'keydown'] as const;

export class PictureDriver {
  private readonly v: ViewParts;
  private readonly sharpest: { max: number; min: number };
  private request: PictureRequest = { detail: 0, lower: true, calm: false, maxFps: null, restFps: null, sharpness: 1 };
  private lastTouch: number;
  /** When the fire last moved on, and to which time. */
  private lastFire = -Infinity;
  private fireTime: number;
  private lastDrawn = 0;
  private cap: number | null = null;
  private drops = 0;
  private wasTooSlow = false;
  private ended = false;
  private readonly undo: (() => void)[] = [];

  constructor(view: object, private readonly looks: () => LookHost | null, private readonly onLowered: (what: Lowered) => void) {
    const missing = NEEDED.filter((k) => !(k in view));
    if (missing.length > 0) throw new Error(`The 3-D view has changed: ${missing.join(', ')} not found.`);
    const v = (this.v = view as ViewParts);
    this.sharpest = { max: v.dpr.maxDpr, min: v.dpr.minDpr };
    this.lastTouch = performance.now();
    this.fireTime = v.displayTime;

    // The wait for the first picture (firstPicture.ts) may stand here too, before this one or after it: this one goes only from its
    // own place, and lets every frame through when somebody still calls it after the end.
    const frame = v.frame;
    const paced = (now: number): void => (this.ended ? frame.call(v, now) : this.frame(now, frame));
    v.frame = paced;
    const dpr = v.dpr;
    const sample = dpr.sample;
    dpr.sample = (dtMs, fps, capFps) => {
      if (!this.request.lower) return null;
      const before = dpr.dpr;
      const now = sample.call(dpr, dtMs, fps, this.cap ?? capFps);
      if (now !== null && now < before) this.onLowered('sharpness');
      return now;
    };
    const system = v.motionQuery;
    const calm = (): boolean => this.request.calm;
    v.motionQuery = {
      get matches() {
        return calm() || !!system?.matches;
      },
      addEventListener: (...a: unknown[]) => (system?.addEventListener as undefined | ((...x: unknown[]) => void))?.call(system, ...a),
      removeEventListener: (...a: unknown[]) => (system?.removeEventListener as undefined | ((...x: unknown[]) => void))?.call(system, ...a),
    };
    this.undo.push(() => {
      if (v.frame === paced) v.frame = frame;
      dpr.sample = sample;
      v.motionQuery = system;
    });
    if (typeof window !== 'undefined') {
      const touch = (): void => void (this.lastTouch = performance.now());
      for (const t of TOUCHES) window.addEventListener(t, touch, { capture: true, passive: true });
      this.undo.push(() => TOUCHES.forEach((t) => window.removeEventListener(t, touch, { capture: true })));
    }
  }

  get current(): PictureRequest {
    return this.request;
  }

  set(r: PictureRequest): void {
    const before = this.request;
    this.request = { ...r };
    if (r.sharpness !== before.sharpness || r.lower !== before.lower) this.sharpness(r.sharpness);
    if (r.calm !== before.calm) this.v.onMotion();
    if (r.detail !== before.detail || r.lower !== before.lower) this.tellLooks();
    this.v.dirty = true;
  }

  /** The looks have just been made, or their detail was changed for a measurement. */
  tellLooks(): void {
    const looks = this.looks();
    if (!looks) return;
    looks.control.fixed = this.request.lower ? null : this.request.detail;
    looks.control.begin(this.request.detail);
    looks.pace(this.cap);
    this.drops = looks.control.drops;
    this.wasTooSlow = false;
  }

  /** The side of the picture as a part of the sharpest one this device may draw. */
  sharpness(part: number): void {
    const { v } = this;
    const d = Math.max(0.25, this.sharpest.max * part);
    v.dpr.maxDpr = d;
    v.dpr.minDpr = Math.min(this.sharpest.min, d);
    v.dpr.dpr = d;
    // As SceneView.frame does when it changes the pixel ratio itself.
    v.renderer.setPixelRatio(d);
    v.u.uDpr!.value = d;
    v.wind.setDpr(d);
    v.glyphs.setDpr(d);
    v.updateViewport();
    if (v.layers.crossSection.enabled) v.drawSection();
    v.dirty = true;
  }

  private frame(now: number, today: (now: number) => void): void {
    const { v } = this;
    if (!v.measuring) return today.call(v, now); // a frame out of turn (renderNow)
    if (v.displayTime !== this.fireTime) {
      this.fireTime = v.displayTime;
      this.lastFire = now;
    }
    const cap = pictureCap(this.request, now - this.lastTouch, now - this.lastFire);
    if (cap !== this.cap) {
      this.cap = cap;
      v.meter.clearHistory();
      this.looks()?.pace(cap);
    }
    if (cap !== null) {
      if (now - this.lastDrawn < 1000 / cap - EARLY_MS) return;
      this.lastDrawn = now;
      if (cap > USUAL_FPS) v.lastRender = 0; // the view holds a playing fire at 30 by the time of its last picture
    }
    today.call(v, now);
    const control = this.looks()?.control;
    if (!control) return;
    if (control.drops > this.drops) this.onLowered('detail');
    if (control.tooSlow && !this.wasTooSlow) this.onLowered('tooSlow');
    this.drops = control.drops;
    this.wasTooSlow = control.tooSlow;
  }

  /** The time of one frame at each of these sharpnesses, one after the other, `ms` long each. The chosen sharpness is put back. */
  async test(drawFrame: () => void, parts: readonly number[], ms: number, stop: () => boolean = () => false): Promise<{ sharpness: number; frameMs: number; p95Ms: number }[]> {
    const gl = this.v.renderer.getContext() as WebGL2RenderingContext;
    const pixel = new Uint8Array(4);
    const out: { sharpness: number; frameMs: number; p95Ms: number }[] = [];
    try {
      for (const part of parts) {
        this.sharpness(part);
        const times: number[] = [];
        const until = performance.now() + ms;
        for (let i = 0; (performance.now() < until || times.length < 3) && !stop(); i++) {
          const t0 = performance.now();
          drawFrame();
          gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel); // waits until the graphics chip has finished
          if (i > 0) times.push(performance.now() - t0); // the first one carries the change of size
          await new Promise((done) => setTimeout(done, 0));
        }
        if (stop()) return [];
        times.sort((a, b) => a - b);
        out.push({ sharpness: part, frameMs: times[times.length >> 1]!, p95Ms: times[Math.floor(times.length * 0.95)]! });
      }
    } finally {
      this.sharpness(this.request.sharpness);
    }
    return out;
  }

  dispose(): void {
    this.ended = true;
    for (const u of this.undo.splice(0)) u();
  }
}

/** The name of the graphics chip as the browser gives it, or null. */
export function chipName(gl: WebGL2RenderingContext): string | null {
  const info = gl.getExtension('WEBGL_debug_renderer_info');
  const name: unknown = gl.getParameter(info ? info.UNMASKED_RENDERER_WEBGL : gl.RENDERER);
  return typeof name === 'string' && name ? name : null;
}
