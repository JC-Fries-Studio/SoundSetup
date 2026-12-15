# MicTune 1.5.8 (EXPERIMENTAL, not tested on real Windows by the builder)

## Why 1.5.8
He switches between microphones (the USB mic and the Realtek array). Until now that meant Alt+Y, Alt+J and the audio service restarting twice, with the screen reader going quiet each time. 1.5.8 installs the filter on several microphones at once and switches LIVE: pick the microphone in MicTune's Microphone combo, and within a second that microphone is the one being processed. No restart, no audio drop, no admin prompt. Each microphone keeps its OWN settings (mono on/off and mode, equalizer, compressor, S-boost, voice clean-up), and they come back when it is chosen again.

## How it works
- Install: Alt+J adds the selected microphone to the filter's set (one audio service restart per added microphone, never again after that). Installed microphones keep their original byte-exact backup, one per microphone (recovery\backup-FxProperties-<guid>.reg). Remove (Alt+Y) still removes the filter from ALL microphones and restores each backup.
- Switch: choosing a microphone in the combo writes ActiveEndpoint in the registry (no admin needed). Every installed filter reads it twice a second. The chosen microphone's filter processes; every other installed microphone's filter passes its sound through untouched.
- Per-microphone settings: choosing a microphone loads its profile (HKLM\SOFTWARE\JCFriesStudio\MicTune\OwnApo\Devices\<guid>) into the app; changing a setting writes it to the active microphone's profile (and to the global key, as the fallback). A microphone without a profile yet keeps the current settings.
- The filter learns which microphone it runs on the way Equalizer APO does: the endpoint property store at Initialize (PKEY_AudioEndpoint_GUID). If that read fails for any reason, the filter ACTS AS ACTIVE with the global settings: a failed read can never silence a microphone.
- Safe mode stays global (one switch for everything), as before.

## Migration from 1.5.7 (simplest path)
1. In 1.5.7: press Alt+Y (remove the filter). His app-side settings are kept by the app itself and are written again on the next start.
2. Run Setup 1.5.8, restart the computer (the DLL file is replaced).
3. Start MicTune, choose the first microphone, Alt+J. Untick Safe mode when ready.
4. Choose the second microphone, Alt+J (one more audio service restart). Done: from now on, switching is just the Microphone combo.

## Also in 1.5.8
- The status lines that still said "heard after an app reopens the microphone or the audio service restarts" now say the change is heard within a second (true since 1.5.6's live reload): mono toggle, equalizer, voice clean-up, the Voice and Enhance windows, and safe mode.
- diagnose.bat prints the installed microphone set, the ACTIVE microphone, and the per-microphone profiles it finds, next to the MONO line from 1.5.7.

## To test
After migration: open an app on microphone A, speak, switch to microphone B in the combo (about a second), check A now passes through untouched and B is processed with B's own settings. Run diagnose.bat and send the file. If a microphone goes silent or lags: choose another microphone (the bad one passes through while inactive), or Alt+Y, then diagnose.bat.
NOT tested on Windows: all of it - the endpoint-id read, the active switch, the per-microphone profiles, the multi-microphone install/remove/recovery. Linux checks look at the source text and run the app-side tests; the DLL builds. Rollback (Alt+Y / recovery.bat) is not verified from Linux.
