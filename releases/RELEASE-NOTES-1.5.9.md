# MicTune 1.5.9 (EXPERIMENTAL, not tested on real Windows by the builder)

## Why 1.5.9
In 1.5.8, changing the equalizer, compressor, S-boost or voice clean-up did not take effect until the microphone app was restarted. Mono worked live.

## Cause (found in the source, and consistent with his MicTune-diagnose.txt, which shows per-microphone profiles for both microphones)
In 1.5.8 the filter reads the selected microphone's own profile key (OwnApo\Devices\<guid>) whenever that key exists. Mono wrote to that profile key, so it was live. The equalizer/compressor/S-boost screen and the voice clean-up screen wrote ONLY to the global key, which the filter ignores once a profile exists. Restarting the app ran the start-up path, which writes the profile too, so the change finally landed.

## Fix
The equalizer/compressor/S-boost and voice clean-up changes now write to the selected microphone's profile as well as the global key, the same way mono does. Only MicTune.exe changed. The filter DLL (MicTuneAPO.dll) is the same as 1.5.8.

## New: install on all microphones
A new button, "Install own mic filter on all microphones" (Alt+S), puts the filter on every microphone that is plugged in and enabled, in one run: one administrator prompt, one audio service restart. Each microphone gets its own byte-exact backup and is covered by Alt+Y and recovery.bat, same as Alt+J. A microphone that already has the filter is kept as is. A microphone with Equalizer APO on it is skipped and named in the status line. Microphones that are unplugged or disabled are not listed by Windows as active, so they are skipped; plug them in and press the button again. It uses the same install code as Alt+J with several microphones named, so nothing new happens to the registry, but this multi-microphone install has never been run on Windows.

## Update from 1.5.8
Run Setup 1.5.9 over 1.5.8. The filter DLL is unchanged, so Alt+Y and reinstalling the filter should not be needed. If Windows says a file is in use, restart the computer. If the filter is no longer installed afterwards, press Alt+J on each microphone again.

## To test
Open a microphone app and keep it open. In MicTune change an equalizer preset, then a compressor preset, S-boost and voice clean-up. Each should be heard within about a second without restarting the app. Switch to the other microphone and check it keeps its own settings. Run diagnose.bat and send the file if anything fails.

## NOT tested on Windows
Everything. The new Install on all microphones button has never been shown on a real screen or run with several real microphones. This is a two-line change to which registry key the app writes; it is covered by Linux source checks and the app-side tests only. The 1.5.8 untested items (endpoint-id read, active switch, multi-microphone install/remove/recovery) still apply. Rollback (Alt+Y / recovery.bat) is not verified from Linux.
