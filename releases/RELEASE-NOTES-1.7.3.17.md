# SoundSetup 1.7.3.17

## The false "in use" stop, fixed at the root

A clean install of 1.7.3.15/1.7.3.16 stopped with all ten files listed as in use. The check ran before the install
folder existed, so every `FileOpen` failed, and every failure was recorded as a lock.

- `!macro CheckOneWritable` now does nothing at all for a file that does not exist (`${If} ${FileExists}`), so a
  missing folder, an empty folder, a first install and a file that was never there are all silent.
- A failure on an existing file is classified with `kernel32::GetLastError` through the System plugin. Only error 32
  (`ERROR_SHARING_VIOLATION`) and 33 (`ERROR_LOCK_VIOLATION`) are treated as "in use" and go into the stop list.
- Any other failure goes into a second list and is reported as an information box and a log line ("Setup could not
  check whether these files are free to replace ... Setup will replace them anyway"). It never stops the install.
- `SecMain` still creates the install folder before the check, so a stale `InstallLocation` also has somewhere to go.

## No more NSIS Abort/Retry/Ignore box

`!macro CopyOrNote NAME` wraps every plain copy (`nvdaControllerClient.dll`, its license, `README.txt`,
`LICENSES.txt`, `NOTICE.txt`, `COPYING.txt`, `diagnose.bat`, `diagnose.ps1`) with `SetOverwrite try` and a per-file
error check that records the name in `$R6`. `ReplaceInUse` does the same for the filter and VST files. At the end of
the section, one message names whatever could not be written and says what to do (wait and run Setup again, or add the
folder to antivirus exclusions). No copy can now produce NSIS's own box.

## Tests

New 1.7.3.17 tests cover the three cases asked for, as far as they can be checked off Windows: a first install with no
folder and no files (nothing is probed, the folder is created first), a folder that exists but is empty (no file is
listed), and one genuinely locked file among free ones (only errors 32 and 33 reach the stop list; everything else
reaches the note and the install continues). They also check that every plain copy records its own failure, and that
the final message names the files it could not write.
