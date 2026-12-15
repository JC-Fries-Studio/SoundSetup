#!/bin/sh
# Shell-level null test for the MicTune APO shell.
#
# Builds apo/MicTuneAPO.cpp from two source trees against the same Win32 shim (tests-linux/apo_shell/inc),
# drives both through the same scenarios (channels, rates, in place and separate buffers, format
# negotiation, safe mode, passthrough, mono weights, silence and NaN input, aggregation, the exports),
# and compares the text report and every output buffer.
#
# Usage:  tests-linux/apo_shell/run.sh <reference tree> [<tree to compare>]
#   <reference tree>  a copy of the source with the original apo/MicTuneAPO.cpp (for example 1.7.0.5)
#   [<tree>]          defaults to the tree this script is in
#
# Exit status 0 means: the report differs only in the copyright string of GetRegistrationProperties,
# the diagnostic log is identical, and every output buffer is byte-identical (sample difference 0).
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
REF="${1:?usage: run.sh <reference tree> [<tree to compare>]}"
NEW="${2:-$(cd "$HERE/../.." && pwd)}"
OUT="${TMPDIR:-/tmp}/apo-shell-null"
rm -rf "$OUT" && mkdir -p "$OUT/ref" "$OUT/new"

for pair in "ref:$REF" "new:$NEW"; do
    tag="${pair%%:*}"; tree="${pair#*:}"
    g++ -O2 -std=c++17 -I "$HERE/inc" -o "$OUT/apo_$tag" "$tree/apo/MicTuneAPO.cpp" "$HERE/apo_shell_test.cpp" -lm -lpthread
    MT_APO_LOG="$OUT/$tag.log" "$OUT/apo_$tag" "$OUT/$tag" > "$OUT/report-$tag.txt"
    sed -E 's/tick=0x[0-9a-f]+ pid=0x[0-9a-f]+ tid=0x[0-9a-f]+//; s/(address low.*)a=0x[0-9a-f]+ b=0x[0-9a-f]+/\1a=X b=X/' "$OUT/$tag.log" > "$OUT/$tag.log.norm"
done

fail=0
if ! diff -q "$OUT/ref.log.norm" "$OUT/new.log.norm" > /dev/null; then
    echo "FAIL diagnostic log differs:"; diff "$OUT/ref.log.norm" "$OUT/new.log.norm" | head -20; fail=1
else
    echo "PASS diagnostic log identical ($(wc -l < "$OUT/ref.log.norm") lines)"
fi

# the only expected difference is the copyright string the filter reports to Windows
diff "$OUT/report-ref.txt" "$OUT/report-new.txt" > "$OUT/report.diff" || true
unexpected=$(grep '^[<>]' "$OUT/report.diff" | grep -vc 'copy=' || true)
if [ "$unexpected" != "0" ]; then
    echo "FAIL $unexpected report lines differ beyond the copyright string:"; grep '^[<>]' "$OUT/report.diff" | grep -v 'copy=' | head -20; fail=1
else
    echo "PASS report identical except the copyright string ($(grep -c 'copy=' "$OUT/report.diff" || true) lines)"
fi

if diff -r "$OUT/ref" "$OUT/new" > /dev/null; then
    echo "PASS $(ls "$OUT/ref" | wc -l) output buffers byte-identical"
else
    echo "FAIL output buffers differ:"; diff -r "$OUT/ref" "$OUT/new" | head; fail=1
fi

python3 - "$OUT" <<'PY' || fail=1
import sys, glob, os
import numpy as np
out = sys.argv[1]
worst = 0.0
files = sorted(glob.glob(os.path.join(out, "ref", "*.f32")))
total = 0
for f in files:
    a = np.fromfile(f, dtype='<f4')
    b = np.fromfile(os.path.join(out, "new", os.path.basename(f)), dtype='<f4')
    if a.shape != b.shape:
        print("FAIL shape", os.path.basename(f)); sys.exit(1)
    total += a.size
    if a.size:
        worst = max(worst, float(np.nanmax(np.abs(a - b))))
print(f"PASS {total} samples in {len(files)} scenarios, max |old - new| = {worst}")
sys.exit(0 if worst == 0.0 else 1)
PY

[ "$fail" = "0" ] && echo "NULL TEST PASSED" || { echo "NULL TEST FAILED"; exit 1; }
