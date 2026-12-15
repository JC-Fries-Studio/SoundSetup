# SoundSetup 1.7.3.13

Says which device Windows just made the default.

## What it does

When the default output or the default microphone changes in Windows (Sound settings, mmsys.cpl, or a device being
plugged in), SoundSetup speaks the new one:

- "Default output: Speakers, Realtek"
- "Default microphone: USB Microphone"

Both directions, because he asked for both. It goes through the same speech path as the volume cues
(`SpeakCue` → `ScreenReaderSpeech`), so it behaves the same with the window open, minimised or in the notification
area, and falls back to the Windows voice and then a beep the same way.

## How

`DeviceWatch` in `src/Audio.cs` (Core Audio lives there):

- one long-lived `MMDeviceEnumerator` on the audio thread, registered with an `IMMNotificationClient`;
- `OnDefaultDeviceChanged` handles `DataFlow.Render` and `DataFlow.Capture` and ignores anything else;
- the friendly name is read with `AudioThread.Invoke(() => NameOf(id))`, never on the callback thread, because
  `IMMDevice` has no marshalling proxy;
- the callback only raises `DeviceWatch.DefaultChanged(bool playback, string name)`; the window does the speaking, and
  touches no control from that thread.

## Saying it once, and staying quiet when it is the app

- Windows reports a default-device change once per role (Multimedia, Communications, Console), so one change in Sound
  settings arrives up to three times. `DeviceCueGate` ignores the same device inside two seconds.
- Installing or removing the microphone filter restarts the audio service, and restarting the virtual cable stops and
  starts devices; both make Windows re-pick defaults. `DeviceWatch.Suppress(TimeSpan)` opens a quiet window around
  them (30 s for the filter install, 10 s for the cable restart), and the callback returns early while it is open.

## The setting

`Settings.SayDeviceChanges`, on by default, with a checkbox in the main window: "Say when the Windows default device
changes", with an `AccessibleName` and an `AccessibleDescription` like the rest. No letter mnemonic: every letter is
already a mnemonic somewhere in that window.

## Tests

`DeviceCue.Text` in both wordings and with a padded name; a blank name is never spoken; the gate says the first change,
ignores the same device inside two seconds, says it again after two seconds, treats a microphone change as a different
change, and never says an empty id; the setting is on by default; and source checks that the watch implements
`IMMNotificationClient`/`OnDefaultDeviceChanged`, covers both data flows, reads the name on the audio thread, uses the
suppression window and the gate, that the window speaks through `SpeakCue`, and that the checkbox and the suppression
calls around the filter install and the cable restart are there.
