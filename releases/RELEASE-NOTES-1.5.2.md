# MicTune 1.5.2 (EXPERIMENTAL, not tested on real Windows by the builder)

Aim: find out why the mic has no sound after Alt+J. Nothing here is a confirmed fix.

## New: diagnose.bat (read only)
Double-click diagnose.bat, or select it and press Enter, in the MicTune folder (for example C:\Program Files\MicTune). Keep diagnose.ps1 next to it. It changes nothing. It saves MicTune-diagnose.txt on your Desktop and its last line says where the file is. Send me that file.
It reports: Windows version and Memory integrity; whether the MicTune install marker exists and which microphone endpoint it used; every microphone on the PC, with the one that has the MicTune filter marked (compare with the microphone you speak into); the filter's FxProperties; the COM registration and the DLL path (does the file exist, is it inside Program Files, who may read it, is it signed); DisableProtectedAudioDG; the Live values; the filter's own log; the audio service state; recent Windows audio events and audiodg crashes. If the events part says it needs administrator, right-click diagnose.bat, choose Run as administrator, and run it again.
Not tested on Windows: the PowerShell script was only checked for matching brackets, ASCII text and that it contains no write commands. A line that fails should print "(could not read ...)" and the rest still runs.

## New: the filter writes a log file
When Windows loads MicTuneAPO.dll, it appends lines to C:\ProgramData\MicTune\apo-load.log: DLL loaded, class object asked for, Initialize, LockForProcess (format, channels, frames), and the first sound block (flags, whether input and output are the same buffer, safe mode), with the process name. Install creates that folder with write access for everyone so the audio service can write to it. Log size is capped at about 200 KB. How to read it: no file = Windows never loaded the DLL (or could not write the log); "DLL loaded" but no Initialize = Windows loaded it and did not use it; Lock line with float ok = 0 = unexpected format; blocks seen = the filter ran.
Not tested on Windows. The log folder is only made by Install (Alt+J), so it also appears after Install only.

## Same as 1.5.1
Unlimited instances, silent fallback, Stages bisect switch, Live registry values, recovery.bat with SYSTEM fallback. See RELEASE-NOTES-1.5.1.md.
Do not reinstall over a filter that is installed: press Alt+Y first (or run recovery.bat).
