#!/bin/bash
# start.sh name flags...
V=/tmp/claude-0/s/106314196903/scratchpad/verify-host
n=$1; shift
cd /home/user/FireSim/.claude/worktrees/agent-ab50249959fe363c4
nohup node desktop/run.mjs "$@" > $V/$n.log 2>&1 &
echo $! > $V/$n.pid
for i in $(seq 100); do grep -q "Ctrl+C\|Cannot\|already\|Usage" $V/$n.log && break; sleep .1; done
cat $V/$n.log
