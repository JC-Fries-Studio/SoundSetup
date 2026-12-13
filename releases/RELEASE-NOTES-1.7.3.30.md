# SoundSetup 1.7.3.30

Eight fixes from an independent review, worst first. This build changes the microphone filter.

## 1. Installer: an upgrade could destroy the microphone's backups

Updating from 1.7.3.14 or earlier with the own mic filter on could leave the microphone with a filter that could never be
taken off. Setup cleared the old program folder's `recovery` backups before the new folder existed, and
`--ownapo-remove` refuses to remove the filter when it has no backup to restore the microphone from. Setup now creates
the new `recovery` folder and copies the `backup-*.reg` files (and any `.bat` and `.ps1`) across before the old folder is
cleared. The uninstaller also removes the app's health log and the filter's own log.

## 2. The Limiter row could remove the limiter the chain needs

1.7.3.29 made the row authoritative, so with the equalizer on and a +12 dB preamp the sound reached 2.787 (clipped)
where it used to stay at 0.891. The rule is now "the limiter runs whenever the equalizer or the compressor is on, and the
row can only add it", on both paths. Measured through the APO loop: peak 0.891 with the row unticked.

## 3. The volume did nothing on the own mic filter

The app wrote only the mono switch and its two weights; the filter had no gain. The slider reached the cable path and
the Test only. The app now writes `GainPercent`, the filter reads it and applies it where the cable path does.
Measured through the APO loop: 100 percent leaves a 0.250 tone at 0.250, 400 percent gives 1.000.

## 4. The cable method went silent when the microphone was unplugged

There was no `RecordingStopped` or `PlaybackStopped` handler anywhere, so the bridge stopped making sound while the
window still said Running. The bridge now handles both, says what happened, stops itself, and the app schedules its
existing retry.

## 5. Best quality weights carried over to another microphone

The weights measured on one microphone were used on another, and the hint claimed they worked like Mix both. `Best` now
reads as untested unless `BestForDeviceId` matches the current microphone, and the hint asks for a Test.

## 6. The VST host could hold the microphone up

The filter waited up to 6 ms of every 10 ms block for the host. It now waits at most 1 ms, and a block that is not
answered in time keeps the dry sound and counts a miss.

## 7. The mute key was described as muting the default microphone

The Read me and the shortcut list both say the microphone chosen in SoundSetup now, which is what the app does.

## 8. The health log went to the old folder

It goes to `C:\ProgramData\SoundSetup\app-health.log`, the folder its comment always named, and the uninstaller removes
it and the filter's own log.

## Not done in this build

The 511-versus-512 delay report in `MicChain`, the `RunElevated` timeout, the 5 s blocking record in the tester, and the
`ElevatedInstall` marker order. They need testing on Windows and were left for a later build.

Still open, unchanged: speech over a steady hum is not cancelled in the half second after a burst, and the C voice
clean-up and its C# mirror do not agree sample for sample (quarantined, C is the reference).
