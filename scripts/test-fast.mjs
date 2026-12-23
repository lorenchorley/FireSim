// `npm run test:fast`: the unit tests without the slow ones. A script, because `NAME=value command` does not start on Windows.
import { spawnSync } from 'node:child_process';

const run = spawnSync('npx', ['vitest', 'run', ...process.argv.slice(2)], { stdio: 'inherit', shell: true, env: { ...process.env, FIRESIM_SKIP_SLOW: '1' } });
process.exit(run.status ?? 1);
