// Vitest global set-up: a run without the speed checks says so at its end, whatever its reporter.
export default function setup() {
  return () => {
    if (process.env.FIRESIM_SPEED !== '1') process.stderr.write('\nNOT PART OF THIS RUN: the speed checks (tests with the tag "speed", shown as skipped). Run them alone, last: npm run test:speed\n');
  };
}
