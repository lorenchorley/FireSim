import { describe, expect, it } from 'vitest';
import { DETAIL, DetailControl } from './stepDown';

const run = (c: DetailControl, seconds: number, ms: number, gpu: number | null = null): void => {
  for (let t = 0; t < seconds * 1000; t += ms) c.sample(ms, gpu);
};

describe('DetailControl', () => {
  /** What:  the detail goes down after frames that take too long.
   *  Why:   a slow computer would show a stuttering map with the finest look.
   *  ELI18: The pictures come too slowly. So the drawing becomes simpler and faster. */
  it('DetailControl lowers the detail when the view stays below 30 pictures per second', () => {
    // Arrange
    const c = new DetailControl();
    // Act
    run(c, 1.5, 50);
    // Assert
    expect(c.index).toBe(1);
  });

  /** What:  the pace of today's loop (one picture every 33 ms) does not count as slow.
   *  Why:   every computer would end with the coarsest look, however fast it is.
   *  ELI18: The map draws 30 pictures per second on purpose. This is not slow. */
  it('DetailControl keeps the detail when the map holds its own pace of 30 pictures per second', () => {
    // Arrange
    const c = new DetailControl();
    // Act
    run(c, 30, 33.4);
    // Assert
    expect(c.index).toBe(0);
  });

  /** What:  the coarsest level that is still too slow is reported.
   *  Why:   nobody would learn that a look misses the target of 30 pictures per second.
   *  ELI18: The simplest drawing is still too slow. The program must say so. */
  it('DetailControl says too slow when the coarsest detail stays below 30 pictures per second', () => {
    // Arrange
    const c = new DetailControl(DETAIL.length - 1);
    // Act
    run(c, 3, 80);
    // Assert
    expect(c.tooSlow).toBe(true);
  });

  /** What:  a level that was too slow is not tried again.
   *  Why:   the picture would change between two levels for ever.
   *  ELI18: One level was too slow. The drawing does not go back to it. */
  it('DetailControl stays down when the finer level was too slow before', () => {
    // Arrange
    const c = new DetailControl();
    run(c, 1.5, 50);
    // Act
    run(c, 60, 33.4, 5);
    // Assert
    expect(c.index).toBe(1);
  });

  /** What:  the frames right after a step down are not judged.
   *  Why:   one slow moment would take the detail down by several levels at once.
   *  ELI18: The drawing became simpler. The program waits a moment before it judges the speed again. */
  it('DetailControl goes down one level only when the slow frames end soon after the step', () => {
    // Arrange
    const c = new DetailControl();
    // Act
    run(c, 1.9, 50);
    // Assert
    expect(c.drops).toBe(1);
  });

  /** What:  a pause between two frames is not measured.
   *  Why:   coming back from another window would lower the detail without a reason.
   *  ELI18: The window was hidden for a while. This is a pause and not a slow picture. */
  it('DetailControl ignores the time when the view was paused', () => {
    // Arrange
    const c = new DetailControl();
    // Act
    for (let i = 0; i < 20; i++) c.sample(5000, null);
    // Assert
    expect(c.index).toBe(0);
  });
});
