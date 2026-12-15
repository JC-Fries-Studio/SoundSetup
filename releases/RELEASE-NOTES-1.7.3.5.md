# MicTune 1.7.3.5

Volume keys release. The sound is the same as 1.7.3.4.

## Volume keys, from any program

- `Windows+F4` and `Windows+F3`: louder and quieter for the app in front. MicTune takes the window in front, finds that program's audio session, and moves its volume one percent per press.
- `Ctrl+Windows+F4` and `Ctrl+Windows+F3`: louder and quieter for the main output, the default playback device.
- Every press is spoken through the same speech path as the mute cue: NVDA, then JAWS, then the Windows voice, then a beep. It says the app and the new level, for example "Chrome 70 percent" or "Main volume 40 percent".
- When the program in front has no audio session, it says so plainly ("Chrome is not playing any audio") instead of doing nothing.
- Each key is registered on its own with `RegisterHotKey` (`MOD_WIN`, and `MOD_WIN|MOD_CONTROL`). If another program already holds one of them, MicTune says which keys it could not take, and the other keys keep working.

## Not changed

- The microphone path, the filter DLL, the equalizer, the compressor and the voice clean-up are untouched. The volume keys never go through MicTune's sound processing: they change other programs' sessions and the device volume, so the sound cannot change.

## New files

- `src/VolumeKeys.cs`: the percent step, the spoken wording and the session choice. Plain data, tested without Windows.
- `src/VolumeHotkeys.cs`: the four registrations on their own hidden window.
- `src/Volume.cs` content lives in `src/Audio.cs` (the app keeps every Core Audio call in that file, on the audio thread).

## Not tested

- Nothing here has been run on Windows. The keys, the sessions and the spoken lines were built and tested on Linux; the sound path is unchanged.
