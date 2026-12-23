#!/bin/bash
# Runs a job list with several processes. Start it again after a cut: it goes on from what is done.
#   bash studies/cliff-effect/scripts/batch.sh <jobs.json> <outDir> <processes>
set -u
jobs=$1; out=$2; n=${3:-6}; code=0
mkdir -p "$out"; t=$(date +%s); pids=()
for ((q=0; q<n; q++)); do
  node --max-old-space-size=1000 studies/cliff-effect/scripts/launch.mjs run.ts "$jobs" "$out" $q $n & pids+=($!)
done
for p in "${pids[@]}"; do wait $p || code=1; done
echo "batch: $(ls "$out"/*.json | wc -l) runs in $out, $(( $(date +%s) - t )) s, exit $code"
exit $code
