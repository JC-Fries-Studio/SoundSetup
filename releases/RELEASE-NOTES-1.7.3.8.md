# MicTune 1.7.3.8

Two installer fixes, both found by testing 1.7.3.7 on Windows. Everything in 1.7.3.7 is in this build.

## Setup remembers the desktop shortcut

`Desktop shortcut` is an optional NSIS section (`Section /o`), so it started unselected on every run and his choice was
never read back. Worse, a quiet install (`/S`, which is exactly how the app's own Update now runs Setup) skips the
components page, so the section stayed unselected and `.onInstSuccess` deleted the shortcut the update was supposed to
keep. That is why he had to tick the box again every time, and why the shortcut kept disappearing after an update.

Now `.onInit` sets the section's flag from what is actually on the desktop: ticked when `$DESKTOP\MicTune.lnk` exists
in either desktop folder, unticked when it does not. `.onInit` runs for silent installs too, so an update keeps the
shortcut he had.

A section label cannot be used in `.onInit` because the sections are declared further down the script, so the section
numbers are two `!define`s (`SEC_MAIN 0`, `SEC_DESKTOP 1`) and the tests read the script and check those numbers
against the order of the `Section` lines.

## Exactly one desktop shortcut and one Start menu group

The installer only ever wrote one path per place, so the second icon came from the *other* place: the desktop and the
Start menu each exist twice, once for all users (`C:\Users\Public\Desktop`, `C:\ProgramData\...\Start Menu`) and once
for the signed-in user (`C:\Users\<name>\Desktop`, and with a OneDrive-redirected Desktop that is a different folder
again). Windows shows both on the desktop. Setup wrote the all-users copy every time and nothing ever cleared the
other one, so any copy left there by an earlier version survived every update and looked like a second MicTune icon.

Two macros now do the clearing, and both are used by the install and the uninstall:

- `ClearDesktopShortcut`: deletes `$DESKTOP\MicTune.lnk` under `SetShellVarContext current` and again under
  `SetShellVarContext all`.
- `ClearStartMenu`: deletes a loose `$SMPROGRAMS\MicTune.lnk` and the `$SMPROGRAMS\MicTune` group's three shortcuts
  and the folder itself, in both contexts.

`SecDesktop` clears both desktops and then writes its one shortcut; `SecMain` clears both Start menus before creating
the group; `.onInstSuccess` clears both when the box was unticked; the uninstaller clears both.

## Tests

The tests read `installer/MicTune.nsi` and check: the `.onInit` pre-tick from an existing shortcut in either folder
(two `SectionSetFlags`, both contexts); the `SEC_*` numbers against the declaration order; exactly one
`CreateShortcut "$DESKTOP\MicTune.lnk"` and exactly three Start menu shortcuts; the clear macro before the write in
both sections; both contexts cleared in each macro; the unticked path clearing both; and the uninstaller using both
macros.
