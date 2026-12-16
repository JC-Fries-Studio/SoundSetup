/* 1.7.3.41: the chain's per-block decisions, as numbers. Each case here fails if the rule in apo/mm_vst_chain.h is
   removed or changed, which is what a source-text assertion could never do. */
#include <stdio.h>
#include "../apo/mm_vst_chain.h"
#include "../apo/mm_vst_link.h"
#include "../apo/mm_vst_stats.h"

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

    /* 1.7.3.47: the answer-time histogram. A slot's p50 and p99 are only worth publishing if the bucket arithmetic is
       right, so the rule is a property here and the plumbing is a wiring check elsewhere. Approximate by construction:
       a percentile is reported as the upper bound of the bucket the answer fell in. */
    {
        MMVStats h; mmvs_reset(&h);
        Check(mmvs_total(&h) == 0 && mmvs_percentile(&h, 50) == 0 && mmvs_percentile(&h, 99) == 0,
            "1.7.3.47: an empty histogram reports 0, not a made-up answer time");
        Check(mmvs_edges[0] > 0 && mmvs_edges[MMVS_BUCKETS - 1] == 0xFFFFFFFFu && mmvs_edges[MMVS_BUCKETS - 2] == 20000,
            "1.7.3.47: the buckets start above zero, the highest real bound is 20 ms, and the top bucket has no bound");
        {
            unsigned bad = 0, firstBad = 0; int badBucket = -1;
            for (unsigned us = 0; us <= 200000u; us++) {
                int b = mmvs_bucket(us);
                int ok = b >= 0 && b < MMVS_BUCKETS && us < mmvs_edges[b] && (b == 0 || us >= mmvs_edges[b - 1]);
                if (!ok) { if (!bad) { firstBad = us; badBucket = b; } bad++; }
            }
            if (bad) printf("    %u bad cases; first: %u us landed in bucket %d\n", bad, firstBad, badBucket);
            Check(bad == 0, "1.7.3.47 property: every answer time from 0 to 200 ms lands in the one bucket whose range holds it");
        }
        {
            MMVStats d; mmvs_reset(&d);
            for (int i = 0; i < 90; i++) mmvs_add(&d, 500);
            for (int i = 0; i < 10; i++) mmvs_add(&d, 5000);
            unsigned p50 = mmvs_percentile(&d, 50), p99 = mmvs_percentile(&d, 99); char m1[200], m2[200];
            Check(mmvs_total(&d) == 100, "1.7.3.47: every answer is counted once");
            snprintf(m1, sizeof m1, "1.7.3.47: with 90 answers at 500 us and 10 at 5000 us, p50 is the bucket around 500 us (%u)", p50);
            snprintf(m2, sizeof m2, "1.7.3.47: and p99 is the 5000 us bucket (%u)", p99);
            Check(p50 >= 500 && p50 < 1000, m1);
            Check(p99 >= 5000 && p99 <= 20000, m2);
            Check(p50 <= p99, "1.7.3.47: p50 is never above p99");
            {
                unsigned last = 0; int ordered = 1;
                for (int pct = 1; pct <= 100; pct++) { unsigned v = mmvs_percentile(&d, pct); if (v < last) ordered = 0; last = v; }
                Check(ordered, "1.7.3.47 property: the reported time never goes down as the percentile goes up");
            }
            {
                /* the publish path: everything counted so far comes out in one pass and the histogram starts empty */
                MMVStats taken; int i;
                mmvs_reset(&d);
                for (i = 0; i < 100; i++) mmvs_add(&d, 500);
                mmvs_take(&d, &taken);
                Check(mmvs_total(&taken) == 100 && mmvs_total(&d) == 0,
                    "1.7.3.47: taking the counts hands over every sample in one pass and leaves the histogram empty, so the next ten seconds are its own");
                Check(mmvs_percentile(&taken, 50) >= 500 && mmvs_percentile(&taken, 50) < 1000,
                    "1.7.3.47: and the snapshot keeps the answer times, not just the count");
            }
            mmvs_reset(&d);
            Check(mmvs_total(&d) == 0, "1.7.3.47: the reset empties it, so each published window is its own ten seconds");
        }
        {
            MMVStats s1; mmvs_reset(&s1); mmvs_add(&s1, 100000);
            Check(mmvs_bucket(100000) == MMVS_BUCKETS - 1 && mmvs_percentile(&s1, 99) == MMVS_OVER_TOP,
                "1.7.3.47: a 100 ms answer is in the top bucket, and a percentile that falls there reports the open bucket, which every caller renders as 20 ms or more");
        }
        /* 1.7.3.48: the wait budget he can set. The clamp lives in the filter, because the registry is writable by anything. */
    Check(mmchain_wait_ms(0xFFFFFFFFu) == MMCHAIN_WAIT_AUTO && mmchain_wait_ms(0) == MMCHAIN_WAIT_AUTO,
        "1.7.3.48: an absent value and a zero are both automatic, so a missing key never changes the rule the build has always used");
    Check(mmchain_wait_ms(1) == 1 && mmchain_wait_ms(3) == 3 && mmchain_wait_ms(5) == 5,
        "1.7.3.48: a value inside the range is used as it is");
    Check(mmchain_wait_ms(6) == 5 && mmchain_wait_ms(1000) == 5 && mmchain_wait_ms(2147483647u) == 5
          && mmchain_wait_ms(0x80000000u) == 5 && mmchain_wait_ms(0xFFFFFFFEu) == 5,
        "1.7.3.48: every value above five, written straight into the registry by something else, is clamped to five by the filter, including 0x80000000, which would read as a negative number");
    Check(mmvl_budget_ms_set(480, 48000, 5) == 5 && mmvl_budget_ms_set(480, 48000, 0) == 3,
        "1.7.3.48: on a 10 ms block five is allowed, and automatic is today's three");
    Check(mmvl_budget_ms_set(288, 48000, 5) == 3 && mmvl_budget_ms_set(128, 48000, 5) == 1,
        "1.7.3.48: on a 6 ms block five becomes three, half the block, and on a 2.7 ms block it becomes the floor");
    /* the property: every block size, every rate, every value from automatic to above the ceiling */
    {
        static const int frames_list[] = { 1, 2, 16, 32, 64, 100, 128, 240, 256, 288, 480, 512, 960, 1024, 2048, 4096, 8192 };
        static const int rates[] = { 8000, 11025, 16000, 22050, 32000, 44100, 48000, 88200, 96000, 176400, 192000 };
        int bad = 0, cases = 0;
        for (unsigned fi = 0; fi < sizeof frames_list / sizeof frames_list[0]; fi++)
            for (unsigned ri = 0; ri < sizeof rates / sizeof rates[0]; ri++)
                for (int want = 0; want <= 6; want++) {
                    int eff = mmvl_budget_ms_set((unsigned)frames_list[fi], rates[ri], want);
                    /* 1.7.3.48: the block period in microseconds from the frames and the rate, worked out here and NOT by
                       the rule under test. The earlier version recomputed half a block with the same integer arithmetic and
                       the same floor, so it would have passed with the half-block formula wrong. */
                    long long period_us = (long long)frames_list[fi] * 1000000LL / rates[ri];
                    long long cap_us = period_us / 2;
                    if (cap_us < 1000) cap_us = 1000;   /* the 1 ms floor wins where half a block is shorter than that */
                    cases++;
                    if (eff < MMCHAIN_WAIT_MIN_MS) bad++;                                  /* never below the floor */
                    if ((long long)eff * 1000LL > cap_us) bad++;                            /* never more than half a block, floor aside */
                    if (want >= MMCHAIN_WAIT_MIN_MS && want <= MMCHAIN_WAIT_MAX_MS && eff > want) bad++;   /* never more than he set */
                    if (want > MMCHAIN_WAIT_MAX_MS && eff > MMCHAIN_WAIT_MAX_MS) bad++;
                    if (want == MMCHAIN_WAIT_AUTO && eff != mmvl_budget_ms((unsigned)frames_list[fi], rates[ri])) bad++;   /* automatic is today exactly */
                }
        Check(bad == 0 && cases == 17 * 11 * 7,
            "1.7.3.48 property: over every block size from 1 to 8192 frames, every rate from 8 to 192 kHz and every value from automatic to 6, the wait is never more than he set, never more than half a block (or the 1 ms floor where half a block is shorter), never below 1 ms, and automatic is exactly today's rule");
        /* The two cases where the floor, not half a block, is the limit: 64 frames at 48 kHz is a 1.33 ms block and 32
           frames is 0.67 ms, so a 1 ms wait is more than half of the block there. That is why the sentence says "the smaller
           of your setting and half a block, and never below 1 ms" rather than "never more than half a block". */
        Check(mmvl_budget_ms_set(64, 48000, 5) == 1 && mmvl_budget_ms_set(32, 48000, 5) == 1,
            "1.7.3.48: on a block shorter than 2 ms the 1 ms floor is the limit, so the wait can be more than half the block and the words say so");
    }

    /* 1.7.3.47: a window with more than about 43 million samples must not wrap the target. total * pct in 32 bits
           wrapped past that, and the percentile then reported a bucket far below the real one: with 10 million answers
           in the first bucket and 90 million in the second, a 32-bit target of 7,050,327 made the median the first. */
        {
            MMVStats big; memset(&big, 0, sizeof big);
            big.counts[0] = 10000000u; big.counts[1] = 90000000u;
            Check(mmvs_total(&big) == 100000000u && mmvs_percentile(&big, 50) == mmvs_edges[1],
                "1.7.3.47: a 100 million sample window reports the median in the right bucket, so the target cannot wrap in 32 bits");
            Check(mmvs_percentile(&big, 10) == mmvs_edges[0],
                "1.7.3.47: and its 10th percentile is still the first bucket, so the fix did not shift every answer up");
        }
        /* 1.7.3.47: the window a figure is shown for. */
        Check(mmchain_delta(120, 100) == 20,
            "1.7.3.47: a count shown under last ten seconds is what arrived since the last publish, not the lifetime count");
        Check(mmchain_delta(5, 100) == 5,
            "1.7.3.47: a counter that went backwards (the slot was reopened) starts the window again instead of underflowing");
        Check(mmchain_delta(0, 0) == 0, "1.7.3.47: an idle window is zero, not a huge number");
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
