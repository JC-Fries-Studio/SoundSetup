# MicTune 1.7.0 (EXPERIMENTAL, never run on real Windows)

Built on 1.6.2. Everything in 1.6.2 is included (no autostart, saved-mic wait, filter-health check, Ctrl+Alt+M window only).

## New: VST plugin hosting (off by default)
1. Press Alt+K (button "VST plugin, experimental"). Import your own 64-bit VST2 plugin, for example LoudMax (loudmax64.dll), with a normal file picker. MicTune copies it to C:\ProgramData\MicTune\plugins. Nothing is bundled or downloaded, except MicTune's own tiny test plugin MicTuneTestVst.dll.
2. The plugin runs out of process in MicTuneVstHost.exe, started by the filter (MicTuneAPO.dll) through shared memory. A plugin crash cannot take Windows audio down. If the host is late, gone or returns bad sound, the filter keeps the dry sound. After 8 late blocks in a row it gives up on the host. A plugin that crashes the host twice is blocked until Try again or a new import.
3. The window has: On/Off switch, status text, parameter list with a value box (keyboard and screen reader friendly), Import, Remove, Try again, Save preset and Load preset (.mtvst files with the parameter values and, when the plugin has one, its own saved state).
4. Real VST2 loading with MicTune's own declarations (apo/mm_vst2.h). No Steinberg SDK file and no logo. NOTICE.txt credits host-side items only.
5. Rebuilt filter DLL (new code path only when VST is on). With VST off its sound path is the same as 1.6.2. Fallback: use-1.6.2-filter.bat (run as administrator) swaps in the 1.6.2 filter file kept in the fallback folder. Alt+Y and recovery.bat work as before.
6. diagnose.ps1 has a VST section (state, plugin folder, vst-info.txt, crash marker, vst-host.log, whether the host is running).

## Limits (by design)
- No plugin window: the host runs in the audio service's session, which has no screen. Settings go through the parameter list and presets.
- VST2 only, 64-bit only, effects only (no instruments), up to 8 channels, channels 1 and 2 go through the plugin. VST3 is planned for 1.7.1.
- One plugin at a time.

## NOT tested on Windows (everything above)
- The host starting from the audio service (audiodg) and the account it runs as (LocalService) reading the plugin folder.
- Real plugins, including LoudMax: loading, parameter names, saved state, crashes.
- Latency: the filter waits up to 3 ms per block for the host. A slow plugin gives late blocks and then the filter stops using it.
- All the new screens have never been shown on a real screen.
- What was tested on Linux: the VST2 host core with a test plugin loaded from a shared library the way the host loads a plugin file (21 checks), the link protocol (13 checks), the app-side parsing and presets (unit tests), and that the Windows programs compile.

## Security note
C:\ProgramData\MicTune is writable by every account (it already was, for the log file). A plugin placed in the plugins folder is loaded by the audio service's account. Import only plugins you trust and use this on a computer only you use.
