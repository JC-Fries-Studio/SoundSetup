# SoundSetup 1.7.3.50

Three fixes to the neural noise removal. Nothing changes unless the Neural noise removal box is ticked.

## 1. The neural stage no longer runs on top of the preset's dB reduction

1.7.3.49 set the dB to zero *after* copying the settings into the snapshot the filter runs, so the copy it actually ran
kept the app's value: Light 4 dB, Voice 6 dB, Strong noise 12 dB. The spectral reducer therefore ran underneath the
neural stage on every preset, two suppressors in series on the same sound, and the neural stage only sounded like itself
when the preset was Custom and the dB had been moved by hand.

Now one function decides, and it is called immediately before the copy, so there is nothing between the decision and the
line that uses it:

```c
s->neural = (ReadDwordFrom(key, L"NeuralNoise", 0) != 0 && p.on) ? 1 : 0;
p.noise_db = mm_stages_noise_db((int)s->neural, p.on, p.noise_db);
s->params = p;
```

`mm_stages_noise_db` (in `apo/mm_stages.h`) returns 0 when the neural stage is on and the clean-up is on, and the
requested amount otherwise.

## 2. The neural stage follows the clean-up's own on/off

A clean-up set to Off now means no neural stage either, in two places that agree: the filter's settings read refuses the
neural flag when the clean-up is off, and `mm_stages_apply` clears it when the Stages bit for the voice clean-up is off
or the voice params are off. Before, a ticked box with the preset Off left a neural stage running under a clean-up that
was off.

## 3. The box lives in the main window, and ticking it never rewrites a preset value

He settled this himself: the neural box is in the main window now, right below the Voice clean-up list, and it is the
only copy (Telegram 203929438: put it in the main window). `Customize voice clean-up` no longer has one, so two controls
cannot disagree.

Ticking it changes one thing about the clean-up and nothing else:

- `VoiceParams.NeuralTicked` (in `src/VoiceClean.cs`, called from `src/MainForm.cs`) turns the clean-up on when the
  preset is Off, keeping every value he set (high-pass, dB, gate, gate range, de-click, limiter). A ticked box on a
  clean-up that is off does nothing at all, so this is the one change it makes.
- It never moves a named preset to Custom and never rewrites a value. His presets are his.
- The filter forces the spectral reducer to 0 dB while the stage is on, so two suppressors can never run in one
  process, and the window shows the amount as 0 dB rather than a number that is not running
  (`VoiceParams.NoiseReductionShown`, used by `src/VoiceForm.cs`, which greys the box and says why). The saved amount is
  untouched and comes back when the box is unticked. That is the one thing the neural stage overrides, and the box's
  description says so plainly.

For a blind user reading by Tab: the box sits in the Tab order immediately after the Voice clean-up list and before
Customize voice clean-up, it has the accessible name "Neural noise removal", a description that says what it does, what
it overrides and what happens with the clean-up Off, and it is a normal checkbox, so Space ticks it and Narrator reads
"checked" or "not checked" as it does for the others.

## 4. diagnose reports what the filter ran, not what the app meant

The neural section of `publish/diagnose.ps1` now reports what the filter actually ran, in one line: the stage on or off
(`LiveNeural`), the dB it is really applying to the spectral reducer (`LiveNeuralNoiseDbX10`, published by
`ReportStats()`), and the delay in force (`LiveNeuralDelay`, with whether the resampler was in the path). If the reducer
was left running under the stage it says `MISMATCH: the filter ran the spectral reducer at N dB underneath the neural
stage, which is the 1.7.3.49 fault`. It also says that the Customize box showing 0 is what the filter runs, and that the
saved amount is kept.

## Tests

`tests-linux/neural_apo_test.cpp` is new. It drives the real `apo/MicTuneAPO.cpp` through `tests-linux/apo_shell/inc`
(the same way `warm_worker_test` does), with the real RNNoise build, and runs four checks:

1. With the neural stage on, the same noise at 6 dB and at 0 dB comes out with the same samples: bit-identical. This is
   the check that fails if the spectral reducer can be left running underneath the neural stage.
2. With the neural stage off, 6 dB and 0 dB differ (largest sample difference 0.0241), so the comparison above is a real
   one and not two silent paths.
3. With the clean-up set to Off, the sound is the same whether the box is ticked or not.
4. The neural stage takes noise away that the clean-up alone does not: -76.3 dBFS through the neural stage against
   -33.3 dBFS through the clean-up alone, on the same 200 blocks of pink noise.

Both ways, with the fixes removed and the test unchanged:

- 1.7.3.49's order restored (copy first, zero after) and the clean-up gate removed: checks 1 and 3 fail, 2 and 4 pass.
- Only the two clean-up gates removed, the dB fix kept: check 3 fails, 1, 2 and 4 pass.

The three C# checks for the tick rule are in `tests/Program.cs`: ticking on an Off clean-up turns it on and changes no
value he set (high-pass, dB, gate, range, de-click and limiter all as they were); ticking on a named preset returns it
exactly as it was, with no move to Custom and no rewritten values; and the window shows the noise reduction as 0 dB
while the stage is on and his 4 dB when it is off.

## What it does to noise, measured

Same stage, same model, 48 kHz, 480-sample blocks, pink noise at -33.3 dBFS: -76.3 dBFS out, 43.0 dB taken away. With
the spectral reducer left underneath it (the 1.7.3.49 behaviour) the same input came out at -33.3 dBFS from the
clean-up alone, which is the two-suppressors fault heard as a thin voice.

## What does not change

The hum canceler, the low-end fix, the updater, the VST chain and the wait budget are untouched. With the neural box
unticked the sound path is byte-identical to the 1.7.3.49 tree: the shell null test's max |old - new| = 0.0 over its
42 scenarios.

## What could not be measured without Windows

- The window's own behaviour (Space on the box, what Narrator reads, and the greyed 0 dB box in Customize) is tested as
  the rules those windows call, not by pressing keys: there is no Windows here to press them on.
- The APO host's real block sizes and the driver's timing: the test uses 480-sample blocks at 48 kHz. The frame adapter's
  other 111 combinations are covered by `tests-linux/neural_test.c`.
- Whether the listener prefers the sound. That is his ear, not a measurement.
