/**
 * J18 [from the helicopter]: a slow flight along the burning front of the simulated fire, looking down at it from the side that the
 * wind comes from. It moves the camera and draws nothing. A hand on the map stops it for a while. Who asked the computer for less
 * motion gets one still place over the front.
 *
 * The flight goes in legs with a short rest: the map places its trees anew only when the camera stands still (SceneView.frame).
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { eyeFor, frontOf, nextPlace, ROOM, type Place } from './frontFlight';

/** A leg: metres along the front, seconds; then a rest (s), longer than the 0.35 s after which the map places its trees. */
const LEG_M = 170;
const LEG_S = 12;
const REST_S = 0.8;
/** When the wind turns (J17) the eye changes its side: the leg then takes longer, so that the eye never goes faster than this (m/s). */
export const FASTEST = 25;
/** The way to the front when the flight begins (s). */
const FIRST_S = 5;
/** After a hand on the map the flight goes on so much later (s). ViewKeyCard.razor says the same. */
export const HANDS_OFF_S = 10;
/** A slow computer makes larger steps, but no jump (s). */
const MOST_STEP_S = 0.25;

/** The camera of the map (src/render/cameraRig.ts, frozen), as far as it is used here. */
interface Rig {
  readonly camera: THREE.PerspectiveCamera;
  readonly controls: { readonly target: THREE.Vector3; addEventListener(type: 'start' | 'end', f: () => void): void; removeEventListener(type: 'start' | 'end', f: () => void): void };
  readonly flying: boolean;
  readonly mode: string;
}

const ease = (t: number): number => t * t * (3 - 2 * t);

export class HelicopterLook implements Look {
  readonly ids: readonly LookId[] = ['j18'];
  readonly plain = true;
  readonly moving = false;
  private on = false;
  private held = false;
  /** It has moved the camera since it was opened. */
  private begun = false;
  private wait = 0;
  private last = 0;
  private part = 1;
  private seconds = FIRST_S;
  private way: 1 | -1 = 1;
  private at: Place | null = null;
  private request = 0;
  private readonly rig: Rig;
  private readonly fromEye = new THREE.Vector3();
  private readonly toEye = new THREE.Vector3();
  private readonly fromTarget = new THREE.Vector3();
  private readonly toTarget = new THREE.Vector3();

  constructor(private readonly inside: SceneInside) {
    this.rig = (inside as unknown as { rig: Rig }).rig;
    this.rig?.controls.addEventListener('start', this.take);
    this.rig?.controls.addEventListener('end', this.leave);
  }

  private readonly take = (): void => {
    this.held = true;
  };

  private readonly leave = (): void => {
    this.held = false;
    if (this.on) this.stop();
  };

  /** The flight rests; after that it begins again from where the camera is then. */
  private stop(): void {
    this.part = 1;
    this.at = null;
    this.wait = this.still ? Infinity : HANDS_OFF_S;
  }

  /** Less motion is asked for: one place, and no way back to it after a hand. */
  private get still(): boolean {
    return !!this.inside.motionQuery?.matches;
  }

  setOn(on: ReadonlySet<LookId>): void {
    const now = on.has('j18');
    if (now === this.on) return;
    this.on = now;
    this.begun = false;
    this.part = 1;
    this.at = null;
    this.wait = 0;
    this.last = 0;
    if (now) this.ask();
  }

  private ask(): void {
    this.request = globalThis.requestAnimationFrame?.(this.frame) ?? 0;
  }

  private readonly frame = (now: number): void => {
    if (!this.on) return;
    this.step(now);
    this.ask();
  };

  /** One step of the flight at this time (ms). */
  step(now: number): void {
    const dt = this.last ? Math.min(MOST_STEP_S, Math.max(0, now - this.last) / 1000) : 0;
    this.last = now;
    if (!this.on || this.held || !this.rig) return;
    // "Fly to the fire", the top view and eye level have the camera now.
    if (this.rig.flying || this.rig.mode !== 'orbit') {
      if (this.begun) this.stop();
      return;
    }
    if (this.part >= 1) {
      this.wait -= dt;
      if (this.wait > 0 || !this.begin()) return;
    }
    this.part = this.still ? 1 : Math.min(1, this.part + dt / this.seconds);
    const k = ease(this.part);
    const { camera, controls } = this.rig;
    controls.target.lerpVectors(this.fromTarget, this.toTarget, k);
    const eye = camera.position.lerpVectors(this.fromEye, this.toEye, k);
    const hf = this.inside.hf!;
    // On the way to the front the eye must not go through a hill.
    eye.y = Math.max(eye.y, hf.worldHeightAt(eye.x, -eye.z) + (ROOM / 2) * Math.min(1, 4 * k) * hf.vex);
    this.inside.dirty = true;
    if (this.part >= 1) this.wait = this.still ? Infinity : REST_S;
  }

  /** The next leg, from where the camera is now. False: nothing burns, or the map is not ready. */
  private begin(): boolean {
    const { snap, hf } = this.inside;
    const front = snap && hf ? frontOf(snap.fire, this.at) : null;
    if (!front) {
      this.wait = 1;
      return false;
    }
    const { camera, controls } = this.rig;
    const first = this.at === null;
    const next = nextPlace(front, this.at ?? [controls.target.x, -controls.target.z], this.way, first ? 0 : LEG_M);
    this.at = next.place;
    this.way = next.way;
    const eye = eyeFor(next.place, snap!.stats?.weather?.windDir10 ?? 0, (x, y) => hf!.heightAt(x, y));
    this.fromEye.copy(camera.position);
    this.fromTarget.copy(controls.target);
    this.toEye.set(eye.x, eye.z * hf!.vex, -eye.y);
    this.toTarget.set(next.place[0], hf!.worldHeightAt(next.place[0], next.place[1]), -next.place[1]);
    this.begun = true;
    this.part = 0;
    // The easing is 1.5 times as fast in the middle as on average.
    this.seconds = first ? FIRST_S : Math.max(LEG_S, (1.5 * this.fromEye.distanceTo(this.toEye)) / FASTEST);
    return true;
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(): boolean {
    return true;
  }

  dispose(): void {
    this.on = false;
    globalThis.cancelAnimationFrame?.(this.request);
    this.rig?.controls.removeEventListener('start', this.take);
    this.rig?.controls.removeEventListener('end', this.leave);
  }
}
