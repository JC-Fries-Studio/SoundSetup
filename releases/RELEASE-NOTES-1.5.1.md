# MicTune 1.5.1 (EXPERIMENTAL, not tested on real Windows by the builder)

Only recovery changes. On 1.5.0 the administrator recovery.bat said "Access is denied" on the filter settings key and "Error accessing the registry" on the restore, even after taking ownership.

- recovery.bat now prints the exact microphone key and filter key it works on, and the owner and permissions of the microphone key before and after.
- own-key.ps1 prints what each ownership step returned: whether the two privileges were enabled, take ownership, give Administrators full control, for the key, FxProperties and its subkeys, with the Windows error text.
- If the restore still fails as administrator, recovery.bat creates a one-time scheduled task that runs the same restore as the SYSTEM account, waits up to 60 seconds, prints its log (recovery\system-fix.log), then deletes the task. The install marker is cleared only when a step really worked.

NOT tested on real Windows: all of it. SYSTEM is not TrustedInstaller, so it may still be refused. Guess: if it is, the output above will show the failing step. Linux tests check the script text and the step order only.

If you do not need to recover, do nothing: with audio enhancements off for the microphone (Win+R, mmsys.cpl) the filter is not used.

## Silent microphone after Alt+J (real-Windows report on 1.5.0)
- Likely cause (a GUESS, not confirmed): the filter was registered with "MaxInstances = 1". Windows can make more than one instance of a stream filter for a microphone, and Equalizer APO's registration allows unlimited. Now unlimited, in the registry and in the DLL.
- The filter also copies the sound across if Windows ever gives separate input and output buffers, so a pass-through cannot become silence.

## Silent-microphone safety and diagnostics (1.5.1)
- The filter keeps a copy of each block it processes. If its result is silent or not a number while the input was not, it hands back the input unchanged and counts it.
- Bisect switch (keyboard only, then restart the Windows audio service or the computer): Win+R, cmd, Enter, then
  reg add "HKLM\SOFTWARE\JCFriesStudio\MicTune\OwnApo" /v Stages /t REG_DWORD /d 0 /f
  Stages is a number: 1 = mono, 2 = voice clean-up, 4 = equalizer, S-boost and compressor. 7 = all (default), 0 = the filter only passes the sound through. Try 0 first, then 2, then 1, then 4.
- The filter writes what it did inside Windows audio to the same registry key (values starting with Live): whether it was loaded, initialised, locked (channels, float format), how many blocks it saw and how loud. To read it: reg query "HKLM\SOFTWARE\JCFriesStudio\MicTune\OwnApo". If no Live values appear after Alt+J and a restart, Windows never loaded the DLL (that points at loading or signing, not at the sound code).
- Guess about the cause so far: the 1.5.0 registration allowed only one instance (fixed). Another candidate: Windows did not load the unsigned DLL and the capture stream fails when a stream filter fails to load. The Live values will tell.
