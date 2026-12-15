# SoundSetup 1.7.3.33

The VST plugin's delay, and a latency readout for it.

## The delay

The filter told every VST plugin that its block size was 4096 frames, whatever the microphone stream really was. A
Windows capture stream delivers about 480 frames (10 ms) at a time, so the plugin was told a block eight and a half
times the real one. A look-ahead limiter sizes its own look-ahead buffer from the block size it is given, so it came
back with a delay in proportion to a number that had nothing to do with the sound.

Now the filter tells the host the stream's real block size before the host loads anything, the host tells the plugin,
and it re-tells the plugin if the stream's blocks change (a different app, a different device, a different rate).

Measured in `tests-linux/vst2_test.c` with a test plugin that sizes its look-ahead from the block size, which is the
pattern described above:

| what the plugin was told | delay it adds |
| --- | --- |
| 4096 frames (what it used to be told) | 4,096 samples, 85.3 ms at 48 kHz |
| 480 frames (the real block) | 480 samples, 10.0 ms at 48 kHz |

The link between the filter and the plugin process adds nothing: an impulse put into the shared block comes out at
sample 0 of the same block.

## The latency readout

- The plugin's own delay is now part of the delay the filter reports to Windows (`GetLatency`), so the microphone is
  lined up with the rest of the audio graph. Before, it was reported as nothing at all.
- The VST window shows it: "Latency: 480 samples (10.0 ms), which the filter adds to its own delay". The host writes the
  sample rate with the delay, so the milliseconds are right at any rate.

## Tests

- The app's suite: ALL PASSED, including the new readout (480 samples at 48 kHz shows as 10.0 ms, and a plugin that
  reports no delay says nothing about latency).
- `tests-linux/vst2_test.c`: 0 failed, including the block size the plugin is told, the delay that follows from it, and
  re-telling a plugin whose stream changed.
- `tests-linux/vst_link_test.c`: 0 failed. `hum_test`, `voice_test`, `apo_glue_test` and `preset_test`: 0 failed.

## Still to come

The chain: up to four plugins, each in its own process, on/off and reorder, 32-bit plugins, and the window for it. The
32-bit host already builds with the same source (checked: `x86-windows-gnu`, one binary from the same code).
