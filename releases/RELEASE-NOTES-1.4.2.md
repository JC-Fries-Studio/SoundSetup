# MicTune 1.4.2 (EXPERIMENTAL, not tested on real Windows by the builder)

Fixes after real-Windows testing of 1.4.1:

- recovery.bat now takes ownership of the microphone's registry key first (Windows resets it after the audio service restarts), then restores the backup. When something fails it prints reg.exe's own message instead of a generic line. It uses a helper file, own-key.ps1, in the same recovery folder.
- In-app Remove (Alt+Y) also takes ownership again before restoring.
- The own mic filter (APO) never fails the stream any more: if the format is not 32-bit float with 1 to 8 channels, it passes the sound through unchanged.
- Capture errors now name the real Windows error code, the microphone and its Windows format.

NOT tested: anything on real Windows. Only the Linux build, 200+ text and tone tests. The cause of "does not support the required audio format" is NOT confirmed. This is a guess that the filter in the chain made Windows refuse the stream.

## If a previous install left the microphone in a bad state (keyboard only)
1. Win+R, type mmsys.cpl, Enter. Recording tab, pick the microphone, Properties, Advanced (or Enhancements) and turn enhancements off. On Windows 11: Settings, System, Sound, Input, the microphone, Audio enhancements: Off.
2. Restart the computer.
3. Install 1.4.2, then run Alt+Y (Remove) in MicTune, or recovery\recovery.bat as administrator. Do not edit the registry by hand. Do not touch Equalizer APO.
