# SoundSetup 1.7.3.43

Five fixes, all of them about a plugin that cannot run being handled honestly: a 32-bit plugin never starting, a plugin
that crashes every time being restarted for ever, a stream restart leaving the filter with no settings thread, the window
saying the chain was running when it was not, and diagnose not being able to say which host a plugin needed.

## A 32-bit plugin could not start from the portable version

Reading the plugin's own PE header to choose between `MicTuneVstHost.exe` and `MicTuneVstHost32.exe` was already there
in 1.7.3.42; what was missing is the 32-bit host itself. The portable zip did not contain `MicTuneVstHost32.exe` at all,
so a portable install had nothing to start for a 32-bit plugin, and diagnose never said which host a plugin needed. Both
are fixed: the host is in the portable zip, and diagnose reads each slot's plugin file and prints the host that plugin
needs.

## A plugin that crashes every time was restarted for ever

Each slot runs its plugin in a host process of its own, so a fault costs the plugin and not the microphone. But the
restarts had no end: a plugin that faulted on every load was started again every three seconds for the whole session,
which is what Leet Delay did about thirteen times in two minutes.

A slot now counts its own consecutive crashes and stops after three. Only a real crash counts: a host that ends itself
because no block reached it for four seconds (a stream that stopped running, or one nobody is capturing) is not a
crash, and a host that could not be started at all keeps its own count. The count is cleared by unticking and reticking
the slot, by choosing the plugin again, by Try again, and by a minute of clean running. The decisions are in
`apo/mm_vst_slot.h` and `tests-linux/vst_slot_test.c` drives them.

The window now says plainly when a slot has stopped for good, and names the tick box as the way back.

## A stream restart left the filter with no settings thread

Windows asks for the filter's settings again when a stream restarts (a volume or mute change, a device switch), and it
does not always unlock first. The filter answered "already locked" and kept answering it, so the object never got a
second settings thread: no VST host, nothing in the logs, and the window still showing VST as on. A second lock is now
treated as what it is, a restart, and the stream is set up again with a fresh worker.

## The window and diagnose could not tell "off" from "never started"

The filter publishes a heartbeat (`LiveVstWorkerTicks`) that only moves while its settings thread is alive, written by
the filter for the active microphone and only while VST is on. Diagnose prints it, checks for `MicTuneVstHost32.exe`,
and reads the plugin bitness of all four slots, so the next report says which host each plugin needed.

## Under the hood

The safety buffer the filter compares against is rebuilt only when its size really changes, and a block reads the
pointer and its size once through a seqlock, so a re-lock can never hand a block a smaller buffer than the one it
measured. A re-lock that cannot stop the old worker in two seconds waits a bounded grace for it and, if it really is
still alive, refuses the lock rather than reporting a stream that has no worker.
