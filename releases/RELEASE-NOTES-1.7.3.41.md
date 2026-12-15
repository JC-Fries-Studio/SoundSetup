# SoundSetup 1.7.3.41

A batch of fixes from two reviews: the pass-2 review of 1.7.3.40 and an independent regression review of the older code.
Each fix has a test that fails when the fix is removed, except where noted as not testable on this machine.

## The VST parameter struct was the wrong struct, and that was my mistake

1.7.3.39 made `MMV2ParamProps` "VST2's VstParameterProperties field for field", following a layout given to me in review.
I applied it without opening the SDK's own header, and the layout was wrong. This release corrects my mistake; it is not
a fresh discovery.

The struct the SDK defines in `aeffectx.h` (VST 2.4, `pluginterfaces/vst2.x`) is 152 bytes, with `stepFloat` at 0,
`label` at 12, `flags` at 76, `minInteger` at 80, `maxInteger` at 84, `stepInteger` at 88, `largeStepInteger` at 92,
`shortLabel` at 96, `displayIndex` at 104 and `categoryLabel` at 112. The 1.7.3.39 struct was 92 bytes with `flags` at 20.
A plugin that filled in the real struct therefore wrote 60 bytes past the host's stack local in `MicTuneVstHost.exe`,
which presents as a host crash, then the retry ladder, then "this plugin stopped the host twice in a row" blaming the
plugin for our bug. The kind detection was also reading `flags` out of the label text.

Now: the struct is copied field for field from the header, every offset and the size are `_Static_assert`ed, the test
plugin writes the struct as raw bytes at the SDK's offsets rather than through our struct, and `vst2_test` keeps a canary
after the host's buffer, so a wrong layout fails the test instead of corrupting the stack. Measured: 0 failed, including
"the plugin's 152-byte write stays inside the host's struct" and "the struct is 152 bytes, not the 92 it was".

## The VST chain

- **A slot's live count read the shared block without counting itself in.** `APOProcess` checked the ready flag and then
  dereferenced the shared memory, so the worker could close and unmap between the two. It now goes through
  `mmguard_with` (count in, read, count out). Test: `slot_guard_test` has the worker try to close the slot from inside
  the guarded read and it is refused; the same read with nobody counted in is caught by the same check, so the test can
  fail.
- **Teardown waits with a bound above the real worst case, checks the answer, and does not free the object if the
  worker is still inside it.** The arithmetic: one worker step can close all four slots (the not-wanted, the resync and
  the dead/failed branches each do), and one close is up to 100 ms of guard wait plus 1500 ms of process wait, so 6.4 s;
  the stop path then gives the four processes one shared 1.6 s. That is 8.0 s before any registry read or plugin start,
  so the wait is 20 s. If the worker still does not come back, the object is leaked on purpose: the destructor keeping
  only the scratch buffer was not enough, because the destructor itself runs from the release that frees the object, so
  the worker kept using freed memory, which is the crash this batch exists to remove. No second worker may start, and a
  later start says so once in the log and shows the slots as "could not start" instead of leaving a silently dead chain.
  The cost, and it is deliberate: the final Release can now block the thread Windows is tearing the stream down on for
  up to 20 seconds before it gives up. That is the trade taken against freeing memory a running thread is still using,
  which takes the whole audio service down.
  **Not tested here:** the wait needs Windows threads and a real host process, so this is source-level only.
- **The clean reopen after a missed block is rate limited to one per 30 seconds per slot.** The host clears its ready
  flag for a whole parameter-apply block, so arrowing through the parameter list could unload and reload the plugin
  about one time in ten. **Not tested here** (needs a real miss): source-level only.
- **A slot whose close times out is no longer opened over.** If the guard close did not get the slot back, the open
  branch would overwrite the mapping and handle pointers and lose the old ones. The close is now retried first and the
  open waits.
- **A plugin that hangs inside its own load no longer leaves the slot silently dry.** After eight seconds the slot
  reports that it could not start instead of reading as running.
- **A slot that fails while it is running is now shown as failed.** The window read the host's report file, which is only
  written on load. The filter now publishes each slot's live state (`LiveVstSlot1` to `LiveVstSlot4`) and the window
  prefers it. The state is cleared to 0 for a slot that is not wanted, for all four when the chain is off, and at
  Initialize, so a slot that was removed does not keep promising a retry and a fresh session does not report a failure
  that has not happened. It is not gated on the report file, because a plugin that hangs on its very first load never
  writes one. Test: `StateText` with a live state of 3 or 4 says "stopped working while the microphone was running" or
  "could not start" and never "is loaded", including with no report file at all.
- **The VST window announces a value once, not twice.** It raised on the form and through the main window's status box.
  It now raises on the form only while it has the focus.
- **The three-second give-up after a parameter change**: `TickCount64` was stored in an `int`, so it wrapped every 49.7
  days and fired immediately for half of each cycle, and a pending say survived a slot switch. It is a `long` now and the
  pending say is cancelled on a slot switch and on close.
- **The pid cache refreshes its own time** when the start-time check passes, so a press does not open a process handle
  per session again after the first second. The pid-reuse decision is still measured from when the process was read.
- **The filter retries every slot, not only slot 1.** Checked against the worker loop, which walks all four slots and
  keeps a per-slot retry time: the pass-2 finding does not reproduce, so nothing was changed for it.

## The filter and the cable

- **Stages: bit 4 gates the chain again.** Since 1.7.3.32 the bit cleared `chainOn`, which the sample loop no longer
  reads, so with Stages 4 the equalizer, S-boost, compressor and hum canceler all still acted on the sound while the
  field said 0 passes it through. The rule now lives in `apo/mm_stages.h`, the APO and the tests apply the same one, and
  it clears the stage switches themselves so the delay does not move. Measured through the real sample loop with a
  +12 dB equalizer and a 12 dB S-boost: peak 0.100 with Stages 0 (the input is 0.100), 0.398 with Stages 4 and 0.398
  with 7.
- **The app's volume is applied in the same place on both paths**: after the voice clean-up and before the equalizer.
  On the cable it used to be inside the mono mix, before the clean-up, so the volume changed what the gate and the noise
  reducer saw. Measured at 400 percent: a -60 dBFS hiss comes out at RMS 1.27e-4 (the gate closes on it) against
  4.00e-3 with the old order; at 100 percent both paths give the same sample.
- **The volume is divided out of the S-boost detector**, in the filter and in the app, along with the preamp that was
  already divided out. Measured through the chain: a -50 dBFS hiss at 400 percent gives +0.00 dB of boost as configured
  and +12.00 dB with `det_gain` forced back to 1.0, so the check fails if the division is removed; a -20 dBFS 6 kHz tone
  still gets its full 12 dB.
  **Where the numbers disagree:** the review said a -60 dBFS hiss reaches the detector at -48 dBFS, above the -52 dBFS
  gate. Measured with `tests-linux/sib_probe.c`, the boost switches on at -54 dBFS and above without the division and
  only at -40 dBFS with it, so the review's example is about 6 dB off. The defect is real at the levels in between; the
  figure in the review is not.

## The app

- **The mute hotkey's failure message** pointed at "Mute hotkey (Alt+R and Alt+1)", a window that no longer sets keys. It
  now points at Keyboard shortcuts (Alt+0).
- **The volume keys' wait is bounded.** `VolumeThread.Invoke` waited with no timeout, so a stuck volume thread hung the
  window. It now gives up after five seconds and throws, which the caller already turns into "Cannot change the volume".
  Test: a never-completing task times out, a finished one still returns its value.
- **Plugin copies no slot uses are removed at start**, and the count is reported in the status box. When not one slot
  name can be read (the key is missing or a read failed) it does nothing at all: that is not evidence that nothing is in
  use, and emptying the folder of imported plugin files is the one outcome that must never happen. Tested both ways.
- **An empty `VstChain` next to a `VstPlugin` is repaired** to slot 1 instead of being left alone, which is the state a
  slot removal left behind because the old single-plugin values are kept for rollback.
- **`SetSlotParam` merges into the unsuffixed `VstParams` for slot 1**, which is the value `SlotParams` reads, so a save
  no longer drops what an older build had written.
- **The Core Audio thread guard sees property-access calls.** The test that requires every Core Audio call to happen
  after its thread's `EnsureOn()` only recognised objects being made, so `session.SimpleAudioVolume` and friends were
  invisible to it. Those members are part of the rule now, and the check passes. The 1.7.3.6 test that said "all on the
  audio thread" now says what is true since 1.7.3.40: the volume path is on its own thread.

## The installer

- **Uninstall removes what it owns.** It deleted the plugin copies, the VST report and crash files (plain and per slot)
  and the filter log from `%APPDATA%\SoundSetup`, where none of them live; they are all in `%ProgramData%\MicTune`. It now
  removes those, deletes that folder recursively, and deletes `HKLM\SOFTWARE\JCFriesStudio\MicTune`, which every earlier
  uninstall left behind. **Not tested here:** NSIS paths on Windows.
- **One `nsExec` result had no `Pop` and the next was popped twice**, so the installer stack was out of step for the rest
  of the uninstall. Every result is popped once now. The same imbalance was in the install side's `CloseSoundSetup`
  (three results, two pops), which left a value on the stack for the rest of the install; that is fixed too.

## Not done in this batch

- The first-step change that would give the engine the chain latency: a dead end, as agreed, because Windows may ask
  before `LockForProcess`. Nothing else from either review is left open.

## Testing

`tests/` (the app) passes in full. `vst2_test`, `slot_guard_test`, `apo_glue_test`, `chain_logic_test`, `chain_test`,
`hum_test` and `preset_test` all report 0 failed, and `sh apo/build-apo.sh` builds `MicTuneAPO.dll` with no errors.
Named as untested on Windows: the StopWorker wait and the reopen-clean rate limit (source-level only), the uninstaller's
paths, and every path that needs a real audio session, a real plugin or a real host process.
