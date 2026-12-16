# SoundSetup 1.7.3.48

The wait budget is yours to set: how long the sound thread waits for a plugin before it gives up on that block and keeps
the unprocessed sound.

## What the budget is

When the sound goes through a plugin, SoundSetup hands it the block and waits for the answer, but never for ever. Past the
budget it keeps the dry sound for that block and counts a miss, which is the share the window and diagnose have been
reporting since 1.7.3.47. Until now that budget was fixed: a third of a block, and never more than 3 ms. At a 10 ms block
that is 3 ms.

## What you can set

The VST window has a new choice, Wait budget: Automatic, or 1 to 5 milliseconds.

- Automatic is what it does today: a third of a block, never more than 3 ms. Leaving it alone changes nothing at all.
- A number you set is used as it is, but the wait is the smaller of that and half a block, and never below 1 ms. On a
  short block the filter uses less than you asked, and the line under the box says so instead of letting you think you got
  it. Below a 2 ms block the 1 ms floor is the limit, so the wait there can be more than half the block.
- It takes effect within about half a second. The line under it also says how the wait is shared out: every running slot
  gets an equal share of it, and because the slots run in chain order a slot's deadline is its own share plus whatever the
  earlier slots left unused, so the last slot can have the whole wait. That is the room to read a slot's miss count
  against.

## Raising it can help, and it can hurt

While a plugin is late, the sound thread is waiting for it, and the plugin is working on the same machine. A larger budget
gives a plugin that is nearly fast enough the room to answer, and the miss share falls. On a machine with no spare core the
waiting thread competes with the very plugin it is waiting for, so a larger budget can also make the misses worse. There
is no number that is right for every machine: the miss share in the same window is how you tell which way it went.

## What the tests do and do not cover

The comparison against 1.7.3.47 runs the whole audio path with the plugin chain switched off: no test scenario names a
chain or a plugin, so nothing exercises the budget arithmetic end to end. That the automatic setting gives exactly the
previous behaviour is proved by the arithmetic test over every block size and rate, not by that comparison.

## What does not change

The sound itself, the chain, its latency, and every setting you already have. The waiting code is the same code it was;
only the number it is given has become yours.
