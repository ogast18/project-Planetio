# run.sh OUT mode(quick|full) names...   -> 3 at a time
out=$1; mode=$2; shift 2; mkdir -p $out
one(){ k=${1%_*}; t=${1#*_}; /d/apps/blender.exe -b --factory-startup --python-exit-code 1 --python hulls.py -- $out $k $t $mode > $out/$1.log 2>&1; echo "$1 exit $?"; grep -E "^INFO|Error|error|line [0-9]+, in" $out/$1.log; }
for n in "$@"; do one $n & [ $(jobs -r | wc -l) -ge 3 ] && wait -n; done; wait
