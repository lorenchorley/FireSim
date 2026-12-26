import { describe, expect, it } from 'vitest';
import { RunPlayer } from './runPlayer';

/** A store with a frame every minute for ten minutes, that answers after `delay` ms, and a watcher at 50 frames a second. */
function rig(delay = 0, step = 60, end = 600) {
  const log: { now: number; t: number }[] = [];
  const shown: { frame: number; from: number; to: number; ms: number }[] = [];
  const mail: { at: number; run: () => void }[] = [];
  let now = 0;
  const player = new RunPlayer<number>({
    show: (frame, from, to, ms, isNew) => void (isNew && shown.push({ frame, from, to, ms })),
    need(after, time, round) {
      const next = after === null ? Math.floor(time / step) * step : after + step;
      mail.push({ at: now + delay, run: () => (next > end ? player.end(round) : player.push(next, next, round, now)) });
    },
  });
  const run = (ms: number): void => {
    for (const until = now + ms; now < until; ) {
      now += 20;
      for (const m of mail.splice(0).filter((x) => (x.at <= now ? true : (mail.push(x), false)))) m.run();
      log.push({ now, t: player.tick(now) });
    }
  };
  return { player, run, log, shown, clock: () => now };
}

describe('RunPlayer', () => {
  /** What:  the shown time of each drawn frame during 20 seconds at 20 times the real speed, over seven stored frames.
   *  Why:   the playback would stop a little at every stored frame and look like a row of pictures.
   *  ELI18: The film must run evenly. In each short moment the shown time goes forward by the same amount. */
  it('RunPlayer moves the shown time by equal steps when it plays over several stored frames', () => {
    // Arrange
    const r = rig(100);
    r.player.setSpeed(20, 0);
    r.player.seek(0, 0);
    r.run(500);
    r.player.play(r.clock());

    // Act
    const from = r.log.length;
    r.run(20_000);

    // Assert
    const steps = r.log.slice(from + 1).map((e, i) => +(e.t - r.log[from + i]!.t).toFixed(6));
    expect([...new Set(steps)]).toEqual([0.4]);
  });

  /** What:  the frames given to the map.
   *  Why:   the fire edge between two stored moments would be drawn from the wrong one.
   *  ELI18: While the film goes from minute 2 to minute 3, the map uses the picture of minute 3 and shows the part that is already burnt. */
  it('RunPlayer shows the frame that comes next when the time is between two frames', () => {
    // Arrange
    const r = rig();
    r.player.setSpeed(60, 0);

    // Act
    r.player.seek(150, 0);
    r.run(100);

    // Assert
    expect(r.shown.map((s) => s.frame)).toEqual([120, 180]);
  });

  /** What:  a store that needs three seconds for a frame, at a speed that plays one frame per second.
   *  Why:   the shown time would run on over a picture that is not there.
   *  ELI18: If the next picture is late, the film waits for it and does not guess. */
  it('RunPlayer waits at the last frame when the next one is late', () => {
    // Arrange
    const r = rig(3000);
    r.player.setSpeed(60, 0);
    r.player.seek(0, 0);
    r.player.play(0);

    // Act
    r.run(5000);

    // Assert
    expect({ t: r.player.timeAt(r.clock()), waiting: r.player.waiting }).toEqual({ t: 0, waiting: true });
  });

  /** What:  the end of the run.
   *  Why:   the play button would stay on "Pause" for ever.
   *  ELI18: At the end of the film the player stops. */
  it('RunPlayer stops at the last frame when the run is over', () => {
    // Arrange
    const r = rig();
    r.player.setSpeed(100, 0);
    r.player.seek(500, 0);
    r.player.play(0);

    // Act
    r.run(3000);

    // Assert
    expect({ t: r.player.timeAt(r.clock()), playing: r.player.playing, finished: r.player.finished }).toEqual({ t: 600, playing: false, finished: true });
  });

  /** What:  an answer of the store to a question asked before the person moved to another time.
   *  Why:   the map would show the fire of the old place for a moment, or for good.
   *  ELI18: You jump to another minute. A picture of the old minute that comes late must be thrown away. */
  it('RunPlayer throws a frame away when it was asked for before a jump', () => {
    // Arrange
    const r = rig(200);
    r.player.seek(0, 0);
    r.run(100);

    // Act
    r.player.seek(300, r.clock());
    r.run(1000);

    // Assert
    expect(r.shown[0]!.frame).toBe(300);
  });

  /** What:  a change of speed in the middle of a run.
   *  Why:   the shown time would jump.
   *  ELI18: Faster means faster from here on. It does not mean another moment. */
  it('RunPlayer keeps the shown time when the speed changes', () => {
    // Arrange
    const r = rig();
    r.player.seek(0, 0);
    r.player.play(0);
    r.run(2000);
    const at = r.player.timeAt(r.clock());

    // Act
    r.player.setSpeed(200, r.clock());

    // Assert
    expect(r.player.timeAt(r.clock())).toBeCloseTo(at, 9);
  });
});
