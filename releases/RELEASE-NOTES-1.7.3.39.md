# SoundSetup 1.7.3.39

Fixes from an independent review of 1.7.3.38, in the order the review put them. The four HIGH findings are fixed and
each one has a test that can fail; the medium ones that touch the chain or the window are fixed too, and what is left is
listed at the end rather than quietly dropped.

## HIGH 1: the shared memory could be unmapped under the sound thread

`apo/mm_slot_guard.h` (new) is now the whole rule, used by both sides: the sound thread counts itself **in** before it
reads the slot, and the worker clears the slot **before** it reads the count. Both are interlocked, so there is no
interleaving where both sides pass. The sound path takes the slot with `mmguard_acquire` and releases it after the block;
`VstClose` uses `mmguard_close` and, if the sound thread is still inside, **does not unmap at all** and tries again on the
next step. `GetLatency` no longer touches the shared memory: it uses the worker's cached delay.

Evidence: `tests-linux/slot_guard_test.c`, two real threads, a slot opened and closed 5000 times: 8,192,929 blocks went
through it with no use after free, a closed slot is never acquired, and a close refuses to report success while the sound
thread is still inside.

## HIGH 2: teardown could free the object under the worker

`VstCloseAll` now asks all four slots to stop first, waits once for the counts to reach zero, and gives the host processes
one shared 1.5 s deadline instead of 1.5 s each (worst case was 6.4 s). The worker sets a `m_workerDone` event as its last
act, and `StopWorker` waits for that event, not for three guessed seconds.

## HIGH 3: a missed block was written over the block the plugin was reading

`mmvl_submit` returns `-1` and counts a miss when the previous request has not been answered, so `in`/`out` are never
touched while the host is inside `processReplacing`. The filter counts that miss the same way as a late answer, and a slot
that missed and then answered sets `resync`, which makes the worker reopen that slot clean: the plugin's own delay line is
no longer a block behind for the rest of the stream.

Evidence: `tests-linux/link_thread_test.c`, a host thread that sits inside the plugin for 3 ms while the sound side polls
for 1 ms: 300 blocks were refused in flight, the plugin never saw a torn block, every used answer belonged to its own
block, 400 misses were counted, and once the host kept up again 100 of 100 blocks came back.

## HIGH 4: the parameter-properties struct was not VST2's

`MMV2ParamProps` is now VST2's `VstParameterProperties` field for field: five floats, then `flags` at offset 20, then
`shortLabel[8]`, then the integer steps at 40 and 44, 92 bytes in all, with `_Static_assert` on every offset. That is why
1.7.3.38 reported every real plugin's parameters as continuous (it read `flags` out of the first float, the parameter's
minimum): a switch took dozens of presses to flip and a stepped control moved in hundredths.

Evidence: the test plugin now answers `effGetParameterProperties` the way a real plugin does, and `tests-linux/vst2_test.c`
reads it back through the host's own code: a continuous parameter with `fMax` 1.0 and the label "Level", a switch with
`stepInteger` 2 and the label "Swap", and the struct size 92.

## MEDIUM, fixed

- 5: the budget is divided by the number of **running** slots, not by the number of places in the chain, so one plugin in a
  four-place chain gets the whole millisecond instead of a quarter.
- 6: the worker's first chain step runs at once instead of after 500 ms, so a host has loaded its plugin before the engine
  asks for the latency.
- 7: the VST window raises its own automation notification as well as the app's status line, so the parameter list is
  announced from the window that has the focus.
- 8: the plugin-text announcement is tied to its slot and only speaks when the host has actually reported a new value; it
  also gives up after 3 s instead of clearing on a stale read.
- 9: Enter no longer speaks the value twice.
- 10: `ChainLatencyMs` counts only plugins that are in the chain and switched on.

## LOW, fixed

- the window names `C:\ProgramData\MicTune\plugins`, not `SoundSetup\plugins`;
- the device cache releases the endpoints it replaces instead of leaking a COM reference per rebuild;
- a plugin file that cannot be opened says so in the log instead of silently answering "64-bit";
- a block too big to send is counted instead of dropped in silence;
- clearing slot 1 also clears the old unsuffixed crash marker;
- the chain's per-slot numbers are still measured and reported as before.

## Not fixed, and why

- 11 (pid reuse in the volume cache): the cache is keyed on the process id with a 30 s life. Keying it on something that
  cannot be reused means opening the process again, which is the cost the cache exists to avoid. I have not changed it.
- 12 (a volume press can block the UI thread while the audio thread is busy): the press still goes through the audio
  thread's queue. That thread now does a few milliseconds of work per press, so the wait is short, but it is still a wait.
  Changing it means giving the Core Audio objects a thread of their own, which is a bigger change than this build.
- The host still writes its info file during the first blocks after a plugin loads; that is on the host's own thread, not
  the sound path.

## Measured

- App test suite: 688 checks, all pass.
- C tests, all run by `build-release.sh` on every build: `slot_guard_test` (threads, 8.2M blocks), `link_thread_test`
  (threads, slow host), `chain_test` (two plugins, 960 samples = 20.0 ms), `vst2_test` (real plugin, parameter
  description), `vst_link_test`, `preset_test`, `voice_test`, `hum_test`, `apo_glue_test`.
- The filter builds at 456,704 bytes.
