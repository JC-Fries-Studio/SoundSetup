# MicTune 1.7.0.2 (EXPERIMENTAL, still not proven on real Windows)

Fix release for the VST window. Everything in 1.7.0.1 is included.

## What the Windows test of 1.7.0.1 showed
- The crash is gone: LoudMax64.dll loads, processes sound ("first sound block came back from the plugin without a crash"), and the host restarts and reloads it correctly each time an app opens the microphone.
- Problem: "the parameter I set does not save". His registry held the default values for every parameter except the last one he edited.

## Cause
Every edit wrote ALL parameters, taken from the VST window's own copy. That copy was refilled from the plugin's read-back (vst-info.txt) whenever the host rewrote it. A plugin can answer with the old value right after a change, or snap it. So the next edit of any parameter wrote the old values of the others back. Only the last edited parameter kept its value.

## Changes
1. Only the parameter you change is saved (it is merged into the saved list). Other saved values are never rewritten from read-back. When the window opens, the box shows the saved value first and the plugin's read-back only for parameters never saved.
2. Value box: Enter saves right away, leaving the box saves a typed number, and the status line says "<name> set to N percent, saved." only after the registry write worked.
3. Import of the same plugin file name keeps the saved values and saved state (a different plugin starts clean; Remove still clears).
4. Host log: "applied N saved parameter(s) at load / after a change in MicTune" and, per parameter, "parameter i set to v, plugin reads back w" (shows if a plugin applies late or snaps a value, for example LoudMax turns 0.99 into 1.0 on a switch), or "no saved parameters at load".
5. diagnose.ps1: prints those lines, the saved values (VstParams) and the change counter.
6. The app keeps all four version numbers. In 1.7.0.1 the app and the updater cut the version to three numbers, so the log said 1.7.0 and the updater could not tell 1.7.0.1 from 1.7.0.

## Not changed (planned separately, only on request)
The filter still gives up on the plugin after 8 late blocks in a row, and then keeps the dry sound until the app reopens the microphone (1.7.0.3 idea: a longer wait, more misses allowed, a retry). This edits the filter DLL and is left out on purpose.

## NOT tested on Windows
- That a value now stays saved across edits, host restarts and window reopening. It is checked by unit tests of the merge and by reading the code; the window and the registry write have never run on Windows.
- Enter and Leave handling of the value box with a screen reader.
- The new host log lines (compiled, never run). Whether LoudMax applies a value late is exactly what they will show.
- Latency and sound quality with a real plugin; no plugin window (by design).
- On Linux: merge and parse tests, version tests, the VST2 host core with the test plugin, the link, and that the Windows programs compile.
