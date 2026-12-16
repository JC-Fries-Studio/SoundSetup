# SoundSetup 1.7.3.47

Two numbers, so you can see what your plugins cost instead of guessing at it: how much of the sound they handled, and how
long each one took to answer. Nothing about the audio changed.

## How much of the sound the plugins handled

The VST window and diagnose now say how many blocks went through the plugins unprocessed and what share of the total that
was, in one sentence:

> Of 1,254,484 blocks through the plugins, 27,939, 2.2 percent, went through unprocessed because a plugin did not answer
> in time, which can be heard as roughness in the sound.

It names the cause, not you. Below one percent it says the share is normally not audible, at five percent and up it says
the plugin is too heavy for the block size the app runs, and with no misses at all it says none of the blocks went through
unprocessed.

It also says which kind of miss they were, because the two mean different things. A block can overrun the deadline: the
plugin answered, just too late for that block. Or the block could not be handed over at all, because the host was still
working on the one before: that plugin is more than a whole block behind, and that is the worse of the two.

## How long a plugin takes to answer

For each slot the VST window and diagnose say how long the plugin took to answer: the time half the blocks came in under,
and the time 99 percent of them came in under, over the last ten seconds.

## What these numbers cannot tell you

- The times are approximate: they are read from buckets, so one can overstate the real time by up to a fifth.
- They only cover the blocks a plugin actually answered. So they can tell you whether a plugin fits inside the wait
  budget, and they can never tell you how far over it was when it did not: a block that missed leaves no time to report.

## What does not change

The audio itself, which was compared sample for sample with 1.7.3.46 and came out identical, the 3 ms wait budget at a
10 ms block, and every setting you already have.
