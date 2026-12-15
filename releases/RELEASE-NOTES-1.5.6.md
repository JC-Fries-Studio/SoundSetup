# MicTune 1.5.6 (EXPERIMENTAL, not tested on real Windows by the builder)

## What the 1.5.5 report showed (his diagnose file)
- The filter ran inside the Windows audio process: Initialize ok, LockForProcess ok (1 channel, 48 kHz, float), 525 blocks counted, no crash lines, no fallbacks.
- The filter really changed the sound: loudest input 0.049, loudest output 0.023 (about half, about -6.6 dB). So the plumbing works and the processing runs.
- His settings were in the registry and correct (equalizer on, compressor on, voice clean-up off, S-boost off, safe mode off).
- But he heard no difference. The 1.5.5 filter read its settings ONCE, when the app opened the microphone. Moving a slider after that did nothing until the app closed and reopened the mic.

## What 1.5.6 changes
1. Live reload of settings. A helper thread (never the sound thread) re-reads the settings twice a second while the mic is open. When something changes, the sound thread picks it up on its next block. Moving a slider should now be audible within about a second, without closing the app. The log line is "settings changed, live reload".
2. Live counters while the mic is open. Blocks, peaks and fallbacks are now written every 2 seconds, not only when the stream stops. diagnose.bat shows them without closing the mic app first.
3. A Demo switch to prove the app hears the filter. In an Administrator Command Prompt:
   reg add "HKLM\SOFTWARE\JCFriesStudio\MicTune\OwnApo" /v Demo /t REG_DWORD /d 1 /f
   With 1 the mic is 20 dB quieter (about one tenth as loud), with 2 it is silent. Back to normal:
   reg add "HKLM\SOFTWARE\JCFriesStudio\MicTune\OwnApo" /v Demo /t REG_DWORD /d 0 /f
   The change is audible within about a second while the mic is open. If Demo = 1 is clearly quieter and the normal sound comes back with 0, his app really hears the filter, and any remaining "no effect" is about which effects are on and how strong they are, not about plumbing.
   (Setup does not create this value; 0 or missing is off. Safe mode and passthrough ignore it.)

## If he still hears nothing with Demo = 1
Then his listening or recording app does not go through the filter. The usual reasons: the app uses the microphone in exclusive or raw mode, or it listens to a different device (for example one of the virtual cable endpoints, not the real "Microphone / USB Audio Device"). The diagnose file lists the endpoints; check which one his app uses.

## To test
Setup 1.5.6 (the DLL is replaced after a restart), restart, Alt+J, restart, open the mic app, speak while moving the Bass slider, then try Demo = 1 and back to 0 with the reg commands above, run diagnose.bat (the mic app can stay open now), send the file. If the mic is silent or the audio lags, Alt+Y first, then run diagnose.bat.
NOT tested on Windows: all of it, including the live reload thread, the Demo switch, and the every-2-seconds counters. Linux checks look at the source text (live reload present, no file or registry I/O on the sound path); the DLL builds.
