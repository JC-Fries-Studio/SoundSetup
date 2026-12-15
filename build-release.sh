#!/bin/sh
# Builds the SoundSetup release on Linux: tests, SoundSetup.exe, MicTuneAPO.dll, the installer and the two zips (exe only; no source zip).
# Needs: .NET 10 SDK, Zig with the Windows SDK headers (apo/build-apo.sh), gcc, nsis (makensis), zip.
set -e
cd "$(dirname "$0")"
V=1.7.3.42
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
if python3 -m ziglang version >/dev/null 2>&1 && [ -f "${MICTUNE_SDK_INC:-$HOME/w/sdk/inc}/audioenginebaseapo.h" ]; then apo/build-apo.sh; elif [ ! -f apo/MicTuneAPO.dll ]; then echo "No Zig/SDK headers and no apo/MicTuneAPO.dll"; exit 1; else echo "Zig or SDK headers missing: reusing apo/MicTuneAPO.dll"; fi
for f in apo/MicTuneAPO.dll apo/MicTuneVstHost.exe apo/MicTuneVstHost32.exe apo/MicTuneTestVst.dll; do
  if [ ! -f "$f" ]; then echo "after:  $f MISSING"; exit 1; fi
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
if ! gcc -O2 -o tests-linux/apo_glue_test tests-linux/apo_glue_test.c -lm; then echo "APO GLUE TEST DID NOT BUILD"; exit 1; fi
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

dotnet publish src/MicTune.csproj -c Release -o dist/publish -warnaserror | tail -2
rm -f apo/*.lib apo/*.pdb
cp dist/publish/SoundSetup.exe publish/nvdaControllerClient.dll publish/NVDA-CONTROLLER-CLIENT-LICENSE.txt apo/MicTuneAPO.dll apo/MicTuneVstHost.exe apo/MicTuneVstHost32.exe apo/MicTuneTestVst.dll publish/README.txt publish/LICENSES.txt publish/NOTICE.txt publish/COPYING.txt publish/diagnose.bat publish/diagnose.ps1 dist/SoundSetup/

(cd installer && makensis -V2 -DSRCDIR=../dist/SoundSetup -DOUTFILE="$OUT/SoundSetup-$V-Setup.exe" MicTune.nsi)

# The checksum file the auto-update checks the Setup against. Upload it to the GitHub release with the Setup, names unchanged.
(cd "$OUT" && sha256sum "SoundSetup-$V-Setup.exe" > "SoundSetup-$V-Setup.exe.sha256")

mkdir -p dist/setup
cp "$OUT/SoundSetup-$V-Setup.exe" publish/README.txt publish/LICENSES.txt publish/NOTICE.txt publish/COPYING.txt dist/setup/
(cd dist/setup && zip -q -9 "$OUT/SoundSetup-$V-Setup.zip" SoundSetup-$V-Setup.exe README.txt LICENSES.txt NOTICE.txt COPYING.txt)
(cd dist/SoundSetup && zip -q -9 "$OUT/SoundSetup-$V-portable.zip" SoundSetup.exe nvdaControllerClient.dll NVDA-CONTROLLER-CLIENT-LICENSE.txt MicTuneAPO.dll MicTuneVstHost.exe MicTuneTestVst.dll diagnose.bat diagnose.ps1 README.txt LICENSES.txt NOTICE.txt COPYING.txt)
ls -la "$OUT"
