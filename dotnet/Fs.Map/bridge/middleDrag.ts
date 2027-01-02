/**
 * The drag with the middle mouse button: it zooms at a speed a person expects, towards the place where the button went down.
 *
 * OrbitControls counts a drag of 100 px like one notch of the wheel (5 %), so a drag over the whole screen changes little. It
 * also zooms to a wrong place: it takes the x of the pointer for its y as well, and after the first move it forgets the place.
 * Both are put right here, only while the middle button is down: the wheel (which OrbitControls ignores during a drag) and the
 * fingers keep their own speed. The camera itself (src/render/cameraRig.ts) is frozen.
 */
import { MOUSE } from 'three';
import type { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';

/** Times the speed of the wheel: 80 px down is a third farther, 80 px up a quarter nearer, about 190 px doubles or halves the distance. */
export const MIDDLE_SPEED = 7;

/** Where the next step zooms to. Not public in OrbitControls: without it the drag still zooms, towards the middle of the map. */
type Inside = { _updateZoomParameters?(clientX: number, clientY: number): void };

/** Call it after the controls were made: on `pointerdown` they have to hear the button first. Gives the way to take it off. */
export function middleDrag(controls: OrbitControls): () => void {
  const el = controls.domElement as HTMLElement;
  let drag: { id: number; x: number; y: number; speed: number } | null = null;
  const aim = (): void => {
    if (drag) (controls as unknown as Inside)._updateZoomParameters?.(drag.x, drag.y);
  };
  const end = (): void => {
    if (drag) controls.zoomSpeed = drag.speed;
    drag = null;
  };
  const onDown = (e: PointerEvent): void => {
    end();
    // At eye level the middle button looks around, and while a line is drawn the map stands still.
    if (e.pointerType !== 'mouse' || e.button !== 1 || !controls.enabled || !controls.enableZoom || controls.mouseButtons.MIDDLE !== MOUSE.DOLLY) return;
    drag = { id: e.pointerId, x: e.clientX, y: e.clientY, speed: controls.zoomSpeed };
    controls.zoomSpeed = drag.speed * MIDDLE_SPEED;
    aim();
  };
  // In the capture phase: the controls listen on the document and make their step there.
  const onMove = (e: PointerEvent): void => {
    if (e.pointerId === drag?.id) aim();
  };
  const onEnd = (e: PointerEvent): void => {
    if (e.pointerId === drag?.id) end();
  };
  const ends = ['pointerup', 'pointercancel', 'lostpointercapture'] as const;
  el.addEventListener('pointerdown', onDown);
  el.addEventListener('pointermove', onMove, true);
  for (const t of ends) el.addEventListener(t, onEnd);
  return () => {
    end();
    el.removeEventListener('pointerdown', onDown);
    el.removeEventListener('pointermove', onMove, true);
    for (const t of ends) el.removeEventListener(t, onEnd);
  };
}
