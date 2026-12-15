# SoundSetup 1.7.3.44

One fix, and it is the one that made 1.7.3.43 unusable. 1.7.3.43 is withdrawn: if you installed it, install this over it.

## After a stream restart, the filter could stop applying anything

Windows restarts a microphone stream whenever the device changes, the format changes or the audio service restarts, and
it locks the filter again when it does. 1.7.3.43 accepted that second lock and set the stream up again, which is what it
should do, but two things then went wrong together:

- The settings thread publishes the settings it reads, and it only publishes when they differ from the last ones it
  sent. A new thread was started for the restarted stream, but it compared against the previous thread's copy, decided
  nothing had changed, and published nothing. From then on the filter never applied a settings change again.
- The chain itself is built from those settings. When the restart happened before the first settings had ever been
  applied, the chain was built from nothing: flat equalizer, compressor off, gate off, no hum canceller, no voice
  clean-up. The app went on showing every stage switched on, and the microphone passed through untouched.

That is what he hit: sound went through, nothing was applied, and nothing in the app said so.

What this version changes:

- The filter no longer depends on the settings thread to build the chain. If no settings have arrived by the first
  block of a stream, the sound thread reads them itself, once, and builds the chain and the voice stage from them. A
  settings thread that never starts, or that is stuck, can no longer leave the chain doing nothing.
- A new settings thread always publishes its first reading, so a change made after a stream restart is applied again.
- The chain is not used for a block until it has been built, so a block that arrives before the settings can never be
  processed against an empty chain.

## diagnose.ps1 could not run

1.7.3.43's diagnose script did not parse at all: an apostrophe inside a quoted line ended the text early, and PowerShell
stopped with "Unexpected token 's' in expression or statement", followed by a cascade of missing brackets that hid
everything else. The wording is fixed, and the build now fails if any single-quoted string in that script holds an
apostrophe or does not close, so this cannot ship again.

## What did not change

The VST chain fixes from 1.7.3.43 are unchanged: the 32-bit host is in the portable zip, a plugin that kills its host
stops after three crashes without a minute of clean running, a stream restart sets the stream up again, and diagnose
prints the state of all four slots.
