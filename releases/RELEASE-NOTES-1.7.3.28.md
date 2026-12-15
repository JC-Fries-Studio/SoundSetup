# SoundSetup 1.7.3.28

The volume keys said everything twice. Hotkeys only: nothing in the microphone filter was touched in this build.

## What he heard

One press of a volume key moved the volume once but spoke the same line twice: "Chrome 71 percent" and then
"Chrome 71 percent" again. It did the same for the app in front (Windows+F3 and Windows+F2) and for the main output
(Ctrl+Windows+F3 and Ctrl+Windows+F2), because both go through one handler.

## Why

`OnVolumeHotkey` stepped the volume and said the line straight away, then started the hold-to-repeat timer. The timer's
first tick came 250 ms later (`VolumeRepeat.DelayMs`), and `OnRepeatTick` could not tell a tap from a hold: it checked
whether the key was still down, found it was not, and said the final level before stopping. For a tap the final level
is the value the press had just said, so the same text was spoken twice.

A second fault in the same two methods: `OnVolumeHotkey` began with `if (repeatAction == action) return;` ("already
moving under a held key"). A tap left that set for the whole 250 ms, so a second press of the same key inside that
window was thrown away: no step, no sound. Tapping up quickly lost steps.

## What changed

- A tap says one line, straight away, as before.
- A hold says the press value and then the final value, once each: two different numbers.
- A new press stops any pending repeat and takes its own step, so every press moves the volume once and says its own
  value once.
- The release names the app that was in front when the key was pressed. Before, it asked Windows again at release, so
  a window that came forward while the key was held could be named instead.
- The decision moved out of the window into `src/VolumeCue.cs` (`VolumePress`), plain data with no Windows, no timer
  and no speech, so the announcement count is tested here instead of guessed at.

## Measured, counting the spoken lines

| case | before 1.7.3.28 | now |
| --- | --- | --- |
| tap (key up before the first tick) | 2 lines, the same text twice | 1 line |
| hold of 1 s | 2 lines (press value, final value) | 2 lines (press value, final value), 20 steps, 70 to 90 percent |
| two presses 100 ms apart | 2 lines, but the volume moved once | 2 lines, volume moved twice |

The tests for this live in `tests/Program.cs` (1.7.3.28) and drive `VolumePress` directly: a tap is 1 line, a one
second hold is 2 lines after `VolumeRepeat.StepsAt(1000)` steps, two presses 100 ms apart are 2 lines and 2 steps, the
release names the app from the press, and after the repeat stops there is nothing left to say. They also check that
the window has no "already moving under a held key" guard left.

## Still open, unchanged

- With speech over a steady hum, the hum is not cancelled in the half second right after a burst (hum test warning, not
  a regression).
- The C voice clean-up and its C# mirror do not agree sample for sample; the build prints a loud warning for that
  comparison instead of passing it silently.
