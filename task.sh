#!/bin/bash
# task.sh <line>: one measurement; the result goes to the log as compressed text
set -u; R=$RUNNER_TEMP; cd $R; read -r what a b <<< "$1"; export DOTNET_TieredCompilation=0 DOTNET_gcServer=0; t=$(echo "$1" | md5sum | cut -c1-8); : > $t.out
if [ $what = stack ]; then
  { bin/Host stack c/$a hi.txt 2 $t.hi > $t.log 2>&1 && bin/Host stack c/$a lo.txt 2 $t.lo >> $t.log 2>&1; } || { echo "FAILED $1"; tail -5 $t.log; }
  python3 - $t.hi $t.lo <<'P' > $t.out
import sys,os
for i,f in enumerate(sys.argv[1:]):
    for l in open(f): p=l.split('\t'); print('hl'[i],os.path.basename(p[0])[:-4],*p[2:6],p[7])
P
else
  # few programs per process: a process with thousands of compiles runs out of memory
  L=$what.txt; awk -v p=${b%/*} -v q=${b#*/} 'NR%q==p' $L > $t.fx; split -l 24 -d -a 3 $t.fx $t.p.
  for l in $t.p.*; do timeout 1200 bin/Host alloc $(echo $a | sed 's#^#c/#; s#,#,c/#g') $l 3 $t.al > $t.log 2>&1 || { echo "FAILED $1 $l"; tail -3 $t.log; }
  python3 - $L $t.al <<'P' >> $t.out
import sys
ix={l.strip():i for i,l in enumerate(open(sys.argv[1]))}
for l in open(sys.argv[2]): p=l.split('\t'); print(ix[p[0]],p[1],p[3],p[4],p[6],p[7],p[8])
P
  done
fi
echo "DONE $1 $(wc -l < $t.out) lines $(date +%T)"; ( flock 9; echo "BEGIN $1"; gzip -9 -c $t.out | base64 -w 4000 | sed 's/^/DATA /'; echo "END $1" ) 9> $R/lock
