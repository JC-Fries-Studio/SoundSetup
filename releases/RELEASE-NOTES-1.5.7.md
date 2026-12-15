# MicTune 1.5.7 (EXPERIMENTAL, not tested on real Windows by the builder)

## Why 1.5.7
His report on 1.5.6: compressor and equalizer now work, mono does not. He hears his mic only on the LEFT (one side of the mic is damaged), and he wants mono to put the working channel on both sides, like Equalizer APO's copy.

## What the code showed (no sound-path change was needed)
- The copy he wants already exists: mono mode "Left only" (weights left 1000, right 0) copies the left channel into both channels of the stream. His saved settings already had these weights; MonoOn was 0 in the 1.5.5 diagnose, and is on now.
- The mono mix runs only when the stream has 2 or more channels. That is correct: a 1-channel stream is mono already, there is no second channel to copy into. No filter can add one; Equalizer APO could not either.
- His 1.5.5 diagnose showed the MicTune filter on "Microphone / USB Audio Device" with a ONE-channel stream, so on that mic mono can never be audible. His old Equalizer APO was attached to other microphones (a "USB PnP Sound Device" and another "USB Audio Device", both unplugged at diagnose time).

## What 1.5.7 changes (diagnostics only, the sound path is untouched)
- New log lines at LockForProcess: "mono mix active; weights left x1000 / right x1000" when the stream has 2 or more channels, or "mono is on, but the stream has 1 channel: nothing to mix, it is mono already".
- New registry value LiveMono, written with the other live values: 0 = mono off (or passthrough), 1 = mono on but the stream has 1 channel, 2 = mono mix active.
- diagnose.bat prints a MONO line that says which of the three cases it found and what it means.

## What he should check (this is the real fix, not the code)
1. In MicTune, in the Microphone combo box, choose the damaged stereo mic (probably "USB PnP Sound Device"). If the filter is installed on another mic, press Alt+Y first, then choose this mic, then Alt+J. Restart the app that uses the mic.
2. Mono: ON, mode "Left only" (weights 1000/0). Both sides now carry the working left channel, at full level (no averaging, no level loss).
3. If the mic really is the "USB Audio Device" with a 1-channel stream: mono is already complete there. If he still hears one side only, the stereo split is in the app or in Windows playback, and the new MONO line in diagnose will say so.
4. Run diagnose.bat while the app that uses the mic is open, and send the file. The MONO line and LiveLockChannels will show exactly what the filter sees.

## To test
Setup 1.5.7 (the DLL is replaced after a restart), restart, Alt+J if needed, open the mic app, run diagnose.bat, send the file. If the mic is silent or the audio lags, Alt+Y first, then diagnose.bat.
NOT tested on Windows: all of it (the new log lines, LiveMono, the diagnose MONO line). The sound path is byte-identical to 1.5.6 apart from the added log calls at LockForProcess, which is not on the sound path. Linux checks look at the source text; the DLL builds.
