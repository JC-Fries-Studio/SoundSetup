# SoundSetup 1.7.3.49

Noise suppression built into the filter itself: RNNoise, the speech-model suppressor, compiled in, not a plugin.

## What it is

Voice clean-up (Alt+Z) has a new box: **Neural noise removal (RNNoise)**. Ticked, the own mic filter takes steady noise
out of the microphone, a fan, a hiss, a room, with a speech model instead of the dB noise reduction. The dB box is not
used while it is ticked, and the filter reads it as zero whatever the app still has saved, because two suppressors in
series eat the consonants.

Unticked, which is how it starts and how an update leaves it, the sound is exactly what 1.7.3.48 gives. The setting is
in the voice clean-up window, the filter's own settings key, and diagnose.

## It is not a plugin

RNNoise's own C sources and its v0.1.1 model are compiled into MicTuneAPO.dll, vendored unmodified in `plugin/rnnoise`.
There is no second program, no shared memory, no wait for an answer, and no block that goes through unprocessed because
a plugin was late. The plugin host is unchanged and still there for LoudMax and anything else you add.

## The delay

The stage adds 10 milliseconds, and that is the model's own delay, not the adapter's: RNNoise is a 50 percent overlap-add,
and the frame it hands back is the one before the frame it was given.

- At 48 kHz with 480-sample blocks, which is what a 10 ms period at 48 kHz gives, the frame is passed straight on and the
  delay is exactly 480 samples. Measured: an impulse comes out 481 samples late.
- Any other block size needs one more frame held back, so it is 960 samples at 48 kHz. Measured at 48 kHz with blocks of
  1, 2, 3, 16, 48, 64, 96, 160, 240, 441, 481 and 1024 samples: 960.
- At another sample rate the same figure is scaled to it, plus the resampler: measured 904 samples at 44.1 kHz, 659 at
  32 kHz, 458 at 22.05 kHz, 335 at 16 kHz, 173 at 8 kHz, 1955 at 96 kHz, 3898 at 192 kHz. Every one matched the figure
  the filter reports to Windows within 6 samples.
- An RNNoise plugin has that same 10 ms, plus the trip to its host (0.8 ms median on the machine it was measured on), so
  the built-in stage is slightly quicker, not slower.
- The filter reports the delay in GetLatency, so Windows keeps the microphone lined up with the rest of the graph.

## What it does to noise and to speech, measured

`tests-linux/neural_test.c`, generated signals, the stage on, 48 kHz, 480-sample blocks:

- steady room noise (pink) at -27.8 dBFS comes out at -77.4 dBFS: 49.6 dB taken away. Over four different noise
  sequences the figure was 44.6 to 56.0 dB.
- a speech-like signal (a 120 Hz pulse train through three formants, in syllables) at -20 dBFS comes out at -20.1 dBFS:
  0.13 dB of change, which is the model leaving it alone.
- noise under that speech, at -33 dBFS: 10.2 dB of it is gone.

Cost, on the build box (one vCPU, so it varies with what else is running): 45 microseconds per 480-sample block on a
quiet run, 177 to 205 on a loaded one. That is 0.45 to 2 percent of one core, and 1.8 to 2.1 percent of a 10 ms block.
It is not his machine; treat it as an order of magnitude.

## The frame adapter

The model wants exactly 480 samples at 48 kHz. Every other block size, and every rate that is not 48 kHz, goes through
the adapter in `plugin/mm_neural.h`: a ring of model frames, and a polyphase resampler for rates that are not 48 kHz.

The test drives 112 combinations: 8 rates (8, 16, 22.05, 32, 44.1, 48, 96 and 192 kHz) by 14 block sizes (1, 2, 3, 16,
48, 64, 96, 160, 240, 441, 480, 481, 960 and 1024 samples). For each one it checks that the delay the stage reports is
the delay it really adds (an impulse in, the peak found in the output, worst difference 5 samples), that no sample is
lost or inserted once the stream is running, and that nothing becomes a NaN or an infinity.

Switching it on and off mid-stream is a crossfade over the delay plus 10 ms, the same shape as the voice clean-up's own:
the largest sample-to-sample step across two switches measured 0.067 against a 1 kHz sine's own 0.065.

## What it does not do

- It does not replace the hum canceler. The hum canceler runs after it, and it is still the thing for mains hum.
- It works in the own mic filter only. On the virtual cable the box does nothing, and the window says so.
- It is not a smaller delay than the algorithm has. 10 ms is the model.

## Licence

RNNoise 0.1.1, BSD 3-Clause, Copyright (c) 2017 Mozilla, Copyright (c) 2007-2017 Jean-Marc Valin, Copyright (c) 2005-2017
Xiph.Org Foundation, Copyright (c) 2003-2004 Mark Borgerding. The full text and that copyright line are in
`publish/LICENSES.txt` (entry 3), `NOTICE.txt` (entry 7), the About window, and `plugin/rnnoise/COPYING` next to the
vendored source. The binary clause is why the notice travels with the installer and with the portable build, not only in
the repository.

## What does not change

The hum canceler, the low-end fix and the updater are untouched. The filter's own stages, the VST chain, the wait budget
and every setting already saved are unchanged, and with the new box unticked the sound path is byte-identical to
1.7.3.48 (the shell null test's 42 scenarios, max |old - new| = 0.0).

## Tests

- `tests-linux/neural_test.c` (new): the 11 checks above.
- `tests-linux/apo_glue_test.c`: the stage mask now carries the neural switch with the voice clean-up.
- The shell null test against 1.7.3.48: 42 scenarios, 67,680 samples, max |old - new| = 0.0.
- The C# tests, the voice C/C# comparison, the hum, preset, chain, link and slot tests: unchanged and passing.
