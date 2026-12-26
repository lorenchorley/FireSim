import { describe, expect, it, vi } from 'vitest';
import { HAND_MS, pictureCap, PictureDriver, REST_MS, type Lowered, type PictureRequest } from './picture';

const USUAL: PictureRequest = { detail: 0, lower: true, calm: false, maxFps: null, restFps: null, sharpness: 1 };

describe('pictureCap', () => {
  /** What:  the most pictures per second, from the settings and the time since the last touch.
   *  Why:   the map would lag behind the finger, or never rest and empty the battery.
   *  ELI18: A moving map needs more pictures. A map that nobody touches needs fewer. */
  it.each([
    [15, null, 0, 30],
    [15, null, HAND_MS, 15],
    [30, 15, 0, null],
    [30, 15, HAND_MS, null],
    [30, 15, REST_MS, 15],
    [60, 15, 0, null],
    [60, null, HAND_MS, 60],
    [15, 15, REST_MS, 15],
  ])('pictureCap gives the right number when %s per second were asked for, %s at rest, %s ms after a touch', (maxFps, restFps, since, expected) => {
    // Arrange
    const request = { maxFps, restFps };
    // Act
    const cap = pictureCap(request, since);
    // Assert
    expect(cap).toBe(expected);
  });
});

/** A view without a graphics card: only the parts that the driver uses. */
function fakeView() {
  const dpr = { dpr: 2, maxDpr: 2, minDpr: 1, next: null as number | null, caps: [] as (number | undefined)[], sample: (_dt: number, _fps: number, cap?: number): number | null => (dpr.caps.push(cap), dpr.next) };
  const view = {
    drawn: [] as number[],
    frame: (now: number): void => void view.drawn.push(now),
    renderer: { setPixelRatio: vi.fn() },
    u: { uDpr: { value: 2 } },
    dpr,
    meter: { clearHistory: vi.fn() },
    wind: { setDpr: vi.fn() },
    glyphs: { setDpr: vi.fn() },
    layers: { crossSection: { enabled: false } },
    updateViewport: vi.fn(),
    drawSection: vi.fn(),
    onMotion: vi.fn(),
    motionQuery: null as { matches: boolean } | null,
    measuring: true,
    lastRender: 0,
    dirty: false,
    displayTime: 0,
  };
  const lowered: Lowered[] = [];
  const driver = new PictureDriver(view, () => null, (what) => void lowered.push(what));
  return { view, driver, lowered };
}

describe('PictureDriver', () => {
  /** What:  pictures are left out to keep to the chosen number.
   *  Why:   "15 per second" would save no battery.
   *  ELI18: The screen asks for 60 pictures in one second. The map draws only 15 of them. */
  it('PictureDriver draws 15 of 60 pictures when 15 per second were asked for', () => {
    // Arrange
    const { view, driver } = fakeView();
    driver.set({ ...USUAL, maxFps: 15 });
    const start = performance.now() + HAND_MS + 100;
    // Act
    for (let i = 0; i < 60; i++) view.frame(start + (i * 1000) / 60);
    // Assert
    expect(view.drawn).toHaveLength(15);
  });

  /** What:  a fire that plays keeps the full number of pictures when nobody touches the map.
   *  Why:   a person who watches the fire would see it stutter after ten seconds.
   *  ELI18: The person watches and does not touch. The fire moves, so the map draws all pictures. */
  it.each([
    ['plays', 1, 60],
    ['is paused', 0, 15],
  ])('PictureDriver draws the right number of 60 pictures when the fire %s and nobody touches the map', (_words, step, expected) => {
    // Arrange
    const { view, driver } = fakeView();
    driver.set({ ...USUAL, maxFps: 60, restFps: 15 });
    const start = performance.now() + REST_MS + 100;
    const second = (from: number): void => {
      for (let i = 0; i < 60; i++) {
        view.displayTime += step;
        view.frame(from + (i * 1000) / 60);
      }
    };
    second(start);
    view.drawn.length = 0;
    // Act
    second(start + 1000);
    // Assert
    expect(view.drawn).toHaveLength(expected);
  });

  /** What:  a lower sharpness makes the drawn picture smaller.
   *  Why:   the choice of 50 % would change nothing.
   *  ELI18: Half the sharpness means half the width and half the height. */
  it('PictureDriver halves the pixel ratio when the sharpness is 50 %', () => {
    // Arrange
    const { view, driver } = fakeView();
    // Act
    driver.set({ ...USUAL, sharpness: 0.5 });
    // Assert
    expect(view.renderer.setPixelRatio).toHaveBeenLastCalledWith(1);
  });

  /** What:  the view does not lower the sharpness when the person does not want it.
   *  Why:   the switch "Lower the detail when the map gets slow" would do nothing.
   *  ELI18: The person switched the help off. The picture stays as it is, also when it is slow. */
  it('PictureDriver keeps the sharpness when lowering is switched off', () => {
    // Arrange
    const { view, driver } = fakeView();
    view.dpr.next = 1;
    driver.set({ ...USUAL, lower: false });
    // Act
    const next = view.dpr.sample(100, 10);
    // Assert
    expect(next).toBeNull();
  });

  /** What:  a lower sharpness is reported.
   *  Why:   the picture would get less sharp and the person would not know why.
   *  ELI18: The map is slow and draws with less. The person must read this. */
  it('PictureDriver reports the sharpness when the view lowers it', () => {
    // Arrange
    const { view, lowered } = fakeView();
    view.dpr.next = 1;
    // Act
    view.dpr.sample(100, 10);
    // Assert
    expect(lowered).toEqual(['sharpness']);
  });

  /** What:  "Calm picture" counts as the wish for less motion.
   *  Why:   the switch would do nothing on a computer whose system does not ask for it.
   *  ELI18: The person wants a calm picture. The map then behaves as if the system had asked. */
  it('PictureDriver says that less motion is wanted when the calm picture is on', () => {
    // Arrange
    const { view, driver } = fakeView();
    // Act
    driver.set({ ...USUAL, calm: true });
    // Assert
    expect(view.motionQuery!.matches).toBe(true);
  });

  /** What:  the view is as before when the driver ends.
   *  Why:   a closed map would keep calls to things that are gone.
   *  ELI18: The driver changed some parts of the view. At the end it puts them back. */
  it('PictureDriver puts the drawing back when it ends', () => {
    // Arrange
    const { view, driver } = fakeView();
    driver.set({ ...USUAL, maxFps: 15 });
    driver.dispose();
    const start = performance.now() + HAND_MS + 100;
    // Act
    for (let i = 0; i < 60; i++) view.frame(start + (i * 1000) / 60);
    // Assert
    expect(view.drawn).toHaveLength(60);
  });
});
