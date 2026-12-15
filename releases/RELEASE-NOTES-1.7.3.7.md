# MicTune 1.7.3.7

Two fixes for the volume keys, both found by testing 1.7.3.6 on Windows.

## Chrome and Brave are now found by the per-app volume keys

`Windows+F3` and `Windows+F2` move the volume of the app in front. On 1.7.3.6 they worked for most programs but
did nothing for Chrome and Brave: those keys said "not playing any audio" even with a video playing.

The cause is how a Chromium browser plays sound. The window belongs to one `chrome.exe`, and the audio session
belongs to a *different* `chrome.exe` helper process with its own process id. 1.7.3.6 looked the session up by
process id alone, so the browser never matched.

1.7.3.7 matches on the foreground app's **executable image name** as well as its process id:

- `Volume.Foreground()` now returns the pid, the image name (`chrome.exe`) and the display name (`Chrome`).
- `VolumeKeys.PickSession(processId, processName, sessions)` accepts a session when either the pid or the
  normalized image name matches. Normalizing lowercases the name and cuts it at the first dot, so `Chrome.EXE`,
  `chrome.exe` and `chrome` are the same app, while `chromedriver.exe` stays a different one.
- A running session still wins over a silent one from the same app, and a pid match is still preferred over a
  name match when both are silent.
- Session 0 (system sounds) has no image name and no window, so it is still never matched.
- When nothing matches, the line is still "<app> is not playing any audio".

## Hold a volume key to keep moving

A tap is still exactly one percent. Hold the key and, after 400 ms, the volume keeps stepping every 60 ms; the
final level is spoken once when the key is let go.

Approach: **MicTune drives the repeat itself, with a `System.Windows.Forms.Timer` plus a `GetAsyncKeyState` poll
of the key and its modifiers**, rather than relying on Windows hotkey auto-repeat. Reasons:

- The four keys are registered with `RegisterHotKey` and `MOD_NOREPEAT` on purpose, so Windows sends exactly one
  `WM_HOTKEY` per press. Turning that off would make the repeat rate depend on the user's key-repeat delay and
  rate settings, which some people turn off entirely and which MicTune cannot read or tune.
- With a timer we choose the rate (400 ms delay, 60 ms interval), we can guarantee a tap is one step, and the
  screen reader is not flooded: nothing is spoken during the repeat, only the final level at the end.
- A stuck key cannot run the volume away: the repeat stops after 5 seconds even if the key-up is never seen.

The schedule is plain maths in `src/VolumeRepeat.cs` (`DelayMs`, `IntervalMs`, `StepsAt`, `Repeats`) so it is
tested without Windows. The timer lives in `MainForm` (`StartRepeat`, `OnRepeatTick`, `VolumeRepeatKeyHeld`),
each tick steps through `AudioThread.Invoke`, and the end of a hold speaks "<app> <n> percent" through the same
screen-reader path as a single press.

## The shortcut recorder never saw a modifier

He opened Keyboard shortcuts, chose Change, held Ctrl and pressed a key, and heard "A combination needs Ctrl, Alt,
Shift or Windows" for every modifier he tried: Ctrl+Alt, Ctrl+Shift, Ctrl+Alt+Shift, Ctrl+Windows. The modifier was
never seen at all.

Two separate faults, both in the recording path:

1. **The modifiers came from one source only.** `HotkeysForm.ModifiersNow` read `Control.ModifierKeys`, which is
   `GetKeyState` on this thread's message queue. In that modal dialog it returned nothing, so every capture looked
   like a bare key press. The modifiers are now read three ways and combined, so one bad source cannot hide a held
   key: `GetAsyncKeyState` (the physical state, which a stale queue cannot fake), `GetKeyState` (the queue state),
   and the message itself (`WM_SYSKEYDOWN` means Alt is down by definition). `Hotkeys.ModsFrom` does the maths and is
   tested over all sixteen combinations.
2. **The capture went through `ProcessCmdKey`.** That override only receives keys the focused control does not treat
   as input, so the arrows, Home, End, Page Up, Page Down, Space and the printable keys never reached the recorder;
   the list moved its selection instead. The dialog is now an `IMessageFilter` (`PreFilterMessage`), installed while
   recording and removed when recording ends, closes or is cancelled. It sees `WM_KEYDOWN` and `WM_SYSKEYDOWN`
   before the list or any button, and swallows every key while recording, so nothing leaks into the list.

Two more things the same path needed:

- **Ctrl, Alt and Shift alone were not offered modifier sets.** Only Ctrl+Alt, Ctrl+Shift, Ctrl+Alt+Shift,
  Alt+Shift, Windows, Windows+Ctrl, Windows+Shift and Windows+Alt were. So even with the modifier read correctly,
  Ctrl+slash was refused as "not a combination MicTune offers". All three now stand on their own, which is what the
  rule says.
- **The punctuation keys were not offered at all.** `VK_OEM_1` to `VK_OEM_7` (; = , - . / ` [ \ ] ') are now in the
  key list, so Ctrl+slash is a combination MicTune can hold. They are named by what they type on a US keyboard; the
  combination records the key, so it works on other layouts too.

The refusals are now exact, through `Hotkeys.Check`:

- no modifier and not a function key: "A combination needs Ctrl, Alt, Shift or Windows, or a function key on its
  own, so <action> keeps its keys";
- a modifier held but the key or modifier set unusable: "<combination> is not a combination MicTune offers, so
  <action> keeps its keys" (or "That key is not a combination MicTune offers" when the key has no name).

A combination that has a modifier is never refused with the needs-a-modifier line. Every capture is also written to
`start.log` ("hotkey capture: key N, modifiers N (async ..., queue ...)"), so if a keyboard still behaves oddly the
log says exactly what the app saw.

## A function key may stand alone

The recording rule in the Keyboard shortcuts window was "a combination needs Ctrl, Alt, Shift or Windows". That was
too strict: a bare function key types nothing, cannot be stolen from normal typing, and is exactly the kind of key a
keyboard-only user may want for a global action.

1.7.3.7 changes the rule to: a combination needs a modifier, unless the key is a function key (F1 to F24), which may
stand alone. A bare letter, digit, space, Tab, Enter, arrow or punctuation key is still refused.

- `Hotkeys.IsFunctionKey(vk)` is `0x70` to `0x87` (F1 to F24); `Hotkeys.IsValid` accepts a bare key only when it is
  one of those, and still requires one of the offered modifier sets when a modifier is present.
- `Hotkeys.KeyChoices` now runs F1 to F24, so a captured F13 to F24 can actually be saved.
- `Hotkeys.Describe(0, vk)` says just the key name ("F9"), with no empty modifier in front, so the list row and the
  spoken line read "Louder: the app in front: F9" and "Louder: the app in front is now F9".
- The refusal line is now `Hotkeys.NeedsModifier`: "A combination needs Ctrl, Alt, Shift or Windows, or a function
  key on its own", and it still ends with the action keeping its keys.
- `HotkeysForm` refuses a bare key only when it is not a function key.

## No tray balloons

He minimised MicTune and Windows showed "New notification from MicTune ... Still running in the system tray", and he
does not want that. Every `NotifyIcon.ShowBalloonTip` call is gone:

- `HideToTray`: no balloon; it just hides.
- `SetEnabled`: no "Mono on" / "Mono off" balloon when the window is hidden.
- `StartUpdateChecks`: no balloon when the app came back from an update while hidden.
- The update check: an update found while the window is hidden is still held in `offeredRelease` and opens the next
  time the window does, but it no longer pops a notification up over whatever he is doing.

The tray icon stays, with its tooltip, its menu, and its double-click to open, so the app is reachable exactly as
before. No first-run hint was added.

## Docs

`docs/SHORTCUT-KEYS.txt` still described the old F4/F3 keys from 1.7.3.5. It now lists what the app actually
registers: `Win+F3` louder and `Win+F2` quieter for the app in front, `Ctrl+Win+F3` and `Ctrl+Win+F2` for the
main output, each with a note that holding keeps going.

## Version lines

`src/MicTune.csproj`, `build-release.sh`, `installer/MicTune.nsi`, `NOTICE.txt`, `publish/NOTICE.txt`,
`publish/LICENSES.txt`, `docs/SHORTCUT-KEYS.txt`, `publish/diagnose.ps1`, `publish/README.txt` and
`tests/Program.cs`: 1.7.3.7.

## Tests

- Session choice by image name where the pids differ (window pid 100, session pid 200, `chrome.exe`).
- Brave the same way, two sessions of one browser (running wins), a mixed list (the name match never crosses apps),
  case and `.exe` insensitivity, a shared prefix that is not the same app, system sounds never matched.
- The repeat schedule: `StepsAt(0) == 1`, `StepsAt(399) == 1`, `StepsAt(400) == 2`, `StepsAt(460) == 3`,
  `Repeats(399) == false`, and a long hold that keeps counting.
- Source checks: the image name is passed into `PickSession`, and the repeat uses `VolumeRepeat` values with a
  five-second cap.
- The cue path: `Notify.For(true)` uses the status box and its notification and does not speak; `Notify.For(false)`
  speaks and does not use the notification; never both; `WindowUsable` for all four combinations of visible and
  minimised; a source check that no `ShowBalloonTip` remains anywhere in `src`, and that the tray icon, its tooltip
  and its visibility are still there.
- The modifier reading: each of Ctrl, Alt, Shift and Windows alone, every pair, and all sixteen combinations of
  `ModsFrom`; each single modifier with the slash key, a function key and a letter; a punctuation key with two
  modifiers; a function key with and without modifiers; the modifier keys recognised and a letter, punctuation key
  and function key not; and the source checks that the capture reads the physical state, the queue state and the
  message, writes the log line, and uses `Hotkeys.ModsFrom`.
- The function-key rule both ways: `IsFunctionKey` at F1, F12 and F24 and just outside at F0, F25 and a letter;
  bare F1, F9 and F24 accepted; bare letter, digit, space, Tab, Enter, arrow and punctuation refused; a function
  key with a modifier still accepted; `Describe` for a bare key; a saved bare F9 read back as itself by
  `HotkeyActions.Current`, named properly in the list row and the spoken line, and seen by the clash check.
