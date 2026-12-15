# SoundSetup 1.7.3.40

Two fixes from the review of 1.7.3.38 that 1.7.3.39 left open, in the order asked for. Nothing else changed: the VST
chain, the parameter window and the audio path are as in 1.7.3.39.

## MEDIUM 12: a volume press could wait behind a recording

`AudioThread` is the one thread that touches Windows Core Audio, and every volume press was queued on it. With a
microphone in use, a key press sat behind whatever job was already there, which is the "app looks hung in front of
people" case.

- New `src/VolumeThread.cs`: a second MTA thread with its own queue, named "SoundSetup Volume Keys", with the same
  `EnsureOn` guard as the audio thread. Core Audio still runs on exactly one thread; it is just a different one for the
  volume path.
- `Volume.StepApp` and `Volume.StepMain` now check `VolumeThread.EnsureOn()` instead of `AudioThread.EnsureOn()`.
- `MainForm` runs both volume steps through `VolumeThread.Invoke`, so a recording holding the audio thread can no longer
  delay a press, and a press can no longer delay a recording.
- The guard test that walks every Core Audio constructor in `Audio.cs` now accepts either thread's guard, and fails if a
  constructor has neither, so a future Core Audio call cannot quietly land on the wrong thread.

## MEDIUM 11: a reused process id could name the wrong app

The app keeps `pid -> (image, package family)` for 30 seconds to avoid opening a process handle per session per press.
Windows reuses process ids, so a new program inheriting a cached id would be spoken, and matched against audio sessions,
by the old program's name.

- The cache entry now carries the process's start time, and a hit is trusted only while the id is younger than one second
  or the process behind it still has that same start time. A reused id misses the cache and is resolved again.
- The comparison is one handle, and only for an entry older than a second; the hot path (a held key repeating on the same
  app) still opens nothing.
- `VolumeKeys.CacheTrusted` is the rule, and it is tested directly: fresh entries are trusted, older ones only with a
  matching start time.

## Measured

- App test suite: 693 checks, all pass, including the new ones for the cache rule, for the volume thread being its own
  MTA thread, for the volume entry points checking it, and for the hotkey running the step there.
- The C tests are unchanged and still pass; the filter and the hosts are byte-for-byte the same code as 1.7.3.39.
- The hotkey path is now: UI thread -> volume thread queue -> one `GetDefaultAudioEndpoint`, one session enumeration on
  the first device that has the app, and the write. Nothing on that path can be behind a recording.

## Not done, on purpose

- The host still writes its plugin info file during the first blocks after a plugin loads. That is on the host's own
  thread, not the sound path, and the review's main asked for it to be left alone.
