# SoundSetup 1.7.3.34

The volume keys now reach every app, including packaged (Store) apps such as Unigram.

## What was wrong

`Volume.StepApp` (src/Audio.cs) looked at the default playback device only, listed its audio sessions, and matched one
by process id and then by image name (`VolumeKeys.PickSession`, src/VolumeKeys.cs). Two things were missing:

- **A packaged app's session reports process id 0.** Windows renders its audio on the app's behalf and keeps the
  identity in the session's instance identifier, which starts with the package family name. With process id 0 there is
  no pid match, and `Process.GetProcessById(0)` throws, so there was no image name to match either. The session fell
  through to "not playing anything", which is exactly what the keys said in Unigram. The same hole covered every
  packaged app: the Store builds of WhatsApp, Spotify, Teams, Netflix, Phone Link and any UWP media app.
- **Only the default device was searched.** An app playing to a headset that was not the default device had no session
  on the device being looked at, so it was invisible as well.

One session per app was also all that was ever changed.

## What it does now

- Every active playback device is searched, not only the default one.
- A session is matched by process id, by image name, or by the package family name taken from its instance identifier
  against the package family name of the window in front (`GetPackageFamilyName`). The package match ignores case, and a
  packaged session is still never confused with Windows' own system sounds, which have no package either.
- Every playing session of that app is turned, so an app that plays through two sessions has both of them changed. A
  silent helper session is not moved, and when nothing is playing the behaviour is unchanged: the one best session is
  turned, which is what keeps "it is not playing any audio" honest.
- All of it still runs on the audio thread through `AudioThread.Invoke`, which is this codebase's rule for Core Audio
  objects.

## The diagnostic

Every press writes a line to `C:\ProgramData\SoundSetup\app-health.log` (through the existing health-log path): the
window's pid, image and package family name, then every session on every active device with its device, pid, image
name, instance identifier and whether it is playing, then which sessions were changed and to what. If an app still does
not respond on his machine, its own log says why, and it costs nothing.

## Tests

- Nine new cases in the app suite, all passing: the package family name is read out of an instance identifier and a
  desktop session has none; a packaged session with process id 0 is found by its package, and a different package in
  the same list is not; with no package to match, a pid-0 session is still never taken for the app in front; an app with
  two playing sessions has both turned and its silent one left alone; a silent helper session of a playing app is not
  moved; the desktop-app and browser cases from 1.7.3.6 and 1.7.3.7 still behave exactly as before.
- The whole app suite: ALL PASSED.
