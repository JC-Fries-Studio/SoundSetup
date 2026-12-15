# MicTune 1.7.0.1 (called 1.7.0b; EXPERIMENTAL, still not proven on real Windows)

Fix release for 1.7.0. Everything in 1.7.0 is included.

## What the first Windows test of 1.7.0 showed
- MicTune 1.7.0 installs, the new filter file loads in the Windows audio service and passes sound with VST off. No audio crash.
- The VST host starts from the audio service, can read the plugin folder, and loads LoudMax64.dll (stereo, 5 parameters).
- Then the host crashed about a second later with an access violation. Windows audio itself stayed up (the host is a separate program, as designed), and after two crashes the plugin was blocked.

## The cause (found by reading the code against the VST2 format)
MicTune's own declaration of the plugin record had two fields that are 4 bytes in the code but pointer-sized (8 bytes) in the real format on 64-bit. Every field after them sat 8 bytes off, so the host read the "process sound" function from the wrong place and jumped to garbage. 1.7.0's test plugin used the same wrong declaration, so the Linux tests could not see it. This is fixed, and the build now stops if the record layout does not match the 64-bit layout (a compile-time check of the field positions).

## Other changes
1. Host callbacks: real time-info record (never a null pointer), process level, input/output latency, speaker-arrangement query (answered "none"), automation state, update display, begin/end edit, size window. The host log shows which host calls a plugin made.
2. Crash steps: every call into the plugin sets a step name. If the host crashes, vst-host.log says the exception code, the address, which file the address is in, and the step ("effOpen", "read parameter name", "processReplacing (sound block)", and so on). The log also records the first sound blocks and "came back without a crash".
3. Two hosts at once (one per audio stream) no longer count one crash as two, and no longer fight over vst-info.txt. The crash marker now holds the owner program; a plugin is blocked after two real crashes. vst-info.txt is written by a temp file per host, with a lock and retries.
4. diagnose.ps1: the summary lines "Install marker present" and "Filter file exists and is registered", the FxProperties section and "Registered path" were wrong in 1.6.2 and 1.7.0 (PowerShell variable scope). Fixed. The VST section shows the last 60 log lines.
5. Version is 1.7.0.1 (so the updater sees it as newer than 1.7.0). Called 1.7.0b in chat.

## NOT tested on Windows
- Whether LoudMax now runs. The layout fix is certain from the code, but nothing proves it is the only fault: another plugin call may fail. The crash steps in the log will say.
- Latency with a real plugin (the filter waits up to 3 ms per block; after 8 late blocks in a row it gives up and keeps the dry sound).
- The new crash log, the lock and marker logic: tested only by compiling the Windows program and by reading the code. They have never run on Windows.
- Quality of the sound through a plugin. No plugin window can open (no screen in the audio service).
- What was tested on Linux: the VST2 host core with the test plugin (and the new layout check), the link protocol, the app-side tests, and that the Windows programs compile.

## Security note
Same as 1.7.0: C:\ProgramData\MicTune is writable by every account, and a plugin placed in the plugins folder is loaded by the audio service's account. Import only plugins you trust and use this on a computer only you use.
