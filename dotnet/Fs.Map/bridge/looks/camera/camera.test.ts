import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import { LookFields } from '../fields';
import type { LookFrame } from '../lookTypes';
import type { LookId } from '../looks';
import { fingerprint, lineFire } from '../testRun';
import { FilmLook } from './filmLook';
import { HotAirLook } from './hotAirLook';

const LAYERS = { overlay: 'none', vegetation: true, canopyStyle: 'natural', zones: false, crossSection: { enabled: false } };
const on = (...ids: LookId[]): ReadonlySet<LookId> => new Set(ids);

function mesh(name: string, order: number): THREE.Mesh {
  const m = new THREE.Mesh();
  m.name = name;
  m.renderOrder = order;
  return m;
}

/** A frame without a graphics card. It writes down how many small pictures are drawn. */
function frameOf(more: { layers?: object; lessMotion?: boolean; difference?: boolean; fire?: ReturnType<typeof lineFire> } = {}) {
  const fields = new LookFields();
  const streaks = mesh('wind', 4);
  const scene = new THREE.Scene();
  scene.add(streaks);
  const snap = { time: 3600, fire: more.fire ?? lineFire() } as unknown as SimSnapshot;
  const inside = {
    scene, snap, hf: null, timeFrom: 3540, timeTo: 3600, layers: { ...LAYERS, ...more.layers }, motionQuery: { matches: !!more.lessMotion }, wind: { streaks: { mesh: streaks } },
    terrainLayer: { uniforms: { uOverlayScale: { value: new THREE.Vector4(0, 1, more.difference ? 1 : 0, 0) } } },
  } as unknown as SceneInside; // prettier-ignore
  fields.data(inside, snap, new Set(['flames']));
  let passes = 0;
  const frame = { inside, camera: new THREE.PerspectiveCamera(), clock: 1, dt: 0.05, width: 320, height: 180, fields, view: fields.u, pass: () => void passes++ } as unknown as LookFrame;
  return { frame, inside, snap, streaks, fields, passes: () => passes };
}

function filmOn(): FilmLook {
  const film = new FilmLook();
  film.setOn(on('g20'));
  return film;
}

function hotAirOn(fields: LookFields): HotAirLook {
  const air = new HotAirLook(fields.u, fields);
  air.setOn(on('g6'));
  return air;
}

const NOTHING_BURNS = (): ReturnType<typeof lineFire> => {
  const fire = lineFire();
  fire.arrivalTime.fill(Infinity);
  fire.burnState.fill(0);
  return fire;
};

describe('FilmLook', () => {
  /** What:  the camera is off while a coloured layer with a key is shown, whichever one it is.
   *  Why:   the colours of the map would no longer be those of the key, and a person would read a wrong number.
   *  ELI18: Some layers use colours to show numbers. The camera must not change these colours. It stops while they show. */
  it('FilmLook changes no colour when a coloured layer is shown (rule 3)', () => {
    // Arrange
    const shown = [{ layers: { overlay: 'intensity' } }, { layers: { crossSection: { enabled: true } } }, { layers: { canopyStyle: 'coded' } }, { layers: { zones: true } }, { difference: true }];
    const film = filmOn();
    // Act
    const works = shown.map((more) => {
      film.develop(frameOf(more).frame, new THREE.Texture());
      return film.compose.uniforms.uG20On!.value as boolean;
    });
    // Assert
    expect(works).toEqual([false, false, false, false, false]);
  });

  /** What:  the camera works on the plain map.
   *  Why:   the switch would do nothing, and the test above would still pass.
   *  ELI18: No coloured layer shows. The camera must do its work. */
  it('FilmLook makes its picture when no coloured layer is shown', () => {
    // Arrange
    const film = filmOn();
    // Act
    film.develop(frameOf().frame, new THREE.Texture());
    // Assert
    expect(film.compose.uniforms.uG20On!.value).toBe(true);
  });

  /** What:  the coloured wind lines are drawn after the camera while it is on.
   *  Why:   their colour is a wind speed with a key: exposure would make it another speed (rule 3).
   *  ELI18: The wind lines have colours that show the speed. The map draws them last, so the camera cannot change them. */
  it('FilmLook puts the wind lines over the camera when it is on (rule 3)', () => {
    // Arrange
    const v = frameOf();
    // Act
    filmOn().light({}, v.inside);
    // Assert: from 9 on, the host draws an object after the camera.
    expect(v.streaks.renderOrder).toBeGreaterThanOrEqual(9);
  });

  /** What:  the wind lines get their old place in the drawing order back.
   *  Why:   today's map would stay changed after a person has tried the camera.
   *  ELI18: Switch the camera on, then off. The wind lines must be where they were. */
  it('FilmLook gives the wind lines their order back when it is switched off', () => {
    // Arrange
    const v = frameOf();
    const film = filmOn();
    film.light({}, v.inside);
    film.light({}, v.inside);
    // Act
    film.setOn(on());
    // Assert
    expect(v.streaks.renderOrder).toBe(4);
  });

  /** What:  the exposure stays where it is when the computer asks for less motion.
   *  Why:   the light of the whole picture would drift for people who asked for a calm one.
   *  ELI18: Some people ask for less motion. The brightness of the picture must then not move by itself. */
  it('FilmLook holds the exposure when less motion is asked for', () => {
    // Arrange
    const film = filmOn();
    const { frame } = frameOf({ lessMotion: true });
    const steps: number[] = [];
    const pass = (m: THREE.Material): void => {
      const dt = (m as THREE.RawShaderMaterial).uniforms.uDt;
      if (dt) steps.push(dt.value as number);
    };
    // Act
    for (let i = 0; i < 3; i++) film.develop({ ...frame, pass }, new THREE.Texture());
    // Assert: the first picture has none before it (below 0), then no time passes for the exposure.
    expect(steps).toEqual([-1, 0, 0]);
  });
});

describe('HotAirLook', () => {
  /** What:  no hot air is made when nothing burns.
   *  Why:   the picture would tremble over ground without fire, and show a fire that the simulation does not have.
   *  ELI18: There is no fire. There must be no hot air. */
  it('HotAirLook bends nothing when the simulation has no flames (rule 2)', () => {
    // Arrange
    const v = frameOf({ fire: NOTHING_BURNS() });
    const air = hotAirOn(v.fields);
    // Act
    air.march(v.frame);
    // Assert
    expect([air.compose.uniforms.uG6On!.value, v.passes(), air.moving]).toEqual([false, 0, false]);
  });

  /** What:  hot air is made when the simulation has flames.
   *  Why:   the switch would do nothing, and the test above would still pass.
   *  ELI18: There is a fire. The look must draw its hot air. */
  it('HotAirLook bends the picture when the simulation has flames', () => {
    // Arrange
    const v = frameOf();
    const air = hotAirOn(v.fields);
    // Act
    air.march(v.frame);
    // Assert
    expect(air.compose.uniforms.uG6On!.value).toBe(true);
  });

  /** What:  the hot air is off when the computer asks for less motion.
   *  Why:   the trembling picture is only movement: it can make people feel ill.
   *  ELI18: Some people ask for less motion. The picture must then not tremble. */
  it('HotAirLook bends nothing when less motion is asked for', () => {
    // Arrange
    const v = frameOf({ lessMotion: true });
    const air = hotAirOn(v.fields);
    // Act
    air.march(v.frame);
    // Assert
    expect(air.compose.uniforms.uG6On!.value).toBe(false);
  });
});

describe('the camera looks', () => {
  /** What:  a drawn frame leaves each byte of the simulation's result as it was.
   *  Why:   a picture could change the fire (rule 1).
   *  ELI18: The looks read the result of the simulation. They must never write in it. */
  it('the camera looks leave the result of the simulation untouched when both draw (rule 1)', () => {
    // Arrange
    const v = frameOf();
    const before = fingerprint(v.snap);
    // Act
    hotAirOn(v.fields).march(v.frame);
    filmOn().develop(v.frame, new THREE.Texture());
    // Assert
    expect(fingerprint(v.snap)).toBe(before);
  });
});
