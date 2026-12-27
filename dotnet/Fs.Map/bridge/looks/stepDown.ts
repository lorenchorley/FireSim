/**
 * How much detail the looks are drawn with, from the measured time between drawn frames: one level down when the view stays
 * below 30 pictures per second because of the drawing, and back up after a while with room; the wait gets longer each time that the
 * finer level proves too slow.
 * Pure logic.
 */
export interface DetailLevel {
  /** Side of the reduced picture as a part of the drawn picture. */
  readonly scale: number;
  /** Most pixels of the reduced picture. */
  readonly maxPixels: number;
  /** Most steps along one ray through the flames; the steps through the smoke come on top. */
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
/** The same after opening a map or switching a look: the first frames also load, prepare and fill. */
const START_S = 4;
/** When the graphics card needs less than this for a frame, something else is slow (a busy computer): less detail would not help. */
const NOT_OURS_MS = 18;
/** Room to go up: the graphics card needs less than this for one frame. */
const ROOM_MS = 13;
/** The finer level is tried after this long with room. Each time that it proves too slow the wait doubles, so the picture does not go to and fro. */
const UP_AFTER_S = 15;
const LONGEST_WAIT_S = 600;
/** Too slow again within this time after going up: that level is not for this computer now. */
const TRIED_FOR_S = 30;
/** A longer time between two frames is a pause (another window, a held view), not a slow frame. */
const PAUSE_MS = 1500;

export class DetailControl {
  /** The finest level that was asked for: it never goes finer by itself. */
  private finest: number;
  /** Below this it is slow: less when fewer pictures were asked for. */
  private slowFps = SLOW_FPS;
  private slowFor = 0;
  private roomFor = 0;
  private wait = UP_AFTER_S;
  private sinceUp = Infinity;
  private mean = 0;
  private settle = START_S;
  /** The lowest level is still too slow. */
  tooSlow = false;
  /** How many times the detail went down. */
  drops = 0;
  /** A level chosen by hand (tests, measuring), or null. */
  fixed: number | null = null;

  constructor(private level = 0) {
    this.finest = level;
  }

  /** Start again from this level, the finest one from now on. */
  begin(level: number): void {
    this.finest = this.level = Math.min(DETAIL.length - 1, Math.max(0, level));
    this.forget();
  }

  /** So many pictures per second are drawn at most now (null: 30): fewer than that is slow, not the smaller number itself. */
  expect(cap: number | null): void {
    this.slowFps = SLOW_FPS * Math.min(1, (cap ?? 30) / 30);
    this.slowFor = this.roomFor = this.mean = 0;
    this.settle = Math.max(this.settle, SETTLE_S); // a map that has just been opened keeps its longer start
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
    const s = ms / 1000;
    if (this.settle > 0) {
      this.settle -= s;
      return false;
    }
    this.mean = this.mean > 0 ? this.mean + (ms - this.mean) * 0.1 : ms;
    if (this.fixed !== null) return false;
    this.sinceUp += s;
    const slow = this.slow;
    this.slowFor = slow && (gpuMs === null || gpuMs > (NOT_OURS_MS * SLOW_FPS) / this.slowFps) ? this.slowFor + s : 0;
    this.roomFor = !slow && (gpuMs === null || gpuMs < ROOM_MS) ? this.roomFor + s : 0;
    this.tooSlow &&= slow;
    if (this.slowFor >= DOWN_AFTER_S) {
      if (this.sinceUp < TRIED_FOR_S) this.wait = Math.min(LONGEST_WAIT_S, this.wait * 2);
      this.slowFor = 0;
      if (this.level >= DETAIL.length - 1) {
        this.tooSlow = true;
        return false;
      }
      this.drops++;
      return this.go(this.level + 1);
    }
    if (this.roomFor >= this.wait && this.level > this.finest) {
      this.sinceUp = 0;
      return this.go(this.level - 1);
    }
    return false;
  }

  private go(level: number): true {
    this.level = level;
    this.slowFor = this.roomFor = this.mean = 0;
    this.settle = SETTLE_S;
    return true;
  }

  /** Another scenario, look or window size: what was too slow before says nothing now. */
  forget(): void {
    this.wait = UP_AFTER_S;
    this.sinceUp = Infinity;
    this.slowFor = this.roomFor = this.mean = 0;
    this.settle = START_S;
    this.tooSlow = false;
  }
}
