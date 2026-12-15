# SoundSetup 1.7.3.38

The volume keys answer at once again. This build touches the volume path only; the VST window, the chain and the audio
processing are exactly as in 1.7.3.37.

## What it was

1.7.3.34 made the volume keys reach every app, including packaged (Store) apps, and paid for it on every single press:

- a new `MMDeviceEnumerator` (COM activation),
- `EnumerateAudioEndPoints` over every active output device,
- every device's `FriendlyName` (a property-store read),
- every device's `AudioSessionManager.Sessions` (a session enumeration per device),
- and per session: `GetProcessID`, then `Process.GetProcessById(pid)` (a process handle opened and the image name read)
  and, for the window in front, `GetPackageFamilyName`.

Nothing was cached, the walk never stopped early, and on top of that the whole survey was written to
`C:\ProgramData\SoundSetup\app-health.log` synchronously on every press (`Directory.CreateDirectory`, `FileInfo`,
`File.AppendAllText`). A machine with a headset, a monitor over HDMI and a virtual cable has several endpoints, so that
is tens of milliseconds of work between the key and the sound moving, and it repeats on every step while the key is held.

It never ran on the audio callback: the work goes through `AudioThread`, a dedicated MTA worker. So it could not glitch
the sound; it delayed the change and the spoken cue, which are what he hears as a slow response.

## What changed

- **The device list is kept.** One enumerator, one list of active output devices, rebuilt only when it is older than ten
  seconds or when the default output device changed under it (plugging in a headset), which is checked with a single
  `GetDefaultAudioEndpoint` per press.
- **The walk stops when it has found the app.** The default output device is looked at first; once something was turned
  there, the walk ends. If the app was found on another device the walk carries on, so an app playing to a non-default
  headset is still found everywhere it plays.
- **Process names are kept.** `pid -> (image, package family)` for 30 seconds, so no process handle is opened per session
  per press, and the window in front is not opened again on every step.
- **The log is no longer written per press.** It is written when a press finds nothing, when a press takes longer than
  25 ms, and otherwise at most once every 30 seconds.
- **Every press measures itself** and appends `took 4.2 ms over 1 of 3 devices, 6 sessions` to the survey line, so the
  next report can quote his machine's real number instead of an estimate.

## Measured

- App test suite: 679 checks, all pass, including the new ones for the cache freshness rule (recent, and the default
  device unchanged), the stop rule (stop only when something was turned on the default device), the default-first order,
  and the log rate limit.
- Per press, the work is now: one `GetDefaultAudioEndpoint`, one session enumeration on the first device that has the
  app, and no process handles. Before: one enumerator, one endpoint enumeration, one property-store read per device, one
  session enumeration per device, one process handle per session, plus a synchronous log write.
- The millisecond figure for his machine comes from the new line in `app-health.log`; it is not something this build can
  measure from here.

## Not changed

- The volume behaviour itself: every playing session of the app in front is still turned, packaged apps are still found
  through their package family name, and the "no app is in front" / "not playing anything" answers are the same.
- The VST window, the chain, the 1.7.3.36 crackle fix and the parameter list from 1.7.3.37.
