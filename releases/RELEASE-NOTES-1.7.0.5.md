# MicTune 1.7.0.5 (EXPERIMENTAL, still not proven on real Windows)

Rename release. Same sound as 1.7.0.4. The filter DLL has NO code change (it is the 1.7.0.3 filter, rebuilt only for the version number); the 1.6.2 fallback (use-1.6.2-filter.bat) is intact.

## Changes
1. The equalizer preset "Boses" is now called "Voice": "Voice: clearer thin voice, EXPERIMENTAL (80 Hz low cut, less 300 Hz, more highs, peaks held under -1 dB)". Same values as before: low cut 80 Hz, -3 dB at 300 Hz, +4 dB at 3500 Hz, +2 dB high shelf at 8 kHz, bass and pre-amp 0. Still the last choice in the preset list (Alt+Q, and the Alt+E window), still off by default. Natural turns it off.
2. Saved settings: the preset is saved as a number (7), never by name, so a saved "Boses" choice is already "Voice" after the update. No migration code was needed. A test now checks that a saved 7 loads as Voice.
3. All text is English. The only Tagalog left was the file BASAHIN-MO.txt (the 1.6.2 voice clean-up guide). It is now VOICE-CLEANUP-GUIDE.txt, translated, same content. A search of the app, installer, scripts, docs and tests found no other Tagalog. (Old file names BASAHIN-MUNA.txt in the installer are only deleted on update, never shown.)
4. Release notes and shortcut text of 1.7.0.4 now say Voice. The 1.7.0.4 notes file is replaced by this one.

## Not changed
Sound code, filter DLL, VST host, diagnose, no 32-bit, no chain, no VST3.

## NOT tested on Windows
- The preset list entry with a screen reader (the text is long).
- How the Voice preset sounds on the user's microphone (only made-up tones on Linux).
- The diagnose Windows level block from 1.7.0.4 has still never run on Windows.
- The filter retry code from 1.7.0.3 is still untested on Windows.
