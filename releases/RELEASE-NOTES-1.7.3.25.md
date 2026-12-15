# SoundSetup 1.7.3.25

Remove mains hum, rebuilt: the filter now learns the hum and subtracts it instead of cutting a fixed notch.

- The hum is cancelled by an adaptive canceller locked to the mains frequency: one adaptive coefficient pair per
  harmonic, from 60 Hz up to 960 Hz (800 Hz on a 50 Hz mains), so the whole series in a ground loop is covered and
  not just the first few teeth.
- It follows the mains: a hum that is not exactly 60 Hz, or that drifts, stays cancelled. On a hum shaped like his
  own recording it takes 37 to 56 dB out of 60 Hz and every harmonic up to 600 Hz, where the notch managed about
  9 dB of the hum in total.
- The voice is left alone: a 200 Hz voice tone changes by 0.0 dB, where the notch took 1.7 dB off it, and
  speech-like sound with no hum in it is unchanged.
- Off by default and saved per microphone as before. The row now reads Off, On 60 Hz and On 50 Hz.

The reason the notch never worked on his microphone: the filter's own sample loop never called the hum stage, so
with the own mic filter method it was set, reported as on, and applied to nothing. Fixed. A test now measures the
hum stage through that loop, and every other stage with it.

The equalizer, the S-boost and the compressor were already called by that loop; they are now measured through it
too, one at a time, so a stage that is set and never called cannot ship again.

Diagnose now reports the canceller: whether the filter read it as on, whether it has locked on, how much it is
taking out, and the mains frequency it locked to.

The low cut row now says what it really does: a 12 dB per octave cut is already 3 dB down at the chosen frequency
and 6 dB down at half of it, so an 80 Hz cut takes 6 dB off the bottom of a deep voice.

Nothing else changed. The low-end fix from 1.7.3.23 and the updater fix from 1.7.3.24 are untouched.

Known, quarantined, not fixed in this build: the C voice clean-up (plugin/mm_voice.h, what the filter runs) and its
C# mirror (src/VoiceClean.cs) do not agree sample for sample. The C output is 20 samples later and 1.9 percent
quieter than the C# output; the shape of the sound is the same (correlation 0.9978 once aligned). The C side is the
reference and the C# mirror has to be made to match it. The build now prints a loud warning naming this comparison
instead of passing it silently, and every other check is hard.
