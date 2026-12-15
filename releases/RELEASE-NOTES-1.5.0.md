# MicTune 1.5.0 (EXPERIMENTAL, not tested on real Windows by the builder)

MicTune no longer uses or needs Equalizer APO.

- Equalizer APO setup, detection and the download prompt are gone. The own mic filter (Alt+J) is the default method. An old Equalizer APO setup from earlier MicTune versions can still be cleaned out (a button shows only when one is found). Equalizer APO itself is not touched.
- Mono mix-down, voice clean-up, equalizer, S-boost, compressor and safety limiter now run inside MicTuneAPO.dll, in that order.
- The Virtual cable method stays as a marked fallback.
- Setup no longer shows Abort/Retry/Ignore when MicTuneAPO.dll is in use by Windows audio. It puts the new file beside it and swaps it in at the next restart. Uninstall does the same.
- Settings changes reach the filter when an app reopens the microphone or the audio service restarts (no live reload yet).

Tested on Linux only: all text tests, plus a host-side C test of the same sample loop the filter runs (mono, passthrough, equalizer gain, six channels, limiter).
NOT tested: anything on real Windows. Best quality mono lacks its small delay, so it is close to, not identical with, before. The unsigned DLL may still not load in audiodg.
If the microphone goes wrong: Win+R, mmsys.cpl, Recording tab, Properties, turn enhancements off, restart. Then use Alt+Y, or recovery\recovery.bat as administrator.

## Removal and install fixes (from real-Windows reports on 1.4.x)
- Setup now rewrites recovery\recovery.bat of an already installed own filter. The 1.4.2 report showed the old recovery.bat from the 1.4.1 install was probably still being run (it printed no reg.exe message); 1.4.2 Setup did not replace it. This is a guess from the missing message.
- Alt+Y (Remove) names the failing step, retries after taking ownership of the key and its subkeys, then falls back to reg.exe and shows its output. Remove already runs through the Windows administrator prompt; the raw "UnauthorizedAccess" in 1.4.2 did not say which step failed. The cause is still unknown.
