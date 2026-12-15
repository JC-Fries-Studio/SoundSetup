# SoundSetup 1.7.3.23

## The updater finds the renamed repository

`Updater.Repo` was still `"MicTune"`. `LatestApiUrl` kept working because GitHub answers the old API path with a 301 and
HttpClient follows it, so the check found release v1.7.3.21 and its five assets. But `DownloadPrefix` was
`https://github.com/JC-Fries-Studio/MicTune/releases/download/`, while every asset URL now reads
`https://github.com/JC-Fries-Studio/SoundSetup/releases/download/v1.7.3.21/...`, so `PickSetup` matched nothing and the
download step threw "The release v1.7.3.21 on GitHub has no SoundSetup Setup file".

- `Repo` is `"SoundSetup"` now, for the API path, the releases page and the primary download prefix.
- `DownloadPrefixes` accepts the SoundSetup path and the MicTune path, and `OwnDownload` is used by both `PickSetup` and
  `PickChecksum`, so a release published before the rename still updates an older install.
- Asset name matching is unchanged: `MicTune-` or `SoundSetup-` followed by a version and `-Setup.exe`.

## Filter build number

`MT_FILTER_VERSION` in `apo/MicTuneAPO.cpp` follows the app version, so the value the filter writes at start matches the
package it came in.
## Voice clean-up keeps the low end of your voice

Reported from a real voice: with voice clean-up on, the bass went away and the voice sounded congested.

What it was:

- The high-pass ran twice (two second-order sections at Q 0.7071), so it was fourth order, 24 dB per octave, and the
  Voice preset started at 80 Hz. That is about 6 dB down at 80 Hz and 24 dB down at 40 Hz, which removes the fundamental
  of a male voice (roughly 85 to 180 Hz) that carries its weight.
- The spectral noise cut was 10 dB. It works bin by bin, so it pulled down the low bins where room rumble sits as well,
  and its moving gains are what made the voice sound hollow and blocked up.

What changed:

- Voice preset: high-pass 50 Hz (about 1 dB down at 80 Hz, 3 dB at 60 Hz, still 24 dB per octave so rumble and desk
  bumps stay out), noise cut 6 dB instead of 10.
- Light: 50 Hz and 4 dB. Strong noise: 80 Hz and 12 dB.
- 50 Hz is a new choice in Customize voice clean-up.
- Saved settings that still carry the old preset numbers and were never edited by hand move to the new ones once, and the
  window says so. Values you set yourself are left alone.
- The old sound is still two clicks away: Customize voice clean-up, high-pass 80 Hz, noise cut 10 dB.

The equalizer and the compressor are off by default, so neither was cutting the low end. Choosing the "Voice" equalizer
preset adds its own 80 Hz low cut and a -3 dB cut at 300 Hz on top of the voice stage.

## Updating from 1.7.3.21 or earlier

The updater in 1.7.3.21 and every version before it still points at the old MicTune repository path, so those installs
cannot fetch this release on their own. Install 1.7.3.23 once by hand; auto-update works from then on.
