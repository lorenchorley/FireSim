import * as THREE from 'three';
import { describe, expect, it, vi } from 'vitest';
import { BurnState, type FuelMap, type SimSnapshot } from '../../../../../src/core/types';
import { TerrainLayer } from '../../../../../src/render/terrainLayer';
import type { SceneInside } from '../../air/sceneInside';
import { realGroundText } from '../land/realGroundGlsl';
import type { LookFrame } from '../lookTypes';
import type { LookId } from '../looks';
import { fingerprint, lineFire } from '../testRun';
import { burnField, crowns, fuelGone, scorchHeight } from './burnField';
import { burntGroundText } from './groundGlsl';
import { GroundLook } from './groundLook';
import { DampMap } from '../land/country';
import { threadPlaces } from './threads';
import { WET_FROM, WET_FULL, wetness } from './wetField';

const NOW = 3600;

/** A forest of 20 m on every cell of the test fire. */
function forest(fire = lineFire(), tall = 20): FuelMap {
  const n = fire.grid.nx * fire.grid.ny;
  return { grid: fire.grid, canopyHeight: new Float32Array(n).fill(tall), canopyCover: new Float32Array(n).fill(0.8) } as unknown as FuelMap;
}

/** Today's ground as src/render makes it, without a graphics card. */
function todaysGround(): TerrainLayer {
  const n = 24;
  const grid = lineFire().grid;
  const flat = (): Float32Array => new Float32Array(n * n);
  return new TerrainLayer({ grid, elevation: flat() } as never, { grid, elevation: flat(), dzdx: flat(), dzdy: flat(), minElevation: 0, maxElevation: 1 } as never, {});
}

/** The state after some rain: how hard it rains now (mm/h) and the moisture of the dead fuel in every cell (%). */
function look(rain = 0, moisture = 8) {
  const ground = todaysGround();
  const today = { material: ground.mesh.material as THREE.ShaderMaterial, aux: ground.uniforms.uFireAux!.value as unknown };
  const fire = lineFire();
  const snap = { time: NOW, fire, moisture: new Float32Array(fire.arrivalTime.length).fill(moisture), stats: { weather: { precipitation: rain } } } as unknown as SimSnapshot;
  const inside = { terrainLayer: ground, scene: new THREE.Scene(), hf: { heightAt: () => 0 }, sampler: null, fuel: forest(fire), snap } as unknown as SceneInside;
  const it = new GroundLook(inside, { uClock: { value: 0 } }, new DampMap());
  const card = { getContext: () => ({ getExtension: () => null }), compile: () => undefined } as unknown as THREE.WebGLRenderer;
  const show = async (...ids: LookId[]): Promise<void> => {
    it.setOn(new Set(ids));
    for (let i = 0; i < 5 && !it.prepare(card, new THREE.Camera()); i++) await Promise.resolve();
  };
  return { look: it, inside, ground, today, snap, show };
}

describe('burntGroundText', () => {
  /** What:  the places in today's ground shader where the look comes in are all there, once each.
   *  Why:   a change in src/render could take the look away, or put it in the wrong place.
   *  ELI18: The look adds text to the text of the old shader. It must find the correct places. */
  it('burntGroundText adds the burnt ground before the coloured layers when it gets the shader of today (rule 3)', () => {
    // Arrange
    const today = todaysGround().material.fragmentShader;
    // Act
    const text = burntGroundText(today);
    // Assert
    expect([text.indexOf('gbGround(gbP, dt') > 0, text.indexOf('gbGround(gbP, dt') < text.indexOf('vec4 ov = overlayColour(')]).toEqual([true, true]);
  });

  /** What:  the light of H16 on the rock is off while the light of G5 is drawn.
   *  Why:   rock above a fire would take the light of the same flames twice.
   *  ELI18: Two looks can light the rock. Only one of them must do it at a time. */
  it('realGroundText leaves out the light of H16 when the light of G5 is drawn (G5, H16)', () => {
    // Arrange
    const ground = burntGroundText(todaysGround().material.fragmentShader);
    // Act
    const text = realGroundText(ground);
    // Assert
    expect(text).toContain('glowLight += rgFire * (1.0 - uFireLit);');
  });

  /** What:  a shader without these places gives a clear error.
   *  Why:   the ground would be drawn as today, and nobody would know that the look is missing.
   *  ELI18: The program stops with a message when it does not know the shader. */
  it('burntGroundText gives an error when the shader of the ground is another one', () => {
    // Arrange
    const other = 'void main() {}';
    // Act
    const act = (): string => burntGroundText(other);
    // Assert
    expect(act).toThrow('The shader of the ground has changed');
  });
});

describe('burnField', () => {
  /** What:  a cell gets values only when the simulated fire has reached it, or beside such a cell.
   *  Why:   the ground could look burnt where the fire never came.
   *  ELI18: The fire did not reach some squares. These squares must stay empty in the picture of the burnt ground. */
  it('burnField leaves every cell empty when no burnt cell touches it (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    const { nx } = fire.grid;
    // Act
    const f = burnField(fire, forest(fire), NOW);
    // Assert
    const wrong: number[] = [];
    for (let j = 1; j < nx - 1; j++) {
      for (let i = 1; i < nx - 1; i++) {
        const near = [-1, 0, 1].some((b) => [-1, 0, 1].some((a) => fire.arrivalTime[(j + b) * nx + i + a]! <= NOW));
        if (!near && f.data.subarray((j * nx + i) * 4, (j * nx + i) * 4 + 4).some((v) => v > 0)) wrong.push(j * nx + i);
      }
    }
    expect(wrong).toEqual([]);
  });

  /** What:  the cells that glow are the cells that the simulation counts as burning.
   *  Why:   "glowing" and "burnt" could not be told apart, or would be wrong.
   *  ELI18: The simulation knows which squares still burn. The picture must show the same squares. */
  it('burnField marks a reached cell as burning when the simulation says so (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const f = burnField(fire, forest(fire), NOW);
    // Assert
    const differ = [...fire.arrivalTime.keys()].filter((k) => fire.arrivalTime[k]! <= NOW && (f.data[k * 4 + 3] === 255) !== (fire.burnState[k] === BurnState.Burning));
    expect(differ).toEqual([]);
  });

  /** What:  the bytes of the fire and of the fuel are the same before and after.
   *  Why:   a picture could change the fire (rule 1).
   *  ELI18: The function reads the fire. It must not write in it. */
  it('burnField leaves the fire and the fuel untouched when it reads them (rule 1)', () => {
    // Arrange
    const fire = lineFire();
    const fuel = forest(fire);
    const before = fingerprint([fire, fuel]);
    // Act
    burnField(fire, fuel, NOW);
    // Assert
    expect(fingerprint([fire, fuel])).toBe(before);
  });
});

describe('crowns', () => {
  /** What:  flames taller than the trees leave no crown.
   *  Why:   the hottest places would not be black from above.
   *  ELI18: A very high flame burns all the leaves. */
  it('crowns gives no crown when the simulated flame is much taller than the tree (J12)', () => {
    // Arrange
    const tree = 20;
    // Act
    const c = crowns(30000, 40, tree);
    // Assert
    expect(c).toEqual({ gone: 1, brown: 0, green: 0 });
  });

  /** What:  heat without flames in the crown turns all of it brown.
   *  Why:   the milder places would look like the hottest or like unburnt forest.
   *  ELI18: The flame is low, but the hot air kills the leaves. They become brown. */
  it('crowns gives brown crowns when the flame is low and the heat reaches the top (J12)', () => {
    // Arrange
    const tree = 20;
    // Act
    const c = crowns(3000, 6, tree);
    // Assert
    expect(c).toEqual({ gone: 0, brown: 1, green: 0 });
  });

  /** What:  a weak fire leaves the crowns green.
   *  Why:   every burnt place would look dead, also where only the ground burnt.
   *  ELI18: A small fire burns the ground. The trees above it stay green. */
  it('crowns gives green crowns when the fire is weak (J12)', () => {
    // Arrange
    const tree = 20;
    // Act
    const c = crowns(300, 1, tree);
    // Assert
    expect(c).toEqual({ gone: 0, brown: 0, green: 1 });
  });
});

describe('scorchHeight', () => {
  /** What:  the heights lie in the range that Van Wagner measured (2 to 17 m) for his weakest and strongest fire (16 and 300 kcal/s-m).
   *  Why:   a wrong factor would turn all crowns brown or none.
   *  ELI18: A scientist measured how high the heat kills leaves. Our numbers must agree with these fires. */
  it.each([
    [16 * 4.184, 2],
    [300 * 4.184, 17],
  ])('scorchHeight gives the measured height when the intensity is %d kW/m', (intensity, metres) => {
    // Arrange (the published ends of the range)
    // Act
    const h = scorchHeight(intensity);
    // Assert
    expect(Math.round(h)).toBe(metres);
  });
});

describe('fuelGone', () => {
  /** What:  the fuel comes back out of the intensity that Byram's equation gives for it.
   *  Why:   the amount of pale ash would not belong to the simulated fire.
   *  ELI18: Intensity is heat times fuel times speed. The function turns this around to find the fuel. */
  it('fuelGone gives the burnt fuel when intensity and spread rate are known', () => {
    // Arrange
    const [fuel, ros] = [1.8, 0.5];
    // Act
    const gone = fuelGone(18600 * fuel * ros, ros);
    // Assert
    expect(gone).toBeCloseTo(fuel, 10);
  });
});

describe('threadPlaces', () => {
  /** What:  each thread of smoke stands in a cell that the fire has reached.
   *  Why:   smoke would rise from ground that never burnt.
   *  ELI18: Smoke comes from burnt ground only. */
  it('threadPlaces gives places in burnt cells only when the fire has a front (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    const g = fire.grid;
    // Act
    const p = threadPlaces(fire, NOW, () => 0);
    // Assert
    const wrong: number[] = [];
    for (let i = 0; i < p.length; i += 6) if (!(fire.arrivalTime[Math.round((p[i + 1]! - g.y0) / g.cellSize) * g.nx + Math.round((p[i]! - g.x0) / g.cellSize)]! <= NOW)) wrong.push(i);
    expect([p.length > 0, wrong]).toEqual([true, []]);
  });
});

/** The rain rate that the threads of smoke and steam work with. */
function steamRain(inside: SceneInside): unknown {
  const threads = inside.scene.getObjectByName('looks-threads') as THREE.Mesh;
  return (threads.material as THREE.ShaderMaterial).uniforms.uRain!.value;
}

describe('wetness', () => {
  /** What:  fuel that no rain has wetted gives dry ground.
   *  Why:   damp night air alone would make the ground shine as after rain (rule 2).
   *  ELI18: The air is damp, but it did not rain. The ground must look dry. */
  it('wetness gives dry ground when the fuel is only as moist as the air makes it (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const wet = wetness(fire, new Float32Array(fire.arrivalTime.length).fill(WET_FROM), NOW);
    // Assert
    expect(wet).toBe(0);
  });

  /** What:  only cells that have not burnt say how wet the ground is.
   *  Why:   the model leaves burnt cells at their old dry value, and a large fire would look dry in heavy rain.
   *  ELI18: The simulation does not wet burnt squares. We ask the other squares how wet it is. */
  it('wetness leaves out the burnt cells when the rain has wetted the others (J13)', () => {
    // Arrange
    const fire = lineFire();
    const moisture = Float32Array.from(fire.arrivalTime, (t) => (t <= NOW ? 4 : WET_FULL));
    // Act
    const wet = wetness(fire, moisture, NOW);
    // Assert
    expect(wet).toBe(1);
  });
});

describe('GroundLook', () => {
  /** What:  switching the looks off gives back the material and the bytes of today.
   *  Why:   the map would stay changed for a person who has only tried a look.
   *  ELI18: Switch the look on, then off. The ground must be the old ground. */
  it('GroundLook puts the ground of today back when it is switched off', async () => {
    // Arrange
    const v = look();
    await v.show('g16', 'j12');
    // Act
    v.look.setOn(new Set());
    // Assert
    expect([v.ground.mesh.material === v.today.material, v.ground.uniforms.uFireAux!.value === v.today.aux, v.inside.scene.children.length]).toEqual([true, true, 0]);
  });

  /** What:  off and on again shows the look at once, without a new snapshot.
   *  Why:   on a paused map the switch would seem to do nothing.
   *  ELI18: The simulation is paused. The switch must still work. */
  it('GroundLook changes the ground again when it is switched on a second time without a new snapshot', async () => {
    // Arrange
    const v = look();
    await v.show('g16');
    v.look.setOn(new Set());
    // Act
    await v.show('g16');
    // Assert
    expect(v.ground.mesh.material).not.toBe(v.today.material);
  });

  /** What:  the trees keep the bytes of today when only the burnt ground is on.
   *  Why:   the switch for the ground would change the trees too.
   *  ELI18: The switch "Burnt ground" is for the ground only. */
  it('GroundLook leaves the trees as today when only G16 is on', async () => {
    // Arrange
    const v = look();
    // Act
    await v.show('g16');
    // Assert
    expect(v.ground.uniforms.uFireAux!.value).toBe(v.today.aux);
  });

  /** What:  no thread of smoke is drawn over a coloured layer.
   *  Why:   grey smoke changes the colours of the layer, and they no longer read as in the key (rule 3).
   *  ELI18: The colours of a layer have a meaning. The smoke must not lie over them. */
  it('GroundLook hides the threads of smoke when a coloured layer is shown (rule 3)', async () => {
    // Arrange
    const v = look();
    (v.ground.uniforms.uOverlayScale!.value as THREE.Vector4).z = 1;
    // Act
    await v.show('g16', 'h17', 'j13');
    // Assert
    expect(v.inside.scene.getObjectByName('looks-threads')?.visible).toBe(false);
  });

  /** What:  the light of G5 leaves the ground when a coloured layer is switched on.
   *  Why:   orange light beside the fire would change the colours of the layer, which have a meaning.
   *  ELI18: The fire lights the ground. It must not light the colours of a layer. */
  it('GroundLook puts back the glow of today when a coloured layer is shown while G5 is lit (rule 3)', async () => {
    // Arrange
    const v = look();
    Object.assign(v.inside, { heldStill: true, hf: { heightAt: () => 0, grid: lineFire().grid } });
    const glow = v.ground.uniforms.uGlow!;
    const today = glow.value as unknown;
    await v.show('g5');
    v.look.march({ inside: v.inside, dt: 0.1, pass: () => undefined } as unknown as LookFrame);
    await v.show('g5');
    const lit = glow.value as unknown;
    (v.ground.uniforms.uOverlayScale!.value as THREE.Vector4).z = 1;
    // Act
    await v.show('g5');
    // Assert
    expect([lit === today, glow.value === today]).toEqual([false, true]);
  });

  /** What:  the snapshot has the same bytes before and after.
   *  Why:   the drawing could change the result of the simulation (rule 1).
   *  ELI18: The look reads the snapshot. It must not write in it. */
  it('GroundLook leaves the snapshot untouched when it takes its data (rule 1)', async () => {
    // Arrange
    const v = look();
    const before = fingerprint(v.snap);
    // Act
    await v.show('g16', 'j12', 'h17', 'j13');
    // Assert
    expect(fingerprint(v.snap)).toBe(before);
  });

  /** What:  no steam rises when the simulated weather has no rain.
   *  Why:   a trainee would see rain that the simulation does not have (rule 2).
   *  ELI18: It does not rain. Then there is no steam. */
  it('GroundLook gives no rain to the steam when the simulated weather is dry (rule 2)', async () => {
    // Arrange
    const v = look(0);
    // Act
    await v.show('j13');
    // Assert
    expect(steamRain(v.inside)).toBe(0);
  });

  /** What:  the steam follows the simulated rain rate.
   *  Why:   heavy and light rain would look the same.
   *  ELI18: The simulation says how hard it rains. The steam uses this number. */
  it('GroundLook gives the simulated rain to the steam when J13 is on (J13)', async () => {
    // Arrange
    const v = look(10);
    // Act
    await v.show('j13');
    // Assert
    expect(steamRain(v.inside)).toBe(10);
  });

  /** What:  the switch of J13 takes the steam away while it rains.
   *  Why:   the look would go on after it is switched off.
   *  ELI18: It rains, but the switch is off. The old picture must stay. */
  it('GroundLook gives no rain to the steam when only G16 is on (J13)', async () => {
    // Arrange
    const v = look(10);
    // Act
    await v.show('g16');
    // Assert
    expect(steamRain(v.inside)).toBe(0);
  });

  /** What:  a ground that the look does not know keeps the material of today.
   *  Why:   a change in src/render would stop the whole map in place of this one look.
   *  ELI18: The look cannot find its place in the ground. The map must still show the old ground. */
  it('GroundLook leaves the ground of today when the shader is another one', async () => {
    // Arrange
    const v = look();
    v.today.material.fragmentShader = 'void main() {}';
    const said = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    // Act
    await v.show('g16');
    // Assert
    expect(v.ground.mesh.material).toBe(v.today.material);
    said.mockRestore();
  });
});
