import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SimSnapshot } from '../../../../../src/core/types';
import { arrivalTexture } from '../../../../../src/render/fields';
import type { SceneInside } from '../../air/sceneInside';
import { LookFields } from '../fields';
import type { LookFrame } from '../lookTypes';
import type { LookId } from '../looks';
import { fingerprint, lineFire } from '../testRun';
import { FLAME_WORK, type FlameStyle } from '../volume/flameStyles';
import { flameFrag, flamesGlsl } from '../volume/marchGlsl';
import { heatFrag } from './heatGlsl';
import { HeatLook } from './heatLook';
import { lineStep, LinesLook } from './linesLook';

const LAYERS = { overlay: 'none', flames: true, vegetation: true, canopyStyle: 'natural', zones: false, crossSection: { enabled: false } };
const on = (...ids: LookId[]): ReadonlySet<LookId> => new Set(ids);

/** A frame without a graphics card, with the ground's own pictures of the fire. */
function frameOf(more: { drawn?: LookId[]; layers?: object; burnt?: boolean; lessMotion?: boolean } = {}) {
  const fields = new LookFields();
  const fire = lineFire();
  const snap = { time: 3600, fire } as unknown as SimSnapshot;
  const g = fire.grid;
  const moves: ((e: object) => void)[] = [];
  const canvas = { addEventListener: (_: string, f: (e: object) => void) => void moves.push(f), removeEventListener: () => undefined, getBoundingClientRect: () => ({ left: 0, top: 0, width: 400, height: 200 }) };
  const arrival = new THREE.DataTexture(arrivalTexture(fire, 3600).data as Float32Array<ArrayBuffer>, g.nx, g.ny, THREE.RedFormat, THREE.FloatType);
  const inside = {
    snap, hf: null, timeFrom: 3540, timeTo: 3600, layers: { ...LAYERS, ...more.layers }, motionQuery: { matches: !!more.lessMotion }, renderer: { domElement: canvas }, dirty: false,
    terrainLayer: {
      mesh: new THREE.Mesh(), material: { fragmentShader: 'x' },
      uniforms: { uOverlayScale: { value: new THREE.Vector4() }, uHasFire: { value: more.burnt === false ? 0 : 1 }, uArrival: { value: arrival }, uFireAux: { value: new THREE.Texture() }, uFireXf: { value: new THREE.Vector4(0, 0, 100, 100) } },
    },
  } as unknown as SceneInside; // prettier-ignore
  fields.data(inside, snap, new Set(['flames']));
  let passes = 0;
  let shader = '';
  const frame = { inside, camera: new THREE.PerspectiveCamera(), clock: 1, dt: 0.05, width: 1280, height: 720, fields, view: fields.u, drawn: on(...(more.drawn ?? [])), pass: (m: THREE.ShaderMaterial) => void (passes++, (shader = m.fragmentShader)) } as unknown as LookFrame;
  return { frame, inside, snap, fields, passes: () => passes, shader: () => shader, move: (e: object) => moves.forEach((f) => f(e)) };
}

function heatOn(v: ReturnType<typeof frameOf>, ...ids: LookId[]): HeatLook {
  const heat = new HeatLook(v.inside, v.fields.u, v.fields);
  heat.setOn(on(...ids));
  return heat;
}

/** Until the program of the chosen style of the flames is there. */
async function prepared(heat: HeatLook): Promise<HeatLook> {
  const renderer = { getContext: () => ({ getExtension: () => null }), compile: () => undefined } as unknown as THREE.WebGLRenderer;
  for (let i = 0; i < 2000 && (!heat.prepare(renderer, new THREE.PerspectiveCamera()) || heat.making); i++) await new Promise((done) => setTimeout(done, 0));
  return heat;
}

describe('HeatLook', () => {
  /** What:  the heat camera makes its picture on the plain map.
   *  Why:   the view would open and show the normal picture.
   *  ELI18: The person opens the heat camera. The map must draw the heat. */
  it('HeatLook draws the heat when no coloured layer is shown', async () => {
    // Arrange
    const v = frameOf();
    const heat = await prepared(heatOn(v, 'h20'));
    // Act
    heat.march(v.frame);
    // Assert
    expect(heat.compose.uniforms.uHeatOn!.value).toBe(true);
  });

  /** What:  the heat camera draws nothing while a layer with a key is shown.
   *  Why:   orange would mean "hot" and at the same time a number of the layer (rule 3).
   *  ELI18: A coloured layer shows numbers as colours. The heat camera has other colours. The map never mixes the two. */
  it('HeatLook changes no colour when a coloured layer is shown (rule 3)', async () => {
    // Arrange
    const v = frameOf({ layers: { overlay: 'intensity' } });
    const heat = await prepared(heatOn(v, 'h20'));
    // Act
    heat.march(v.frame);
    // Assert
    expect([heat.compose.uniforms.uHeatOn!.value, heat.covers(v.inside), v.passes()]).toEqual([false, false, 0]);
  });

  /** What:  the lens leaves the rest of the picture to the other looks.
   *  Why:   flames and smoke round the lens would stop, because the map leaves their work out under a full heat camera.
   *  ELI18: The lens is a small window. The map must go on drawing the picture round it. */
  it('HeatLook does not stand in for the whole picture when only the lens is open', () => {
    // Arrange
    const v = frameOf();
    // Act
    const covers = heatOn(v, 'j19').covers(v.inside);
    // Assert
    expect(covers).toBe(false);
  });

  /** What:  the lens goes where the mouse is.
   *  Why:   it would stay in the middle, and a person could not look at a place with it.
   *  ELI18: The person moves the mouse. The round window moves with it. */
  it('HeatLook moves the lens when the mouse moves', () => {
    // Arrange
    const v = frameOf();
    const heat = heatOn(v, 'j19');
    // Act
    v.move({ clientX: 100, clientY: 50, pointerType: 'mouse' });
    // Assert
    expect((heat.compose.uniforms.uHeatLens!.value as THREE.Vector3).toArray().slice(0, 2)).toEqual([0.25, 0.75]);
  });

  /** What:  the heat camera and the lens draw the flames of the style that is chosen.
   *  Why:   another flame would stand in the lens than beside it.
   *  ELI18: There are four ways to draw a flame. The lens must use the same way as the picture round it. */
  it.each(Object.keys(FLAME_WORK) as FlameStyle[])('HeatLook draws the flames of the style in use when it is %s', async (style) => {
    // Arrange
    const v = frameOf();
    const heat = await prepared(heatOn(v, 'j19', style));
    // Act
    heat.march(v.frame);
    // Assert
    expect([v.shader(), flameFrag(style)].map((text) => text.includes(flamesGlsl(style)))).toEqual([true, true]);
  });

  /** What:  the heat of a painted flame does not come from the colour of the paint.
   *  Why:   the paint is given by chance, and a person would read hot and cold places in the flames that mean nothing.
   *  ELI18: The painted flames have four colours for beauty. The heat camera must not read them as heat. */
  it('heatFrag sets the heat anew after the paint when the flames are painted (G2)', () => {
    // Arrange
    const text = heatFrag('g2');
    // Act
    const places = [text.indexOf('g = flame('), text.indexOf('heat = 1.02'), text.indexOf('sum += ')];
    // Assert
    expect(places[0]! > 0 && places[1]! > places[0]! && places[2]! > places[1]!).toBe(true);
  });

  /** What:  the shader of the heat has every value that the flames of each style read.
   *  Why:   the text of the flames belongs to another look. A new value there would stop the heat camera without a message.
   *  ELI18: The heat camera borrows the flames of another look. The test checks that it also borrows all that they need. */
  it.each(Object.keys(FLAME_WORK) as FlameStyle[])('HeatLook knows every value when the text of the flames changes: %s', (style) => {
    // Arrange
    const used = [...new Set(flamesGlsl(style).match(/\bu[A-Z]\w*/g) ?? [])];
    // Act
    const missing = used.filter((name) => !new RegExp(`uniform \\w+ ${name}\\b`).test(heatFrag(style)));
    // Assert
    expect(missing).toEqual([]);
  });

  /** What:  the heat camera asks for the lean of the flames at each place while the gully and the meeting fronts are on.
   *  Why:   its flames would lean another way than those round the lens.
   *  ELI18: In some places the flames lean more. The heat camera must know these places too. */
  it('HeatLook asks for the lean of each place when flames in gullies and between fronts are on', () => {
    // Arrange
    const v = frameOf();
    // Act
    const needs = heatOn(v, 'j19', 'j2', 'j4').needs();
    // Assert
    expect([...needs].sort()).toEqual(['flames', 'leanSlope', 'leanWind']);
  });

  /** What:  the snapshot is the same before and after the heat camera has drawn.
   *  Why:   a view could change the simulated fire (rule 1).
   *  ELI18: The heat camera only looks at the fire. It must not change it. */
  it('HeatLook leaves the result of the simulation untouched when it draws (rule 1)', async () => {
    // Arrange
    const v = frameOf();
    const before = fingerprint(v.snap);
    const heat = await prepared(heatOn(v, 'h20'));
    // Act
    heat.march(v.frame);
    // Assert
    expect(fingerprint(v.snap)).toBe(before);
  });
});

describe('LinesLook', () => {
  /** What:  the lines are drawn when the simulation has a fire and no coloured layer is shown.
   *  Why:   the view would open without lines.
   *  ELI18: There is a fire. The map must draw its edge. */
  it('LinesLook draws lines when there is a fire', () => {
    // Arrange
    const v = frameOf();
    const lines = new LinesLook();
    // Act
    lines.march(v.frame);
    // Assert
    expect(lines.compose.uniforms.uJ20On!.value).toBe(true);
  });

  /** What:  no line is drawn before anything has burnt.
   *  Why:   the map would show an edge of a fire that the simulation does not have (rule 2).
   *  ELI18: Nothing burns. There is no edge to draw. */
  it('LinesLook draws nothing when the simulation has no fire (rule 2)', () => {
    // Arrange
    const v = frameOf({ burnt: false });
    const lines = new LinesLook();
    // Act
    lines.march(v.frame);
    // Assert
    expect(lines.compose.uniforms.uJ20On!.value).toBe(false);
  });

  /** What:  no line is drawn over a layer with a key.
   *  Why:   the orange line would be read as a value of the layer (rule 3).
   *  ELI18: A coloured layer shows numbers as colours. An orange line on it would look like a number. */
  it('LinesLook draws nothing when a coloured layer is shown (rule 3)', () => {
    // Arrange
    const v = frameOf({ layers: { zones: true } });
    const lines = new LinesLook();
    // Act
    lines.march(v.frame);
    // Assert
    expect(lines.compose.uniforms.uJ20On!.value).toBe(false);
  });

  /** What:  the lines leave out the edge of now when the look K1 already draws it.
   *  Why:   two orange lines side by side would look like two edges of the fire.
   *  ELI18: Another look draws the edge of the fire. This look must not draw it a second time. */
  it('LinesLook leaves the edge of now to K1 when K1 is drawn', () => {
    // Arrange
    const v = frameOf({ drawn: ['k1', 'j20'] });
    const lines = new LinesLook();
    // Act
    lines.march(v.frame);
    // Assert
    expect(lines.compose.uniforms.uJ20Edge!.value).toBe(false);
  });

  /** What:  the time between two lines, for several times of a run.
   *  Why:   the key (ViewKey.cs, same table in ViewKeyTests) would name another time than the lines show.
   *  ELI18: The map draws a line every few minutes. The key says how many. Both must use the same rule. */
  it('lineStep gives the minutes of the key when the run gets longer', () => {
    // Arrange
    const times = [0, 360, 1440, 3600, 3601, 36000];
    // Act
    const steps = times.map(lineStep);
    // Assert
    expect(steps).toEqual([1, 1, 5, 10, 15, 120]);
  });
});
