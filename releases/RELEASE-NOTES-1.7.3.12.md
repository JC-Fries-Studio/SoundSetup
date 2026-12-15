# SoundSetup 1.7.3.12

One place to set a key, and a way to reach it from the main window.

## The mute hotkey had two homes

Since 1.7.3.6 the mute key could be set in the main window ("Mute hotkey, modifier keys" and "Mute hotkey, key" lists)
and in the Keyboard shortcuts window. Two controls, one setting: change it in one place and the other still shows the
old value until the window is reopened, and a screen reader user has to learn both.

The two lists are gone, along with `cmbMuteMods`, `cmbMuteKey` and `MuteHotkeyChanged`. The Keyboard shortcuts window
(Alt+0) is the only place a key is set, and it already lists the mute action first, so nothing moved out of reach.

Nothing to redo: the key lives in `MuteHotkeyMods` / `MuteHotkeyKey` exactly as before, `HotkeyActions.Current` reads it
from there, and `StartMuteHotkey` registers it at every start. A key he set yesterday is the key he has now.

## The Keyboard shortcuts window is reachable from the main window

It was only on Alt+0 and in the notification area menu. There is now a button next to Hide to tray, Exit and About:

- text "Keyboard shortcuts (Alt+0)", so the key is in the button's name, the way the other buttons show theirs;
- `AccessibleName` "Keyboard shortcuts" and an `AccessibleDescription` that says what it opens, matching the other
  buttons;
- no letter mnemonic: Alt+0 already opens it and every letter is taken by another control, so a letter would only add a
  second, ambiguous way to press it.

## Tests

The main window source has no `cmbMuteMods`, `cmbMuteKey` or `MuteHotkeyChanged`; the button exists with its text,
accessible name, description and `OpenHotkeys` handler, and sits between Hide to tray, Exit and About; the mute action is
still in the Keyboard shortcuts list; a fresh `Settings` still yields Ctrl+Alt+F10 for it, so the saved value is read
from where it always was; and the Read me and the shortcut keys list drop the old mute lists and say the Keyboard
shortcuts window is the only place a key is set.
