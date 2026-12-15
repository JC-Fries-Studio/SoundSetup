# MicTune 1.5.3 (EXPERIMENTAL, not tested on real Windows by the builder)

Based on a real report from 1.5.2: Windows loads MicTuneAPO.dll into audiodg.exe and asks for the class factory (7 times), but the filter's Initialize is never called, so it never runs and the mic is silent.

## Likely cause (a GUESS, not confirmed)
1. The filter's own registration data did not match the registry. The DLL said MinorVersion 5, the registry (written by Install) said 4, and the copyright text differed ("JC-Fries-Studio" against "JC Fries Studio"). Windows may compare what GetRegistrationProperties returns with the registry and drop the filter. Fixed: the DLL now says 4 and the same copyright text. This works with a filter that is already installed, because the registry already says 4.
2. Windows asks the filter object for an interface we answer "no" to. The IIDs in the code match Microsoft's published IAudioProcessingObject, ...RT, ...Configuration and IAudioSystemEffects ids; the log now records the exact id asked and the answer.
3. Something fails between the factory and Initialize (CreateInstance, GetRegistrationProperties, format checks). The log now shows each step.

## New in the log (C:\ProgramData\MicTune\apo-load.log)
Each line has the process, then: DllGetClassObject with the interface id and result, Factory QueryInterface, Factory CreateInstance and its result, every APO QueryInterface with the id asked and the result (a=0x00000000 yes, 0x80004002 = no), GetRegistrationProperties, IsInput/OutputFormatSupported, Initialize called, LockForProcess, Unlock, LockServer, first block.
diagnose.bat prints those lines in one block (and "The filter reached Initialize: True/False" in the summary).

## How to use (no reinstall needed for the log)
Put the new MicTuneAPO.dll in place with Setup 1.5.3 (it replaces the DLL; if Windows has it locked, restart the PC). Restart, speak into the mic, run diagnose.bat, send the file. If the mic is silent when the filter is installed, do Alt+Y first.
NOT tested on Windows: all of it. The code builds and Linux checks pass (text and C tests); whether the version mismatch was the cause is unknown.
