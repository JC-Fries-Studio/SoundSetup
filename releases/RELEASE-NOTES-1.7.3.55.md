# SoundSetup 1.7.3.55

1.7.3.52 plus the three review items from 1.7.3.53. The late-block fallback is removed from the tree, not disabled.

## The fallback is gone

1.7.3.53's pass path was measured on the 1.7.3.53 source and withdrawn: a pass block still pushed every sample into the
frame buffer, the frame filled on its last sample, and the model ran inside the pass block anyway, so a pass cost 190.9
microseconds against a normal block's 220.4 (13 percent), and it only became cheap once a frame was dropped, which starts
four pass blocks in. It also changed the sound: each pass was a 10 ms skip plus a 10 ms repeat, and on a clean tone the
seam step was 1.7 times the signal's own largest step. The code is deleted: `mmnr_pass_next`, `MMNR_DEBT_MAX`, the debt
and pass counters and the pass branch in `mmnr_chan` are not in the tree, and `tests-linux/neural_test.c` no longer has
the three pass checks. Nothing is left behind a flag.

The bookkeeping the reviewer flagged (the o48 ring dropping silently while the debt kept counting, so debt stuck at 896)
went with the code.

## What is in this build

- 1.7.3.52's two blockers: the per-microphone profile decided by `Settings.DeviceId` (`ProfileMap.LoadProfile`), and the
  exclusion enforced in `ApplyVoice` through `VoiceParams.NeuralFor`, so neither window can leave the clean-up on with the
  box ticked.
- The Customize window's stale flag: `src/VoiceForm.cs` asks one method, `NeuralNow()`, everywhere it depends on the flag
  (`Fill`, the noise-reduction handler, the mix row's `Enabled` and the amount it shows), so the spoken number is the one
  the filter is running.
- The Read Me has a 1.7.3.52 section and a 1.7.3.54 section; 1.7.3.51's claims about the lag and about "the newer of the
  two records wins" are corrected where they appear.
- The dead text about `ProfileIsNewer` is gone from `src/Settings.cs` and `src/OwnApo.cs`, and `MainForm.LoadProfile`
  says in a comment that it writes out the rule `ProfileMap.LoadProfile` states, and why.

## The instrument, for his numbers

The filter measures every block and publishes, for diagnose and for its own log:

- `LivePeriodUs`: the period the engine gave this stream, in microseconds.
- `LiveBlockCount`, `LiveWorstBlockUs`: blocks so far, and the slowest one.
- `LiveSlowBlocks`: blocks whose own processing took more than half the period.

and one readable line in the log he already sends:

```
block time: period us / blocks / worst us / over half a period / frames per block
```

That line tells a filter problem from a machine stall: if the worst block is far under the period, the filter was never
late and the stream was starved by something else.

## Tests

- C# suite: 814 checks, ALL PASSED.
- `tests-linux/neural_test.c`: 14 checks, all passing (the three mismatched block sizes from 1.7.3.52, no pass checks).
- `tests-linux/neural_apo_test.cpp`: 6 checks, all passing.
- Shell null test against the 1.7.3.48 tree: 42 scenarios, 67,680 samples, max |old - new| = 0.0, diagnostic log 387 of
  387 lines.
- No latency is added anywhere, and the unticked path is untouched.

## 1.7.3.55: the filter in the installer, and a line he can read

- The installer for 1.7.3.54 carried a stale filter: `apo/MicTuneAPO.dll` was still the 1.7.3.52 build (616,960 bytes, the
  build-apo step was cut off by a time limit), so the block-time line was not in it at all. This build rebuilds it and the
  build script's own before/after check confirms it, and the DLL inside the installer is checked for the new line.
- The block-time line is decimal and labelled now, through a new `ApoLogText`: 

  `block time: period 10000 us, 200 blocks, worst 108 us, 0 over half a period`
