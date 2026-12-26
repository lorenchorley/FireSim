// node diff.mjs FRAMES_A FRAMES_B : every value of the two sets of messages, compared bit for bit.
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { decodeMessage } from '../../../src/sim/remote/codec';

const load = (dir: string): { type: string }[] => readdirSync(dir).filter((f) => f.endsWith('.bin')).sort().map((f) => decodeMessage(new Uint8Array(readFileSync(join(dir, f)))) as { type: string });
const show = (v: unknown): string => (ArrayBuffer.isView(v) ? v.constructor.name : JSON.stringify(v))?.slice(0, 80) ?? String(v);

function walk(a: unknown, b: unknown, path: string, out: string[]): void {
  if (ArrayBuffer.isView(a) && ArrayBuffer.isView(b)) {
    const x = Buffer.from(a.buffer, a.byteOffset, a.byteLength), y = Buffer.from(b.buffer, b.byteOffset, b.byteLength);
    if (a.constructor !== b.constructor || !x.equals(y)) out.push(`${path}: ${a.constructor.name}[${x.length} bytes] differs from ${b.constructor.name}[${y.length} bytes]`);
  } else if (a !== null && b !== null && typeof a === 'object' && typeof b === 'object') {
    const keys = new Set([...Object.keys(a), ...Object.keys(b)]);
    for (const k of keys) walk((a as Record<string, unknown>)[k], (b as Record<string, unknown>)[k], `${path}.${k}`, out);
  } else if (!Object.is(a, b)) out.push(`${path}: ${show(a)} / ${show(b)}`);
}

const [from, to] = process.argv.slice(2) as [string, string];
const a = load(from), b = load(to);
console.log(`${from}: ${a.map((m) => m.type).join(' ')}`);
console.log(`${to}: ${b.map((m) => m.type).join(' ')}`);
// Run and pause follow the screen's clock: everything else is what the two solvers are asked to compute.
const asked = (m: { type: string }[]): { type: string }[] => m.filter((x) => x.type !== 'run' && x.type !== 'pause');
const out: string[] = [];
walk(asked(a), asked(b), 'messages', out);
console.log(out.length ? out.slice(0, 60).join('\n') : 'every value is the same, bit for bit');
console.log(`${out.length} differences`);
