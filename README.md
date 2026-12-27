# SoundSetup

SoundSetup, by JC Fries Studio, is a Windows app that turns a stereo microphone (for example a Realtek laptop microphone) into one clear mono channel, so every app hears all of your voice. It adds a voice equalizer and a compressor, and works fully with NVDA, JAWS and Narrator.

SoundSetup was called Mono Mic before version 1.2.0.

## Download

Get the newest version from the [Releases page](https://github.com/JC-Fries-Studio/MicTune/releases):

- `SoundSetup-<version>-Setup.exe`: the installer. Recommended.
- `SoundSetup-<version>-portable.zip`: no install.

SoundSetup is not code-signed, so Windows SmartScreen may say "Windows protected your PC". Choose More info, then Run anyway.

SoundSetup 1.6.0 and later include their own .NET runtime (no separate install). Since 1.6.0 it does not use Equalizer APO: mono in every app comes from SoundSetup's own microphone filter (`apo/MicTuneAPO.cpp`, experimental, install it with Alt+J), and the virtual cable method also works. The Read me first file (`publish/README.txt`) has every step and shortcut.

## Features

- Mono from a stereo microphone: mix both, left only, right only, fix cancelling channels, or Best quality, which measures and aligns the two channels.
- Equalizer and compressor in SoundSetup's own Equalizer APO plugin, with presets and a settings window.
- S-boost (1.2.3 adds the screen and presets; Virtual cable and Test mirror it): the plugin lifts the "s" band only while an "s" is heard, for a weak or muffled "s".
- Neural noise removal (1.7.3.49): RNNoise, the speech-model noise suppressor, compiled into the own mic filter
  (`plugin/rnnoise`, `plugin/mm_neural.h`) instead of run as a VST plugin. Ticked in the voice clean-up window (Alt+Z),
  it takes steady noise out of the microphone with no second program and no wait for a plugin. Off by default. It adds
  one model frame of delay (10 ms at 48 kHz with 10 ms blocks). BSD 3-Clause, see Credits.
- Voice clean-up, also in C for the future Windows audio plugin (`plugin/mm_voice.h`, checked against the C# code by `tests-linux/voice_test.c`) (1.3.0, Virtual cable method): high-pass, de-click, noise reduction, noise gate and a final limiter, with presets Off, Light, Voice, Strong noise and Custom (Alt+L, and Alt+Z for every value). The code is `src/VoiceClean.cs`.
- Turn mono on and off with Ctrl+Alt+M while the SoundSetup window is focused (not system-wide since 1.6.1), with a beep.
- Does not start with Windows (start it yourself when you want it).
- Automatic updates from this repository's GitHub Releases, checked with SHA-256.

## S-boost

The s-boost lives in the plugin (`plugin/mm_sibilance.h`), between the equalizer and the compressor. It compares
the energy around the s band with the low band of the voice and adds the s band back, louder, only while an "s"
stands out. A gate keeps quiet hiss from being boosted. It is on by default (6 dB at 6000 Hz, sensitivity -18 dB,
release 35 ms) and is tuned with these DWORD values in `HKLM\SOFTWARE\JCFriesStudio\MicTune\Sound`
(SoundSetup 1.2.3 sets them from its Equalizer window, Alt+E, and the "Fix weak S" list in the main window; edit them by hand only for fine tuning, see `docs/SBOOST-TUNING.reg`):

- `SBoostOn`: 1 on, 0 off.
- `SBoost`: most boost in tenths of a dB plus 100000 (100060 = 6.0 dB; 0 to 12 dB).
- `SBoostFreq`: middle of the s band in Hz, 3000 to 10000 (6000 default).
- `SBoostSens`: sensitivity in tenths of a dB plus 100000; how far the s band must stand out (99820 = -18.0 dB default; lower hears a weaker s, down to -22; up to -2).
- `SBoostRelease`: release in ms, 5 to 100 (35 default).

The plugin's `Live` key also reports `SBoostOn`, `SBoost` and `SBoostNow` (the boost happening right now).

## Building

The release is built on Linux with the .NET 10 SDK, MinGW-w64 and NSIS:

```
./build-release.sh
```

This runs the tests, builds `SoundSetup.exe`, the Equalizer APO plugin and the installer, and writes the zips and the checksum file to `out/`.

See [docs/RELEASING.md](docs/RELEASING.md) for how to publish a release so that SoundSetup's auto-update finds it.

## Layout

- `src/`: the app (C#, WinForms, NAudio).
- `plugin/`: the Equalizer APO plugin (C).
- `installer/`: the NSIS installer script.
- `tests/`: tests for the sound processing, the Equalizer APO setup, the move from Mono Mic and the updater.
- `publish/README.txt`: the Read me first file shipped with the app.
- `docs/`: guides and tuning notes (shortcut keys, voice clean-up, S-boost tuning, releasing).
- `releases/`: release notes for every version; `releases/archive/` holds the per-release commit checklists.

## Plugin DLL

`plugin/MicTuneDynamics.dll` is committed on purpose, so `./build-release.sh` works without MinGW-w64. If MinGW-w64 is installed, the script rebuilds it from `plugin/*.c`.

## License

Copyright (c) 2026 JC Fries Studio. All rights reserved. See [LICENSE](LICENSE). Third-party notices: `publish/LICENSES.txt`.

Credits to JC Fries Studio.

SoundSetup contains RNNoise 0.1.1 by Jean-Marc Valin and contributors, Copyright (c) 2017 Mozilla, Copyright (c) 2007-2017 Jean-Marc Valin, Copyright (c) 2005-2017 Xiph.Org Foundation, Copyright (c) 2003-2004 Mark Borgerding, under the BSD 3-Clause License (https://github.com/xiph/rnnoise, tag v0.1.1). It is vendored unmodified in `plugin/rnnoise`, with its licence in `plugin/rnnoise/COPYING`, and it is the speech model behind Neural noise removal. The full text is in `publish/LICENSES.txt` and `NOTICE.txt`, and in the About window.

## 1.4.0: own mic filter (experimental) and license

- `apo/` holds `MicTuneAPO.cpp`, the experimental audio processing object that runs the voice clean-up inside Windows (see `releases/RELEASE-NOTES-1.4.0.md`). Build it with `apo/build-apo.sh` (Zig, plus Microsoft's three APO headers, see the script).
- `src/OwnApo.cs` installs and removes it. The install and the rollback have not been run on Windows.
- License: the SoundSetup License (`LICENSE`, `COPYING.txt`, `NOTICE.txt`). Free to download and use; not open source: no selling, sharing, changing or reverse engineering.

