/**
 * The few private parts of the 3-D view (src/render/SceneView.ts, frozen) that the air views and the playback need. They are
 * named here once; `insideOf` says at once when one of them is missing instead of failing later in a drawn frame.
 */
import type * as THREE from 'three';
import type { FireField, FuelMap, SimSnapshot } from '../../../../src/core/types';
import type { LayerState } from '../../../../src/render/layers';
import type { OverlayField } from '../../../../src/render/fields';
import type { OverlayScale } from '../../../../src/render/legends';
import type { CameraRig } from '../../../../src/render/cameraRig';
import type { HeightField } from '../../../../src/render/heightfield';
import type { FlameLayer } from '../../../../src/render/fireLayer';
import type { SmokeLayer } from '../../../../src/render/smokeLayer';
import type { EmberLayer } from '../../../../src/render/emberLayer';
import type { SkyDome } from '../../../../src/render/skyDome';
import type { VegetationLayer } from '../../../../src/render/vegetationLayer';
import type { AtmosphereSampler } from '../../../../src/render/atmosphereSampler';

export interface SceneInside {
  readonly renderer: THREE.WebGLRenderer;
  readonly scene: THREE.Scene;
  /** Uniforms shared by the materials: uVex, uViewport, uDpr, uExposure, uFogColour, uFogDensity. */
  readonly u: Record<string, THREE.IUniform>;
  /** The camera; its controls hear the mouse and the fingers (middleDrag.ts). */
  readonly rig: CameraRig;
  readonly motionQuery: MediaQueryList | null;
  readonly hf: HeightField | null;
  readonly terrainLayer: { readonly group: THREE.Object3D; setOverlay(field: OverlayField | null, scale: OverlayScale | null, fireDerived: boolean): void } | null;
  readonly snap: SimSnapshot | null;
  readonly fire: FireField | null;
  readonly fuel: FuelMap | null;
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
  // What the looks (bridge/looks) stand in for, and where they read today's light, lean and smallest flame.
  readonly flames: FlameLayer;
  readonly smoke: SmokeLayer;
  readonly embers: EmberLayer;
  readonly sky: SkyDome;
  readonly vegetation: VegetationLayer | null;
  readonly sampler: AtmosphereSampler | null;
  /** False while a frame is drawn out of turn (renderNow): such a frame says nothing about the speed. */
  readonly measuring: boolean;
}

const NEEDED = ['renderer', 'scene', 'u', 'rig', 'hf', 'terrainLayer', 'snap', 'fuel', 'layers', 'atmBase', 'heldStill', 'dirty', 'displayTime', 'timeFrom', 'timeTo', 'timeT0', 'timeDur', 'flames', 'smoke', 'embers', 'sky', 'vegetation', 'sampler', 'measuring'];

export function insideOf(view: object): SceneInside {
  const missing = NEEDED.filter((k) => !(k in view));
  if (missing.length > 0) throw new Error(`The 3-D view has changed: ${missing.join(', ')} not found.`);
  return view as unknown as SceneInside;
}
