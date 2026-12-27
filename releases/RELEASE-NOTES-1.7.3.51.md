# SoundSetup 1.7.3.51

Four fixes: the neural stage's rule, the s, the microphone profile, and the capture thread.

## 1. The neural stage runs only while the voice clean-up is Off

His rule, in his words: the two must not run together. The filter enforces it in two places, and the window refuses the
tick and says why.

- `apo/mm_stages.h`: `if (neural && vp && vp->on) *neural = 0;` — any clean-up that is on means no neural stage, whatever
  the preset's dB says. Bit 2 of Stages clears `vp->on` first, so a clean-up switched off by Stages leaves the stage free.
- `apo/MicTuneAPO.cpp`: `s->neural = (ReadDwordFrom(key, L"NeuralNoise", 0) != 0 && !p.on) ? 1 : 0;`, and
  `p.noise_db = mm_stages_noise_db((int)s->neural, p.noise_db);` immediately before `s->params = p;` (1.7.3.50's order,
  kept: the decision is the line before the copy).
- `src/VoiceClean.cs`: `VoiceParams.NeuralAllowed(v) => !v.On`, used by `src/MainForm.cs` when the box is ticked and when
  the preset changes. The box refuses, says "Neural noise removal stays off while the voice clean-up is on. Set Voice
  clean-up to Off first...", and puts itself back. It never touches a preset: 1.7.3.50 turned the preset into Custom to
  force the clean-up on, which is the bug he reported.

## 2. The s comes back: the high-band split

`plugin/mm_neural.h`, `mmnr_shape`. The model keeps the sound below `MMNR_SPLIT_HZ` (4.5 kHz); the original signal keeps
everything above it, read from a dry ring (`MMNR_DRY`, 8192 floats per channel, allocated inside the `MMNr` the APO
creates in LockForProcess, so nothing is allocated on the sound path) `n->delay` samples back, which is the stage's own
reported delay, so the two halves are the same input sample.

- The split is a Linkwitz-Riley 4th order pair (two Butterworth sections each, Q = 0.7071), whose two halves sum to an
  allpass. Measured on the two halves alone: **flat to 0.000 dB**, a dense sweep from 100 Hz to 19.3 kHz, so the corner
  adds no notch and no ripple.
- At 8 kHz the Nyquist frequency is below the corner, so the split is switched off for that rate (a filter designed above
  Nyquist is not a filter) and the model keeps the whole band, as in 1.7.3.50.
- Measured through the real filter (tests-linux/neural_apo_test.cpp): above 5 kHz, split on gives -49.7 dBFS where split
  off gives -92.7 dBFS on the same pink noise: 43 dB more of the top band kept.

## 3. The wet/dry mix

`MMNrParams.mix_pct` (0..100), written by the app as `NeuralMix`, read by the filter, and set in
Customize voice clean-up ("Neural noise removal, your own voice back, percent"). 0 is the model alone and is the default,
so nothing changes until it is moved. At 100 percent the stage hands the original signal on: measured, the level comes
back to the clean-up's own within 0.5 dB.

## 4. The per-microphone profile keeps the preset names

`src/ProfileMap.cs` (new) and `src/OwnApo.cs`. The profile stored values and an on/off bit but not which preset they came
from, so `LoadProfile` had to guess and always said Custom or Off; and a stale profile could put old numbers back over
newer work and save them as the app's own settings.

- `WriteParams` now writes `Preset`; `WriteEnhance` writes `EqPreset`, `CompPreset` and `SBoostPreset`; every profile
  write stamps `SavedUnix`.
- `ProfileMap` maps a stored name back, and falls back to the old on/off rule only when a profile has no name (one from
  an older build) or a name that is not a real preset.
- `ProfileMap.ProfileIsNewer(profileSaved, settingsSaved)`: a microphone's profile only wins when it was written after the
  app's own settings. Otherwise the app's settings stay and are written into that microphone's profile instead.

## 5. The microphone no longer drops out while another program loads

His report: the microphone cuts in and out while Chrome loads, then recovers. That is the capture thread being starved,
not the filter's cost: measured, the neural stage takes 190.6 microseconds per 480-sample block, 1.91 percent of one core,
and the whole chain is in-place with no allocation, no lock and no file or registry access on the sound path.

- `src/Audio.cs`: the capture callback raises its own thread to `ThreadPriority.Highest` on the first block, and the
  garbage collector runs in `GCLatencyMode.SustainedLowLatency` while the cable runs, so a collection does not stop the
  world under a 20 ms capture period.
- What this does not change: the buffer sizes. The capture period stays 20 ms and the cable buffer 500 ms, so the latency
  he speaks into is exactly what it was.

## Tests

`tests-linux/neural_apo_test.cpp`, six checks, all passing, each of which fails if its rule is taken out:

1. With the clean-up on, ticked and unticked give the same samples (the guard).
2. With the clean-up on, its own dB reduction still works: 6 dB and 0 dB differ.
3. With the clean-up Off, ticking the box suppresses noise (-48.9 dBFS ticked against -30.1 unticked).
4. With the stage running, the dB key makes no difference at all.
5. The split keeps the top band: 43.0 dB more above 5 kHz than with the split off.
6. At 100 percent mix the level is the clean-up's own, within 0.5 dB.

`tests/Program.cs`: `NeuralAllowed` on every preset and on Custom, the mix clamp, the four `ProfileMap` preset mappings
with an old profile and with a bad name, and `ProfileIsNewer` in both directions.

`tests-linux/neural_test.c` is unchanged and still passes its 11 checks: with the split off the model's own numbers are
exactly what 1.7.3.50 measured.

## What could not be measured without Windows

- The window's own behaviour (the refusal sentence in Narrator, the new mix row, the Tab order) is tested as the rules
  those windows call, not by pressing keys.
- The capture thread's priority and the GC mode are set through .NET APIs that cannot run here.
- Whether the s is back to his ear, and whether 20 or 30 percent is the right mix for his room.
