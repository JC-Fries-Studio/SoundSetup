# SoundSetup 1.7.3.37

The VST window's parameter list is the way to work now: reaching a parameter, changing it, and hearing what it became.
This build is the parameter experience only; the chain and the crackle fix are unchanged from 1.7.3.36.

## The list

- The window opens with the keyboard already in the parameter list, on the parameter he was last on in that slot. Alt+R
  goes back to it from anywhere in the window. Nothing has to be hunted for.
- One line per parameter, read as one item: name, the plugin's own value and unit, then how it changes. For example
  "Threshold: -12.0 dB, continuous, 40 percent", "Ratio: -6.0 dB, step 5 of 10", "Bypass: On, switch, on".
- The kind is the plugin's own description of the parameter now (VST2 `effGetParameterProperties`, opcode 56), which the
  host asks for and writes into `vst-info-<slot>.txt` after the four fields the app has always read. A plugin that does
  not describe its parameters reads as continuous, which is what it was before.

## Keys in the list

- Up / Down: previous / next parameter, read by the screen reader as it moves.
- Left / Right: change the value where it is. A switch flips; a parameter with steps moves one step of its own grid; a
  continuous one moves a hundredth.
- Shift+Left / Shift+Right, PageUp / PageDown: the same, ten times as far.
- Ctrl+Home / Ctrl+End: lowest / highest value. Plain Home and End keep their usual meaning (first and last parameter).
- Enter: the value box, number selected, for typing an exact value.
- Every change is saved at once, and never leaves 0..1 or the parameter's own step grid, so the plugin always sees a
  value it can display.

## What is said

- At once, on each change: name, the value in percent or the step number, and the kind ("Threshold: 41 percent,
  continuous", "Ratio: 33.3 percent, step 4 of 10", "Bypass: 100 percent, switch, on").
- About half a second later, once the host reports it: the plugin's own value text ("Threshold: -12.0 dB"). This second
  line is behind one flag in `src/VstForm.cs` (`const bool SayPluginValue = true;`), so it can be turned off with a
  one-line change if it is noisy.

## Access keys

- The parameter list is Alt+R, not Alt+P: Alt+P is the compressor in the main window, and Alt+R has been free since
  1.6.x. Every access key in the VST window is now its own (U chain on/off, C choose, T take out, M move up, W move
  down, G try again, R parameters, V value, S save preset, L load preset, D done, 1-4 slot), which a test checks.

## Focus and repeats

- The focused parameter is remembered per slot and restored when the window opens and when the slot changes.
- The sentence about the plugin's own window is a plain label: it is not a tab stop, it is never spoken by an
  announcement, and it appears once per time the window is opened.

## Measured

- App test suite: 671 checks, all pass, including the new ones: the three kinds are told apart (and an older host's line
  still reads as continuous), the step maths for a switch, a 10-step parameter and a continuous one, the spoken text for
  each kind, the keys the list handles, the focus memory, and no two controls in the window sharing an access key.
- The host now calls `effGetParameterProperties` per parameter; `apo/build-apo.sh` builds it.

## Not changed

- The chain, the slots, the crackle fix from 1.7.3.36, the volume keys and the audio path are untouched.

## Rollback

- Storage is unchanged: `VstParams<n>` per slot, with slot 1 also written under the old unsuffixed names, so 1.7.3.36,
  1.7.3.35 and 1.7.3.34 all read their settings back.
