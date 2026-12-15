# SoundSetup 1.7.3.19

## The status line waits for the window

1.7.3.18 stopped the filter status line being spoken at sign-in. This build also says it once when the user opens the
window himself:

- `StartupReport` keeps the text in `pendingStartReport` when the window is not usable (a hidden start), and announces it
  straight away through `AnnounceInBox` when it is (a start where he opened the app).
- `OnShown` announces the kept text once, through the Status box's UI Automation notification, and clears it.
- `AnnounceInBox` raises the box notification only: no Windows voice, no beep, no tray balloon.

So: nothing at sign-in, one announcement when he opens the window, and the cues he asks for (mute key, volume keys,
default device change) are unchanged.
