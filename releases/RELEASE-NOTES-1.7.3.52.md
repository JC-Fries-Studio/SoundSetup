# SoundSetup 1.7.3.52

Fixes from an independent review of 1.7.3.51. The sibilance work, the split and the mix are unchanged and stay.

## 1. The per-microphone profile loads again, and no longer overwrites the other microphone

1.7.3.51 decided it with a timestamp, and every save of the app's own settings stamps that file to now, including the
save that runs a line before the comparison (`src/MainForm.cs` MicChanged -> SaveFromControls -> `Settings.Save`). So
"the newer record wins" was never true: every switch took the branch that wrote the current microphone's values into the
new one's profile and never loaded anything. That is the bug he reported, unchanged, plus new data loss.

Now `Settings.DeviceId` decides, which already records which microphone the app's settings belong to:
`ProfileMap.LoadProfile(settingsBelongToThisMic, profileExists)`. Switching back to that microphone keeps the app's
settings and writes them into its profile; switching to another one loads that microphone's own profile when it has one.
No save can make the load path unreachable, and a stale profile cannot overwrite newer work.

## 2. The exclusion is enforced in the Customize window too

`ApplyVoice` is the one place both windows pass through, and it now applies the rule itself
(`VoiceParams.NeuralFor(v, wanted)`): with any clean-up that is on, the stored flag is false and he is told. Before, the
Customize window's callback carried its own flag, so changing the preset or a value there could leave the app holding
"clean-up on plus box ticked" while the filter refused the stage: the box stayed ticked and noise removal stopped
silently.

## 3. The block-size assumption in the split

`mmnr_chan` assumed every Process block was a whole number of 480-sample model frames because it decided that from the
registered maximum. The engine may deliver shorter blocks (a 5 ms period against a 10 ms maximum), and then the samples
queued up: measured, block 240 against a maximum of 480 gave 720 samples of real delay against 480 reported, and a notch
at the split corner. The first block that does not fit now switches the stream to the buffered path and the delay is
recomputed from the block size that really arrives. `tests-linux/neural_test.c` drives 240, 441 and 160 against a maximum
of 480: reported and measured agree exactly (960 samples in all three).

## 4. The lag: what this build does and does not claim

He says the microphone cuts in and out while Chrome loads. The filter's own cost is not the mechanism: measured, the
neural stage is 190.6 microseconds per 480-sample block (1.9 percent of one core), and the sound path allocates nothing,
takes no lock, and touches no file or registry. But the 1.7.3.51 note claimed the fix applied to him, and it did not: the
thread priority and the garbage-collector change are in the virtual cable's capture callback, and he is on the own mic
filter, where that code does not run.

So this build adds an instrument instead of a claim: the filter now measures how long each block takes and publishes
`LiveWorstBlockUs` and `LiveSlowBlocks` (blocks over half a 10 ms period) for diagnose. The next report of a dropout can
be told apart from the engine's own scheduling with a number. The cable-path change stays, because it is free and right
for anyone on the cable, and the note no longer claims it for his microphone.

## 5. Smaller corrections

- The screen-reader description of the neural box no longer says that ticking it turns the clean-up on (that was
  1.7.3.50's rule); it says the box refuses while the clean-up is on and never touches the preset.
- `apo/mm_stages.h` no longer claims that a Stages bit clearing the clean-up frees the neural stage: the filter computes
  the flag from the registry's `On` first, so only the clean-up's own Off does. The guard is the second one, not the first.
- The dry ring's read is clamped to the ring, so a delay longer than the ring (above about 384 kHz) cannot wrap.
- The mix row in Customize voice clean-up is greyed out while the neural box is unticked, and says it is not in use.

## Tests

- C# suite: 813 checks, ALL PASSED, including the new `NeuralFor` cases (a 12 dB Custom preset included) and
  `ProfileMap.LoadProfile` in all four combinations.
- `tests-linux/neural_test.c`: 14 checks, all passing (the three mismatched block sizes are new).
- `tests-linux/neural_apo_test.cpp`: 6 checks, all passing, unchanged.
- The shell null test against the 1.7.3.48 tree: 42 scenarios, 67,680 samples, max |old - new| = 0.0.
