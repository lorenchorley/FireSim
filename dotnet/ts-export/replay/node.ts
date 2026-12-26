// Node: node node.js FRAMES_DIR OUT_DIR [embers=off]
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { replay } from './core';

const [from, to, change] = process.argv.slice(2) as [string, string, string?];
const frames = readdirSync(from).filter((f) => f.endsWith('.bin')).sort().map((f) => new Uint8Array(readFileSync(join(from, f))));
mkdirSync(to, { recursive: true });
const figures = replay(frames, change !== 'embers=off').map(({ arrival, ...figure }) => {
  writeFileSync(join(to, `arrival-${figure.t}.f32`), new Uint8Array(arrival.buffer));
  return figure;
});
writeFileSync(join(to, 'figures.json'), JSON.stringify(figures, null, 1));
console.log(JSON.stringify(figures));
