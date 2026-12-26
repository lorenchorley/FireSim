import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SceneInside } from '../air/sceneInside';
import type { SimSnapshot } from '../../../../src/core/types';
import { LookHost } from './lookHost';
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
  scene.add(mesh('ground'), flames, smoke, embers, mesh('icons', 20));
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
    motionQuery: null, hf: null, terrainLayer: null, snap: null, fire: null, sampler: null, layers: { flames: true, smoke: true }, atmBase: 0, heldStill: false, dirty: false, measuring: false,
    displayTime: 0, timeFrom: 0, timeTo: 0, timeT0: 0, timeDur: 1,
    flames: { mesh: flames, count: 1, uniforms: { uMinAngle: u(0), uLean: u(new THREE.Vector2()) } }, smoke: { mesh: smoke, uniforms: light },
    embers: { group: embers }, sky: { mesh: mesh('sky'), uniforms: { uSunDir: u(new THREE.Vector3(0, 1, 0)) } },
  } as unknown as SceneInside; // prettier-ignore
  const camera = new THREE.PerspectiveCamera();
  return { inside, drawn, frame: () => renderer.render(scene, camera), camera };
}

/** Draws until the looks are prepared. */
async function untilDrawn(host: LookHost, frame: () => void): Promise<void> {
  for (let i = 0; i < 2000 && host.report().drawn.length === 0; i++) {
    frame();
    await new Promise((done) => setTimeout(done, 0));
  }
}

const EVERYTHING = ['ground', 'flames', 'smoke', 'embers', 'icons'];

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
    expect(v.drawn.flatMap((d) => d.visible)).toEqual(['ground', 'smoke', 'embers', 'icons']);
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
});
