// Makes phone-looks.html, one file that opens from disk: page-phone.html, list-phone.json and the parts in phone/.
//   node build-phone.mjs
// The parts phone/base.js, flames.js and puffs.js are made before by base.mjs, flames.mjs and puffs.mjs (only when they change).
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { fill } from './compose.mjs';
import { bundle } from './phone/bundle.mjs';

const here = dirname(fileURLToPath(import.meta.url)), read = (f) => readFileSync(join(here, f), 'utf8'), list = JSON.parse(read('list-phone.json'));
const html = fill(read('page-phone.html'), { DATA: JSON.stringify(list).replace(/</g, '\\u003c'), PHONE: bundle(join(here, 'phone')).replace(/<\/script/g, '<\\/script') });
writeFileSync(join(here, 'phone-looks.html'), html); console.log(`phone-looks.html: ${Math.round(html.length / 1024)} KB, ${list.sketches.length} proposals, ${list.sketches.filter((s) => s.ms != null).length} with a measured cost`);
