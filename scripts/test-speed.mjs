// `npm run test:speed`: only the tests with the tag `speed` (a limit on the wall clock), one worker, nothing else beside them.
// Run it on a quiet machine, after the other tests: a busy one makes them fail and says nothing about the code.
import { spawnSync } from 'node:child_process';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const tests = (dir) => readdirSync(dir, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? tests(join(dir, e.name)) : e.name.endsWith('.test.ts') ? [join(dir, e.name)] : []));
const files = ['src', 'desktop', 'tests'].flatMap(tests).filter((f) => /tags: \['speed'\]/.test(readFileSync(f, 'utf8'))).map((f) => f.replaceAll('\\', '/'));
console.log(`Speed checks: ${files.length} files, one after the other.`);
const run = spawnSync('npx', ['vitest', 'run', '--tags-filter=speed', '--maxWorkers=1', ...files, ...process.argv.slice(2)], { stdio: 'inherit', shell: true, env: { ...process.env, FIRESIM_SPEED: '1' } });
process.exit(run.status ?? 1);
