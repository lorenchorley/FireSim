import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { holdFirstPicture } from './firstPicture';

/** A view whose loop calls `frame`, with a driver that says when its programs are linked. */
class View {
  drawn = 0;
  dirty = false;
  settleNow = false;
  scene = {};
  rig = { camera: {} };
  linked: (() => void)[] = [];
  renderer = {
    extensions: { has: () => this.parallel },
    compileAsync: () => new Promise<void>((r) => this.linked.push(r)),
  };
  constructor(private readonly parallel = true) {}
  frame(): void {
    this.drawn++;
  }
  loop(): void {
    this.frame();
  }
}

/** The few parts of an element that the sign needs. */
function element(): HTMLElement {
  const children: unknown[] = [];
  const el = {
    children, dataset: {}, style: {}, parent: null as null | { children: unknown[] },
    setAttribute: () => undefined,
    append: (...c: unknown[]) => void children.push(...c),
    appendChild(c: { parent: unknown }) {
      children.push(c);
      c.parent = el;
    },
    remove: () => void el.parent?.children.splice(el.parent.children.indexOf(el), 1),
  }; // prettier-ignore
  return el as unknown as HTMLElement;
}

describe('holdFirstPicture', () => {
  beforeEach(() => vi.stubGlobal('document', { createElement: element }));
  afterEach(() => vi.unstubAllGlobals());

  /** What:  the steps of the drawing loop while the driver still links the programs.
   *  Why:   the page would stop for seconds at the first picture and answer to nothing.
   *  ELI18: The map waits until its drawing programs are ready. During this time the page stays free. */
  it('holdFirstPicture draws nothing in the loop when the programs are not linked yet', () => {
    // Arrange
    const view = new View();
    holdFirstPicture(element(), view);

    // Act
    view.loop();

    // Assert
    expect(view.drawn).toBe(0);
  });

  /** What:  the drawing loop after the driver has linked the programs of the scenario.
   *  Why:   the map would stay empty for ever.
   *  ELI18: When the drawing programs are ready, the map is drawn. */
  it('holdFirstPicture lets the loop draw when the programs are linked', async () => {
    // Arrange
    const view = new View();
    const ready = holdFirstPicture(element(), view)!.ready();
    for (const done of view.linked) done();
    await ready;

    // Act
    view.loop();

    // Assert
    expect(view.drawn).toBe(1);
  });

  /** What:  the sign over the map before and after the wait.
   *  Why:   the user would look at an empty screen without a word, or at a sign that never goes.
   *  ELI18: A short text says that the map is being prepared. It goes away when the map is there. */
  it('holdFirstPicture shows its sign only until the programs are linked', async () => {
    // Arrange
    const [view, container] = [new View(), element()];
    const hold = holdFirstPicture(container, view)!;
    const before = container.children.length;

    // Act
    const ready = hold.ready();
    for (const done of view.linked) done();
    await ready;

    // Assert
    expect([before, container.children.length]).toEqual([1, 0]);
  });

  /** What:  the wait for a driver that never answers.
   *  Why:   a lost graphics card would leave the sign for ever.
   *  ELI18: The wait has an end. After the longest time the map is drawn in any case. */
  it('holdFirstPicture lets the loop draw when the driver never answers', async () => {
    // Arrange
    const view = new View();
    await holdFirstPicture(element(), view, 5)!.ready();

    // Act
    view.loop();

    // Assert
    expect(view.drawn).toBe(1);
  });

  /** What:  a frame that is asked for by name (renderNow) during the wait.
   *  Why:   screenshots and tests would get an empty picture.
   *  ELI18: Some callers need a picture immediately. They get it, also during the wait. */
  it('holdFirstPicture still draws a frame when it is asked for by name', () => {
    // Arrange
    const view = new View();
    holdFirstPicture(element(), view);
    view.settleNow = true;

    // Act
    view.frame();

    // Assert
    expect(view.drawn).toBe(1);
  });

  /** What:  a driver that cannot compile beside the page.
   *  Why:   the wait would gain nothing there and only delay the picture.
   *  ELI18: Some computers cannot prepare the programs in advance. There the map is drawn as before. */
  it('holdFirstPicture holds nothing when the driver cannot compile beside the page', () => {
    // Arrange
    const view = new View(false);

    // Act
    const hold = holdFirstPicture(element(), view);

    // Assert
    expect(hold).toBeNull();
  });
});
