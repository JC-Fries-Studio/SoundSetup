# MicTune 1.7.1.0 (EXPERIMENTAL, built on Linux, not run on Windows)

New: a microphone mute hotkey, spoken, with a silent start with Windows. The filter DLL has NO code change (proven 1.7.0.x filter, byte-identical). The mono toggle Ctrl+Alt+M is unchanged (works only while a MicTune window is focused).

## What is new
1. Mute hotkey Ctrl+Alt+F10 (system-wide, through Windows RegisterHotKey). It toggles Windows' own mute switch on the DEFAULT microphone, and reads the real state on every press. If the default communications microphone is a different device, it gets the same state.
2. The result is spoken, in this order: NVDA (nvdaControllerClient.dll, if NVDA is running), JAWS (COM object FreedomSci.JawsApi, if JAWS is running), a Windows (SAPI) voice, then a beep (high = on, low = muted). Only one of them speaks. Texts: "Mic muted", "Mic on".
3. Settings in the main window: hotkey modifier keys (Alt+R), hotkey key (Alt+1), Say the cue through the screen reader (Alt+2), Windows voice (Alt+3), Mute or unmute now (Alt+4). The tray menu has Mute microphone.
4. Start MicTune with Windows (Alt+W), on by default, hidden in the tray, silent: no sound, no balloon, no status. One Run entry for the current user: the full path in quotes with --tray --autostart. Windows' own startup switch for the entry is set to on at every start, and the entry is rewritten at every start, so a moved install folder repairs itself. The working folder is set to MicTune's folder. Setup and updates no longer delete the entry; only the old Mono Mic entry is removed at install, and the uninstaller removes MicTune's.
5. A quiet log line per start in %APPDATA%\MicTune\start.log (time, auto or manual start, hotkey registered or not). Never shown.
6. If another program owns the hotkey, MicTune retries after 5, 15, 30 and 60 seconds, then writes one line in the Status box. Changing the keys re-registers at once.

## Licensing
nvdaControllerClient.dll 2026.3.2 (64-bit) from NV Access, LGPL 2.1, shipped as a separate file with its license (NVDA-CONTROLLER-CLIENT-LICENSE.txt); noted in NOTICE.txt.

## NOT tested on Windows
Everything above: RegisterHotKey of Ctrl+Alt+F10 with a screen reader running, the NVDA, JAWS and SAPI speech calls, Windows mute on a real USB and Realtek microphone, the Run entry and Windows' startup switch at a real sign-in, and the new Settings controls with a screen reader. Please restart the PC once and try the hotkey.
