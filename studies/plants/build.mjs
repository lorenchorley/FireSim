// Makes studies/plants/plants.html: one file, no network. Run: node studies/plants/build.mjs [OUT.html]
// Needs vite from the node_modules of the repository (NODE_ROOT=<folder with node_modules> when the worktree has none).
import { readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = fileURLToPath(new URL('.', import.meta.url));
const root = process.env.NODE_ROOT || join(here, '../..');
const { build } = await import(createRequire(join(root, 'package.json')).resolve('vite').replace(/^([A-Z]:)/, 'file:///$1'));
const facts = JSON.parse(readFileSync(join(here, 'species.json'), 'utf8'));
const r = await build({
  configFile: false, root: here, publicDir: false, logLevel: 'warn',
  define: { __FACTS__: JSON.stringify({ species: facts.species, reserve: facts.reserve }) },
  build: { write: false, target: 'es2022', lib: { entry: join(here, 'page.ts'), formats: ['es'], fileName: () => 'page.js' } },
});
const script = [r].flat()[0].output.filter((o) => o.type === 'chunk').map((o) => o.code).join('\n').replace(/<\/script/g, '<\\/script');
const html = readFileSync(join(here, 'page.html'), 'utf8').replace('/*SCRIPT*/', () => script);
const out = process.argv[2] || join(here, 'plants.html');
writeFileSync(out, html);
console.log(`${out}: ${Math.round(html.length / 1024)} KB, ${facts.species.length} species in the facts`);
