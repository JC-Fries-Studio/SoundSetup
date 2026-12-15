# SoundSetup 1.7.3.36

The VST chain no longer crackles. This build is that fix only: the chain, the slots and the parameters work exactly as in
1.7.3.35, and nothing else changed.

## What was wrong

Three separate faults, all in the chain's sound path, all able to break up the audio:

1. **A timeout that waits for a timer tick.** Each plugin was given one millisecond of a ten millisecond block, and when
   that ran out the sound thread waited with a timeout. On Windows an expiring timeout waits for the next system timer
   tick, up to 15.6 ms at the default resolution, so one slow answer held the audio thread past its own block and the
   stream underran. With a single plugin that was a rare glitch; with a chain there are up to four such waits per block.
   The answer is now polled with a zero timeout inside the same one millisecond, measured by the performance counter, so
   the sound thread cannot be held longer than the budget.
2. **The budget was per plugin, not per block.** The whole chain now shares the one millisecond, in equal parts between
   the running slots, so a slow plugin spends its own share and no more.
3. **The chain order was rewritten under the sound thread.** The worker thread re-read `VstChain` from the registry every
   step (about four times a second) and wrote into the same array the sound thread walked, so a block could run in a
   half-updated order or through a slot twice: a click every step. The order is now published as one 32-bit word (one
   byte per place) that the sound thread reads with a single atomic load.

A fourth fault, not audible but wrong: the filter looked for the plugin file by its bare name, which the audio service
resolves in its own folder rather than `C:\ProgramData\MicTune\plugins`. The lookup failed, so `PluginIs32` always
answered "64-bit" and a 32-bit plugin was handed to the 64-bit host, which cannot load it. It now opens the file in the
plugin folder first.

## Measured

- App test suite: 659 checks, all pass, including three new ones for this fix: the order is one atomic word, the answer is
  polled with a zero timeout (and the old timeout wait is gone), and the plugin file is opened in the plugin folder.
- The retry ladder is unchanged and still checked: 32 late blocks in a row before a slot is given up, six tries 3 s apart,
  then one every 30 s, no permanent give-up.
- Chain timing, unchanged from 1.7.3.35: two plugins of 480 samples each delay the sound by 960 samples, 20.0 ms at
  48 kHz; a slot that misses a block leaves the previous slot's sound (0.250 measured, not silence).
- The filter builds at 455,680 bytes (was 453,120).

## Rollback

- Storage is unchanged from 1.7.3.35, so 1.7.3.35 and 1.7.3.34 both read their own settings back as before.

## Still open

- The parameter list is hard to use with a screen reader: reaching it, changing a value, and the plugin's own editor
  window. That is the next build, on its own.
