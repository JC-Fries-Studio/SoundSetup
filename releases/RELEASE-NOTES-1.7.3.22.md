# SoundSetup 1.7.3.22

## The filter is built from source again

The build machine now has the Zig toolchain and the three Microsoft headers `apo/build-apo.sh` needs
(`audioenginebaseapo.h`, `AudioAPOTypes.h`, `audiomediatype.h` from the NuGet package `Microsoft.Windows.SDK.CPP`), so
`build-release.sh` takes the build branch instead of reusing the prebuilt DLL. Rebuilt with no DSP change first: the new
`apo/MicTuneAPO.dll` is the same size as the prebuilt one and differs in 20 bytes, the PE timestamp and the debug/PDB
path. The Microsoft headers stay out of the source zip and out of the package.

## The filter says which build it is

`apo/MicTuneAPO.cpp` defines `MT_FILTER_VERSION` and writes it as the string value `FilterVersion` under
`HKLM\SOFTWARE\JCFriesStudio\MicTune\OwnApo` at `Initialize`. `OwnApo.LoadedFilterVersion()` reads it, the health log
records it, and `publish/diagnose.ps1` prints it. That is how a filter build on his machine can be told apart from the
one before it.

## Mains hum notch

- New `plugin/mm_hum.h`: four peaking cuts, the base and its next three harmonics, each 16 Hz wide, minus 18 dB, in
  plain C with no allocation. No latency (IIR), a few multiplies per sample.
- `plugin/mm_chain.h` runs it before the equalizer, and the chain now runs when only the hum notch is on.
- The filter reads `HumOn` and `HumBase` (50 or 60, anything else means 60) from its settings key.
- The app: `Settings.HumOn` (off by default) and `Settings.HumBaseHz` (60), the row "Remove mains hum" with Off,
  On 60 Hz and On 50 Hz, an accessible name and description, the same tab order and label pattern as the other rows,
  `OwnApo.WriteHum` writing `HumOn`/`HumBase` to the microphone's profile and the global key, and `SyncOwnFilterToSettings`
  pushing it at start and on device changes.
- Turning it on or off keeps the filter states, so it does not click; the states are cleared only when the sample rate or
  the base frequency changes.

## Tests

- New `tests-linux/hum_test.c`, run by `build-release.sh`: about 18 dB down at 60, 120, 180 and 240 Hz, untouched at
  1 kHz, 1.15 dB at 300 Hz, a 50 Hz base moves the family, a 60 Hz tone is not cut with a 50 Hz base, off is a true
  bypass, the state survives an on/off toggle, an unknown base becomes 60, and a low sample rate cannot divide by zero.
- C# tests: the defaults, the written registry names, the window row and its labels, the sync path, the filter reading
  the two values, and `MT_FILTER_VERSION` matching the app version.
