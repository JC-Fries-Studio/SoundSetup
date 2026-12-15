# SoundSetup 1.7.3.11

Setup can no longer be stopped by a running copy of the app.

## The defect

During an update he got NSIS's own dialog: "Error opening file for writing: C:\Program Files\MicTune\nvdaControllerClient.dll", with Abort / Retry / Ignore. The old copy of the app was still running and held the DLL.

The installer had a close step, but it only ran `taskkill /IM ${EXE} /F` on the *new* exe name. Two things were wrong with that:

1. **It never touched the old name.** An update from 1.7.3.8 runs with `MicTune.exe` still running, and the close step only knew `SoundSetup.exe`.
2. **It only forced.** A forced kill is fine, but there was no polite attempt first, no wait, no check that the files were actually free, and nothing to stop NSIS showing its raw Abort/Retry/Ignore box when a file was still locked.

## What it does now

`CloseSoundSetup` runs before any file is written, and:

- asks `SoundSetup.exe` and `MicTune.exe` to close (`taskkill` without `/F`, so a copy closes the way its own Exit does; SoundSetup saves every setting as it changes, so nothing is lost);
- waits 1.5 s;
- forces whichever is still there (`/F`);
- also ends `MicTuneVstHost.exe` (it can be running under the audio service and holds its own exe) and `MonoMic.exe` (it held the Ctrl+Alt+M hotkey);
- records in the install log whether it closed anything.

`CheckFilesWritable` then tries to open every file Setup is about to replace for writing: `SoundSetup.exe`, `MicTune.exe`, `nvdaControllerClient.dll`, `MicTuneAPO.dll`, `MicTuneVstHost.exe`, `MicTuneTestVst.dll`, `Uninstall SoundSetup.exe`, `README.txt`, `LICENSES.txt`, `NOTICE.txt`, `COPYING.txt`, `diagnose.bat`, `diagnose.ps1`. If any of them is still in use, Setup names them and says what to close ("Close SoundSetup from the notification area (right-click its icon, then Exit) ... Nothing has been changed yet") and stops before touching anything.

The program file copy is also `SetOverwrite try` with a plain sentence and an Abort, so even a race (he restarts the app during Setup) cannot produce the raw NSIS box.

## Running state

- An update started from SoundSetup itself passes `/RELAUNCH`, and Setup already starts the app again through Explorer, so it comes back in the notification area or with its window as it was.
- When Setup closed a copy and there is no relaunch, the last page says so and "Open SoundSetup now" (ticked by default) starts it again.
- The uninstaller closes both names and the VST host too.

## Tests

The installer script is checked by the test suite: the polite-then-forced sequence for both exe names, the 1.5 s wait, the VST host and Mono Mic, that the close and the writability check both run before the first `File`, that every replaced file is probed with `FileOpen` and a locked one aborts with the plain message, that the exe copy itself fails with a sentence, that the last page mentions the closed copy and the log records it, and that the uninstaller closes both names.
