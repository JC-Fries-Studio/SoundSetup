# SoundSetup 1.7.3.42

One fix: the settings stay applied when Windows restarts the microphone filter.

## What was wrong

Changing the microphone volume in mmsys.cpl, or muting and unmuting the microphone, is enough to make Windows restart the
endpoint's stream, and that re-creates SoundSetup's microphone filter. A new filter instance reads its settings once, in
`Initialize` (`apo/MicTuneAPO.cpp`, `LoadSnap`), and then keeps them in memory for the life of that stream.

`LoadSnap` decides which registry key to read on two things: the endpoint id Windows hands it at `Initialize`, and the
`ActiveEndpoint` value the app writes. A new instance that Windows did not tell its endpoint id reads the global key
instead of the microphone's own `Devices\<guid>` key, and an instance that finds `ActiveEndpoint` naming a different
endpoint deliberately passes the sound through untouched. Either way the instance could come up on the filter's own
defaults while the SoundSetup window still showed the settings that had been applied, which is exactly what he saw: the
sound plain, the window right.

Nothing corrected it. The app wrote the filter's settings only when something changed in the app or at its own start, and
nothing watched the filter starting again, so a re-created instance stayed on its defaults.

## The fix

The app now watches the filter's own start counter (`LiveInitCount`, which the filter increments at every `Initialize`).
When the counter goes up, it writes the settings it is showing back to the filter: the global key, the chosen
microphone's profile key and `ActiveEndpoint`, for mono, the equalizer, the S-boost, the compressor, the voice clean-up and
the hum canceler. It also writes one line to the health log, so a later occurrence can be read from the log.

It writes nothing while the saved microphone is not connected, the same rule the app's start already used, so a late USB
microphone cannot have another microphone's profile written onto it.

The rule itself is a plain function (`OwnApo.NeedsRepush`) so it is tested without Windows: re-push when the counter is
above zero and has changed, write nothing otherwise.

## Testing

`tests/` passes in full, including six new checks for the rule and for the watcher. With the rule forced back to "never
re-push", the same run fails two of them, so the checks are sensitive to the behaviour and not to the text around it.

Not tested here: the filter restart itself needs Windows and a real endpoint. The filter log at
`C:\ProgramData\MicTune\apo-load.log` records which branch an instance took (`endpoint id read`, `per-microphone settings
profile in use`, `this microphone is not the active one`), and the app now records the re-push beside it.

## Everything else

Unchanged from 1.7.3.41.
