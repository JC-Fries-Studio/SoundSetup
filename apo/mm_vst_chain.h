/* MicTune chain logic (1.7.3.41). The decisions the filter makes for every block, taken out of the audio callback so
   they can be tested: how much of the block budget each slot gets, and what a submitted block turned into.

   These were source-text assertions before ("the filter contains VstPollDone"), which cannot fail unless the text
   changes. Here they are numbers, and tests-linux/chain_logic_test.c fails if any of them is wrong. */
#ifndef MM_VST_CHAIN_H
#define MM_VST_CHAIN_H

/* 1.7.3.39: the whole chain gets the same budget one plugin used to have, in performance-counter ticks. */
static long long mmchain_budget(long long freq, int wait_ms) {
    if (freq <= 0) return 0;
    if (wait_ms < 0) wait_ms = 0;
    return freq * (long long)wait_ms / 1000;
}

/* 1.7.3.39: the deadline for the slot that has just been submitted. The budget is shared between the slots that are
   RUNNING, not between the places the chain has: one plugin in a four-place chain gets the whole budget, and two running
   plugins get half each, in the order they are submitted. A deadline never moves backwards and never passes the end of
   the budget, so the sound thread can never be held past it. */
static long long mmchain_deadline(long long t0, long long budget, int turned, int running) {
    if (running < 1) running = 1;
    if (turned < 1) turned = 1;
    if (turned > running) turned = running;
    long long end = t0 + budget * (long long)turned / (long long)running;
    long long last = t0 + budget;
    return end > last ? last : end;
}

/* what one submitted block came to */
enum {
    MMCHAIN_SKIP = 0,        /* nothing was submitted (slot closed, plugin not loaded, or the block did not fit) */
    MMCHAIN_USED = 1,        /* the host answered for this block and the answer is in the sound */
    MMCHAIN_MISS_LATE = 2,   /* submitted, but no answer inside the deadline: the dry sound is kept, one miss counted */
    MMCHAIN_MISS_INFLIGHT = 3, /* refused: the host is still on the previous block. One miss counted, sound untouched */
    MMCHAIN_RESYNC = 4,      /* answered, but the slot had missed before: the plugin's delay line is a block behind, so
                                the slot has to be reopened before its sound can be trusted again */
};

/* q is what mmvl_submit returned: >0 submitted, 0 too big or not applicable, <0 in flight. got is what mmvl_collect
   returned (1 used). missesBefore is the slot's consecutive-miss count before this block. */
static int mmchain_verdict(int q, int got, unsigned missesBefore) {
    if (q < 0) return MMCHAIN_MISS_INFLIGHT;
    if (q == 0) return MMCHAIN_SKIP;
    if (!got) return MMCHAIN_MISS_LATE;
    return missesBefore > 0 ? MMCHAIN_RESYNC : MMCHAIN_USED;
}

/* 1.7.3.48: the wait budget he can set, in milliseconds, and the clamp that makes any value safe.
   MMCHAIN_WAIT_AUTO (0) is automatic: today's rule, a third of the block capped at 3 ms, and the default. A value he sets
   himself is 1 to 5 ms. The app writes VstWaitMs, but anything can write that key, so the filter clamps what it reads
   rather than trusting it: an absent value or a zero is automatic, every value above the ceiling is the ceiling. What the
   filter then uses is the smaller of that and half the block period, with a 1 ms floor by mmvl_budget_ms_set: on a block
   shorter than 2 ms the floor is what the wait is, so the wait can be more than half of such a block. Tested as a property
   in tests-linux/chain_logic_test.c. */
#define MMCHAIN_WAIT_AUTO       0
#define MMCHAIN_WAIT_MIN_MS     1
#define MMCHAIN_WAIT_MAX_MS     5
static int mmchain_wait_ms(unsigned raw) {
    /* 1.7.3.48: taken as the unsigned DWORD it is, so 0x80000000 cannot arrive as a negative number and read as automatic:
       every value above five is five, and only the sentinel and a zero mean automatic. */
    if (raw == 0xFFFFFFFFu) return MMCHAIN_WAIT_AUTO;   /* the value is not there at all */
    if (raw == 0) return MMCHAIN_WAIT_AUTO;
    if (raw > MMCHAIN_WAIT_MAX_MS) return MMCHAIN_WAIT_MAX_MS;
    return (int)raw;
}

/* 1.7.3.47: how many counts arrived since the last publish, so a figure shown under "last ten seconds" is that window
   and not the life of the slot. A counter that went backwards means the slot was reopened (the client is zeroed when a
   slot opens), so the window starts again from what it has now instead of underflowing to a huge number. */
static unsigned mmchain_delta(unsigned now, unsigned before) { return now >= before ? now - before : now; }

/* 1.7.3.43: a plugin that kills its host is contained by the host being a process of its own, but the retry ladder had no
   end: a plugin that faults every time it was loaded was started again every three seconds for ever (his Leet Delay did
   this about thirteen times in two minutes, and nothing told him). The host's own "two crashes in a row" block cannot
   catch it, because a fault while the sound runs happens after the load, and the load's marker is cleared once the plugin
   reports ready. So the slot counts its own consecutive crashes and stops after this many.
   Only a real host process exit counts: late blocks have their own count and never reach this limit.
   The count is cleared in three places, all of them in the worker: a slot that is not wanted (unticked, or out of the
   chain), a slot that has run clean for a minute, and a slot whose VstReloadSeq<n> or VstPlugin<n> changed, which is what
   the app's Try again and its plugin chooser write. The decisions themselves are in apo/mm_vst_slot.h and are tested as a
   branch in tests-linux/vst_slot_test.c; this limit is the number they use. */
#define MMCHAIN_CRASH_LIMIT 3
static int mmchain_should_retry(int crashesInARow) { return crashesInARow < MMCHAIN_CRASH_LIMIT; }

#endif
