# MicTune 1.6.2 (EXPERIMENTAL, not tested on real Windows by the builder)

## What changed
1. MicTune no longer starts with Windows. The equalizer, compressor, S-boost, voice clean-up and mono of the own microphone filter run inside Windows' audio service, so they keep working without the MicTune window open. Removed: the "Start with Windows" checkbox (Alt+W is free), all writing of the startup (Run) entry, the Windows startup-switch handling added in 1.6.0, and Setup's "Start MicTune with Windows" page.
2. Old entries are cleaned up. Setup (install and update) and the uninstaller delete the MicTune and Mono Mic startup entries and Windows' own startup-switch value for them, for the account running Setup and for every other loaded Windows account. MicTune also deletes them for the current account every time it starts. An account that is not loaded during Setup is only cleaned the next time MicTune runs under it.
3. Saved microphone not connected yet (any start of the app): if your saved microphone (for example the USB one) is not in the list when MicTune starts, MicTune no longer writes settings into another microphone's profile or makes that one active. It says so, looks again every 10 seconds for 2 minutes, and syncs when your microphone appears. If it never appears, it changes nothing.
4. Includes 1.6.1 (Ctrl+Alt+M only while a MicTune window is focused), 1.6.0 (self-contained .NET, no runtime install, about 50 MB Setup) and 1.5.9. The filter DLL (MicTuneAPO.dll) is the same proven 1.5.8 file, byte for byte. No VST in this version.

## Notes
- The tray icon and the hidden state stay. Closing the window still hides MicTune in the notification area.
- If you want it open after a restart, start it yourself (Start menu or the desktop shortcut). Nothing breaks if it is closed.
- Mono with the own filter is applied inside Windows, but changing settings or switching microphones needs the MicTune window.

## NOT tested on Windows
Everything. Not run on Windows: Setup removing the startup entries (including the loop over other loaded accounts), the uninstaller, the app removing the entries at start, the saved-microphone wait at start, and that the filters really keep working after a restart with MicTune closed (this is how the 1.5.x filter is built, but I have not seen it on a restarted machine). The 1.6.1, 1.6.0, 1.5.9 and 1.5.8 untested items still apply.

## Filter gone after a restart (code-reading audit, EXPERIMENTAL, untested on Windows)

The user reported that the filter is sometimes gone after a restart.
- Saved-mic fix: explains "another mic is active after restart" (the saved mic was not listed yet). It does not explain the filter leaving the registry.
- MicTune itself removes the filter only on Remove (Alt+Y), uninstall or recovery. Nothing in the app removes it on exit, mic switch or start.
- Other causes MicTune cannot prevent: the sound driver or Windows rewriting the microphone's FxProperties (driver update), a USB microphone in a different port (new endpoint ID), or Audio enhancements switched off in Windows.
- New in 1.6.2: at start MicTune checks every installed microphone and says in the status line if the filter is no longer attached or enhancements are off, and Alt+J / Alt+S attach it again (also when only enhancements were off). It writes C:\ProgramData\MicTune\app-health.log with the time on every start.
- diagnose.ps1 has a new section: per microphone attached yes/no, disable-enhancements flag, device state, boot time, audiodg start, MicTuneAPO.dll loaded or not, app-health.log, sound driver versions and audio driver installs.
- Delay vs loss: Windows loads the filter when an app opens the microphone, not at boot. No delay in the registry attachment is expected. Untested on Windows.
