# SoundSetup 1.7.3.27

The equalizer presets, rebuilt, plus three new ones and a way to save your own. Every preset now has one clear
purpose, no preset brings a low cut any more, and every number here was measured through the same equalizer the
microphone filter runs (plugin/mm_eq.h), not written down from memory.

## The low cut stops doubling

No preset brings a low cut. The voice clean-up's 50 Hz high-pass is the only low cut in the chain, so nothing takes
the bottom out of a voice twice. The low cut row in the equalizer window is still there, and every preset leaves it
exactly where he set it.

A saved setting that still carries a preset's low cut, on that preset's own band values, has the cut taken out once,
because it was never his choice. His saved Less harsh was exactly that: 80 Hz, from the preset. After this update his
voice keeps more of its bottom end and may sound fuller. The window says so once, and the Read me says how to put a
low cut back if he wants one (the low cut row, Alt+E).

A low cut he set himself, or one on bands he set himself, is left alone.

## The presets that did not do what their names said

Warm and Radio voice came out quieter everywhere, because their preamp took away more than their boost added. Measured
on 1.7.3.26: Warm was -0.1 dB at 60 Hz and -3.8 at 6 kHz (a duller sound, not a fuller one), Radio voice was -2.2 at
60 Hz and -0.4 at 3 kHz (quieter everywhere, no presence lift). Both were retuned and now measure as their sentences
say.

## The three new presets

- **Deep voice**: for a voice that sounds small or thin. +4.6 dB at 60 Hz, +1.8 at 120, top left open (+0.4 at 3 kHz,
  -0.2 at 6 kHz), and no low cut, so the bottom of the voice stays.
- **Noisy room**: for a fan, a computer or traffic. Bottom trimmed (-2.0 dB at 60 Hz, -1.4 at 120), words lifted
  (+2.7 dB at 3 kHz), voice band left alone (+0.1 dB at 1 kHz). Sets the compressor to Gentle. The steady hiss itself
  is the noise cut's job, in voice clean-up.
- **Quiet talker**: for a soft or distant voice. +3.6 dB at 3 kHz, voice band near flat (+0.4 dB at 1 kHz), and the
  compressor set to Strong so quiet speech comes up and stays even.

## Save as my preset

A new button in the equalizer window. Type a name, press Enter, and everything in that window is saved under it. It
appears in the preset list as "My preset: your name", it is kept in settings.json, so it is still there after an
update, and Delete my preset removes it. The name box has a label a screen reader reads, and the list is a plain
combo box, so the whole thing works from the keyboard.

## Measured, dB at each frequency, through plugin/mm_eq.h

```
  preset          60 Hz   120 Hz   300 Hz   1 kHz   3 kHz   6 kHz
  Natural          +0.0     +0.0     +0.0    +0.0    +0.0    +0.0
  Clear voice      -1.1     -1.4     -3.0    -0.9    +1.7    +0.5
  Warm             +2.8     +1.2     +0.1    -1.0    -1.9    -2.0
  Reduce boom      -2.9     -1.9     -2.1    -0.2    -0.0    -0.0
  Less harsh       -0.0     -0.0     -0.0    -0.3    -2.8    -2.1
  Radio voice      +3.5     +0.8     -4.8    -1.0    +3.5    +1.2
  Voice            -0.1     -0.6     -3.0    +0.1    +3.6    +2.0
  Deep voice       +4.6     +1.8     -1.8    -1.0    +0.4    -0.2
  Noisy room       -2.0     -1.4     -2.0    +0.1    +2.7    +1.4
  Quiet talker     +1.9     +1.0     +0.1    +0.4    +3.6    +1.8
```

## Where the numbers come from

`tests-linux/preset_test.c` measures every preset through the filter's own equalizer and prints that table. The table
itself lives in `tests-linux/presets.txt`, and the C# tests read the same file and compare it with the values in
`src/Enhance.cs`, so the window and the filter cannot drift apart without a test going red. The test fails if any
preset brings a low cut, if Natural is not flat, or if Deep voice, Noisy room and Quiet talker do not measure the way
their sentences say. It runs in `build-release.sh`, and the build stops if it fails.

## Still open, unchanged

- With speech over a steady hum, the hum is not cancelled in the half second right after a burst. The same as 1.7.3.26
  and 1.7.3.25, not a regression; the hum test prints it as a warning rather than a pass.
- The C voice clean-up and its C# mirror do not agree sample for sample (C output 20 samples later and 1.9 percent
  quieter). The C side is the reference. The build prints a loud warning for that comparison instead of passing it
  silently.
