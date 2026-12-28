#!/bin/sh
# Builds the SoundSetup release on Linux: tests, SoundSetup.exe, MicTuneAPO.dll, the installer and the two zips (exe only; no source zip).
# Needs: .NET 10 SDK, Zig with the Windows SDK headers (apo/build-apo.sh), gcc, nsis (makensis), zip.
set -e
cd "$(dirname "$0")"
V=1.7.3.59
export PATH="$HOME/.dotnet:$PATH"
OUT="$(pwd)/out"
rm -rf "$OUT" dist && mkdir -p "$OUT" dist/SoundSetup

# 1.7.3.0: plugin/MicTuneDynamics.dll is no longer built or shipped (the app does the voice clean-up itself).
gcc -O2 -Wall -o plugin/dyn_reference plugin/dyn_reference.c -lm

# MicTuneAPO.dll (experimental own mic filter, 1.4.0). Rebuilt with Zig when the Windows SDK headers are there (see apo/build-apo.sh); otherwise the apo/MicTuneAPO.dll that is already in the tree is used.
# 1.7.3.41: the Windows side of the build is listed by name, with its time and hash, before and after, so the log itself shows
# that MicTuneAPO.dll and the two host executables were built in this run rather than reused from the tree. build-release.sh
# quietly reuses a checked-in DLL when Zig or the SDK headers are missing, which used to be invisible.
BUILD_STARTED=$(date +%s)
for f in apo/MicTuneAPO.dll apo/MicTuneVstHost.exe apo/MicTuneVstHost32.exe apo/MicTuneTestVst.dll; do
  if [ -f "$f" ]; then echo "before: $f $(stat -c %y "$f" | cut -d. -f1) $(sha256sum "$f" | cut -c1-16)"; else echo "before: $f (absent)"; fi
done
# 1.7.3.59 (review item 9): the old fallback said it would reuse apo/MicTuneAPO.dll and then failed the mtime check below,
# so a release build without Zig always aborted after promising the opposite. It now says what it means: this machine
# cannot build a release. Set MICTUNE_ALLOW_REUSE_DLL=1 to build a test package from the checked-in DLL anyway; that
# prints a warning, skips the mtime assertion, and is never for a release.
if python3 -m ziglang version >/dev/null 2>&1 && [ -f "${MICTUNE_SDK_INC:-$HOME/w/sdk/inc}/audioenginebaseapo.h" ]; then
  apo/build-apo.sh
  ALLOW_REUSE=0
elif [ "${MICTUNE_ALLOW_REUSE_DLL:-0}" = "1" ] && [ -f apo/MicTuneAPO.dll ]; then
  echo "WARNING: no Zig or SDK headers, so the Windows binaries are the ones already in the tree. This package is for testing only and must not be released."
  ALLOW_REUSE=1
else
  echo "This machine cannot build a release: no Zig, or no Windows SDK headers in ${MICTUNE_SDK_INC:-$HOME/w/sdk/inc}. Nothing was built."
  exit 1
fi
for f in apo/MicTuneAPO.dll apo/MicTuneVstHost.exe apo/MicTuneVstHost32.exe apo/MicTuneTestVst.dll; do
  if [ ! -f "$f" ]; then echo "after:  $f MISSING"; exit 1; fi
  if [ "${ALLOW_REUSE:-0}" = "1" ]; then echo "after:  $f reused from the tree (test package only)"; continue; fi
  if [ "$(stat -c %Y "$f")" -lt "$BUILD_STARTED" ]; then echo "after:  $f $(stat -c %y "$f" | cut -d. -f1) $(sha256sum "$f" | cut -c1-16) NOT REBUILT IN THIS RUN"; exit 1; fi
  echo "after:  $f $(stat -c %y "$f" | cut -d. -f1) $(sha256sum "$f" | cut -c1-16) rebuilt in this run"
done

(cd tests && dotnet run -c Release) > "$OUT/../test-results.txt" || { tail -20 "$OUT/../test-results.txt"; echo "TESTS FAILED"; exit 1; }
tail -2 "$OUT/../test-results.txt"

# The C voice clean-up (plugin/mm_voice.h) must give the same samples as the C# one.
mkdir -p "$OUT/vd" && (cd tests && MICTUNE_DUMP="$OUT/vd" dotnet run -c Release > /dev/null)
if ! gcc -O2 -Wall -o tests-linux/voice_test tests-linux/voice_test.c -lm; then echo "C VOICE TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/voice_test "$OUT/vd" > "$OUT/voice-test.txt"; then
    # 1.7.3.31: this is a real failure again, not a quarantine. It passed all along; the reason it looked like a
    # mismatch was that the C side of the test was run with the numbers the Voice preset carried before 1.7.3.22
    # (80 Hz, 10 dB) while the app's preset had moved to 50 Hz and 6 dB, so two different settings were compared. The
    # numbers now come from voice_params.txt, which the C# side writes next to its dumps, and every stage is compared
    # on its own. Both are bit-identical: largest difference 0 at every stage.
    tail -20 "$OUT/voice-test.txt"
    echo "C VOICE TEST FAILED: the C voice clean-up and the C# mirror do not agree"
    exit 1
fi
tail -3 "$OUT/voice-test.txt"

# 1.7.3.25: the adaptive hum canceler, measured: attenuation at 60 Hz and every harmonic up to 600 Hz, a 200 Hz
# voice tone, convergence, a hum that drifts, speech-like sound with and without hum, and the notch it replaced.
# 1.7.3.25: the result is checked, not the tail of the output: piping a test through tail made its exit status
# disappear, so a failing test could not stop the build.
if ! gcc -O2 -Wall -o tests-linux/hum_test tests-linux/hum_test.c -lm; then echo "HUM TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/hum_test > "$OUT/hum-test.txt"; then tail -20 "$OUT/hum-test.txt"; echo "HUM CANCELER TEST FAILED"; exit 1; fi
tail -4 "$OUT/hum-test.txt"

# 1.7.3.31: every equalizer preset, measured through the filter's own equalizer (plugin/mm_eq.h). The table lives in
# tests-linux/presets.txt, and the C# tests read the same file, so the window's presets and the filter's cannot drift
# apart. It stops the build if any preset brings a low cut: the voice clean-up's high-pass is the only low cut now.
if ! gcc -O2 -Wall -o tests-linux/preset_test tests-linux/preset_test.c -lm; then echo "PRESET TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/preset_test tests-linux/presets.txt > "$OUT/preset-test.txt"; then tail -20 "$OUT/preset-test.txt"; echo "PRESET TEST FAILED"; exit 1; fi
cat "$OUT/preset-test.txt"

# The APO sample loop (apo/mm_apo_glue.h) is the same code MicTuneAPO.dll runs: test it on the host. Since 1.7.3.25
# it also measures every stage through that loop (hum, equalizer, S-boost, compressor), so a stage that is set and
# never called cannot ship again.
# 1.7.3.43: which host can load a plugin (32-bit plugins need MicTuneVstHost32.exe), the rule the filter applies.
if ! gcc -O2 -Wall -o tests-linux/host_pick_test tests-linux/host_pick_test.c; then echo "HOST PICK TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/host_pick_test > "$OUT/host-pick-test.txt"; then tail -10 "$OUT/host-pick-test.txt"; echo "HOST PICK TEST FAILED"; exit 1; fi
tail -2 "$OUT/host-pick-test.txt"
# 1.7.3.43: the slot retry and give-up rule (apo/mm_vst_slot.h), driven as a branch: three host starts for a plugin that
# faults every time, no give-up for late blocks, and a cleared count after Try again.
if ! gcc -O2 -Wall -Wno-unused-function -o tests-linux/vst_slot_test tests-linux/vst_slot_test.c; then echo "VST SLOT TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/vst_slot_test > "$OUT/vst-slot-test.txt"; then tail -20 "$OUT/vst-slot-test.txt"; echo "VST SLOT TEST FAILED"; exit 1; fi
tail -2 "$OUT/vst-slot-test.txt"
# 1.7.3.43: the per-block state (buffer, size, channels) taken once between two reads of the seqlock word, and the re-lock
# refusal with its grace. Both are branches: the tests fail if the rule is reverted.
# 1.7.3.43: the real filter has to compile on the host too, through tests-linux/apo_shell/inc. That is what lets the
# tests below drive apo/MicTuneAPO.cpp itself rather than a model of it, and it is a compile check of the Windows-only
# code on every build.
# 1.7.3.49: the vendored RNNoise is compiled as C once and linked into every build of the filter below (it has to be C:
# rnnoise_init assigns void* to float*, which g++ rejects).
if ! gcc -O2 -Wall -I plugin/rnnoise -c -o "$OUT/rnnoise_all.o" plugin/rnnoise/rnnoise_all.c; then echo "THE VENDORED RNNOISE DOES NOT COMPILE"; exit 1; fi
echo "rnnoise: the vendored library compiles as C ($(stat -c %s "$OUT/rnnoise_all.o") bytes of object)"
if ! g++ -O2 -std=c++17 -fpermissive -w -I tests-linux/apo_shell/inc -c -o "$OUT/apo_shell_check.o" apo/MicTuneAPO.cpp; then echo "THE FILTER DOES NOT COMPILE ON THE HOST (apo_shell)"; exit 1; fi
echo "apo_shell: apo/MicTuneAPO.cpp compiles on the host"
# 1.7.3.43: compiling is not enough. The IID declarations this harness needs were removed from inc/audioenginebaseapo.h once
# and the shell test stopped linking, so the build now builds and runs it too. run.sh is the same test as a null test against
# a reference tree: set MM_APO_REF=/path/to/a/source/tree to run it. Its audio-buffer line is the invariant that must hold
# (every scenario byte-identical); the report and log lines may differ where this version changes behaviour on purpose.
if ! g++ -O2 -std=c++17 -I tests-linux/apo_shell/inc -o "$OUT/apo_shell_test" apo/MicTuneAPO.cpp tests-linux/apo_shell/apo_shell_test.cpp "$OUT/rnnoise_all.o" -lm -lpthread; then echo "THE SHELL TEST DOES NOT BUILD"; exit 1; fi
if ! "$OUT/apo_shell_test" "$OUT/apo-shell" > "$OUT/apo-shell-test.txt"; then tail -20 "$OUT/apo-shell-test.txt"; echo "THE SHELL TEST FAILED"; exit 1; fi
echo "apo_shell: the shell test builds and runs ($(wc -l < "$OUT/apo-shell-test.txt") report lines)"
if [ -n "${MM_APO_REF:-}" ]; then
  tests-linux/apo_shell/run.sh "$MM_APO_REF" > "$OUT/apo-shell-null.txt" 2>&1 || true
  if ! grep -q 'max |old - new| = 0.0' "$OUT/apo-shell-null.txt"; then tail -20 "$OUT/apo-shell-null.txt"; echo "THE SHELL NULL TEST: OUTPUT BUFFERS DIFFER FROM $MM_APO_REF"; exit 1; fi
  grep -E 'PASS (report|diagnostic|[0-9]+ samples)|^FAIL' "$OUT/apo-shell-null.txt" | sed 's/^/apo_shell null test vs reference: /'
fi
# 1.7.3.46: the deferred close. A stream that ends keeps the VST worker and its hosts warm for a few seconds, so the next
# stream reuses them instead of paying a plugin load; one that does not come back lets the worker close the hosts itself.
# The test drives the real filter and judges it from the filter's own log: the same worker is reused inside the window
# (no second "VST worker started"), and with no stream the worker logs its exit and goes.
if ! g++ -O2 -std=c++17 -fpermissive -w -I tests-linux/apo_shell/inc -I apo -o "$OUT/warm_worker_test" apo/MicTuneAPO.cpp tests-linux/warm_worker_test.cpp "$OUT/rnnoise_all.o" -lm -lpthread; then echo "THE WARM WORKER TEST DOES NOT BUILD"; exit 1; fi
if ! "$OUT/warm_worker_test" "$OUT/warm-worker.log" > "$OUT/warm-worker-test.txt" 2>&1; then tail -20 "$OUT/warm-worker-test.txt"; echo "THE WARM WORKER TEST FAILED"; exit 1; fi
grep -E 'measured:|WARM WORKER TEST' "$OUT/warm-worker-test.txt"
# 1.7.3.46: the branch where a stream starts while the warm worker is closing. MM_PROBE_SLOW_CLOSE_MS makes that close
# outlast the short re-lock wait, which is the margin the review measured at about 400 ms, so the wait-or-refuse path is
# driven for real instead of argued. The test is the one that fails if the lock answers S_OK with a worker that is exiting.
if ! g++ -O2 -std=c++17 -fpermissive -w -DMM_PROBE_SLOW_CLOSE_MS=2300 -I tests-linux/apo_shell/inc -I apo -o "$OUT/warm_close_race_test" apo/MicTuneAPO.cpp tests-linux/warm_close_race_test.cpp "$OUT/rnnoise_all.o" -lm -lpthread; then echo "THE WARM CLOSE RACE TEST DOES NOT BUILD"; exit 1; fi
if ! "$OUT/warm_close_race_test" "$OUT/warm-close-race.log" > "$OUT/warm-close-race-test.txt" 2>&1; then tail -20 "$OUT/warm-close-race-test.txt"; echo "THE WARM CLOSE RACE TEST FAILED"; exit 1; fi
grep -E 'the lock that lands|after that lock|WARM CLOSE RACE' "$OUT/warm-close-race-test.txt"
# 1.7.3.46: the refusal and the retry. MM_PROBE_SLOW_CLOSE_MS is set above the old 20 s teardown bound on purpose, so the
# close outlasts every wait a lock may do: the lock has to be refused, a retry has to be refused again until the worker has
# really finished, and only then may a stream be started. This is the test that fails if a retry can answer S_OK with a
# worker that is still inside its exit path.
if ! g++ -O2 -std=c++17 -fpermissive -w -DMM_PROBE_SLOW_CLOSE_MS=21000 -I tests-linux/apo_shell/inc -I apo -o "$OUT/warm_refuse_test" apo/MicTuneAPO.cpp tests-linux/warm_refuse_test.cpp "$OUT/rnnoise_all.o" -lm -lpthread; then echo "THE WARM REFUSE TEST DOES NOT BUILD"; exit 1; fi
if ! "$OUT/warm_refuse_test" "$OUT/warm-refuse.log" > "$OUT/warm-refuse-test.txt" 2>&1; then tail -20 "$OUT/warm-refuse-test.txt"; echo "THE WARM REFUSE TEST FAILED"; exit 1; fi
grep -E 'the lock that lands|the retry|after the close finished|WARM REFUSE' "$OUT/warm-refuse-test.txt"
# MM_PROBE_TORN compiles the probe hook into apo/mm_scratch_pub.h, so the test can land the writer between the reader's
# two reads: the real reader, the real interleaving.
if ! gcc -O2 -Wall -DMM_PROBE_TORN -o tests-linux/scratch_triple_test tests-linux/scratch_triple_test.c; then echo "SCRATCH TRIPLE TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/scratch_triple_test > "$OUT/scratch-triple-test.txt"; then tail -10 "$OUT/scratch-triple-test.txt"; echo "SCRATCH TRIPLE TEST FAILED"; exit 1; fi
tail -2 "$OUT/scratch-triple-test.txt"
if ! gcc -O2 -Wall -pthread -o tests-linux/relock_grace_test tests-linux/relock_grace_test.c; then echo "RE-LOCK GRACE TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/relock_grace_test > "$OUT/relock-grace-test.txt"; then tail -10 "$OUT/relock-grace-test.txt"; echo "RE-LOCK GRACE TEST FAILED"; exit 1; fi
tail -2 "$OUT/relock-grace-test.txt"
if ! gcc -O2 -o tests-linux/apo_glue_test tests-linux/apo_glue_test.c -lm; then echo "APO GLUE TEST DID NOT BUILD"; exit 1; fi
# 1.7.3.49: the built-in neural suppressor: what it does to noise and to speech, and the frame adapter for every block
# size and rate (the delay it reports against the delay it really adds, no sample lost, no NaN).
if ! gcc -O2 -Wall -I plugin -I plugin/rnnoise -o tests-linux/neural_test tests-linux/neural_test.c "$OUT/rnnoise_all.o" -lm; then echo "THE NEURAL TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/neural_test > "$OUT/neural-test.txt"; then tail -25 "$OUT/neural-test.txt"; echo "THE NEURAL TEST FAILED"; exit 1; fi

# 1.7.3.50: the neural stage through the real APO. Drives apo/MicTuneAPO.cpp with the apo_shell headers and the RNNoise
# build, and checks that the spectral reducer cannot be left running underneath the neural stage, that an Off clean-up
# means no neural stage, and that the stage really suppresses.
if ! g++ -O2 -std=c++17 -fpermissive -w -I tests-linux/apo_shell/inc -I apo -o tests-linux/neural_apo_test apo/MicTuneAPO.cpp tests-linux/neural_apo_test.cpp "$OUT/rnnoise_all.o" -lm -lpthread; then echo "THE NEURAL APO TEST DID NOT BUILD"; exit 1; fi
if ! tests-linux/neural_apo_test "$OUT/../neural-apo-test.log" > "$OUT/neural-apo-test.txt"; then tail -25 "$OUT/neural-apo-test.txt"; echo "THE NEURAL APO TEST FAILED"; exit 1; fi
cat "$OUT/neural-apo-test.txt"
grep -E 'noise|speech|adapter|SWITCH|NEURAL TEST' "$OUT/neural-test.txt" | tail -12
if ! tests-linux/apo_glue_test > "$OUT/apo-glue-test.txt"; then tail -20 "$OUT/apo-glue-test.txt"; echo "APO GLUE TEST FAILED"; exit 1; fi
# 1.7.3.31: what each stage that cannot be switched off does to a clean tone and to a voice at his level. It reports
# rather than passes: the point is the number (a stage that clips would show a harmonic at -40 dB, not -100).
if ! gcc -O2 -o tests-linux/stage_probe tests-linux/stage_probe.c -lm; then echo "STAGE PROBE DID NOT BUILD"; exit 1; fi
tests-linux/stage_probe > "$OUT/stage-probe.txt"
echo "stage probe: $(grep -c 'worst harmonic' "$OUT/stage-probe.txt") configurations measured"
tail -12 "$OUT/apo-glue-test.txt"

# 1.7.0: the VST2 host core and the link, tested on the host with SoundSetup's test plugin loaded like a real plugin file.
gcc -O2 -fPIC -shared -o tests-linux/MicTuneTestVst.so apo/MicTuneTestVst.c && gcc -O2 -o tests-linux/vst2_test tests-linux/vst2_test.c -lm -ldl || { echo "VST2 HOST TEST DID NOT BUILD"; exit 1; }
if ! (cd tests-linux && ./vst2_test ./MicTuneTestVst.so > ../out/vst2-test.txt); then tail -20 out/vst2-test.txt; echo "VST2 HOST TEST FAILED"; exit 1; fi
tail -3 out/vst2-test.txt
gcc -O2 -o tests-linux/vst_link_test tests-linux/vst_link_test.c -lm || { echo "VST LINK TEST DID NOT BUILD"; exit 1; }

# 1.7.3.40: the chain's concurrency, with real threads. The slot guard keeps the sound thread out of a slot the worker is
# unmapping, and the link test drives a host that is slower than the block budget.
gcc -O2 -pthread -o tests-linux/slot_guard_test tests-linux/slot_guard_test.c || { echo "SLOT GUARD TEST DID NOT BUILD"; exit 1; }
if ! tests-linux/slot_guard_test > "$OUT/slot-guard-test.txt"; then tail -20 "$OUT/slot-guard-test.txt"; echo "SLOT GUARD TEST FAILED"; exit 1; fi
gcc -O2 -pthread -o tests-linux/link_thread_test tests-linux/link_thread_test.c -lm || { echo "LINK THREAD TEST DID NOT BUILD"; exit 1; }
if ! tests-linux/link_thread_test > "$OUT/link-thread-test.txt"; then tail -20 "$OUT/link-thread-test.txt"; echo "LINK THREAD TEST FAILED"; exit 1; fi
gcc -O2 -o tests-linux/chain_test tests-linux/chain_test.c -lm || { echo "CHAIN TEST DID NOT BUILD"; exit 1; }
gcc -O2 -o tests-linux/chain_logic_test tests-linux/chain_logic_test.c -lm || { echo "CHAIN LOGIC TEST DID NOT BUILD"; exit 1; }
if ! tests-linux/chain_logic_test > "$OUT/chain-logic-test.txt"; then tail -20 "$OUT/chain-logic-test.txt"; echo "CHAIN LOGIC TEST FAILED"; exit 1; fi
if ! tests-linux/chain_test > "$OUT/chain-test.txt"; then tail -20 "$OUT/chain-test.txt"; echo "CHAIN TEST FAILED"; exit 1; fi
if ! tests-linux/vst_link_test > out/vst-link-test.txt; then tail -20 out/vst-link-test.txt; echo "VST LINK TEST FAILED"; exit 1; fi
tail -2 out/vst-link-test.txt

# 1.7.3.59 (review item 15): a pipeline's status is tail's, so a failed publish used to surface later as a bare cp failure.
dotnet publish src/MicTune.csproj -c Release -o dist/publish -warnaserror > "$OUT/publish.log" 2>&1 || { tail -30 "$OUT/publish.log"; echo "PUBLISH FAILED"; exit 1; }
tail -2 "$OUT/publish.log"
# 1.7.3.43: NOTICE.txt at the top of the tree is the only copy. The one under publish/ said 1.7.3.23 and was the one both
# packages shipped, so the version in the package was three dozen releases stale. This copy keeps them from drifting again.
cp NOTICE.txt publish/NOTICE.txt
rm -f apo/*.lib apo/*.pdb
cp dist/publish/SoundSetup.exe publish/nvdaControllerClient.dll publish/NVDA-CONTROLLER-CLIENT-LICENSE.txt apo/MicTuneAPO.dll apo/MicTuneVstHost.exe apo/MicTuneVstHost32.exe apo/MicTuneTestVst.dll publish/README.txt publish/LICENSES.txt publish/NOTICE.txt publish/COPYING.txt publish/diagnose.bat publish/diagnose.ps1 dist/SoundSetup/

(cd installer && makensis -V2 -DSRCDIR=../dist/SoundSetup -DOUTFILE="$OUT/SoundSetup-$V-Setup.exe" MicTune.nsi)

# The checksum file the auto-update checks the Setup against. Upload it to the GitHub release with the Setup, names unchanged.
(cd "$OUT" && sha256sum "SoundSetup-$V-Setup.exe" > "SoundSetup-$V-Setup.exe.sha256")

mkdir -p dist/setup
cp "$OUT/SoundSetup-$V-Setup.exe" publish/README.txt publish/LICENSES.txt publish/NOTICE.txt publish/COPYING.txt dist/setup/
(cd dist/setup && zip -q -9 "$OUT/SoundSetup-$V-Setup.zip" SoundSetup-$V-Setup.exe README.txt LICENSES.txt NOTICE.txt COPYING.txt)
# 1.7.3.43: MicTuneVstHost32.exe was missing from this list, so a portable install had no 32-bit host at all and a
# 32-bit plugin could not start there however the filter picked it. It is in dist/SoundSetup already (above); it now goes
# into the zip, and publish/README.txt lists it too.
(cd dist/SoundSetup && zip -q -9 "$OUT/SoundSetup-$V-portable.zip" SoundSetup.exe nvdaControllerClient.dll NVDA-CONTROLLER-CLIENT-LICENSE.txt MicTuneAPO.dll MicTuneVstHost.exe MicTuneVstHost32.exe MicTuneTestVst.dll diagnose.bat diagnose.ps1 README.txt LICENSES.txt NOTICE.txt COPYING.txt)
ls -la "$OUT"
