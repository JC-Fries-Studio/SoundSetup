MicTune 1.3.0
New: Voice clean-up. It cleans the microphone before the equalizer and compressor: a high-pass filter for rumble, de-click for mouth clicks, noise reduction for hiss and room noise, a noise gate for pauses, and a final limiter so you never clip. Presets: Off, Light, Voice (default), Strong noise, Custom.
Main window: "Voice clean-up" list (Alt+L) and "Customize voice clean-up" (Alt+Z), with every value and a "Turn voice clean-up off" button. Changes are heard right away.
Voice clean-up works with the Virtual cable method (the CABLE Input / CABLE Output pair of VB-CABLE). Equalizer APO's MicTune plugin does not have it. Test and Compare include it.
It adds about 19 ms of delay on top of the capture and playback buffers (estimate, not measured on a PC). With voice clean-up Off, the sound is the same as 1.2.3 plus 1.5 ms.
If voice clean-up ever fails inside the app, it switches itself off and plain sound goes on, and Status says so.
Not tested on a real Windows PC. The sound code passes 190 automatic checks on Linux; the new screens and the real microphone path have never run on Windows.
Installs over the old version and keeps your settings. The first start of 1.3.0 uses the Voice preset (change it in the Voice clean-up list).
