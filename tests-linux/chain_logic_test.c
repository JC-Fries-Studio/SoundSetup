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
