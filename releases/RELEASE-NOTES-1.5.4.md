# MicTune 1.5.4 (EXPERIMENTAL, not tested on real Windows by the builder)

## What the 1.5.3 report showed
The log from a real Windows 11 PC (apo-load.log, from audiodg.exe) showed, again and again: Windows asks for the class factory (this worked), then calls CreateInstance with an outer object ("aggregation"), and MicTune's filter answered "refused: aggregation". So Windows never got a filter object, Initialize was never reached, and the mic had no sound. The version number was not the cause: 1.5.3 already matched the registry and the log is the same.

## Fix (a real defect, found in the log; still not proven to make the sound work)
The filter now supports COM aggregation, as Equalizer APO's code does (it keeps the outer object Windows gives it, and forwards the normal interfaces to it). This is the standard COM pattern: an inner IUnknown holds the reference count; the other interfaces forward to the outer one.

## Not changed
The version in the DLL and the registry stay equal (4). Unifying them is correct in principle, but it was not the reason it failed.

## Log
Same log as 1.5.3 (C:\ProgramData\MicTune\apo-load.log). New line: "Factory CreateInstance called (aggregated)". If it works you should now see APO QueryInterface lines, GetRegistrationProperties, Initialize called, LockForProcess, and "first APOProcess block". diagnose.bat shows them and "The filter reached Initialize: True".

## To test
Setup 1.5.4 (the DLL is replaced after a restart), Alt+J, restart, speak, run diagnose.bat, send the file. If the mic is silent, press Alt+Y.
NOT tested on Windows: the aggregation code and whether the filter then processes sound correctly. The Linux checks look at the source text only; the DLL builds.
