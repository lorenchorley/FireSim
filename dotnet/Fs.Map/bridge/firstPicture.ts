/**
 * The first picture of the 3-D map without a frozen page. The first drawn frame needs every shader program; drawn at once, the page waits
 * for the graphics driver to link them (2.5 s measured on Windows with an empty shader cache). Here the programs are compiled beside the
 * page (KHR_parallel_shader_compile), the drawing loop waits for them, and a sign says that the map is being prepared.
 * A frame that is asked for by name (renderNow) is still drawn at once. A driver without the extension draws as before.
 */
import type * as THREE from 'three';

export const PREPARING = 'Preparing the map…';
/** The longest wait (ms): after it the loop draws whatever the driver says. */
export const LONGEST_WAIT_MS = 15_000;

/** What this needs of src/render/SceneView.ts (frozen). `frame` is the drawing loop's step, a method of its class. */
interface Drawn {
  readonly renderer: Pick<THREE.WebGLRenderer, 'compileAsync'> & { extensions: { has(name: string): boolean } };
  readonly scene: THREE.Scene;
  readonly rig: { readonly camera: THREE.Camera };
  readonly settleNow: boolean;
  dirty: boolean;
  frame?: (now: number) => void;
}

export interface FirstPicture {
  /** The scenario is in the scene: compile its programs too, then let the loop draw. Resolves when it may draw. */
  ready(): Promise<void>;
  /** Stop waiting and take the sign away. */
  end(): void;
}

function sign(container: HTMLElement): HTMLElement {
  const el = document.createElement('div');
  el.className = 'status-line map-preparing';
  el.dataset.testid = 'map-preparing';
  el.setAttribute('role', 'status');
  el.style.cssText = 'position:absolute;inset:0;justify-content:center;pointer-events:none';
  const turning = document.createElement('span');
  turning.className = 'spinner';
  turning.setAttribute('aria-hidden', 'true');
  el.append(turning, PREPARING);
  container.appendChild(el);
  return el;
}

/** Hold the drawing loop of a view that was just made. Null when there is nothing to wait for. */
export function holdFirstPicture(container: HTMLElement, view: object, longestMs = LONGEST_WAIT_MS): FirstPicture | null {
  const v = view as Drawn;
  const draw = v.frame;
  if (typeof draw !== 'function' || !v.renderer?.extensions?.has('KHR_parallel_shader_compile')) return null;
  const compile = (): Promise<unknown> => v.renderer.compileAsync(v.scene, v.rig.camera).catch(() => undefined);
  const el = sign(container);
  // The loop calls `this.frame`: an own property stands in front of the method until the end. Another part of the bridge may stand
  // there too (looks/picture.ts), before this one or after it: this one goes only from its own place, and lets every frame through
  // when somebody still calls it after the end.
  const own = Object.hasOwn(v, 'frame');
  let ended = false;
  const held = (now: number): void => {
    if (ended || v.settleNow) draw.call(v, now);
  };
  v.frame = held;
  let over = (): void => undefined;
  const end = (): void => {
    if (ended) return;
    ended = true;
    over();
    if (v.frame === held) {
      if (own) v.frame = draw;
      else delete v.frame;
    }
    v.dirty = true;
    el.remove();
  };
  void compile(); // the parts every scene has: they compile while the scenario is still on its way
  return {
    async ready() {
      if (ended) return;
      let limit: ReturnType<typeof setTimeout> | undefined;
      await Promise.race([compile(), new Promise<void>((r) => (limit = setTimeout((over = r), longestMs)))]);
      clearTimeout(limit);
      end();
    },
    end,
  };
}
