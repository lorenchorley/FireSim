import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { BurnState, type SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import { EmberLook } from '../embers/emberLook';
import type { LookFrame } from '../lookTypes';
import type { LookId } from '../looks';
import { fingerprint, lineFire } from '../testRun';
import { fireLamps, flameArea, lightPlace, mapSides, MOST_LAMPS } from './fireLamps';
import { FireLight } from './fireLight';
import { litTreeText, putBeside } from './fireLightGlsl';

const NOW = 3600;

/** A fire that burns in many small places, far from each other. */
function scattered() {
  const fire = lineFire({ n: 80 });
  fire.arrivalTime.fill(Infinity);
  fire.burnState.fill(0);
  for (let j = 2; j < 80; j += 6) {
    for (let i = 2; i < 80; i += 6) {
      const k = j * 80 + i;
      fire.arrivalTime[k] = NOW - 10;
      fire.burnState[k] = BurnState.Burning;
      fire.flameHeight[k] = 4;
      fire.ros[k] = 0.1;
      fire.intensity[k] = 2000;
    }
  }
  return fire;
}

describe('fireLamps', () => {
  /** What:  the number of lamps stays under the limit for a fire with many separate flames.
   *  Why:   the light picture would take too long, or the last flames would give no light.
   *  ELI18: Many small fires burn. Some of them share one lamp. */
  it('fireLamps gives at most the allowed number of lamps when many places burn (G5)', () => {
    // Arrange
    const fire = scattered();
    // Act
    const lamps = fireLamps(fire, NOW);
    // Assert
    expect([lamps.length > 1, lamps.length <= MOST_LAMPS]).toEqual([true, true]);
  });

  /** What:  the lamps together have the flame area of all burning cells.
   *  Why:   a large fire would get darker only because its flames are put together.
   *  ELI18: Flames are joined into lamps. No light gets lost. */
  it('fireLamps keeps the whole area of the flames when it joins cells (G5)', () => {
    // Arrange
    const fire = scattered();
    const all = Array.from(fire.arrivalTime, (_, k) => flameArea(fire, k, NOW)).reduce((a, b) => a + b, 0);
    // Act
    const sum = fireLamps(fire, NOW).reduce((a, l) => a + l.area, 0);
    // Assert
    expect(sum).toBeCloseTo(all, 3);
  });

  /** What:  a straight front from south to north gives lamps that run from south to north.
   *  Why:   the light would stand across the front and shine from places without flames.
   *  ELI18: The lamp must lie along the line of fire. */
  it('fireLamps lays the lamps along the front when the front is straight (G5)', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const lamps = fireLamps(fire, NOW, 1);
    // Assert
    expect(Math.abs(lamps[0]!.by - lamps[0]!.ay)).toBeGreaterThan(3 * Math.abs(lamps[0]!.bx - lamps[0]!.ax));
  });

  /** What:  there is no lamp when no cell has flames.
   *  Why:   light without fire would tell a trainee that something burns (rule 2).
   *  ELI18: Nothing burns. Then nothing gives light. */
  it('fireLamps gives no lamp when nothing burns (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    fire.arrivalTime.fill(Infinity);
    fire.burnState.fill(0);
    // Act
    const lamps = fireLamps(fire, NOW);
    // Assert
    expect(lamps).toEqual([]);
  });
});

describe('lightPlace', () => {
  /** What:  the light picture stays inside the map.
   *  Why:   a part of the small picture would be spent on ground that does not exist.
   *  ELI18: The light is only worked out where there is ground. */
  it('lightPlace stays inside the map when the fire is at its edge (G5)', () => {
    // Arrange
    const lamp = { ax: 0, ay: 0, bx: 100, by: 0, tall: 5, area: 500 };
    // Act
    const place = lightPlace([lamp], [0, -500, 4000, 4000]);
    // Assert
    expect(place).toEqual([0, -500, 1600, 2000]);
  });
});

describe('mapSides', () => {
  /** What:  the sides of the light picture that are the end of the map are known.
   *  Why:   a rock wall near the end of the map stayed dark beside the fire.
   *  ELI18: The light gets weak at the edge of its picture. At the end of the map it must stay strong. */
  it('mapSides marks only the sides where the map ends when the light picture touches them (G5)', () => {
    // Act
    const sides = mapSides([0, 100, 1000, 900], [0, -500, 4000, 1500]);
    // Assert
    expect(sides).toEqual([1, 0, 0, 1]);
  });
});

describe('litTreeText', () => {
  /** What:  the places in today's tree shader where the light comes in are there, once each.
   *  Why:   a change in src/render could take the light of the trees away.
   *  ELI18: The light adds text to the old shader of the trees. It must find the correct places. */
  it('litTreeText adds the light to the shader of the trees when it is the one of today (G5)', () => {
    // Act
    const text = litTreeText();
    // Assert
    expect([text.vert.includes('vFl = vec4(flT.g'), text.frag.includes('flFace * vFl.w')]).toEqual([true, true]);
  });
});

describe('litTreeText (crowns)', () => {
  /** What:  the crowns thin out by today's picture of the flames, not by the new light.
   *  Why:   the light reaches far, and whole forests lost their crowns in it.
   *  ELI18: The light shines on a far tree. The tree must keep its leaves. */
  it('litTreeText thins the crowns by the old picture when the new light reaches far (G5)', () => {
    // Act
    const thin = litTreeText().vert.split('\n').find((l) => l.includes('float flameNear'));
    // Assert
    expect(thin).toContain('texture(uFlNear');
  });
});

describe('putBeside', () => {
  /** What:  an error when the place in the text is missing.
   *  Why:   the look would be on and show nothing, without a message.
   *  ELI18: The text has another form now. Somebody must hear about it. */
  it('putBeside gives an error when the place is not there', () => {
    // Act
    const act = (): string => putBeside('void main() {}', 'vec3 glow', (s) => s);
    // Assert
    expect(act).toThrow('has changed');
  });
});

function light() {
  const snap = { time: NOW, fire: lineFire() } as unknown as SimSnapshot;
  const tree = new THREE.Mesh(new THREE.BufferGeometry(), new THREE.ShaderMaterial({ uniforms: { uGlow: { value: null } } }));
  const group = new THREE.Group().add(tree);
  const inside = { snap, vegetation: { group }, hf: { grid: snap.fire.grid, heightAt: () => 0 }, heldStill: true, dirty: false } as unknown as SceneInside;
  const it = new FireLight(inside, { uClock: { value: 0 } });
  const today = { texture: new THREE.Texture(), place: new THREE.Vector4(1, 2, 3, 4) };
  const uniforms = { uGlow: { value: today.texture as unknown }, uGlowXf: { value: today.place.clone() } };
  let passes = 0;
  const frame = { inside, dt: 0.03, pass: () => void passes++ } as unknown as LookFrame;
  const card = { getContext: () => ({ getExtension: () => null }), compile: () => undefined } as unknown as THREE.WebGLRenderer;
  const show = async (): Promise<void> => {
    it.prepareTrees(card, new THREE.Camera());
    await Promise.resolve();
    await Promise.resolve();
    it.step(frame);
    it.putIn(uniforms);
  };
  return { light: it, snap, tree, treeToday: tree.material, uniforms, today, frame, show, passes: () => passes };
}

describe('EmberLook', () => {
  /** What:  the small fires of J9 give no light of their own when the light from the fire is on.
   *  Why:   the ground around a small fire would be lit twice.
   *  ELI18: The fire already lights the ground. A second light would be too much. */
  it('EmberLook leaves out the light of small fires when the light from the fire is drawn (J9, G5)', () => {
    // Arrange
    const it = new EmberLook({});
    const on = new Set<LookId>(['j9', 'g5']);
    it.setOn(on);
    const inside = { snap: null, layers: {}, u: {}, timeFrom: 0, timeTo: 0 };
    // Act
    it.march({ inside, camera: new THREE.PerspectiveCamera(), fields: {}, drawn: on } as unknown as LookFrame);
    // Assert
    expect((it as unknown as { u: { uLights: THREE.IUniform } }).u.uLights.value).toBe(false);
  });
});

describe('FireLight', () => {
  /** What:  switching off gives the light picture of today back, with its place.
   *  Why:   the ground would keep the new light, or read the old picture at a wrong place.
   *  ELI18: The switch goes off. The old light must come back. */
  it('FireLight gives the light of today back when it is switched off (G5)', async () => {
    // Arrange
    const v = light();
    await v.show();
    // Act
    v.light.putBack(v.uniforms);
    // Assert
    expect([v.uniforms.uGlow.value === v.today.texture, v.uniforms.uGlowXf.value.toArray()]).toEqual([true, [1, 2, 3, 4]]);
  });

  /** What:  switching off gives the trees the material of today back.
   *  Why:   the trees would keep a shader that nobody asked for.
   *  ELI18: The switch goes off. The trees look as before. */
  it('FireLight gives the trees of today back when it is switched off (G5)', async () => {
    // Arrange
    const v = light();
    await v.show();
    const lit = v.tree.material !== v.treeToday;
    // Act
    v.light.putBack(v.uniforms);
    // Assert
    expect([lit, v.tree.material === v.treeToday]).toEqual([true, true]);
  });

  /** What:  our trees get today's picture of the flames, with its place.
   *  Why:   crowns would thin out at a wrong place, or everywhere the light reaches.
   *  ELI18: The tree asks how near the fire is. It must get the old answer. */
  it('FireLight gives the picture of today to the trees when its own light is in place (G5)', async () => {
    // Arrange
    const v = light();
    // Act
    await v.show();
    // Assert
    const u = (v.tree.material as THREE.ShaderMaterial).uniforms;
    expect([u.uFlNear!.value === v.today.texture, u.uFlNearXf!.value.toArray()]).toEqual([true, [1, 2, 3, 4]]);
  });

  /** What:  the same snapshot is worked out once.
   *  Why:   the light would cost its full time in each frame.
   *  ELI18: The fire did not change. The light is not worked out again. */
  it('FireLight does nothing more when the snapshot stays the same (G5)', async () => {
    // Arrange
    const v = light();
    await v.show();
    const before = v.passes();
    // Act
    v.light.step(v.frame);
    // Assert
    expect([before > 0, v.passes()]).toEqual([true, before]);
  });

  /** What:  the snapshot has the same bytes before and after.
   *  Why:   the drawing could change the result of the simulation (rule 1).
   *  ELI18: The light reads the fire. It must not write in it. */
  it('FireLight leaves the snapshot untouched when it works out the light (rule 1)', async () => {
    // Arrange
    const v = light();
    const before = fingerprint(v.snap);
    // Act
    await v.show();
    // Assert
    expect(fingerprint(v.snap)).toBe(before);
  });
});
