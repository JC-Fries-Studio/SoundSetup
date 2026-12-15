# MicTune 1.7.3.6

Keyboard shortcuts release. The sound is the same as 1.7.3.5.

## The volume keys moved to F2 and F3

- `Windows+F3` louder and `Windows+F2` quieter for the app in front.
- `Ctrl+Windows+F3` louder and `Ctrl+Windows+F2` quieter for the main output.
- One percent each press, and every press is spoken: "Chrome 70 percent", "Main volume 40 percent".
- `Ctrl+Windows+F4` was already held by another program on his machine, so the old F4 key could never register. F2 and F3 are free by default.

## Every key can be changed: the Keyboard shortcuts window

- New window at Alt+0 in the main window, or "Keyboard shortcuts" in the tray menu.
- It lists the five actions MicTune owns: the microphone mute toggle and the four volume keys. Each row says the action and the keys it has now, for example "Louder: the app in front: Windows+F3", so a screen reader reads the whole picture on the way in.
- Enter or Change starts recording. The window says which action it is recording for, announces the captured combination ("Louder: the app in front is now Windows+F4"), and Escape cancels and says the action keeps its keys.
- Every refusal is spoken and nothing is saved: a combination another of our own actions already uses ("already used by Louder: the main output"), one Windows says another program holds ("is used by another program"), one with no modifier, and one MicTune does not offer.
- A refused change never disturbs the old key: it keeps working.
- The chosen keys are saved in the app's settings file and survive a restart. Anyone who never opens the window keeps the defaults.

## New files

- `src/HotkeyActions.cs`: the five actions, their names, their defaults, the clash check and every spoken line about them. Plain data, tested without Windows.
- `src/HotkeysForm.cs`: the Keyboard shortcuts window.

## Changed

- `src/VolumeHotkeys.cs`: one registration per action, each changeable on its own, each reporting its own Windows error.
- `src/Settings.cs`: the four volume combinations are saved beside the mute one, with the defaults filled in for anyone who never changes them.
- `src/Hotkeys.cs`: Windows alone is a modifier choice now, so Win+F3 can be saved.
- `src/MainForm.cs`: the volume keys register from the settings, the shortcut window saves through one path that checks clashes, and the mute key's own combo boxes use the same path.
- `docs/SHORTCUT-KEYS.txt`, `publish/README.txt`, the notice and licence version lines, the installer and `build-release.sh`: 1.7.3.6.

## Not tested

- Nothing here has been run on Windows. The window, the recording, the registration and the speech were built and unit-tested on Linux; the sound path is unchanged.
