# MicTune 1.7.2.1 (EXPERIMENTAL, built on Linux, not run on Windows)

One fix: the automatic update check no longer spends a GitHub call every time MicTune opens.

## The fix
1. MicTune checks GitHub for a newer version at most once every 23 hours, even when you open it many times a day. Before, every start asked GitHub 20 seconds after the window opened, no matter when it had last checked.
2. Why: GitHub allows only a few update checks an hour from one internet connection. Where one connection is shared by many people, that limit is often used up, and the check then said "GitHub allows only a few update checks an hour from one internet connection, and that limit is used up right now." Now opening the app does not use up the limit.
3. Check for updates (Alt+O), pressed by you, still asks GitHub right away, any time.

## Not changed
Everything else: sound code, own mic filter, VST, mute hotkey, start after boot, the rate-limit message itself (it stays, in case the shared limit is used up by something else).

## NOT tested on Windows
This build has not been run on a real Windows PC. The change is small (one condition in the update timer), the tests pass on Linux, but the app, the Setup and the update flow are untested on Windows, with a screen reader, with a real microphone.
