/* 1.7.3.43: the slot retry rule as a branch, driven over a simulated minute.
   Build: gcc -O2 -Wall -o vst_slot_test vst_slot_test.c

   The first cut of 1.7.3.43 was tested by asserting that a source file contained a call, which passed while the branch
   it guards was wrong in three ways. This file runs the branch itself: a slot is opened, its host dies or misses, and
   the step loop is the same one apo/MicTuneAPO.cpp runs (VstWorkerStep), with the decisions taken from
   apo/mm_vst_slot.h. Three models are compared so the numbers can be checked against a real one:

     shipped  - 1.7.3.42: a 3 s retry that becomes 30 s after six tries, and no give-up at all.
     reviewed - 1.7.3.43 as the independent review measured it: a give-up that wrote 0xFFFFFFFF into retryAt and was
                reopened on the next step.
     fixed    - this batch: a real give-up, and lateness kept apart from a process exit.
*/
#include <stdio.h>
#include "../apo/mm_vst_slot.h"

static int fails = 0;
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }

/* one slot's step loop, at the worker's 500 ms cadence */
typedef struct {
    unsigned now;            /* ms */
    int running;
    unsigned okTicks;
    unsigned opens;
    unsigned tries;          /* the shipped and reviewed models count here */
    unsigned retryAt;
    MMSlotCounts counts;     /* the fixed model counts here */
} Sim;

static void sim_reset(Sim* s) { s->now = 0; s->running = 0; s->okTicks = 0; s->opens = 0; s->tries = 0; s->retryAt = 0; mmslot_clear(&s->counts); }

/* what a running host does on this step: 0 runs on, 1 the process exits, 2 too many late blocks, 3 ends itself */
enum { HOST_RUNS = 0, HOST_EXITS = 1, HOST_LATE = 2, HOST_IDLE = 3 };

/* model: 0 shipped 1.7.3.42, 1 reviewed 1.7.3.43, 2 fixed */
static void sim_step(Sim* s, int what, int model) {
    if (s->running) {
        if (what == HOST_RUNS) {
            if (s->okTicks < MMSLOT_OK_TICKS) s->okTicks++;
            if (model == 2) mmslot_healthy(&s->counts, s->okTicks);
            else if (s->okTicks >= MMSLOT_OK_TICKS) s->tries = 0;
            return;
        }
        s->running = 0; s->okTicks = 0;
        if (model == 2) {
            mmslot_on_stop(&s->counts, what == HOST_EXITS ? MMSTOP_EXIT : what == HOST_IDLE ? MMSTOP_IDLE : MMSTOP_LATE, s->now, &s->retryAt);
        } else if (what == HOST_EXITS) {
            s->tries++;
            /* the reviewed 1.7.3.43 wrote a "never" marker and nothing remembered that it had given up */
            if (model == 1 && s->tries >= MMCHAIN_CRASH_LIMIT) s->retryAt = 0xFFFFFFFFu;
            else s->retryAt = s->now + (s->tries >= 6 ? 30000u : 3000u);
        } else {
            s->tries++;
            s->retryAt = s->now + (s->tries >= 6 ? 30000u : 3000u);
        }
        return;
    }
    int may;
    if (model == 2) may = mmslot_may_open(&s->counts, s->now, s->retryAt);
    else may = s->retryAt == 0 || (int)(s->now - s->retryAt) >= 0;   /* the retry test as reviewed */
    if (may) { s->opens++; s->running = 1; s->okTicks = 0; }
}

/* run the loop for `seconds` from where it is now, with a host that does `what` on the step after it opens */
static void sim_run(Sim* s, unsigned seconds, int what, int model) {
    unsigned end = s->now + seconds * 1000u;
    while (s->now < end) { sim_step(s, s->running ? what : HOST_RUNS, model); s->now += 500u; }
}

/* wait for the slot to open (the retry time has to pass), then have its host do `what` on that step */
static void sim_stop_after_open(Sim* s, int what, int model) {
    int guard = 0;
    while (!s->running && guard++ < 4000) { sim_step(s, HOST_RUNS, model); s->now += 500u; }
    sim_step(s, what, model);
    s->now += 500u;
}

int main(void) {
    /* 1. the shipped build, for the number the review measured: 7 host starts in a minute of a plugin that faults */
    Sim s; sim_reset(&s); sim_run(&s, 60, HOST_EXITS, 0);
    printf("    1.7.3.42: %u host starts in 60 s of a plugin that faults every time\n", s.opens);
    Check(s.opens == 7, "1.7.3.42 restarts a plugin that faults every time 7 times in 60 s (the review's figure)");

    /* 2. the branch as reviewed: the give-up marker is a time that has already passed, so it reopens at once */
    sim_reset(&s); sim_run(&s, 60, HOST_EXITS, 1);
    printf("    1.7.3.43 as reviewed: %u host starts in 60 s\n", s.opens);
    Check(s.opens >= 30, "the reviewed give-up reopened the slot on the next step: at least 30 starts in 60 s, not 3");
    Check(s.opens > 7, "the reviewed give-up restarted more often than 1.7.3.42 did, which is the regression the review measured");

    /* 3. the fixed branch: three starts, then nothing, however long the stream runs */
    sim_reset(&s); sim_run(&s, 60, HOST_EXITS, 2);
    printf("    1.7.3.43 fixed: %u host starts in 60 s\n", s.opens);
    Check(s.opens == 3 && s.counts.gaveUp, "a plugin that faults every time is started exactly three times in 60 s, then the slot gives up");
    sim_run(&s, 600, HOST_EXITS, 2);
    Check(s.opens == 3, "a slot that gave up does not open a host again in the next ten minutes");

    /* 4. and it does not reopen because retryAt happens to look like a time that has passed */
    {
        MMSlotCounts c; unsigned retryAt;
        mmslot_clear(&c);
        mmslot_on_stop(&c, MMSTOP_EXIT, 1000, &retryAt);
        mmslot_on_stop(&c, MMSTOP_EXIT, 5000, &retryAt);
        int gaveUp = mmslot_on_stop(&c, MMSTOP_EXIT, 10000, &retryAt);
        Check(gaveUp == 1 && c.gaveUp == 1 && !mmslot_may_open(&c, 10000, retryAt) && !mmslot_may_open(&c, 0xFFFFFFFFu, retryAt),
              "the third crash in a row is a give-up, and no time value at all makes a given-up slot open");
        retryAt = 0xFFFFFFFFu;   /* the marker the reviewed branch wrote */
        Check(!mmslot_may_open(&c, 20000, retryAt), "the reviewed branch's 0xFFFFFFFF marker no longer opens a slot that gave up");
        Check(!mmslot_may_open(&c, 20000, 0), "a given-up slot with no retry time is still not opened");
    }

    /* 5. lateness is not a crash: it never gives up, and it keeps its own ladder */
    sim_reset(&s); sim_run(&s, 60, HOST_LATE, 2);
    printf("    late blocks only: %u host starts in 60 s, crashes %u, late stops %u, gave up %d\n",
           s.opens, s.counts.crashes, s.counts.lates, s.counts.gaveUp);
    Check(s.counts.crashes == 0 && !s.counts.gaveUp, "a slot that only misses blocks never counts a crash and never gives up");
    Check(s.opens == 7, "late blocks stay on the 3 s ladder (7 starts in 60 s), the same as 1.7.3.42");
    sim_run(&s, 300, HOST_LATE, 2);
    Check(!s.counts.gaveUp && s.counts.lates >= 8, "five more minutes of late blocks still do not stop the slot");

    /* 6. the two counts do not add up: two crashes and any number of late stops are still not three crashes */
    sim_reset(&s);
    { int i; for (i = 0; i < 2; i++) sim_stop_after_open(&s, HOST_EXITS, 2); }
    { int i; for (i = 0; i < 5; i++) sim_stop_after_open(&s, HOST_LATE, 2); }
    printf("    mixed: crashes %u, late stops %u, gave up %d\n", s.counts.crashes, s.counts.lates, s.counts.gaveUp);
    Check(s.counts.crashes == 2 && s.counts.lates == 5 && !s.counts.gaveUp,
          "two process exits and five late stops do not add up to a give-up: the two are counted apart");
    sim_stop_after_open(&s, HOST_EXITS, 2);
    Check(s.counts.gaveUp == 1, "the third process exit is the one that gives up, late stops or not");

    /* 7. a minute of clean running forgets the crashes, so a plugin that faulted long ago is not stopped for ever */
    sim_reset(&s);
    { int i; for (i = 0; i < 2; i++) sim_stop_after_open(&s, HOST_EXITS, 2); }
    sim_run(&s, 70, HOST_RUNS, 2);
    Check(s.counts.crashes == 0 && s.counts.lates == 0 && !s.counts.gaveUp, "a minute of clean running clears the count");

    /* 8. Try again: the app writes VstReloadSeq, the worker clears the count, and the slot gets its three tries again */
    sim_reset(&s); sim_run(&s, 60, HOST_EXITS, 2);
    Check(s.counts.gaveUp == 1, "the slot gave up before Try again is pressed");
    mmslot_clear(&s.counts); s.retryAt = 0; s.running = 0; s.okTicks = 0;   /* what VstReadChain does on a new VstReloadSeq */
    unsigned before = s.opens;
    sim_run(&s, 60, HOST_EXITS, 2);
    printf("    after Try again: %u more host starts\n", s.opens - before);
    Check(s.opens - before == 3 && s.counts.gaveUp, "Try again clears the count, and the slot is tried three times again");

    /* 9. a slot that is unticked and reticked goes through the same clear (the not-wanted branch calls mmslot_clear) */
    {
        MMSlotCounts c; unsigned retryAt = 0;
        mmslot_clear(&c);
        mmslot_on_stop(&c, MMSTOP_EXIT, 1, &retryAt);
        mmslot_on_stop(&c, MMSTOP_EXIT, 2, &retryAt);
        mmslot_on_stop(&c, MMSTOP_EXIT, 3, &retryAt);
        mmslot_clear(&c);
        Check(!c.gaveUp && c.crashes == 0 && mmslot_may_open(&c, 4, 0), "clearing the count (untick and retick) lets the slot open again");
    }

    /* 10. a host that ends itself on purpose is not a crash. The host returns 0 when the filter has sent it no block for
       4 s, which is what a stream with no sound looks like, so a microphone that goes quiet must not add up to a give-up.
       The second review measured the opposite before this fix: 10 s of sound, 10 s of silence, three starts, three
       crashes and a give-up at t=39 s, on a plugin that never crashed. */
    sim_reset(&s);
    { int cycle; for (cycle = 0; cycle < 4; cycle++) { sim_run(&s, 10, HOST_RUNS, 2); sim_stop_after_open(&s, HOST_IDLE, 2); } }
    printf("    10 s of sound then silence, four times: %u starts, crashes %u, late stops %u, gave up %d\n",
           s.opens, s.counts.crashes, s.counts.lates, s.counts.gaveUp);
    Check(s.opens >= 4 && s.counts.crashes == 0 && s.counts.lates == 0 && !s.counts.gaveUp,
          "a host that ends itself while the microphone is quiet is not a crash, and four quiet spells do not give up");
    {
        MMSlotCounts c; unsigned retryAt = 0;
        mmslot_clear(&c);
        mmslot_on_stop(&c, MMSTOP_IDLE, 1000, &retryAt);
        Check(retryAt == 1000 + MMSLOT_BACKOFF_MS && c.crashes == 0 && c.lates == 0 && !c.gaveUp,
              "an idle stop asks for a new try in 3 s and counts nothing");
        Check(!mmslot_may_open(&c, 3999, retryAt) && mmslot_may_open(&c, 4000, retryAt),
              "the slot opens again when the 3 s are up, exactly as after any other pause");
        { int i; for (i = 0; i < 20; i++) mmslot_on_stop(&c, MMSTOP_IDLE, 5000 + (unsigned)i * 4000, &retryAt); }
        Check(!c.gaveUp && c.crashes == 0 && c.lates == 0, "twenty quiet spells in a row still do not count a crash or give up");
    }

    /* 12. the crash spacing is part of the rule. The third review found that a crash retried with no 3 s backoff, and an
       idle end that cleared the crash count, both passed everything. */
    {
        MMSlotCounts c; unsigned retryAt = 0;
        mmslot_clear(&c);
        mmslot_on_stop(&c, MMSTOP_EXIT, 10000, &retryAt);
        Check(retryAt == 10000 + MMSLOT_BACKOFF_MS && !mmslot_may_open(&c, 12999, retryAt) && mmslot_may_open(&c, 13000, retryAt),
              "after a crash the slot waits the full 3 s before it starts a host again, it does not reopen at once");
        mmslot_on_stop(&c, MMSTOP_EXIT, 20000, &retryAt);
        mmslot_on_stop(&c, MMSTOP_EXIT, 30000, &retryAt);
        Check(c.gaveUp && !mmslot_may_open(&c, 100000, retryAt), "three crashes 10 s apart still give up: the spacing does not add up to a fresh start");
    }
    {
        /* an idle end must not clear the crash count either: two crashes, a quiet spell, then a third crash is a give-up */
        MMSlotCounts c; unsigned retryAt = 0;
        mmslot_clear(&c);
        mmslot_on_stop(&c, MMSTOP_EXIT, 1000, &retryAt);
        mmslot_on_stop(&c, MMSTOP_EXIT, 5000, &retryAt);
        mmslot_on_stop(&c, MMSTOP_IDLE, 9000, &retryAt);
        Check(c.crashes == 2 && !c.gaveUp, "a quiet spell between crashes does not count a crash and does not clear the ones before it");
        mmslot_on_stop(&c, MMSTOP_EXIT, 13000, &retryAt);
        Check(c.gaveUp, "the third crash is still a give-up when a quiet spell came in between");
    }

    /* 11. a host that could not be started at all has its own count, and a minute of clean running clears it. Without
       that, one failed open after a good run jumped straight to "could not start" (the second review's point). */
    {
        MMSlotCounts c; unsigned retryAt = 0;
        mmslot_clear(&c);
        Check(mmslot_on_open_fail(&c, 1000, &retryAt) == 0 && c.openFails == 1 && retryAt == 1000 + MMSLOT_BACKOFF_MS,
              "the first failed open is not 'could not start' and asks for a new try in 3 s");
        mmslot_on_open_fail(&c, 5000, &retryAt);
        Check(mmslot_on_open_fail(&c, 9000, &retryAt) == 4 && c.openFails == 3,
              "the third failed open in a row is 'could not start'");
        Check(mmslot_healthy(&c, MMSLOT_OK_TICKS) == 1 && c.openFails == 0 && c.crashes == 0 && c.lates == 0,
              "a minute of clean running clears the open count along with the other two");
        Check(mmslot_on_open_fail(&c, 100000, &retryAt) == 0,
              "after that clear, one failed open is back to 'trying', not straight to 'could not start'");
        mmslot_on_open_fail(&c, 200000, &retryAt);
        mmslot_clear(&c);
        Check(c.openFails == 0 && !c.gaveUp && c.crashes == 0, "Try again, and a slot that is unticked, clear the open count too");
    }

    /* 13. a host that refused the block is not reopened. The seventh review measured 60 host starts in a minute here,
       because retryAt = 0 means "may open now" and nothing else stopped it. */
    {
        MMSlotCounts c; unsigned retryAt = 0;
        mmslot_clear(&c);
        Check(mmslot_on_stop(&c, MMSTOP_REFUSED, 1000, &retryAt) == 2 && c.refused && c.refusals == 1 && c.crashes == 0,
              "a host that refused the block is not a crash, and it reports the refused outcome");
        Check(retryAt == 1000 + MMSLOT_BACKOFF_MAX_MS, "a refused slot waits the slow 30 s before it tries the host again");
        { int opens = 0; unsigned now; for (now = 1000; now < 61000; now += 500) {
              if (mmslot_may_open(&c, now, retryAt)) { opens++; mmslot_on_stop(&c, MMSTOP_REFUSED, now, &retryAt); } }
          printf("    refused slot: %d host start(s) in the next 60 s\n", opens);
          Check(opens == 1, "a refused slot opens the host once in the next minute, on the 30 s ladder, not 120 times"); }
        Check(!mmslot_may_open(&c, 30999, 31000) && mmslot_may_open(&c, 31000, 31000), "and that one try is at 30 s, not before");
        mmslot_clear(&c);
        Check(!c.refused && mmslot_may_open(&c, 2000, 0), "Try again, an untick or a new plugin clears the refusal, so the slot opens again");
    }

    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
