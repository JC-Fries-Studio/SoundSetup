# MicTune 1.7.2.0 (EXPERIMENTAL, built on Linux, not run on Windows)

Fixes for a VST that stopped working after a restart, and a faster start after boot. The filter DLL and the VST host program HAVE changed in this build (C++/C, rebuilt with Zig 0.17.1; earlier builds used an older Zig). The proven 1.6.2 filter is still in the fallback folder (use-1.6.2-filter.bat).

## VST (works the same for ANY VST2 plugin file; nothing is specific to LoudMax)
1. The host's crash counter (C:\ProgramData\MicTune\vst-crash.txt) no longer counts a host that was only ended by a restart, shutdown or microphone switch. It now starts counting only when the plugin's own code starts to run, and it is settled (reset to the earlier real crashes) as soon as the plugin has opened and read its settings, and again at its first sound block.
2. A real crash is counted when it happens (the host's crash filter). Two real crashes in a row still block the plugin until Try again or a new import.
3. A counter file written before the last restart of Windows is ignored. (Windows "Fast startup" shutdowns do not count as a restart; covered by points 1 and 2.)
4. The filter no longer gives up for good after 6 failed host starts. It tries 6 times 3 seconds apart, then once every 30 seconds, so a host that could not start while Windows was still starting is recovered by itself.
5. The "blocked" message in the VST window now says in plain words that the host was stopped twice in a row, that a restart or microphone switch can cause a false alarm, and to press Try again.

## Start after boot
6. The mute hotkey and the tray icon are set up first. Listing the audio devices (slow right after boot) and the rest of the start wait until the hotkey is live. A visible start (not autostart) is unchanged.
7. Setup creates a Task Scheduler task "MicTune start at sign-in" (at log on, current user, limited rights, hidden). It has no Run-key startup delay. The Run entry stays as a backup. If both start, the second copy leaves quietly without showing the window. "Start MicTune with Windows" (Alt+W) controls both: when it is off, an autostart copy exits at once. The uninstaller removes the task. The task is made for the account that runs Setup.
8. start.log (in %APPDATA%\MicTune) gets: a line at the very first moment of the program, a line when the hotkey is registered and one when the devices are listed, each with the milliseconds since the process started, and a line for any unhandled error.

## Not changed
Sound code, mute hotkey behavior, speech order, Ctrl+Alt+M.

## NOT tested on Windows
Everything above, including the task creation (XML written by Setup, user from the USERNAME and USERDOMAIN variables), the new crash-counter logic, and the new filter/host builds.
