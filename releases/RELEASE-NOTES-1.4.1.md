# MicTune 1.4.1 - fix for the own mic filter install (still EXPERIMENTAL)

**Still experimental.** The fixes below were made on Linux from the error you reported and from reading Equalizer APO's source. They have NOT been run on Windows. The install, the filter loading in Windows audio, the rollback and the sound quality are all untested. Rollback is not verified.

## What went wrong in 1.4.0
Alt+J said: "Could not save the backup of the microphone's settings, so nothing was changed."
Cause (found by reading the code, high confidence): MicTune looked for the microphone's registry key without the curly braces Windows uses (`Capture\{guid}`). That key does not exist, so `reg export` failed, and the install stopped before changing anything. The same mistake also made the "Equalizer APO is on this microphone" check always say no. Both are fixed. A test now checks the braces.

## Other problems found while checking (guesses about real Windows, fixed from Equalizer APO's source)
- The filter's Windows audio registration only had a name. It now also writes the properties Windows reads (flags, connections, interface), as Equalizer APO's registration does. Without these, Windows would very likely not use the filter even after a good install.
- Windows keeps the microphone keys under TrustedInstaller. If a write is refused, MicTune now takes ownership for Administrators and tries once more (same idea as Equalizer APO). Ownership is not given back on removal.
- A microphone with no FxProperties key has nothing to back up. MicTune now handles that: no backup file, and removal deletes the key. recovery.bat does the same.
- It now writes the processing-mode value Windows expects next to the filter, and removes the "disable enhancements" flag for that microphone (the backup is taken first).
- Every error now includes the real reason: reg.exe's exit code and text, or the Windows error.
- The filter DLL now reports the same interface as the registry.
- The status message now says to restart the computer after installing. This is a guess: Windows audio may need a restart to load an unsigned filter.

## Tested here (Linux)
C# test suite ALL PASSED (new checks: braces in the endpoint key, braces not doubled, recovery.bat without a backup). The DLL builds with Zig. The C voice code matches the C# code.

## NOT tested (experimental)
Installing on a real microphone, taking ownership of the key, `reg export` and `reg import`, the audio service restart, the filter loading in audiodg, rollback and recovery.bat running, sound quality, screen readers.

## If it still fails
Send the whole message shown after Alt+J (it now includes the reason). It is also safe to press Alt+Y or run recovery\recovery.bat as administrator afterwards, but those are untested too.

MicTune is GNU GPL v2 or later (see LICENSE, COPYING.txt, NOTICE.txt).
