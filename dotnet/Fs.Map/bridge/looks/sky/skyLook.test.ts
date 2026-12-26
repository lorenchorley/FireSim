import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SceneInside } from '../../air/sceneInside';
import type { LookFields } from '../fields';
import type { LookId } from '../looks';
import { fingerprint, smokyAir } from '../testRun';
import { smokeFromAir } from '../volume/smokeField';
import { SkyLook } from './skyLook';

/** A view and a scene with today's light, a sun of the given height, and an eye on the ground in the shade of the smoke. */
function stage(more: { elevation?: number; layers?: object; weather?: object; smoke?: number; on?: LookId[]; nightLighting?: number } = {}) {
  const u = (value: unknown): THREE.IUniform => ({ value });
  const el = ((more.elevation ?? 60) * Math.PI) / 180;
  const colour = (r: number, g: number, b: number): THREE.IUniform => u(new THREE.Color(r, g, b));
  const view = {
    uNight: u(0), uToSun: u(new THREE.Vector3(Math.cos(el), 0, Math.sin(el))), uCameraPlace: u(new THREE.Vector3(550, 450, 602)), uLightExposure: u(1),
    uSunLight: colour(1.3, 1.3, 1.3), uSkyLight: colour(0.2, 0.3, 0.4), uFogColour: colour(0.5, 0.5, 0.5), uFogDensity: u(0.0001), uSmokeRed: u(new THREE.Vector3()), uSmokeShade: u(1),
  }; // prettier-ignore
  const scene = new THREE.Scene();
  const light = { uSunColour: colour(1, 1, 1), uSunI: u(1.3), uSkyAmb: colour(0.4, 0.6, 0.8), uAmbI: u(0.5) };
  const weather = { cloudCover: 0, relativeHumidity: 40, ...more.weather };
  const inside = {
    scene, hf: null, snap: { stats: { weather } }, smoke: { uniforms: { uSunColour: colour(1, 1, 1), uSunI: u(1.3), uSkyAmb: colour(0.4, 0.6, 0.8), uAmbI: u(0.5) } },
    u: { ...light, uGroundAmb: colour(0.1, 0.1, 0.1), uFogDensity: u(0.0001), uShadowGain: u(more.nightLighting ?? 1) },
    layers: { smoke: true, overlay: 'none', zones: false, vegetation: true, canopyStyle: 'real', ...more.layers },
  } as unknown as SceneInside; // prettier-ignore
  const fields = { noiseReady: () => true, smoke: smokeFromAir(smokyAir(more.smoke), 600), u: { uSmokeMix: u(1) } } as unknown as LookFields;
  const look = new SkyLook(view, fields);
  look.setOn(new Set(more.on ?? ['g19', 'h9', 'j6']));
  const uniforms = look.compose.uniforms;
  const lit = (): string => JSON.stringify([Object.values(inside.u), Object.values(inside.smoke.uniforms)].map((a) => a.map((x) => x.value as unknown)));
  return { view, inside, look, lit, uniforms, fields, dome: () => scene.getObjectByName('look-sky') };
}

describe('SkyLook', () => {
  /** What:  after the scene is drawn, the materials of the map have exactly the light that they had before.
   *  Why:   the light of the look would stay in the map after the look is switched off.
   *  ELI18: The look lends its light to the map for one drawing. Then it gives the old light back. */
  it("SkyLook puts today's light back when the scene is drawn", () => {
    // Arrange
    const s = stage();
    const before = s.lit();
    s.look.light(s.view, s.inside);
    const during = s.lit();
    // Act
    s.look.march();
    // Assert
    expect([during !== before, s.lit()]).toEqual([true, before]);
  });

  /** What:  while a coloured layer is shown, ground and trees keep today's light and get no shade and no haze (GRAPHICS.md rule 3).
   *  Why:   a dark or copper colour would no longer match the key of the layer, and a trainee would read a wrong number.
   *  ELI18: The colours of the map have a meaning. The look must not change these colours. */
  it.each([[{ overlay: 'slope' }], [{ zones: true }], [{ canopyStyle: 'coded' }]])('SkyLook leaves the ground as it is when a coloured layer is shown (rule 3): %j', (layers) => {
    // Arrange
    const s = stage({ layers });
    const before = s.lit();
    // Act
    s.look.light(s.view, s.inside);
    // Assert
    expect([s.lit(), s.uniforms.uSkyDay!.value, s.uniforms.uSkyAir!.value]).toEqual([before, false, false]);
  });

  /** What:  the picture of the smoke and the weather have the same bytes before and after a frame (GRAPHICS.md rule 1).
   *  Why:   a look could change the run that it only has to show.
   *  ELI18: The look reads the simulation. It must never write to it. */
  it('SkyLook leaves smoke and weather as they were when it lights a frame', () => {
    // Arrange
    const s = stage();
    const before = [fingerprint(s.fields.smoke), fingerprint(s.inside.snap)];
    // Act
    s.look.light(s.view, s.inside);
    // Assert
    expect([fingerprint(s.fields.smoke), fingerprint(s.inside.snap)]).toEqual(before);
  });

  /** What:  the sun seen from under the smoke has more red than blue on the screen, compared with the sun without smoke.
   *  Why:   the small red sun of a smoky day (J6) would be a white spot.
   *  ELI18: You look at the sun through smoke. The sun must look red. */
  it('SkyLook shows a redder sun when smoke stands before it', () => {
    // Arrange
    const [clear, smoky] = [stage({ layers: { smoke: false } }), stage({ smoke: 2e-3 })];
    // Act
    const ratio = [clear, smoky].map((s) => {
      s.look.light(s.view, s.inside);
      const d = s.uniforms.uSkyDisc!.value as THREE.Vector4;
      return d.x / d.z;
    });
    // Assert
    expect(ratio[1]).toBeGreaterThan(ratio[0]! * 1.02);
  });

  /** What:  the clouds of the look cover as much of the sky as the simulated weather says.
   *  Why:   the picture would show fair weather in a run with an overcast sky.
   *  ELI18: The weather says 80 % clouds. The look must use 80 %. */
  it('SkyLook takes its clouds from the weather when the weather gives a cloud cover', () => {
    // Arrange
    const s = stage({ weather: { cloudCover: 80 } });
    // Act
    s.look.light(s.view, s.inside);
    // Assert
    expect(s.uniforms.uCover!.value).toBe(0.8);
  });

  /** What:  with only H9 on, the sky of the look stays away.
   *  Why:   each switch must do only what its name says.
   *  ELI18: One switch is for the sky. The other is for the shade of the smoke. They work alone. */
  it('SkyLook does not draw its sky when only the smoke shade is on', () => {
    // Arrange
    const s = stage({ on: ['h9'] });
    // Act
    s.look.light(s.view, s.inside);
    // Assert
    expect([s.dome()?.visible ?? false, s.uniforms.uSkyDay!.value]).toEqual([false, true]);
  });

  /** What:  the setting "Night lighting" at full strength keeps today's light on the ground.
   *  Why:   a person who asked for a bright map at night would get a black one.
   *  ELI18: The user can ask for a bright map at night. The look must respect that. */
  it('SkyLook keeps the light of the map when the user has night lighting at full strength', () => {
    // Arrange
    const s = stage({ nightLighting: 0 });
    // Act
    s.look.light(s.view, s.inside);
    // Assert
    const c = s.inside.u.uSunColour!.value as THREE.Color;
    expect([c.r, c.g, c.b].map((v) => v * (s.inside.u.uSunI!.value as number))).toEqual([1.3, 1.3, 1.3]);
  });

  /** What:  copper light alone changes the colour of the shade but takes no light away.
   *  Why:   the switch "Copper light" would also darken the map, which is the work of another switch.
   *  ELI18: One switch gives colour. The other switch makes it dark. Copper alone must not make it dark. */
  it("SkyLook leaves G9's shade in place when only copper light is on", () => {
    // Arrange
    const s = stage({ on: ['j6'] });
    // Act
    s.look.light(s.view, s.inside);
    // Assert
    expect([s.view.uSmokeShade.value, (s.uniforms.uSkyTint!.value as THREE.Vector4).w, s.uniforms.uSkyOpen!.value]).toEqual([1, 0, 1]);
  });
});
