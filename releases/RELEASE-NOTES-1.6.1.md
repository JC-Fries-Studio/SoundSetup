# MicTune 1.6.1 (EXPERIMENTAL, not tested on real Windows by the builder)

## What changed
Ctrl+Alt+M is no longer a system-wide hotkey. It now works only while a MicTune window has the keyboard focus. When MicTune is hidden in the notification area, Ctrl+Alt+M does nothing, and other programs can use that shortcut again. MicTune no longer registers any global hotkey with Windows.

- Same behavior when it fires: mono toggles, high beep for on, low beep for off, status line updated.
- The Alt+K checkbox "Ctrl+Alt+M hotkey" is removed, because there is nothing global left to turn off. Alt+K is free. Your old setting in settings.json is ignored.
- From the tray (hidden), toggle mono with the notification area menu (Windows+B, find MicTune, Applications key) or open the window first.
- The window text now says "Turn on mono (Ctrl+Alt+M while this window is open)". README, SHORTCUT-KEYS and Setup text are updated.
- Everything else is 1.6.0: self-contained .NET, start-with-Windows fix, 1.5.9 features. The filter DLL (MicTuneAPO.dll) is the same proven 1.5.8 file, byte for byte.

## NOT tested on Windows
Everything. Specifically: that Ctrl+Alt+M is caught by the window's key handling (ProcessCmdKey) before the Alt+M mnemonic that moves to the Microphone box, whether a screen reader or keyboard layout that uses Ctrl+Alt as AltGr changes this, and that the removed hotkey code leaves no other effect. The 1.6.0 untested items (self-contained exe start, 50 MB Setup, antivirus/SmartScreen, startup switch handling) and the 1.5.8 and 1.5.9 ones still apply.
