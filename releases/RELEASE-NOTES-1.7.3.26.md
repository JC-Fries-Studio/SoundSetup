# SoundSetup 1.7.3.26

No echo after speech. This fixes the fault he heard in 1.7.3.25, "parang nasa loob ng malawak na bahay".

- The hum canceller now stops learning while the input is speech. It learned a little of every burst, and then went
  on subtracting that little bit from the silence after the words, which is heard as a room tail or an echo.
- A hum that stops no longer rings: the estimate is let go quickly when the level collapses.
- A hum that comes back, as his USB microphone does every time it is plugged in, is taken as a level to learn rather
  than mistaken for speech, and is cancelled again.
- The frequency tracker is damped while the input is speech and while the cancellation is not working, so a burst
  cannot rotate the reference off the mains.

Measured in tests-linux, all relative to the speech burst:
- Speech burst then silence: 1.7.3.25 left +10 ms -36.0, +50 ms -36.7, +400 ms -46.5 dB. Now: +10 ms -79.6,
  +50 ms -116.6, +400 ms -214.9 dB. Nothing is left.
- A hum that stops at 2 s: ring after it stops was -5.7 dB, now -51.7 dB.
- A hum that comes back at 3 s: cancelled again to -33.1 dB by 4.5 s (1.7.3.25: -34.4 dB), so no worse.
- Everything 1.7.3.25 did still holds: 60 Hz -43.8 dB, harmonics to 600 Hz -37.9 dB or better, a 200 Hz voice tone
  within 0.01 dB, convergence 1.25 s, the drift cases, and the notch comparison.

Still open, reported by the test rather than passed: with speech over a steady hum, the hum is not cancelled in the
half second right after a burst, because the burst pulls the estimate and it has to settle again. The same is true
of 1.7.3.25, so it is not a regression, and it is the next thing to fix.

Also still open, unchanged from 1.7.3.25: the C voice clean-up and its C# mirror do not agree sample for sample
(the C output is 20 samples later and 1.9 percent quieter); the build prints a loud warning for that comparison
instead of passing it silently.
