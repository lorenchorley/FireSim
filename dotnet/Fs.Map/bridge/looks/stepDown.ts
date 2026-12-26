/**
 * How much detail the looks are drawn with, from the measured time between drawn frames: one level down when the view stays
 * below 30 pictures per second, back up only after a long time with room, and never again to a level that was too slow here.
 * Pure logic.
 */
export interface DetailLevel {
  /** Side of the reduced picture as a part of the drawn picture. */
  readonly scale: number;
  /** Most pixels of the reduced picture. */
  readonly maxPixels: number;
  /** Most steps along one ray. */
  readonly steps: number;
  /** Steps through the smoke. */
  readonly smokeSteps: number;
}

export const DETAIL: readonly DetailLevel[] = [
  { scale: 0.5, maxPixels: 640_000, steps: 150, smokeSteps: 40 },
  { scale: 0.4, maxPixels: 420_000, steps: 110, smokeSteps: 32 },
  { scale: 0.33, maxPixels: 260_000, steps: 80, smokeSteps: 24 },
  { scale: 0.25, maxPixels: 150_000, steps: 56, smokeSteps: 18 },
];

/** Today's map draws a running fire at 30 pictures per second at most (SceneView.frame), so a full 30 is never measured. */
export const SLOW_FPS = 28;
const DOWN_AFTER_S = 1;
/** After a change nothing is judged for this long: the frames still carry the old level and the work of the change itself. */
const SETTLE_S = 1;
const UP_AFTER_S = 20;
/** Room to go up: the graphics card needs less than this for one frame. */
const ROOM_MS = 12;
/** A longer time between two frames is a pause (another window, a held view), not a slow frame. */
const PAUSE_MS = 1500;

export class DetailControl {
  /** The finest level that was asked for: it never goes finer by itself. */
  private finest = 0;
  /** Below this it is slow: less when fewer pictures were asked for. */
  private slowFps = SLOW_FPS;
  private slowFor = 0;
  private roomFor = 0;
  private best = 0;
  private mean = 0;
  private settle = 0;
  /** The lowest level is still too slow. */
  tooSlow = false;
  /** How many times the detail went down. */
  drops = 0;
  /** A level chosen by hand (tests, measuring), or null. */
  fixed: number | null = null;

  constructor(private level = 0) {}

  /** Start again from this level, the finest one from now on. */
  begin(level: number): void {
    this.finest = this.level = Math.min(DETAIL.length - 1, Math.max(0, level));
    this.forget();
  }

  /** So many pictures per second are drawn at most now (null: 30): fewer than that is slow, not the smaller number itself. */
  expect(cap: number | null): void {
    this.slowFps = SLOW_FPS * Math.min(1, (cap ?? 30) / 30);
    this.slowFor = this.roomFor = this.mean = 0;
    this.settle = SETTLE_S;
  }

  /** Too slow for what was asked for. */
  get slow(): boolean {
    return this.fps > 0 && this.fps < this.slowFps;
  }

  get index(): number {
    return this.fixed ?? this.level;
  }
  get detail(): DetailLevel {
    return DETAIL[Math.min(DETAIL.length - 1, Math.max(0, this.index))]!;
  }
  /** Pictures per second over about the last ten frames; 0 before the first. */
  get fps(): number {
    return this.mean > 0 ? 1000 / this.mean : 0;
  }

  /** One drawn frame: the time since the frame before (ms) and, when it is known, the time on the graphics card (ms). True when the level changed. */
  sample(ms: number, gpuMs: number | null): boolean {
    if (!(ms > 0) || ms > PAUSE_MS) return false;
    if (this.settle > 0) {
      this.settle -= ms / 1000;
      return false;
    }
    this.mean = this.mean > 0 ? this.mean + (ms - this.mean) * 0.1 : ms;
    if (this.fixed !== null) return false;
    const s = ms / 1000;
    if (this.fps < this.slowFps) {
      this.slowFor += s;
      this.roomFor = 0;
    } else {
      this.slowFor = 0;
      this.roomFor = gpuMs !== null && gpuMs < ROOM_MS ? this.roomFor + s : 0;
    }
    if (this.slowFor >= DOWN_AFTER_S) {
      this.slowFor = 0;
      if (this.level >= DETAIL.length - 1) {
        this.tooSlow = true;
        return false;
      }
      this.level++;
      this.best = this.level;
      this.drops++;
      this.mean = 0;
      this.settle = SETTLE_S;
      return true;
    }
    this.tooSlow &&= this.fps < this.slowFps;
    if (this.roomFor >= UP_AFTER_S && this.level > this.best) {
      this.roomFor = 0;
      this.mean = 0;
      this.settle = SETTLE_S;
      this.level--;
      return true;
    }
    return false;
  }

  /** Another scenario or window size: what was too slow before says nothing now. */
  forget(): void {
    this.best = this.finest;
    this.slowFor = this.roomFor = this.mean = this.settle = 0;
    this.tooSlow = false;
  }
}
