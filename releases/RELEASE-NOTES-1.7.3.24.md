# SoundSetup 1.7.3.24

## Mains hum notch, second pass

1.7.3.22 cut four teeth at -18 dB in a fixed 16 Hz window, and the hum was still there with the notch on and voice
clean-up off (Telegram 110673580). The voice clean-up "Strong noise" preset did remove it, which says the hum has real
energy low down, not just a clean 60 Hz sine.

The notch now cuts six teeth (60, 120, 180, 240, 300, 360 Hz, or the 50 Hz family), still before the equalizer:

- the fundamental: -30 dB, Q 20 (about 3 Hz wide at 60 Hz)
- each harmonic: -18 dB, Q 25 (about 5 Hz wide at 120 Hz)

The width matters more than the depth. The first plan was six teeth at -30 dB with Q 2 on the fundamental and Q 4 on
the harmonics; measured on a synthetic 60 Hz hum it cut 200 Hz by 45 dB, which is the body of the voice. The shipped
widths were chosen from the measurement, not by ear.

tests-linux/hum_test.c now proves it on every build. On a synthetic hum (60 Hz at -20 dBFS with harmonics falling
away, plus a 200 Hz voice-sized tone):

| tooth | attenuation |
| ----- | ----------- |
| 60 Hz | -30.0 dB |
| 120 Hz | -18.3 dB |
| 180 Hz | -18.4 dB |
| 240 Hz | -18.5 dB |
| 300 Hz | -18.7 dB |
| 360 Hz | -18.5 dB |
| 200 Hz voice tone | -1.7 dB |

Total hum level drops 9.1 dB, and the notch runs with the rest of the chain off, because the chain is switched on by
the notch alone.

Known limit: the teeth are narrow on purpose. A hum whose frequency wanders more than about a hertz, or a buzz with
strong energy between the teeth, will leave a residue. Removing that properly means subtracting the hum instead of
filtering it (an adaptive sine canceler locked to the mains reference), which is a separate piece of work.

## Diagnose now shows what the filter actually read

The filter writes these back so diagnose can tell "the app never wrote the setting here" from "it arrived and the hum
is still there":

- LiveHumOn, LiveHumBase: the notch switch and base frequency as the filter read them
- LiveChainOn: whether the processing chain is on
- LiveProfileUsed: 1 when the settings came from this microphone's own profile key, 0 when they came from the global
  fallback
- LiveStages and FilterVersion, as before

## Unchanged from 1.7.3.23

The voice clean-up low-end fix (50 Hz high-pass and 6 dB noise cut, with 80 Hz and 10 dB still available), the updater
repository fix, and the update-path note: installs on 1.7.3.21 or earlier must install this once by hand.
