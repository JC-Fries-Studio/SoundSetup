# SoundSetup 1.7.3.45

One fix: the VST chain gives a plugin longer to answer before its block is dropped.

## A stereo plugin that needs a little longer no longer crackles

The chain waited a fixed 1 ms for the plugin to answer. A stereo noise suppressor such as RNNoise needs most of a
millisecond per block on a loaded laptop, so blocks came back late, and a block that comes back late is replaced by the
unprocessed sound for that block: heard as crackle.

The wait is now up to max(1 ms, a third of a block), at most 3 ms. For a 10 ms block, which is what a 48 kHz stream
usually runs, that is 3 ms instead of 1 ms, three times what it was. A short block never gets a wait longer than a third
of itself, and the floor is 1 ms.

What it costs, plainly: while a plugin is late, the sound thread spins for that time, up to that limit, on one core.

What does not change: the latency SoundSetup reports to Windows (this is a wait budget, not buffering, so nothing is held
back), the audio itself, and the rule that a slot which keeps failing is given up after 32 late blocks.
