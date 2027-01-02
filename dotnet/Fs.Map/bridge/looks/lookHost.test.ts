import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SceneInside } from '../air/sceneInside';
import { composeText } from './composePass';
import type { Look } from './lookTypes';
import type { SimSnapshot } from '../../../../src/core/types';
import { LookHost } from './lookHost';
import { WindInPlantsLook } from './land/windInPlantsLook';
import { WindChangeLook } from './sky/windChangeLook';
import { cleanLooks, LOOKS } from './looks';
import { fingerprint, lineFire, smokyAir } from './testRun';

/** A view without a graphics card: it writes down what is drawn, and with which objects. */
function fakeView() {
  const drawn: { target: unknown; visible: string[] }[] = [];
  let target: unknown = null;
  const mesh = (name: string, order = 0): THREE.Mesh => {
    const m = new THREE.Mesh();
    m.name = name;
    m.renderOrder = order;
    return m;
  };
  const scene = new THREE.Scene();
  const flames = mesh('flames', 5);
  const smoke = mesh('smoke', 8);
  const embers = new THREE.Group();
  embers.add(mesh('embers', 6));
  const ground = mesh('ground');
  const trees = mesh('trees');
  scene.add(ground, trees, flames, smoke, embers, mesh('icons', 20));
  const renderer = {
    info: { autoReset: true, reset: () => undefined },
    autoClear: true,
    getContext: () => ({ getExtension: (name: string) => (name.includes('timer') ? null : {}) }),
    getRenderTarget: () => target,
    setRenderTarget: (t: unknown) => void (target = t),
    getDrawingBufferSize: (v: THREE.Vector2) => v.set(320, 180),
    compileAsync: () => Promise.resolve(),
    render(s: THREE.Scene, camera: THREE.Camera) {
      const visible: string[] = [];
      s.traverseVisible((o) => o.name && o.layers.test(camera.layers) && visible.push(o.name));
      drawn.push({ target, visible });
    },
  };
  const u = (value: unknown): THREE.IUniform => ({ value });
  const light = { uExposure: u(1), uSunColour: u(new THREE.Color()), uSunI: u(1), uSkyAmb: u(new THREE.Color()), uAmbI: u(0.5) };
  const inside = {
    renderer, scene, u: { uVex: u(1), uTime: u(0), uNight: u(0), uFogColour: u(new THREE.Color()), uFogDensity: u(0) },
    motionQuery: null, hf: null, terrainLayer: { group: ground }, vegetation: { group: trees, crownSource: () => ({ serial: 1, sets: () => [] }) }, snap: null, fire: null, sampler: null, layers: { flames: true, smoke: true }, atmBase: 0, heldStill: false, dirty: false, measuring: false,
    displayTime: 0, timeFrom: 0, timeTo: 0, timeT0: 0, timeDur: 1,
    flames: { mesh: flames, count: 1, uniforms: { uMinAngle: u(0), uLean: u(new THREE.Vector2()) } }, smoke: { mesh: smoke, uniforms: light },
    embers: { group: embers }, sky: { mesh: mesh('sky'), uniforms: { uSunDir: u(new THREE.Vector3(0, 1, 0)) } },
  } as unknown as SceneInside; // prettier-ignore
  const camera = new THREE.PerspectiveCamera();
  return { inside, drawn, frame: () => renderer.render(scene, camera), camera };
}

/** A look that does only what a test needs. It answers to the switch of G9. */
const plainLook = (more: Partial<Look>): Look => ({ ids: ['g9'], setOn: () => undefined, replaces: () => [], prepare: () => true, moving: false, dispose: () => undefined, ...more });

/** Draws until all chosen looks are prepared. */
async function untilDrawn(host: LookHost, frame: () => void): Promise<void> {
  for (let i = 0; i < 2000 && host.report().drawn.length < host.report().on.length; i++) {
    frame();
    await new Promise((done) => setTimeout(done, 0));
  }
}

/** The looks that the host made, and the values that they share. */
const insideHost = (host: LookHost): { looks: Look[]; view: Record<string, THREE.IUniform> } => host as unknown as { looks: Look[]; view: Record<string, THREE.IUniform> };

const EVERYTHING = ['ground', 'trees', 'flames', 'smoke', 'embers', 'icons'];

describe('LookHost', () => {
  /** What:  with no look on, a frame is one drawing of the whole scene on the screen.
   *  Why:   today's map would change for people who never asked for a look.
   *  ELI18: All switches are off. The map draws as it did before. */
  it('LookHost draws the frame of today when no look is on', () => {
    // Arrange
    const v = fakeView();
    new LookHost(v.inside);
    // Act
    v.frame();
    // Assert
    expect(v.drawn).toEqual([{ target: null, visible: EVERYTHING }]);
  });

  /** What:  while a look is being prepared, the frame is today's.
   *  Why:   the map would be empty or frozen for seconds after a switch.
   *  ELI18: The new look needs some time to start. The old drawing stays until then. */
  it('LookHost draws the frame of today when the look is not ready yet', () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.setLooks(['g4']);
    // Act
    v.frame();
    // Assert
    expect(v.drawn).toEqual([{ target: null, visible: EVERYTHING }]);
  });

  /** What:  the flames of today are left out when the flames with volume are drawn.
   *  Why:   two fires would stand in the same place.
   *  ELI18: The new flames take the place of the old flames. The old flames must not show. */
  it('LookHost leaves out the flames of today when G4 is drawn', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.setLooks(['g4']);
    await untilDrawn(host, v.frame);
    v.drawn.length = 0;
    // Act
    v.frame();
    // Assert
    expect(v.drawn.flatMap((d) => d.visible)).toEqual(['ground', 'trees', 'smoke', 'embers', 'icons']);
  });

  /** What:  every other way to draw the flames also leaves out the flames of today.
   *  Why:   with one of them two fires would stand in the same place.
   *  ELI18: There are four ways to draw the new flames. With each way, the old flames must not show. */
  it.each(['h5', 'g3', 'g2'])('LookHost leaves out the flames of today when the style %s is drawn', async (style) => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.setLooks([style]);
    await untilDrawn(host, v.frame);
    v.drawn.length = 0;
    // Act
    v.frame();
    // Assert
    expect(v.drawn.flatMap((d) => d.visible)).toEqual(['ground', 'trees', 'smoke', 'embers', 'icons']);
  });

  /** What:  every other way to draw the smoke also leaves out the smoke of today.
   *  Why:   with one of them the smoke would be drawn twice, and hide twice as much of the fire.
   *  ELI18: There are three ways to draw the new smoke. With each way, the old smoke must not show. */
  it.each(['h10', 'g8'])('LookHost leaves out the smoke of today when the style %s is drawn', async (style) => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.setLooks([style]);
    await untilDrawn(host, v.frame);
    v.drawn.length = 0;
    // Act
    v.frame();
    // Assert
    expect(v.drawn.flatMap((d) => d.visible)).toEqual(['ground', 'trees', 'flames', 'embers', 'icons']);
  });

  /** What:  switching a look off brings back the frame of today, with every object.
   *  Why:   embers or icons could stay lost after a person has tried a look.
   *  ELI18: Switch the look on, then off. The map must be complete again. */
  it('LookHost draws the frame of today again when the look is switched off', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.setLooks(['g4', 'g9']);
    await untilDrawn(host, v.frame);
    host.setLooks([]);
    v.drawn.length = 0;
    // Act
    v.frame();
    // Assert
    expect(v.drawn).toEqual([{ target: null, visible: EVERYTHING }]);
  });

  /** What:  drawing with every built look on leaves each byte of the simulation's result as it was (rule 1).
   *  Why:   a picture could change the fire, and nobody would see that the numbers come from the drawing.
   *  ELI18: The looks read the result of the simulation. They must never write in it. */
  it('LookHost leaves the result of the simulation untouched when every look is on', async () => {
    // Arrange
    const v = fakeView();
    const snap = { time: 3600, fire: lineFire(), atmosphere: smokyAir() } as unknown as SimSnapshot;
    Object.assign(v.inside, { snap, timeFrom: 3540, timeTo: 3600 });
    const host = new LookHost(v.inside);
    const before = fingerprint(snap);
    host.setLooks(cleanLooks(LOOKS.map((l) => l.id)));
    // Act
    await untilDrawn(host, v.frame);
    v.frame();
    // Assert
    expect([host.report().volume?.smoke, fingerprint(snap)]).toEqual(['simulated', before]);
  });

  /** What:  trees and ground of today are left out when a look stands in for them.
   *  Why:   two forests would stand in the same place, or the old ground would show through the new one.
   *  ELI18: A look can bring its own trees and ground. The old ones must not show then. */
  it('LookHost leaves out trees and ground of today when a look replaces them', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.add(plainLook({ replaces: () => ['trees', 'ground'] }));
    host.setLooks(['g9']);
    await untilDrawn(host, v.frame);
    v.drawn.length = 0;
    // Act
    v.frame();
    // Assert: the smoke of today may still be there, because the look of G9 itself is being prepared.
    expect(v.drawn.flatMap((d) => d.visible).filter((o) => o === 'trees' || o === 'ground')).toEqual([]);
  });

  /** What:  the camera of a look works on the joined picture before anything reaches the screen.
   *  Why:   glare and exposure would be made from the frame before, or from a picture that is already cut to the screen.
   *  ELI18: First the picture is put together. Then the camera changes it. Then the screen shows it. */
  it('LookHost calls the camera of a look between the joined picture and the screen', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    let targets: boolean[] = [];
    host.add(plainLook({ develop: () => void (targets = v.drawn.map((d) => d.target === null)) }));
    host.setLooks(['g9']);
    await untilDrawn(host, v.frame);
    v.drawn.length = 0;
    // Act
    v.frame();
    // Assert: when it was called, pictures were drawn and none of them on the screen.
    expect([targets.length > 1, targets.includes(true)]).toEqual([true, false]);
  });

  /** What:  another light of a look stays out of the values that today's materials use.
   *  Why:   the ground and the trees of today would get a wrong haze, and keep it after the look is switched off.
   *  ELI18: A look can change the light. It changes its own copy and not the values of the map. */
  it('LookHost keeps the haze of today when a look changes the light', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.add(plainLook({ light: (view) => (view.uFogDensity!.value = 9) }));
    host.setLooks(['g9']);
    // Act
    await untilDrawn(host, v.frame);
    v.frame();
    // Assert
    expect(v.inside.u.uFogDensity!.value).toBe(0);
  });

  /** What:  the scene goes straight to the screen when no look that is on needs the picture.
   *  Why:   a cheap look would pay for a whole picture and a pass over the full screen.
   *  ELI18: The look changes only the ground. Then the map draws once, as before. */
  it('LookHost draws the scene straight to the screen when every look is plain', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.add(plainLook({ ids: ['h20'], plain: true }));
    (host as unknown as { on: Set<string> }).on = new Set(['h20']);
    v.frame();
    v.drawn.length = 0;
    // Act
    v.frame();
    // Assert
    expect(v.drawn.map((d) => d.target)).toEqual([null, null]);
  });

  /** What:  the host does not ask for more frames for a look that can never be prepared.
   *  Why:   a map that stands still would draw 60 times a second for nothing.
   *  ELI18: The look is broken. The map must not wait for it. */
  it('LookHost asks for no frame when a look is broken', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.add(plainLook({ ids: ['h19'], broken: true, prepare: () => false })); // H19 is not built: no other look answers to it
    (host as unknown as { on: Set<string> }).on = new Set(['h19']);
    // Act
    v.frame();
    await new Promise((done) => setTimeout(done, 40));
    // Assert
    expect(v.inside.dirty).toBe(false);
  });

  /** What:  while the cost is measured, the map's own frames are not drawn.
   *  Why:   each measured frame would also wait for the map's own frame, and the time would be twice too long.
   *  ELI18: We measure the time of one picture. No other picture must be drawn at the same time. */
  it('LookHost draws only the measured frames when the cost is measured', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    const context = { ...v.inside.renderer.getContext(), readPixels: () => undefined };
    v.inside.renderer.getContext = () => context as unknown as WebGL2RenderingContext;
    let own = 0;
    const loop = setInterval(() => {
      const before = v.drawn.length;
      v.frame();
      own += v.drawn.length - before;
    }, 0);
    // Act
    await host.measure(v.frame, 10, [[]]);
    clearInterval(loop);
    // Assert
    expect(own).toBe(0);
  });

  /** What:  the smoke of a new snapshot is worked in after the frame that brings the flames.
   *  Why:   all the work in one frame would hold the picture up each time that the simulation gives a new result.
   *  ELI18: A new result has much data. The map takes it in small parts, one part for each picture. */
  it('LookHost takes the smoke in a later frame than the flames when a snapshot arrives', async () => {
    // Arrange
    const v = fakeView();
    const host = new LookHost(v.inside);
    host.setLooks(['g4', 'g9']);
    await untilDrawn(host, v.frame);
    const snap = { time: 3600, fire: lineFire(), atmosphere: smokyAir() } as unknown as SimSnapshot;
    Object.assign(v.inside, { snap, timeFrom: 3540, timeTo: 3600, measuring: true });
    const seen: string[] = [];
    // Act
    for (let i = 0; i < 3; i++) {
      v.frame();
      seen.push(`${host.report().volume!.flameCells > 0} ${host.report().volume!.smoke}`);
    }
    // Assert
    expect(seen).toEqual(['true none', 'true none', 'true simulated']);
  });

  /** What:  each look that Settings or the View menu offers has one part of the map that draws it.
   *  Why:   when the work of several people is joined, a look can get lost, or be drawn twice, without a message.
   *  ELI18: Each switch must have one drawing behind it: not none, and not two. */
  it('LookHost has exactly one part for each look when the look is built', () => {
    // Arrange
    const built = LOOKS.filter((l) => l.built).map((l) => l.id);
    // Act
    const served = insideHost(new LookHost(fakeView().inside)).looks.flatMap((l) => l.ids);
    // Assert
    expect([...served].sort()).toEqual([...built].sort());
  });

  /** What:  with all looks on, the last pass declares no function and no value twice.
   *  Why:   the graphics card refuses such a text, and then no look at all is drawn.
   *  ELI18: Many people wrote parts of one program. Two parts must not use the same name. */
  it('LookHost joins all looks without a name that is there twice', () => {
    // Arrange
    const { looks } = insideHost(new LookHost(fakeView().inside));
    const text = composeText(looks.flatMap((l) => l.compose ?? [])).replace(/\/\/.*$|\/\*[\s\S]*?\*\//gm, '');
    // Act
    const values = [...text.matchAll(/^\s*uniform\s+(?:(?:highp|mediump|lowp)\s+)?\w+\s+(\w+)/gm)].map((m) => m[1]!);
    const functions = [...text.matchAll(/^(?:void|bool|u?int|float|[iub]?vec[234]|mat[234])\s+(\w+)\s*\([^;{)]*\)\s*\{/gm)].map((m) => m[1]!);
    const names = [...values, ...functions];
    // Assert
    expect([names.length > 100, names.filter((n, i) => names.indexOf(n) !== i)]).toEqual([true, []]);
  });

  /** What:  a value of the last pass that two looks name alike is the same value.
   *  Why:   the look that comes last would silently win, and the other one would draw with a wrong number.
   *  ELI18: Two looks use one name for a number. Then it must be the same number. */
  it('LookHost gives no name to two different values when all looks are joined', () => {
    // Arrange
    const { looks, view } = insideHost(new LookHost(fakeView().inside));
    const seen = new Map<string, THREE.IUniform>(Object.entries(view));
    const twice: string[] = [];
    // Act
    for (const l of looks) {
      for (const [name, value] of Object.entries(l.compose?.uniforms ?? {})) {
        if (seen.has(name) && seen.get(name) !== value) twice.push(name);
        seen.set(name, value);
      }
    }
    // Assert
    expect(twice).toEqual([]);
  });

  /** What:  the wind change (J17) and the wind in the plants (H18) are both given back at the end.
   *  Why:   the two had the same name in the code once; the one that is forgotten keeps memory of the graphics card for good.
   *  ELI18: The map closes. Both wind looks must clean up after themselves. */
  it('LookHost ends both looks of the wind when the map closes', () => {
    // Arrange
    const host = new LookHost(fakeView().inside);
    const both = insideHost(host).looks.filter((l) => l instanceof WindChangeLook || l instanceof WindInPlantsLook);
    const ended: string[] = [];
    for (const l of both) {
      const dispose = l.dispose.bind(l);
      l.dispose = () => {
        ended.push(l.ids[0]!);
        dispose();
      };
    }
    // Act
    host.dispose();
    // Assert
    expect(ended.sort()).toEqual(['h18', 'j17']);
  });
});
