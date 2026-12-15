# MicTune 1.7.2.2 (EXPERIMENTAL, built on Linux, not run on Windows)

One robustness fix in the sound filters (the own mic filter and the Equalizer APO plugin).

## The fix
1. If a broken driver or another program ever hands the filters a garbage sound sample (not a number, or an absurdly huge spike), the sample is now treated as a moment of silence. Before, one such sample poisoned the filters' memory: the microphone could stay silent or distorted until the audio stream restarted.
2. When Windows resets the audio stream, the own mic filter now starts the filters with fresh memory (the Reset call did nothing before).
3. The Equalizer APO plugin cleans garbage into its own buffers; the host program's buffers are never written.

## Not changed
Everything else: sound processing of clean audio is bit for bit the same, update checks (23 hours), VST, mute hotkey, start after boot.

## What was tested on Linux
- The C# test suite passes (304 checks), including three new ones that pin this fix.
- The host-side C tests of the filter's sample loop pass, including a new one: a block with NaN and huge spikes comes out fully finite, the filters keep working afterwards, and the output stays bounded.

## NOT tested on Windows
This build has not been run on a real Windows PC. The change is small (input cleaning plus fresh state on Reset), the tests pass on Linux, but the app, the Setup and the update flow are untested on Windows, with a screen reader, with a real microphone.
