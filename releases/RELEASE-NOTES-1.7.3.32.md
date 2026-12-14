# SoundSetup 1.7.3.32

Seven things an independent review of the filter found, fixed worst first, plus three smaller ones. Every figure below
is measured through the filter's own sample loop in `tests-linux`, not assumed.

## The seven

**1. The S-boost was not in the limiter's rule (high).** `plugin/mm_chain.h` decided the limiter from the switch, the
equalizer and the compressor, and not from the s-boost, which is the one stage that can add 12 dB. Measured with
everything else off: a 6 dB s-boost on an ordinary "s" reached 1.115 with 24 samples over full scale, and 12 dB reached
2.128 with 3,188 samples over. The s-boost is in the rule now, in the filter and in the app's own chain
(`src/Enhance.cs`, `src/VoiceClean.cs`). After: limiter on, peak 0.891, no sample over.

**2. The hum canceler's attenuation meter was wrong (high).** It summed `|e*cos|^2 + |e*sin|^2` over the harmonics,
which is the harmonic count times the error's power: 198 times the real residual on a 16-harmonic hum. Every published
figure and the "locked" state came from it, so a microphone with ordinary room noise read "not locked" and the
recentre then walked the tracked frequency off the hum. It now correlates first and squares after, with one-pole
accumulators per harmonic. Measured on a 16-harmonic hum: true residual power ratio +45.9 dB, meter +45.9 dB, and the
residual it reports is 1.00 times the true residual power (the estimate is 1.00 times the true hum power).

**3. The speech decision was taken from channel 0 only.** A stereo microphone whose right side carries the voice never
told the canceler that anyone was talking, so it kept learning and ate the voice's own harmonics. Measured with a hum on
the left and hum plus a voice on the right: the voice's 240 Hz harmonic came out 21.4 dB down. It follows the louder
channel now: 0.0 dB.

**4. Mono applied the volume and the soft clip before the voice clean-up; stereo applied them after.** The volume
therefore changed what the gate and the noise reducer saw, and the two paths gave different sound at the same volume.
Measured, mono against stereo at 300 percent on a signal 8 dB under the gate: 25.0 dB apart (mono opened the gate,
stereo kept it shut). The volume is applied in one place, after the clean-up, in both paths: largest difference
0.000000.

**5. Switching the voice clean-up or the chain on and off jumped the stream, and GetLatency said 0.** The clean-up adds
767 samples of delay at 48 kHz and it was switched in and out in a single block. The path now always runs, the clean-up
crossfades over its own delay plus 10 ms (the way `src/VoiceClean.cs` already did it), and `GetLatency` reports the real
delay. Measured, switching the clean-up on in the middle of a 1 kHz tone: the biggest step between two samples was
0.2165, 6.6 times the tone's own 0.0327; it is 0.0328 now. Reported delay at 48 kHz: 72 samples (1.50 ms) with the
clean-up off, 839 (17.48 ms) with it on, 823 (17.15 ms) with de-click off. At 44.1 kHz: 1.50 ms, 18.44 ms, 18.07 ms.

**6. The equalizer's preamp moved the S-boost's hiss gate.** The detector saw the preamped signal, so +12 dB of preamp
turned 12 dB of s-boost on for a -60 dBFS hiss and the hiss came out 23 dB louder. The preamp is divided out of the
detector only. Measured, a 6 kHz tone at -60 dBFS with a 12 dB s-boost: +12 dB preamp used to add 12.0 dB of boost on
top of the preamp's own 12 (output +24.0 dB); now 0.0 dB. A loud "s" at -20 dBFS still gets its full 12.0 dB.

**7. A stream that started mid-sentence was attenuated for the first 0.4 s.** The noise estimate is seeded from the
first frame, and the first frame of a stream is as likely to be speech as noise. Measured, a stream that starts
mid-sentence with 6 dB of noise reduction: the first 0.1 s came out 5.6 dB low and the whole first second 6.0 dB low.
The reducer now passes the sound at unity for the first 0.4 s while it learns the noise: the first 0.4 s comes out
unchanged, and the reduction is unchanged afterwards (6.00 dB in the pause, and the app's own hiss test still reads
-50.5 dB in, -59.0 dB out).

## The three smaller ones

- **A denormal guard in the hum canceler.** In silence the estimate decays towards zero, and denormal arithmetic is
  slow enough to click. Anything below -400 dBFS is flushed to a clean zero, every 128 samples.
- **The equalizer's flush now covers the filters that are fading out**, and runs while a fade is in progress. Before,
  only the current filters were flushed, so for 30 ms after a settings change the old ones could sit in the denormal
  range.
- **`mmv_latency` counted the de-click lookahead even when de-click was off**, which made the reported delay 16 samples
  too long. Fixed in `plugin/mm_voice.h` and in its C# mirror.

## The honest limitation, now in the code's own comments

The canceler can only learn the hum while the hum is on its own. With continuous speech and no gaps at all it has
nothing to learn from and cancels only about 3.6 dB of hum while someone talks without pausing. Every normal
conversation has gaps between phrases, and those are enough: measured during a one second sentence, 60 Hz is 56 to 60 dB
down, 120 Hz 43 to 45, 180 Hz 45 to 48.

The comments in `plugin/mm_humcancel.h` that described a least-mean-squares update (the code correlates the input with
each harmonic's reference and averages it, which is a least-squares fit, with no gradient step) and a step "normalised
by the running input power" are corrected.

## Also found while fixing 5

The dynamics stage hung, or would have silenced the microphone, when it was handed a chain that had never been
configured (`win` 0 made its sliding-minimum loop run forever). It passes the sound through instead. Nothing in the app
could reach that state, but the tests could, and so could a future caller.

## Tests

- The app's own suite: ALL PASSED, including the C filter against the C# chain on eight settings, largest difference
  0.00 at every sample.
- `tests-linux/voice_test`: ALL PASSED, every stage compared on its own.
- `tests-linux/hum_test`: 0 failed.
- `tests-linux/apo_glue_test`: 0 failed, including a new test that switches the voice clean-up on in the middle of a
  stream and fails if the biggest step between samples is more than the tone's own.
- `tests-linux/preset_test`: 0 failed.
- `tests-linux/stage_probe`: worst harmonic -172 dB for the stages on their own, -114 dB for the hum canceler, -95 dB
  with his own settings and the Strong compressor.
