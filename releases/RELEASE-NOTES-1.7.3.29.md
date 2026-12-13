# SoundSetup 1.7.3.29

A bug pass over the whole app, nine fixes. The two that could cost him something real came first.

## 1. Settings could be lost without a word

`settings.json` was read with a catch-all: any parse failure became a fresh set of defaults, and the next save wrote over
the old file. Now a save writes `settings.tmp` and swaps it in with `File.Replace`, keeping the previous good file as
`settings.bak.json`; a write that fails half way leaves both files as they were. A file that will not read is kept as
`settings.bad.json`, the last good copy is used if there is one, otherwise defaults, and the window says one plain line
at the next start.

## 2. The Limiter row meant two different things

The filter worked the limiter out from the equalizer and the compressor and never read the row, while the cable path
honoured it. The app writes `LimitOn` now and the filter obeys it. A snapshot written by an older build has no such
value, and then the old rule still applies, so nothing changes for a settings file that never set it. (1.7.3.30 changed
this again: the row can now only add the limiter, never remove the one the chain needs.)

## 3 to 9

- The "works only while mono is on" note is only said on the cable path: the filter runs those stages either way.
- The Compare button says it leaves out mains hum removal.
- The voice clean-up row no longer says it only works with the virtual cable method.
- The filter's stage mask (`Stages`) is written with every change, and diagnose prints it and names any stage that is
  switched off.
- The dead `DynOn` value is gone; the filter reads `CompOn`.
- The low cut row says the voice high-pass is there whenever voice clean-up is on.
- The preset description under the equalizer preset list is also the list's own description, so a screen reader can read
  it at any time.
- Diagnose prints the hum canceler's state as a word beside its number and says a 0 dB reading is normal at the start of
  a stream; the canceler's own meter no longer reports 0 dB for near-perfect cancellation.

Still open, unchanged: speech over a steady hum is not cancelled in the half second after a burst, and the C voice
clean-up and its C# mirror do not agree sample for sample (quarantined, C is the reference).
