/**
 * Playback of a stored run, on its own clock and separate from the calculation. Pure: the picture and the store are given.
 *
 * The clock is a straight line: shown time = start + speed x time passed. It never waits for the calculation, only for a
 * frame that has not arrived (`waiting`). Which stored frames are used at which speed is decided by the store
 * (Fs.App/Analysis/PlaybackPlan.cs): at high speed it leaves frames out. Between two frames the picture is interpolated: the
 * fire edge follows the simulated arrival time in each cell, the air goes in a straight line from frame to frame, and the
 * embers and the smoke are moved by the drawing.
 */
export interface PlayedFrame<T> {
  time: number;
  frame: T;
}

export interface PlayerHost<T> {
  /** Show the air and the fire of `frame` (its time is `to`) while the shown time goes from `from` to `to` in `ms`; `ms` 0: stand still at `from`. */
  show(frame: T, from: number, to: number, ms: number, isNew: boolean): void;
  /**
   * Ask the store for the frame after `after` (null: the last one at or before `time`). It answers with `push` or `end` and the
   * same `round`; an answer of an earlier round (before a seek or a change of speed) is thrown away.
   */
  need(after: number | null, time: number, round: number): void;
}

/** Frames kept ready behind the one on the screen. */
const AHEAD = 2;

export class RunPlayer<T> {
  speed = 10;
  playing = false;
  private queue: PlayedFrame<T>[] = [];
  private shown: PlayedFrame<T> | null = null;
  private round = 0;
  private started = false;
  private asked = false;
  private ended = false;
  /** The clock: at `wall` (ms) the shown time was `at` (s). */
  private at = 0;
  private wall = 0;

  constructor(private readonly host: PlayerHost<T>) {}

  /** A new place in the run: the frames there are asked for. */
  seek(time: number, now: number): void {
    this.at = time;
    this.wall = now;
    this.queue = [];
    this.shown = null;
    this.started = true;
    this.newRound();
    this.tick(now);
  }

  private newRound(): void {
    this.round++;
    this.asked = false;
    this.ended = false;
  }

  push(time: number, frame: T, round: number, now: number): void {
    if (round !== this.round) return;
    this.asked = false;
    const waited = this.waiting;
    if (waited) this.anchor(now);
    this.queue.push({ time, frame });
    this.tick(now);
  }

  /** The store has nothing after the last frame. */
  end(round: number): void {
    if (round !== this.round) return;
    this.asked = false;
    this.ended = true;
  }

  play(now: number): void {
    if (this.playing) return;
    this.anchor(now);
    this.playing = true;
    this.retime(now);
    this.tick(now);
  }

  pause(now: number): void {
    if (!this.playing) return;
    this.anchor(now);
    this.playing = false;
    this.retime(now);
  }

  setSpeed(speed: number, now: number): void {
    if (!(speed > 0)) return;
    this.anchor(now);
    this.speed = speed;
    // Frames chosen for the old speed are dropped, except the next one: the store is asked again at the new speed.
    this.queue.length = Math.min(this.queue.length, this.shown && this.at < this.shown.time ? 0 : 1);
    this.newRound();
    this.retime(now);
    this.tick(now);
  }

  /** The shown time at `now`: never past the last frame that is here. */
  timeAt(now: number): number {
    const t = this.playing ? this.at + ((now - this.wall) / 1000) * this.speed : this.at;
    const last = this.last;
    return last ? Math.min(t, Math.max(last.time, this.at)) : this.at;
  }

  /** Playing, but the next frame is not here. */
  get waiting(): boolean {
    const last = this.last;
    return this.playing && !this.ended && (!last || this.at >= last.time);
  }

  get finished(): boolean {
    return this.ended && this.queue.length === 0 && !!this.shown && this.at >= this.shown.time;
  }

  private get last(): PlayedFrame<T> | null {
    return this.queue[this.queue.length - 1] ?? this.shown;
  }

  /** Once per drawn frame while playing. */
  tick(now: number): number {
    const t = this.timeAt(now);
    // The first frame shows the start; after that a frame is shown from the moment the one before it is reached.
    while (this.queue.length > 0 && (!this.shown || t >= this.shown.time)) {
      const from = this.shown ? this.shown.time : t;
      this.shown = this.queue.shift()!;
      this.showNow(Math.max(from, Math.min(t, this.shown.time)), true);
    }
    const last = this.last;
    if (last && t >= last.time) {
      // The clock stands at the last frame: the end of the run, or a frame that is late.
      this.at = t;
      this.wall = now;
      if (this.ended && this.playing) {
        this.playing = false;
        this.retime(now);
      }
    }
    if (this.started && !this.asked && !this.ended && this.queue.length < AHEAD) {
      this.asked = true;
      this.host.need(last ? last.time : null, t, this.round);
    }
    return t;
  }

  private anchor(now: number): void {
    this.at = this.timeAt(now);
    this.wall = now;
  }

  private retime(now: number): void {
    if (this.shown) this.showNow(this.timeAt(now), false);
  }

  private showNow(from: number, isNew: boolean): void {
    const s = this.shown!;
    const ms = this.playing && from < s.time ? ((s.time - from) / this.speed) * 1000 : 0;
    this.host.show(s.frame, from, s.time, ms, isNew);
  }
}
