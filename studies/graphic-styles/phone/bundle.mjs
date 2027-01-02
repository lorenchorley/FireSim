// Puts the parts of the phone page in one text without imports, so that a page opens from disk. A missing part (not finished yet) is an empty list.
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const FILES = ['base.js', 'flames.js', 'puffs.js', 'engine.js', 'fire.js', 'smoke.js', 'land.js'];
export function bundle(dir) { // the whole: const PHONE = { BASE, makeEngine, FIRE, ... }
  let s = 'const PHONE = {};\n';
  for (const f of FILES) {
    if (!existsSync(join(dir, f))) { console.warn(`${f} is not there yet`); continue; }
    const names = [], text = readFileSync(join(dir, f), 'utf8').replace(/\r/g, '')
      .replace(/^import\s*\{([^}]*)\}\s*from\s*['"][^'"]*['"];?[^\n]*$/gm, (m, n) => `const { ${n.replace(/\bas\b/g, ':')} } = PHONE;`)
      .replace(/^export\s+(async\s+function|function|const|let|class)\s+(\w+)/gm, (m, k, n) => { names.push(n); return `${k} ${n}`; })
      .replace(/^export const /gm, 'const ');
    for (const m of text.matchAll(/^const (?:\w+ = [^;\n]*, )/gm)) void m;
    s += `// ---- ${f}\n(() => {\n${text}\nObject.assign(PHONE, { ${names.join(', ')} });\n})();\n`;
  }
  return s;
}
