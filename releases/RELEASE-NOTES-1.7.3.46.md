# SoundSetup 1.7.3.46

One fix: the plugin host is no longer closed and reloaded every time the microphone stream ends, so the noise suppressor
no longer drops out and comes back when another app opens.

## The microphone no longer blips when another app opens

When a program opened the microphone, Windows ended SoundSetup's audio stream and started it again. Ending it made
SoundSetup close the plugin host, the separate process that runs the noise suppressor, and starting it again loaded the
plugin from scratch. That is the moment the sound disappeared and came back.

A stream that ends now keeps the plugin host for five seconds, and a stream that comes back inside that window reuses it:
nothing is reloaded, so there is no gap. If no stream comes back, the host closes itself and exits, so nothing is kept
running for ever.

A re-lock on the same format, which is what Windows does on a volume change, a device switch or another app opening the
stream, keeps the host as well. A stream that changes its rate or channel count still reloads the plugin, because the host
is opened at the stream's format and cannot follow a change.

## The end of a stream no longer holds the audio engine

Tearing a stream down used to wait for the plugin host to close, up to 20 seconds. That wait is gone: the host closes on
its own thread while the stream is already finished.

## The honest edge

If a plugin host is genuinely wedged and takes more than five seconds to close, that one stream can fail to start rather
than start with no processing, and the app will try again; if an app ever shows no microphone, close and reopen the app.

## What does not change

The latency SoundSetup reports to Windows, the audio itself, and the rule that a plugin slot which keeps failing is given
up after 32 late blocks.
