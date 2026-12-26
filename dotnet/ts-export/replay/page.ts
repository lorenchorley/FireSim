// A page script: window.replayFrames(framesBase64) gives the figures, the arrival times as base64.
import { replay } from './core';

const bytes = (t: string): Uint8Array => Uint8Array.from(atob(t), (c) => c.charCodeAt(0));
const text = (u: Uint8Array): string => {
  let t = '';
  for (let i = 0; i < u.length; i += 0x8000) t += String.fromCharCode(...u.subarray(i, i + 0x8000));
  return btoa(t);
};
(window as unknown as { replayFrames: unknown }).replayFrames = (frames: string[], embers: boolean) =>
  replay(frames.map(bytes), embers).map((f) => ({ ...f, arrival: text(new Uint8Array(f.arrival.buffer)) }));
