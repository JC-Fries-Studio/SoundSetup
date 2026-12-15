# SoundSetup 1.7.3.18

## No speech at sign-in

Started by the logon task the window is hidden, so `Notify.For(WindowUsable(false, false))` chose the spoken path for
every `Status` cue. The first thing `StartBackgroundWork` does is write the filter status line
(`StartNote() + ApoStatusText() + FilterHealth()`), so at every logon the whole line was spoken out loud, and Narrator
reported it.

- New `MainForm.StartupReport(string)`: writes the text into the Status box and one line into `start.log`, and does not
  speak, does not raise a UI Automation notification, and does not beep. The text is there for the user to read when he
  opens the window himself.
- The four start-time reports use it: the filter status line, "your saved microphone is not connected yet", and the two
  follow-ups from the saved-microphone retry.
- `RestartBridge(bool startup = false)` sends its messages ("Choose a microphone", "No virtual cable found", the speaker
  warning, "Could not start") through `ReportOrStartup(startup, text)`, so a virtual-cable start at logon is silent too,
  while the same messages from something he did still speak. `StartBackgroundWork` and `ScheduleBridgeRetry` pass
  `startup: true`.
- Everything he asks for is unchanged: `Status` still uses `Notify.For`, so the mute cue, the volume cues and the
  default-device cue speak exactly as before, including while the window is hidden.

## Tests

New 1.7.3.18 tests check that `StartupReport` writes the box and the log and never speaks or notifies, that the filter
status line and both saved-microphone messages go through it, that the bridge messages go through
`ReportOrStartup` and that the start paths pass `startup: true`, and that `Status` still speaks through `Notify.For`
and the device cue still uses `SpeakCue`.
