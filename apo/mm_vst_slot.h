/* 1.7.3.43: what the worker does with a slot that is not running, in one place so it can be tested as a branch rather
   than as source text. tests-linux/vst_slot_test.c drives this over a simulated minute and fails if any of it is wrong.

   Three things the first cut of 1.7.3.43 got wrong, and what this file does instead:

   1. The give-up had no state of its own. The slot set retryAt to 0xFFFFFFFF as a "never" marker, and the retry test
      (LONG)(now - retryAt) >= 0 is true for that value straight away, so a slot that had given up was reopened on the
      very next step: 55 host starts in 60 s where 1.7.3.42 did 7. The give-up is now a flag (gaveUp), and a slot that
      has given up never opens a host again.

   2. Lateness was counted as a crash. A host that missed 32 blocks in a row (about 320 ms, ordinary on a loaded
      machine) and a host that exited on its own heartbeat watchdog both went through the same counter, so three such
      episodes inside a minute of clean running stopped a plugin that had never faulted. Only a real process exit
      counts toward MMCHAIN_CRASH_LIMIT now; late blocks keep their own count and their own ladder and never give up.

   3. Nothing cleared the count. The app's Try again writes VstReloadSeq<n> and choosing a plugin writes VstPlugin<n>;
      the worker watches both for every slot (VstReadChain) and clears the count when either changes, which is what the
      window's text and this header's comment promise. Unticking and reticking the slot clears it too, through the
      not-wanted branch.
*/
#ifndef MM_VST_SLOT_H
#define MM_VST_SLOT_H

#include "mm_vst_chain.h"

/* what stopped a slot that was running.
   LATE: a late block. Not a fault: the sound is still there, the host answered nothing in time.
   EXIT: the host process ended through a crash, so its exit code is not zero.
   IDLE: the host ended itself, cleanly, with exit code 0 and its own cleanExit flag set. The host does that on purpose
   when no block has reached it for 4 s (apo/MicTuneVstHost.c, "no heartbeat from the APO for 4 s", then MarkCleanEnd
   and return 0), which is a stream that has stopped running: a locked stream nobody is capturing, a paused stream,
   push-to-talk between transmissions. Silence itself still sends blocks, so it does not do this. Counting these as
   crashes stopped a healthy plugin for good after three of them, which the second review measured: 10 s of sound, 10 s
   of no blocks, three starts, three crashes, a give-up at t=39 s, on a plugin that never crashed.
   Exit code 0 without that flag is a plugin calling exit(0) from its own code, and that IS a crash. */
enum { MMSTOP_LATE = 0, MMSTOP_EXIT = 1, MMSTOP_IDLE = 2, MMSTOP_REFUSED = 3 };

#define MMSLOT_BACKOFF_MS 3000u        /* after one stop: a new try in 3 s */
#define MMSLOT_BACKOFF_AFTER 6u        /* from the sixth stop of the same kind: one try per 30 s */
#define MMSLOT_BACKOFF_MAX_MS 30000u
#define MMSLOT_OK_TICKS 120u           /* 120 steps of 500 ms: a minute of clean running clears the count */

/* crashes and lates are what stopped a running slot; openFails is a host that could not be started at all, which never
   ran and so is not a crash either. All three are cleared by the same events: a slot that is not wanted, a minute of
   clean running, and the app's Try again or plugin chooser. */
typedef struct { unsigned crashes; unsigned lates; unsigned openFails; unsigned refusals; int gaveUp; int refused; } MMSlotCounts;

static void mmslot_clear(MMSlotCounts* c) { c->crashes = 0; c->lates = 0; c->openFails = 0; c->refusals = 0; c->gaveUp = 0; c->refused = 0; }

static unsigned mmslot_backoff(unsigned n) { return n >= MMSLOT_BACKOFF_AFTER ? MMSLOT_BACKOFF_MAX_MS : MMSLOT_BACKOFF_MS; }

/* A slot that was running has stopped. kind is MMSTOP_LATE, MMSTOP_EXIT, MMSTOP_IDLE or MMSTOP_REFUSED.
   Returns 0 = a new try follows after the backoff, 1 = the slot has given up for good (state 5), 2 = the host refused
   the block and this slot is not tried again (state 4, "could not start"), because the fault is a SoundSetup whose
   filter and host are from different builds, not a plugin. */
static int mmslot_on_stop(MMSlotCounts* c, int kind, unsigned now, unsigned* retryAt) {
    if (kind == MMSTOP_REFUSED) {
        /* The host refused the block it was given. That does not heal by starting it again at once: retryAt = 0 means
           "may open now" everywhere else, and the worker opened a host every 500 ms for ever (120 in a minute,
           measured). So it goes on the slow ladder, one try every 30 s: a version mismatch then costs one restart every
           30 s, and a transient failure (the section could not be mapped) heals by itself. refused is separate from
           gaveUp so the filter publishes "could not start" rather than "stopped for good". */
        c->refusals++;
        c->refused = 1;
        *retryAt = now + MMSLOT_BACKOFF_MAX_MS;
        return 2;
    }
    if (kind == MMSTOP_IDLE) {
        /* the host ended itself on purpose: count nothing, climb nothing, just open it again as for any other pause */
        *retryAt = now + MMSLOT_BACKOFF_MS;
        return 0;
    }
    if (kind == MMSTOP_EXIT) {
        if (!mmchain_should_retry(++c->crashes)) { c->gaveUp = 1; *retryAt = 0; return 1; }
        *retryAt = now + mmslot_backoff(c->crashes);
        return 0;
    }
    c->lates++;
    *retryAt = now + mmslot_backoff(c->lates);
    return 0;
}

/* A host that could not be started at all. It never ran, so it is not a crash: its own count, its own backoff, and the
   "could not start" state after three. Returns the state to publish (0 while trying, 4 could not start). */
static unsigned mmslot_on_open_fail(MMSlotCounts* c, unsigned now, unsigned* retryAt) {
    if (c->openFails < 1000) c->openFails++;
    *retryAt = now + mmslot_backoff(c->openFails);
    return c->openFails >= 3 ? 4u : 0u;
}

/* May this slot start a host on this step? A slot that gave up never may, whatever retryAt says. */
static int mmslot_may_open(const MMSlotCounts* c, unsigned now, unsigned retryAt) {
    if (c->gaveUp) return 0;
    if (retryAt == 0) return 1;
    /* the difference is taken as a signed 32-bit number: unsigned arithmetic wraps modulo 2^32, and on a 64-bit build a
       plain (long) cast of the wrapped value is a huge positive number, which would make every slot look due. */
    return (int)(now - retryAt) >= 0;
}

/* A slot that has run clean long enough forgets the stops before it, so a plugin that faulted once months ago is not
   three faults away from being stopped for ever. okTicks is the slot's count of consecutive running steps. */
static int mmslot_healthy(MMSlotCounts* c, unsigned okTicks) {
    if (okTicks < MMSLOT_OK_TICKS) return 0;
    c->crashes = 0; c->lates = 0; c->openFails = 0;
    return 1;
}

#endif
