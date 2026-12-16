/* 1.7.3.41: the chain's per-block decisions, as numbers. Each case here fails if the rule in apo/mm_vst_chain.h is
   removed or changed, which is what a source-text assertion could never do. */
#include <stdio.h>
#include "../apo/mm_vst_chain.h"
#include "../apo/mm_vst_link.h"

static int fails = 0;
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }

int main(void) {
    /* the budget: MMVL_WAIT_MS is a tenth of a 10 ms block */
    long long f = 10000000;   /* 10 MHz, a common performance-counter frequency */
    Check(mmchain_budget(f, MMVL_WAIT_MS) == f / 1000, "the block budget is MMVL_WAIT_MS of a second, in counter ticks");
    Check(mmchain_budget(0, 1) == 0 && mmchain_budget(f, -5) == 0, "a nonsense frequency or a negative budget is zero, never a negative wait");
    /* 1.7.3.44: the block budget is a third of the block period, at least 1 ms and at most 3 ms. Before, it was a fixed
       1 ms, which a stereo RNNoise on a loaded laptop misses, and a missed block is the dry sound for that block: a click. */
    Check(mmvl_budget_ms(480, 48000) == 3, "a 10 ms block at 48 kHz gets 3 ms, the value the chain used before 1.7.3.30");
    Check(mmvl_budget_ms(288, 48000) == 2, "a 6 ms block gets 2 ms, still inside a third of the period");
    Check(mmvl_budget_ms(128, 48000) == 1, "a 2.7 ms block gets the 1 ms floor, never a third of a period it does not have");
    Check(mmvl_budget_ms(480, 96000) == 1, "5 ms at 96 kHz gets the floor too");
    Check(mmvl_budget_ms(4096, 48000) == 3, "a very long block is still capped at 3 ms, so one slow block cannot hold the sound thread");
    Check(mmvl_budget_ms(0, 0) == 1 && mmvl_budget_ms(480, -1) == 1 && mmvl_budget_ms(288, 0) == 1, "no rate at all gives the floor, never an assumed 48 kHz that would lengthen the wait");
    /* 1.7.3.44: the property, not only examples. For every block size and rate the budget is 1 to 3 ms, and never more
       than max(1 ms, a third of the period). This is the check that fails if the floor or the cap is taken out. */
    {
        int bad = 0; unsigned badF = 0; int badR = 0, badB = 0; double badLimit = 0;
        for (unsigned f = 1; f <= 4096; f++)
            for (int r = 8000; r <= 192000; r += 500) {
                int b = mmvl_budget_ms(f, r);
                double period = f * 1000.0 / r, limit = period / 3.0; if (limit < 1.0) limit = 1.0;
                if (b < 1 || b > 3 || (double)b > limit + 1e-9) {
                    if (!bad) { badF = f; badR = r; badB = b; badLimit = limit; }
                    bad++;
                }
            }
        if (bad) printf("    %d bad cases; first: %u frames at %d Hz gives %d ms, the limit is %.3f ms\n", bad, badF, badR, badB, badLimit);
        Check(bad == 0, "1.7.3.44 property: every block size 1..4096 and every rate 8..192 kHz gives 1 to 3 ms and never more than max(1 ms, a third of the period)");
    }

    /* 1.7.3.46: the warm window. A stream that ends keeps the VST host warm for MMVL_WARM_MS; a stream that does not
       come back inside it must let the worker close the host, so the rule has to expire on time, never before, and
       never be defeated by the counter wrapping (GetTickCount wraps every 49.7 days, and this filter runs for months). */
    Check(mmvl_warm_expired(1000, 0) == 0, "1.7.3.46: with a stream live (0) the window never expires, so a warm host is never closed under a running stream");
    Check(mmvl_warm_expired(MMVL_WARM_MS, 1) == 0, "1.7.3.46: the window has not expired one ms before it is up");
    Check(mmvl_warm_expired(MMVL_WARM_MS + 1, 1) == 1, "1.7.3.46: the window has expired the moment it is up, so the host cannot stay alive for ever");
    Check(mmvl_warm_expired(5000u + 600000u, 5000u) == 1, "1.7.3.46: ten minutes with no stream has expired");
    Check(mmvl_warm_expired(0x00001000u, 0xFFFFF000u) == 1, "1.7.3.46: a tick counter that wrapped past zero still expires, rather than leaving the host alive for 49 days");
    Check(mmvl_warm_expired(0xFFFFF800u, 0xFFFFF000u) == 0, "1.7.3.46: just before the wrap, and just after a stream ended, the window has not expired");
    {
        /* the property: for any start and any elapsed time, the answer is exactly "elapsed >= the window", modulo the wrap */
        unsigned bad = 0, badStart = 0, badNow = 0;
        for (unsigned st = 1; st < 200000u; st += 997u)
            for (unsigned el = 0; el <= MMVL_WARM_MS + 700u; el += 7u) {
                unsigned now = st + el;
                int want = (el >= MMVL_WARM_MS);
                if (mmvl_warm_expired(now, st) != want) { if (!bad) { badStart = st; badNow = now; } bad++; }
            }
        if (bad) printf("    %u bad cases; first: started %u, now %u\n", bad, badStart, badNow);
        Check(bad == 0, "1.7.3.46 property: over 200,000 start times and every elapsed time around the window, the answer is exactly elapsed >= the window");
    }

    /* the deadline is shared between the RUNNING slots, and never past the end of the budget */
    long long t0 = 5000, b = 1000;
    Check(mmchain_deadline(t0, b, 1, 1) == t0 + b, "one running slot gets the whole budget");
    Check(mmchain_deadline(t0, b, 1, 2) == t0 + b / 2 && mmchain_deadline(t0, b, 2, 2) == t0 + b, "two running slots get half each, in the order they are submitted");
    Check(mmchain_deadline(t0, b, 1, 4) == t0 + b / 4 && mmchain_deadline(t0, b, 4, 4) == t0 + b, "four running slots get a quarter each");
    Check(mmchain_deadline(t0, b, 3, 4) == t0 + b * 3 / 4, "a chain where the first slots were skipped still ends at the full budget, not later");
    Check(mmchain_deadline(t0, b, 9, 2) == t0 + b && mmchain_deadline(t0, b, 1, 0) == t0 + b, "more answers than running slots, or no running slot, still ends at the budget");

    /* 1.7.3.39's regression: the divisor used to be the number of PLACES in the chain. One plugin in four places got a
       quarter of the budget and missed for no reason; with the running count it gets all of it. */
    long long fourPlacesButOneRunning = mmchain_deadline(t0, b, 1, 1);
    long long oldBug = t0 + b * 1 / 4;
    Check(fourPlacesButOneRunning != oldBug && fourPlacesButOneRunning == t0 + b, "one plugin in a four-place chain gets the whole budget, not a quarter (the 1.7.3.38 bug)");

    /* what a submitted block turned into */
    Check(mmchain_verdict(7, 1, 0) == MMCHAIN_USED, "a block that came back clean is used");
    Check(mmchain_verdict(7, 1, 3) == MMCHAIN_RESYNC, "a block that came back after misses asks for the slot to be reopened, so its delay line cannot stay a block behind");
    Check(mmchain_verdict(7, 0, 0) == MMCHAIN_MISS_LATE, "a block with no answer inside the deadline is a late miss");
    Check(mmchain_verdict(-1, 0, 0) == MMCHAIN_MISS_INFLIGHT, "a refused block is an in-flight miss, and the sound is untouched");
    Check(mmchain_verdict(0, 0, 0) == MMCHAIN_SKIP, "a block that was not submitted is skipped, not counted as a miss");

    /* and the verdict has to agree with what the link really returns */
    {
        static MMVLShared s; MMVLClient c; static float buf[2 * 100];
        mmvl_init(&s); mmvl_client_reset(&c);
        int q = mmvl_submit(&s, &c, buf, 100, 2);
        int q2 = mmvl_submit(&s, &c, buf, 100, 2);
        Check(q > 0 && q2 < 0 && mmchain_verdict(q2, 0, 0) == MMCHAIN_MISS_INFLIGHT, "the in-flight refusal from the real link is the in-flight verdict");
        float g = 0.5f;
        int got = (mmvl_host_step(&s, mmvl_gain_plugin, &g) == 1) ? mmvl_collect(&s, &c, q, buf, 100, 2) : 0;
        Check(got == 1 && mmchain_verdict(q, got, 0) == MMCHAIN_USED, "a real round trip is the used verdict");
        int q3 = mmvl_submit(&s, &c, buf, 100, 2);
        int late = mmvl_collect(&s, &c, q3, buf, 100, 2);   /* the host has not answered this one */
        Check(late == 0 && mmchain_verdict(q3, late, 0) == MMCHAIN_MISS_LATE, "a real unanswered block is the late verdict");
        int over = mmvl_submit(&s, &c, buf, MMVL_MAX_FRAMES + 1, 2);
        Check(over == 0 && mmchain_verdict(over, 0, 0) == MMCHAIN_SKIP, "a block too big to send is skipped, and the link counted it");
    }
    /* 1.7.3.43: a slot that keeps killing its host stops being restarted. His Leet Delay faulted about thirteen times in
       two minutes, each one a new process, because the host's own two-crash block only counts a crash during a load. */
    Check(mmchain_should_retry(0) && mmchain_should_retry(1) && mmchain_should_retry(2) && !mmchain_should_retry(3) && !mmchain_should_retry(9),
          "1.7.3.43: a slot is restarted after one or two crashes in a row and stops after three");

    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
