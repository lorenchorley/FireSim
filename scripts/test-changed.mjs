// `npm run test:changed [-- REF]`: while you work, only the tests that import a file changed since REF (default: where the branch left develop).
// It follows imports only: a test that reads a file by its path (public/demo, docs, style sheets) is not found. The gate stays `npm run test:fast`.
import { execSync, spawnSync } from 'node:child_process';

const args = process.argv.slice(2);
const ref = args[0] && !args[0].startsWith('-') ? args.shift() : execSync('git merge-base HEAD origin/develop').toString().trim();
console.log(`Tests of what changed since ${ref} (by imports). This is not the gate.`);
const run = spawnSync('npx', ['vitest', 'run', `--changed=${ref}`, ...args], { stdio: 'inherit', shell: true, env: { ...process.env, FIRESIM_SKIP_SLOW: '1' } });
process.exit(run.status ?? 1);
