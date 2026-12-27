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
# the diagnostic log has every line the reference has (1.7.3.46: new lines are allowed, removed or changed ones are not),
# and every output buffer is byte-identical (sample difference 0).
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
REF="${1:?usage: run.sh <reference tree> [<tree to compare>]}"
NEW="${2:-$(cd "$HERE/../.." && pwd)}"
OUT="${TMPDIR:-/tmp}/apo-shell-null"
rm -rf "$OUT" && mkdir -p "$OUT/ref" "$OUT/new"

# 1.7.3.49: the vendored RNNoise is compiled as C once, from the tree under test, and linked into both builds (the
# reference tree has no such sources; the extra object is simply unused there).
gcc -O2 -I "$NEW/plugin/rnnoise" -c -o "$OUT/rnnoise_all.o" "$NEW/plugin/rnnoise/rnnoise_all.c"

for pair in "ref:$REF" "new:$NEW"; do
    tag="${pair%%:*}"; tree="${pair#*:}"
    g++ -O2 -std=c++17 -I "$HERE/inc" -o "$OUT/apo_$tag" "$tree/apo/MicTuneAPO.cpp" "$HERE/apo_shell_test.cpp" "$OUT/rnnoise_all.o" -lm -lpthread
    MT_APO_LOG="$OUT/$tag.log" "$OUT/apo_$tag" "$OUT/$tag" > "$OUT/report-$tag.txt"
    # 1.7.3.56: the two PEAK fields are instrument values, not sound. This version makes them a running maximum over the
    # stream instead of the last block's peak, so they differ from the reference on purpose; c and d are masked in both
    # logs and both reports below. Every other number (blocks, fallbacks) is still compared, and the sample comparison at
    # the end is the gate that the sound did not move.
    sed -E 's/tick=0x[0-9a-f]+ pid=0x[0-9a-f]+ tid=0x[0-9a-f]+//; s/(address low.*)a=0x[0-9a-f]+ b=0x[0-9a-f]+/\1a=X b=X/; s/(peak out x1000 a=0x[0-9a-f]+ b=0x[0-9a-f]+ c=)0x[0-9a-f]+( d=)0x[0-9a-f]+/\1X\2X/' "$OUT/$tag.log" > "$OUT/$tag.log.norm"
done

fail=0
# 1.7.3.46: two things make a plain equality wrong here. The lines that describe the worker's life are the behaviour this
# version changes on purpose (a stream that ends keeps its host warm, a re-lock on the same format keeps it, a worker that
# took the close is waited for), so they are taken out of BOTH logs before comparing; what is left is the filter's real
# work, and that has to match line for line and in order. And the filter caps its own log at 400 lines per run
# (apo/MicTuneAPO.cpp: "never flood"), so a version that logs more loses the tail of the reference log: the comparison
# covers only the lines the new log still holds, and the reference lines the cap cut are NOT compared. That short log is
# accepted only when the new log is at the 400-line cap; any other shortfall fails.
WORKER='VST worker started; it stays warm|VST worker reused; the host was kept warm|no stream came back inside the warm window|the warm worker had closed itself|a re-lock on the same format|no worker could be provided for this stream'
# 1.7.3.56: the lines this version ADDS are named here and taken out of the new log only, so the comparison below stays a
# plain line-for-line diff. That keeps the .54 strength: a reference line that is present but CHANGED fails, because it
# is still in the diff. A bare containment check would not catch that, and allowing any extra line at all would hide it.
# What is removed: the settings-key line (one per filter instance) and the block-time line, neither of which exists in the
# reference tree. The 400-line cap is handled exactly as before: a shortfall passes only when the new log IS at the cap.
ADDED='settings key read:|block time: period '
grep -Ev "$WORKER" "$OUT/new.log.norm" > "$OUT/new.log.noworker" || true
grep -Ev "$ADDED" "$OUT/new.log.noworker" > "$OUT/new.log.kept" || true
grep -Ev "$WORKER" "$OUT/ref.log.norm" > "$OUT/ref.log.kept" || true
kept=$(wc -l < "$OUT/new.log.kept"); refkept=$(wc -l < "$OUT/ref.log.kept"); newlines=$(wc -l < "$OUT/new.log.norm")
head -n "$kept" "$OUT/ref.log.kept" > "$OUT/ref.log.head"
if ! diff -q "$OUT/ref.log.head" "$OUT/new.log.kept" > /dev/null; then
    echo "FAIL diagnostic log differs from the reference, worker-lifecycle lines excluded:"; diff "$OUT/ref.log.head" "$OUT/new.log.kept" | head -20; fail=1
elif [ "$kept" -lt "$refkept" ] && [ "$newlines" != "400" ]; then
    echo "FAIL diagnostic log has $kept of the reference's $refkept comparable lines, and the new log is $newlines lines, not the 400-line cap"; fail=1
else
    echo "PASS diagnostic log matches the reference line for line, worker-lifecycle lines excluded ($kept of $refkept lines compared$([ "$kept" -lt "$refkept" ] && echo "; the 400-line cap cut the reference tail, which is not compared"))"
fi

# the only expected differences are the copyright string the filter reports to Windows, and the peak in/out figures,
# which 1.7.3.56 makes a running maximum over the stream (see the log normalization above for why they are masked).
sed -E 's/ peakin=[0-9]+ peakout=[0-9]+//' "$OUT/report-ref.txt" > "$OUT/report-ref.norm"
sed -E 's/ peakin=[0-9]+ peakout=[0-9]+//' "$OUT/report-new.txt" > "$OUT/report-new.norm"
diff "$OUT/report-ref.norm" "$OUT/report-new.norm" > "$OUT/report.diff" || true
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
