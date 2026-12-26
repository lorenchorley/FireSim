// Writes what the TypeScript explain engine was given and what it answered, for the replay of Fs.Explain.Tests.
// A file is a gzip stream (one member per frame) of [u32 length][codec frame]. Typed arrays are written once, as
// {blob, data} frames, and named {"$ref": id} in the call frames. Observation only: nothing under src/ changes.
import { createHash } from 'node:crypto';
import { appendFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { gzipSync } from 'node:zlib';
import { encodeValue } from '../../../src/sim/remote/codec';

const dir = process.env.FS_REC_DIR;
let file: string | null = null;
const blobs = new Map<string, number>();

/** Start the recording of one test file. */
export function openRecording(name: string): void {
  if (!dir) return;
  mkdirSync(dir, { recursive: true });
  file = join(dir, `${name}.rec.gz`);
  writeFileSync(file, new Uint8Array(0));
  blobs.clear();
}

function frame(v: unknown): void {
  const body = encodeValue(v);
  const out = new Uint8Array(4 + body.byteLength);
  new DataView(out.buffer).setUint32(0, body.byteLength, true);
  out.set(body, 4);
  appendFileSync(file!, gzipSync(out, { level: 4 }));
}

function blob(a: ArrayBufferView): { $ref: number } {
  const key = `${a.constructor.name}:${createHash('sha1').update(new Uint8Array(a.buffer, a.byteOffset, a.byteLength)).digest('hex')}`;
  let id = blobs.get(key);
  if (id === undefined) {
    id = blobs.size;
    blobs.set(key, id);
    frame({ blob: id, data: a });
  }
  return { $ref: id };
}

/** A copy without functions, the typed arrays replaced by their blob names. */
export function plain(v: unknown): unknown {
  if (v === null || typeof v !== 'object') return v;
  if (ArrayBuffer.isView(v)) return blob(v);
  if (Array.isArray(v)) return v.map(plain);
  const o: Record<string, unknown> = {};
  for (const [k, x] of Object.entries(v)) if (typeof x !== 'function' && x !== undefined) o[k] = plain(x);
  return o;
}

export function write(op: Record<string, unknown>): void {
  if (file) frame(plain(op));
}

export const recording = (): boolean => file !== null;

// ── answers of the callbacks asked for during one call ─────────────────────────────────────────────────────────────
type Answer = { fn: string; a: number; b?: number; out: unknown };
let answers: Answer[] | null = null;
let seen = new Set<string>();

/** Wrap a callback so that each distinct question asked during a call is written with its answer. */
export function ask<F extends (...args: never[]) => unknown>(fn: string, f: F, key: (args: unknown[]) => [number, number?]): F {
  const w = ((...args: unknown[]) => {
    const out = (f as unknown as (...a: unknown[]) => unknown)(...args);
    if (answers) {
      const [a, b] = key(args);
      const id = `${fn}:${a}:${b}`;
      if (!seen.has(id)) {
        seen.add(id);
        answers.push({ fn, a, b, out: out === undefined ? null : structuredClone(out) });
      }
    }
    return out;
  }) as unknown as F & { recorded: true };
  (w as { recorded: true }).recorded = true;
  return w;
}

/** Run `f`, collecting the answers of the wrapped callbacks. A nested call (the engine calling itself) is not split. */
export function collect<T>(f: () => T): { out: T; answers: Answer[] } {
  const before = answers;
  const beforeSeen = seen;
  answers = [];
  seen = new Set();
  try {
    const out = f();
    return { out, answers };
  } finally {
    answers = before;
    seen = beforeSeen;
  }
}
