# MicTune 1.4.0 - EXPERIMENTAL own microphone filter (no Equalizer APO)

**Read this first. The new part of this release is experimental.**
It was built on Linux. Nothing in it has been run on Windows. That includes the install, the DLL loading inside the Windows audio service, the rollback, and the sound quality. The rollback has been written and its text checked by tests, but it has NOT been proven to work. The first real test is on a real PC.

## What is new
- **Own mic filter** (`MicTuneAPO.dll`): MicTune's voice clean-up (high-pass, de-click, noise reduction, noise gate) can run inside Windows itself, directly on the microphone, like Equalizer APO. No virtual cable. No Equalizer APO needed.
- Press **Alt+J** (Install own mic filter) to put it on the selected microphone. Press **Alt+Y** to remove it.
- **Safe mode** is a checkbox. The install starts in safe mode: the filter is loaded but the sound is not changed. Untick it to turn the clean-up on.
- (See RELEASE-NOTES-1.4.1.md for the 1.4.1 fix.)
- Everything from 1.3.0 still works (Equalizer APO method, virtual cable method, voice clean-up presets).

## What the install does (so you can decide)
1. Needs administrator permission (one Windows prompt).
2. Refuses a microphone where Equalizer APO is attached. It never changes Equalizer APO.
3. Saves a backup of that microphone's settings (`recovery\backup-FxProperties.reg`) and writes `recovery\recovery.bat`.
4. Registers its own filter (its own ID, separate from Equalizer APO).
5. Sets the Windows value `DisableProtectedAudioDG` to 1 so Windows lets an unsigned filter load. This weakens a Windows protection for protected audio. The value it had before (including "did not exist") is saved and put back on removal.
6. Restarts the Windows audio service. Sound cuts out for a second.

## Removing it
- Alt+Y, or uninstall MicTune, or run `recovery\recovery.bat` as administrator. recovery.bat works without MicTune. It checks each step and prints FAILED if one fails. It clears the install marker only when everything worked. If it says FAILED, do not reinstall; restart the computer and tell the developer what it printed.
- EXPERIMENTAL: this rollback is untested on Windows.

## What was tested here (Linux)
- The C# test suite: ALL PASSED, including checks that Equalizer APO's IDs are recognised, that our ID is different, and the text of recovery.bat (restores the earlier value or deletes it when it was absent, checks the backup exists first, fails visibly, clears the marker only after success).
- The C version of the voice clean-up gives the same samples as the C# one on a test signal.
- MicTuneAPO.dll compiles and links with Zig for 64-bit Windows against Microsoft's headers. Its exports and imports were read from the file.

## NOT tested (experimental)
- Installing on a real microphone, the registry steps, `reg export` and `reg import`, the audio service restart.
- The DLL loading inside Windows audio (audiodg), format handling with real microphones, any crash or glitch.
- Rollback and recovery.bat on Windows.
- Sound quality of the clean-up on a real voice. Presets are starting points chosen by calculation, not by ear.
- Screens and keys with a screen reader.
- Windows older than 10. Not supported.

## Suggested first test
Make a Windows restore point. Install, leave safe mode on, check the microphone still works. Untick safe mode, record a short clip. Then press Alt+Y and check the microphone is back as before.

## License
MicTune is now GNU GPL v2 or later (see LICENSE, COPYING.txt, NOTICE.txt). Reason: the own mic filter follows the design of Equalizer APO (GPL v2 or later). Source is in the source zip and the GitHub repository. NAudio stays MIT.
