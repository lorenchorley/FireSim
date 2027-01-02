import { beforeEach, describe, expect, it } from 'vitest';
import { CameraRig } from '../../../src/render/cameraRig';
import { FakeElement, FakeTarget, H, syntheticHeightField, W } from '../../../src/render/testing/rigHarness';
import { middleDrag } from './middleDrag';

const MOUSE = { pointerType: 'mouse', pointerId: 1 } as const;

/** The camera of the map over flat ground, tilted, with the middle button put right. */
class Map3d {
  readonly el = new FakeElement(new FakeTarget());
  readonly rig = new CameraRig(this.el as unknown as HTMLElement, W / H);
  readonly off: () => void;
  private clock = performance.now();
  constructor() {
    this.rig.setHeightField(syntheticHeightField(() => 0));
    this.rig.resize(W / H, W, H);
    this.rig.home(false);
    this.frames(30);
    this.off = middleDrag(this.rig.controls);
  }
  frames(n: number): void {
    for (let i = 0; i < n; i++) this.rig.update((this.clock += 16));
  }
  /** A drag in steps of 10 px, a frame after each, then at rest. */
  drag(button: number, x: number, y: number, dy: number, init: object = MOUSE): void {
    this.el.fire('pointerdown', { ...init, button, clientX: x, clientY: y });
    for (let d = 10; d <= Math.abs(dy); d += 10) {
      this.el.fire('pointermove', { ...init, clientX: x, clientY: y + Math.sign(dy) * d });
      this.frames(1);
    }
    this.el.fire('pointerup', { ...init, button, clientX: x, clientY: y + dy });
    this.frames(30);
  }
  /** The ground (m) under a point of the screen. The ground is flat at height 0. */
  ground(x: number, y: number): [number, number] {
    const cam = this.rig.camera;
    cam.updateMatrixWorld();
    const far = cam.position.clone().set((x / W) * 2 - 1, 1 - (y / H) * 2, 0.5).unproject(cam).sub(cam.position); // prettier-ignore
    const t = -cam.position.y / far.y;
    return [cam.position.x + far.x * t, cam.position.z + far.z * t];
  }
  get distance(): number {
    return this.rig.cameraState().distance;
  }
}

describe('middleDrag', () => {
  let map: Map3d;
  beforeEach(() => {
    map = new Map3d();
  });

  /** What:  the distance after a drag of 80 px down with the middle button.
   *  Why:   without the correction the same drag changes it by 4 %, and a person thinks the button does nothing.
   *  ELI18: Hold the middle button and pull the mouse down a little. The map must go clearly farther away. */
  it('middleDrag moves the camera about a third farther when the middle button is dragged 80 px down (beta 3, weak zoom)', () => {
    // Arrange
    const before = map.distance;
    // Act
    map.drag(1, W / 2, H / 2, 80);
    // Assert
    expect(map.distance / before).toBeGreaterThan(1.25);
    expect(map.distance / before).toBeLessThan(1.45);
  });

  /** What:  the ground under the place where the middle button went down, after a drag that comes nearer.
   *  Why:   OrbitControls aims at a wrong place here, and a fast zoom would carry the map away from what the person looks at.
   *  ELI18: Point at a house and zoom in with the middle button. The house must stay where it is on the screen. */
  it('middleDrag keeps the ground under the start of the drag in place when the drag zooms in (Help: towards the pointer)', () => {
    // Arrange
    const [x, y] = [300, 560];
    const before = map.ground(x, y);
    const start = map.distance;
    // Act
    map.drag(1, x, y, -80);
    // Assert
    const after = map.ground(x, y);
    expect(Math.hypot(after[0] - before[0], after[1] - before[1]) / start).toBeLessThan(0.01);
  });

  /** What:  one notch of the wheel after a drag with the middle button.
   *  Why:   a speed that is not put back would make the wheel jump seven times as far.
   *  ELI18: The wheel must work as before, also after you used the middle button. */
  it('middleDrag leaves a notch of the wheel at its 5 % when the middle button was used before (wheel unchanged)', () => {
    // Arrange
    map.drag(1, W / 2, H / 2, 80);
    const before = map.distance;
    // Act
    map.el.fire('wheel', { clientX: W / 2, clientY: H / 2, deltaY: 100, deltaMode: 0 } as object);
    map.frames(30);
    // Assert
    expect(map.distance / before).toBeCloseTo(1 / 0.95, 2);
  });

  /** What:  the speed of the zoom when the system takes the pointer away in the middle of a drag.
   *  Why:   the button then never goes up, and the wheel and the fingers would stay seven times as fast.
   *  ELI18: Windows can interrupt a drag. The zoom must go back to its normal speed by itself. */
  it('middleDrag puts the speed back when the drag is cancelled (touch and wheel unchanged)', () => {
    // Arrange
    const speed = map.rig.controls.zoomSpeed;
    map.el.fire('pointerdown', { ...MOUSE, button: 1, clientX: 200, clientY: 400 });
    // Act
    map.el.fire('pointercancel', { ...MOUSE, clientX: 200, clientY: 420 });
    // Assert
    expect(map.rig.controls.zoomSpeed).toBe(speed);
  });

  /** What:  the speed of the zoom while a finger is down.
   *  Why:   a pinch uses the same number, and would run away from the fingers.
   *  ELI18: On a touch screen nothing changes. Only the middle button of a mouse is faster. */
  it('middleDrag leaves the speed alone when a finger touches the map (touch unchanged)', () => {
    // Arrange
    const speed = map.rig.controls.zoomSpeed;
    // Act
    map.el.fire('pointerdown', { pointerType: 'touch', pointerId: 5, isPrimary: true, button: 0, clientX: 200, clientY: 400 });
    // Assert
    expect(map.rig.controls.zoomSpeed).toBe(speed);
  });
});
