#!/bin/bash
# guard.sh name limitMiB : kills only my host of that name above the limit
p=$(cat /tmp/claude-0/s/106314196903/scratchpad/verify-host/$1.pid); peak=0
while [ -r /proc/$p/status ]; do r=$(awk '/VmRSS/{print int($2/1024)}' /proc/$p/status 2>/dev/null); [ -z "$r" ] && break; [ $r -gt $peak ] && peak=$r; if [ $r -gt $2 ]; then kill -9 $p; echo "WATCHDOG killed $1 at $r MiB"; exit; fi; sleep 0.03; done
