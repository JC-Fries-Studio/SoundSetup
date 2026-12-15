# SoundSetup 1.7.3.16

## A clean machine no longer stops with "a program is still using them"

`CheckFilesWritable` probes every file Setup is about to replace with `FileOpen ... a`, and recorded a failure as "in
use". On a machine that never had SoundSetup the install folder does not exist when the check runs, so `FileOpen`
failed for all ten files, Setup listed all ten and stopped. An update never showed it, because the folder was always
there.

- `!macro CheckOneWritable` now skips a file that does not exist: `${If} ${FileExists} "${WHAT}"` around the probe.
  A missing file cannot be held by anything.
- `SecMain` runs `CreateDirectory "$INSTDIR"` before `Call CheckFilesWritable`, so the folder exists on a first
  install, and a stale `InstallLocation` from an old uninstall key still has somewhere to install to.
- The probe no longer creates zero-byte files as a side effect, because it no longer opens files that are not there.

## Antivirus holding the program file

The program copy (`File "${SRCDIR}\${EXE}"`) now waits 1.5 s and tries once more before stopping, so a scanner that
holds a freshly written file for a moment does not end the install. The message that remains names both possible
holders (an open copy of SoundSetup, or antivirus scanning the file) and suggests adding the SoundSetup folder to the
antivirus exclusions.

## Tests

New 1.7.3.16 tests check that the probe is wrapped in a file-exists test, that the folder is created before the check
and before the copy, that the program copy retries once with a wait, and that the message names antivirus.
