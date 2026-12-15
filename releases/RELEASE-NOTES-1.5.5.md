# MicTune 1.5.5 (EXPERIMENTAL, not tested on real Windows by the builder)

## What the 1.5.4 report showed (his diagnose file)
- Aggregation now worked: Windows created the filter and asked for its interfaces (IUnknown, IAudioProcessingObject, IAudioSystemEffects, and one the filter does not have: IAudioSystemEffects3, answered "no", which is normal).
- Then the Windows audio process (audiodg.exe) CRASHED, over and over (Application log: Exception 0xc0000005, faulting module AUDIODG.EXE, the same offset 0x2bf80 each time; once 0xc0000409). Windows restarted it each time. That crash loop is the lag and the "microphone does not support the required audio format" error (the audio engine kept dying). No GetRegistrationProperties, no format call, no Initialize was ever reached. The crash is inside audiodg.exe, not in MicTune's code, so the guess is that audiodg used an object that had been freed.

## Likely cause and fix (a GUESS from the log and from Equalizer APO's code; not proven)
1. Reference counting in the aggregated filter was wrong in 1.5.4. When the engine asked for an interface (not IUnknown), the filter counted it on its own inner count, but the engine releases such pointers through its own outer object. The counts did not match, so the engine could free itself or the filter early, then crash. Equalizer APO counts through the returned pointer (inner for IUnknown, outer for the others). 1.5.5 does the same.
2. The format functions said "yes" to every format. 1.5.5 follows the SDK base class (as Equalizer APO does): only 32-bit float, in and out must match in rate and channels, otherwise S_FALSE with a suggested 32-bit float format. Windows offered no format in the 1.5.4 log (it crashed first), so this is not shown to be the problem.
3. No file or registry writes on the sound path any more (blocks are only counted; the totals are written when the stream stops). Log lines are limited to 400 per audio process run. (Logging was NOT the cause of the lag: the crash loop was.)

## New in the log
- "CRASH-EXCEPTION" lines: if audiodg hits an access violation or similar, the filter writes the exception code, the offset, whether it is in the exe, in MicTune or elsewhere, the address and four registers (low 32 bits). It only records; it does not catch.
- "APO object created / destroyed" with the address, format calls with the formats (type, channels, bytes, valid bits, rate, channel mask) and "accepted" or "suggested".
- diagnose.bat prints these, and has a summary line for crash records.

## To test
Setup 1.5.5 (the DLL is replaced after a restart), restart, Alt+J, restart, speak, run diagnose.bat, send the file. If the mic is silent or the audio lags, Alt+Y first, then run diagnose.bat.
NOT tested on Windows: all of it, including the new reference counting, the format functions, and whether audiodg stops crashing. Linux checks only look at the source text; the DLL builds.
