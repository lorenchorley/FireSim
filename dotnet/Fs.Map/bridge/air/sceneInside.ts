/**
 * The few private parts of the 3-D view (src/render/SceneView.ts, frozen) that the air views and the playback need. They are
 * named here once; `insideOf` says at once when one of them is missing instead of failing later in a drawn frame.
 */
import type * as THREE from 'three';
import type { FireField, SimSnapshot } from '../../../../src/core/types';
import type { LayerState } from '../../../../src/render/layers';
import type { OverlayField } from '../../../../src/render/fields';
import type { OverlayScale } from '../../../../src/render/legends';
import type { HeightField } from '../../../../src/render/heightfield';

export interface SceneInside {
  readonly renderer: THREE.WebGLRenderer;
  readonly scene: THREE.Scene;
  /** Uniforms shared by the materials: uVex, uViewport, uDpr, uExposure, uFogColour, uFogDensity. */
  readonly u: Record<string, THREE.IUniform>;
  readonly motionQuery: MediaQueryList | null;
  readonly hf: HeightField | null;
  readonly terrainLayer: { setOverlay(field: OverlayField | null, scale: OverlayScale | null, fireDerived: boolean): void } | null;
  readonly snap: SimSnapshot | null;
  readonly fire: FireField | null;
  readonly layers: LayerState;
  /** Height above sea level of the lowest ground of the air model. */
  readonly atmBase: number;
  /** Nobody touched the view for a minute: ambient movement is held. */
  readonly heldStill: boolean;
  /** Ask for one more drawn frame. */
  dirty: boolean;
  // The shown time runs from timeFrom to timeTo during timeDur ms from timeT0 on.
  displayTime: number;
  timeFrom: number;
  timeTo: number;
  timeT0: number;
  timeDur: number;
}

const NEEDED = ['renderer', 'scene', 'u', 'hf', 'terrainLayer', 'snap', 'layers', 'atmBase', 'heldStill', 'dirty', 'displayTime', 'timeFrom', 'timeTo', 'timeT0', 'timeDur'];

export function insideOf(view: object): SceneInside {
  const missing = NEEDED.filter((k) => !(k in view));
  if (missing.length > 0) throw new Error(`The 3-D view has changed: ${missing.join(', ')} not found.`);
  return view as unknown as SceneInside;
}
