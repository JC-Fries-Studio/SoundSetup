# SoundSetup 1.7.3.9 (formerly MicTune)

The rename, the migration, the faster hold-to-repeat, and everything in 1.7.3.8.

## What was renamed

- `AssemblyName`, `RootNamespace`, `AssemblyTitle`, `Product` and `Description`: SoundSetup. The program is
  `SoundSetup.exe`.
- The C# namespace: `namespace MicTune` is now `namespace SoundSetup` in every file.
- Every user-visible string: window titles, tray tooltip and menu, the About screen, the keyboard shortcuts window,
  the status lines, the Setup name and product name, the Start menu group, the desktop shortcut, the README, the
  NOTICE, the LICENCES, the licence text (COPYING.txt) and the diagnose scripts.
- The settings folder: `%APPDATA%\SoundSetup`. The startup Run value: `SoundSetup`. The logon task:
  `SoundSetup start at sign-in`.

## What was deliberately left alone, and why

- **`MicTuneAPO.dll`, its friendly name and its CLSID.** Windows audio holds this DLL registered as the microphone's
  audio processing object. Renaming the file would leave every existing install pointing at the old registered file
  while the new one sat unused beside it, and would need a re-registration of the effect during an upgrade that also
  has to survive the file being in use. So the filter keeps its name, and the notice explains it.
- **The registry key `SOFTWARE\JCFriesStudio\MicTune`** that holds the filter's state and the old Equalizer APO
  settings, and the Equalizer APO file names (`MicTune.txt`, `MicTuneDynamics.dll`, the `# MicTune ...` markers in
  Equalizer APO's config). Those are read by an installed filter and by existing Equalizer APO setups.
- **The uninstall entry `JCFriesStudio.MicTune` and the install folder.** Setup reads `InstallLocation` from it, so
  an update replaces the existing install in its existing folder instead of putting a second app beside it. A fresh
  install goes to `C:\Program Files\SoundSetup`.
- **The `MicTuneVstHost.exe` and `MicTuneTestVst.dll` file names**, which the filter and the VST window launch.
- **The single-instance mutex and the show-event names**, so an old and a new copy cannot both start during the
  upgrade.
- **The GitHub repository and its URLs**, which are renamed separately; the feedback endpoint and its app field.
- **The Setup asset name `MicTune-<version>-Setup.exe`**, because the installed 1.7.3.8 updater only looks for that
  name; the updater in this build accepts `MicTune-` and `SoundSetup-`, so a later release can switch.

## The migration

`Settings.Load` copies `%APPDATA%\MicTune\settings.json` to `%APPDATA%\SoundSetup\settings.json` once, before the
older Mono Mic fallback, and only when the new folder has no settings file yet. The old file is left in place.
`Settings.MovedFromMicTune` records it, and the first status line says "MicTune is now called SoundSetup. Your
settings came along." The installer also removes the old program, shortcuts, Run value and logon task, so the old
name leaves nothing running and nothing on the desktop.

## Faster hold-to-repeat

`VolumeRepeat.DelayMs` 400 → 250 and `IntervalMs` 60 → 40. A tap is still exactly one percent and the final level is
still spoken once on release. The tests that pin the numbers were updated with it.

## Tests

Rename and migration: the settings folder, the renamed-from folder and the Mono Mic folder names; a MicTune settings
file copied once and not a second time; a newer settings file in the new folder never overwritten by the old one;
`Startup.ValueName` and `Startup.OldValueName`; the About name and the assembly name; the installer keeping the
uninstall key, deleting the old exe, the old Run value and the old task, and clearing the old shortcut names; the
updater reading a release whose asset is named either way; and the internals that must not change (`MicTuneAPO.dll`,
the registry key, the Equalizer APO names).
