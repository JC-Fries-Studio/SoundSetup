# SoundSetup 1.7.3.59

The full review of 1.7.3.58 came back NO-GO. This build answers every finding in it, and adds his ask: the filter can be
replaced by restarting the audio service, without restarting Windows.

## The three that held the release

**1. Remove said "Removed" while the filter was still on the microphone.**
`ElevatedRemove` returned success on an empty install marker. It now asks Windows what is actually attached -
`OwnApo.AttachedEndpoints()` scans every capture endpoint for our CLSID in its FxProperties SFX slot, and
`RegistrationPresent()` looks for the COM registration - and removes what it finds. The marker is only a hint about which
backups to use. At the end it re-scans and answers with a code: 0 only when nothing is left, 2 when something is still
attached. `RemoveVerdict` holds that decision as plain arithmetic and is tested. The app prints "Removed" only on 0.

**2a. A half-finished install left no marker.**
`ElevatedInstall` now writes the marker BEFORE the attach loop, with the endpoints it is about to attach, and `UndoAttach`
puts back what it touched if the loop throws (each endpoint is restored from the backup taken moments earlier, or detached
if it had none), so a failed install leaves nothing behind.

**2b. The uninstaller deleted the marker after a failed removal.**
`DeleteRegKey HKLM\SOFTWARE\JCFriesStudio\MicTune` moved inside the success branch. The branch is now chosen by the
helper's exit code rather than by the marker, which is the very thing that can be missing: 0 removed, 2 still attached,
3 removed but the audio service is down, 4 removed but a microphone's original settings could not be restored. On 2 the
DLL, the key and the recovery folder are all kept.

**3. The audio service restart was not checked.**
`RestartAudio` now records whether the service was running, stops it only if it was, starts it, waits for Windows to
report RUNNING (`sc query audiosrv`), retries once, and returns the result. Install and Remove act on it: on failure the
sentence is "The Windows audio service did not start... Restart the computer." instead of "Installed".

## His ask: no reboot to replace the filter

Microsoft's audio architecture note is the basis: audiodg.exe is the process that loads APOs, and the Windows Audio
service manages it (learn.microsoft.com/windows-hardware/drivers/audio/windows-audio-architecture). With the service
stopped, audiodg is gone and the file is free.

The installer's new `ReplaceApoDll` macro, used for MicTuneAPO.dll only: if the file is not loaded it is replaced as
before; if it is loaded, the audio service is stopped, the file is polled for up to 8 seconds until it is free, the new
one is moved into place, and the service is started again and checked. If the file is still locked, or the service will
not start, it falls back to exactly what 1.7.3.58 did (stage `.new`, rename at the next start, say so). The VST host
executables keep the old path, because audiodg is not what holds them.

## The rest of the list

- 4 settings: `Save` returns a bool, and the first failure is said once in the status line and in start.log.
- 5 the loaded filter: `FilterHealth` compares the filter build Windows loaded with this program's version, and says either
  "the new filter is waiting for a restart" (a `.new` sits beside it) or "Windows is running filter build X, press Alt+J".
- 6 volume keys: `Normalize` strips only a trailing ".exe" (it cut at the first dot, so Microsoft.Photos matched
  Microsoft.Teams), and the checks cover that pair.
- 7 `AudioThread.Invoke` has a 5 second bound and throws `AudioThreadTimeout`; the device list says "the audio engine is
  not answering" instead of hanging.
- 8 the window-raise event is created in `Program.Main` before the mutex check, so a second launch inside the startup
  window no longer exits in silence.
- Smaller ones: the volume hotkeys and the repeat timer are disposed on close; the feedback window keeps Send usable after
  a successful send; the stale tray-balloon comment is corrected.

## Verified here, and not

Verified by running it: the app suite, 835 PASS lines, ALL PASSED, including new checks for `RemoveVerdict` (0 only when
nothing is attached; 2 with the microphone count or the registration named) and for the installer's new macro (the filter
path stops and starts the service and falls back to the next-start rename; the VST files keep their path). The installer
compiles: `makensis` builds the whole script with the new macro, warnings unchanged. The negative control for the verdict
was run before the fix existed: an empty marker used to return success for a filter that was attached.

NOT verified here, because it needs Windows: that stopping audiosrv really frees the DLL on his machine, that the new
filter is the one loaded afterwards, that `PendingFileRenameOperations` is left clean, and that the uninstaller's new
branches behave. The health log line from finding 5 is the check that answers the second one, and diagnose's FilterVersion
answers it directly.

Still open from the review, and not in this build: the beep and playback waits are still unbounded; `MicAnalyzer` still
runs on the window thread after a Test; `EnhanceForm` still saves on every arrow press; `GetLatency` still reads the voice
state without an atomic publish; `MicTuneAPO.cpp`'s `guard` still does not gate the DSP call (I would rather change it
with the shell null test in hand than in a batch this size); the Read Me does not yet say the portable zip carries
MicTuneTestVst.dll.
