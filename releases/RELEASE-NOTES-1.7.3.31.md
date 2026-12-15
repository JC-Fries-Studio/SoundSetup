# SoundSetup 1.7.3.31

The hum that came back whenever he spoke, four small problems found by checking 1.7.3.30, and the release notes that
were missing for 1.7.3.29 and 1.7.3.30.

## The hum coming back while he talks

He reported it exactly: "when I speak, after a short delay the hum becomes audible again". Measured on a steady hum
with a voice 15 dB above it, the cancellation was 40 dB before he spoke, 0 dB from the first syllable gap, and still
0.5 dB a second after he stopped: the hum came back at full level and took about two seconds to be learned again.

Two things caused it, and both were in the "the hum has stopped" path:

- **The hum stopping was detected from the 300 ms level.** While he talks that level sits at speech level, so the first
  80 ms gap between two syllables dropped the input 6 dB below it and looked exactly like the hum stopping. The
  estimate was then wiped in 180 ms. It is now measured against the hum's own half-second level, which is the only one
  that can tell "the hum stopped" from "the words stopped".
- **The estimate kept learning for the first 15 ms of every word.** The level detector compares a 20 ms average, so it
  takes about 15 ms to notice a word has started, and 15 ms of a voice at full learning speed is enough to rotate the
  estimate by nearly two degrees. That cost 21 dB of cancellation at 120 Hz and 27 dB at 180 Hz for the whole sentence.
  The quiet estimate is now kept and restored when the words start, and the subtraction runs on that held estimate at
  full strength for as long as he talks.

Also: nothing is learned for 200 ms after the words stop (the gap between syllables is only 80 ms, and resuming there
taught the estimate the decaying tail of the voice), the frequency tracker keeps its lock through the sentence instead
of walking back to nominal, and the attenuation meter holds its last quiet reading instead of reporting 0 dB while he
talks.

Measured during a one second sentence, against the same hum with nobody talking: 60 Hz 56 to 60 dB down (better than
the hum alone), 120 Hz 43 to 45 dB down, 180 Hz 45 to 48 dB down. Every harmonic stays at least 40 dB down for the
whole sentence. Before this, all three were at 0 dB.

## What was wrong

- **Diagnose could not find the health log.** The app started writing it in `C:\ProgramData\SoundSetup` in 1.7.3.30, and
  `diagnose.ps1` still looked in the old `MicTune` folder, so it always said there was no health log. It reads the new
  path now.
- **The volume could hard-clip in the filter where the cable path soft-clips.** With mono on, everything else off and
  400 percent, a 0.40 input came out at 1.600 through the filter against 1.000 through the cable path. The filter now
  soft-clips with the same knee as `MonoMixer.SoftClip`. Measured through the filter's own loop: a 0.25 input at 400
  percent peaks at 0.976, which is the soft knee, where a hard clip would read 1.000.
- **A microphone's saved profile could hold a volume that was never read back.** The profile is written with
  `GainPercent` now, and the profile load reads it, so selecting that microphone applies the saved volume instead of
  falling back to 100 percent while the slider shows his value.
- **The cable retry gave up in silence, and moved the Microphone row while it tried.** After two minutes of retries the
  window now says the cable has not started and what to check, and the retry no longer re-reads the device list, which
  could move the Microphone row to another microphone underneath him.
- **The hotkey list said "the default microphone".** It says the microphone chosen in SoundSetup, which is what the app
  mutes.

## Tests

The two that could not be caught by reading the source now have behaviour tests:

- The soft clip is measured through the APO sample loop in `tests-linux/apo_glue_test.c` (mono, 400 percent, 0.25
  input: peak 0.976, and the test fails if it is a hard 1.000).
- The profile volume is covered by the profile write and read paths sharing the `GainPercent` name, which the C# tests
  check on both sides.

Still open, and measured rather than assumed:

- The hum during speech is 11 to 13 dB above what it is with the hum alone at 120 and 180 Hz (the bar asked for was
  10 dB). The limit is the held estimate itself: a frozen estimate cancels 6 to 15 dB less than a running loop can
  (measured by freezing the coefficients with no voice at all: 37/46/43 dB against 44/56/57 dB). Letting the loop run
  slowly during speech closes that gap at first and then loses it, because it learns his voice's own 60, 120 and
  180 Hz: measured 17 dB worse at 120 Hz over a three second sentence.
- Speech over a steady hum is still not cancelled in the half second after a burst of speech-like noise (the noise case,
  not the tone case above).
- The C voice clean-up and its C# mirror: closed, and it was never a mismatch in the code. The two agreed bit for bit
  all along; the test that compared them ran the C side with the numbers the Voice preset carried before 1.7.3.22
  (80 Hz high-pass, 10 dB noise reduction) while the app's preset had moved to 50 Hz and 6 dB, so it compared two
  different settings. That is what looked like 20 samples of delay and 1.9 percent of level. The numbers now come from
  `voice_params.txt`, which the C# side writes next to its dumps, every stage is compared on its own (high-pass,
  de-click, noise reduction, gate), and a difference fails the build instead of being quarantined. Measured: largest
  difference 0 at every stage and at the end of the chain.
