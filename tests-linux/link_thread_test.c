/* 1.7.3.39: the link with a real host thread, and a host that is slower than the block budget.

   The review found that a missed block overwrote the block the plugin was still processing, so the plugin processed a
   torn buffer, its answer was discarded, and the same dry audio went through the chain twice. This test runs the exact
   thing: a host thread that sits inside "processReplacing" for 3 ms while the sound side submits every millisecond.

   It fails if:
   - the plugin is ever handed a buffer that mixes two blocks (a torn block),
   - a block is submitted while the previous request is still unanswered,
   - a miss is not counted, or the answer to a late request is used for a newer one. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include <pthread.h>
#include <unistd.h>
#include <time.h>
#include "../apo/mm_vst_link.h"

static MMVLShared gShared;
static MMVLClient gClient;
static volatile int gStop;
static volatile int gTorn, gBlocksHost, gSlowBlocks;
static volatile int gSlow = 1;   /* 1: the host is slower than the budget, 0: it keeps up */

/* the plugin: every sample of one block must be the same value, because that is how the sound side fills it */
static void slow_plugin(const float* in, float* out, unsigned frames, unsigned ch, void* ctx) {
    (void)ctx;
    float v = in[0];
    for (unsigned i = 0; i < frames * ch; i++) if (in[i] != v) { gTorn = 1; break; }
    for (unsigned i = 0; i < frames * ch; i++) out[i] = v;
    gBlocksHost++;
    if (gSlow) usleep(3000);     /* 3 ms inside the plugin: three blocks' worth of a 1 ms budget */
    gSlowBlocks++;
}

static void* host_thread(void* p) {
    (void)p;
    while (!gStop) {
        mmvl_host_step(&gShared, slow_plugin, 0);   /* answers the request it finds, if any */
        usleep(200);
    }
    return 0;
}

int main(void) {
    int fails = 0;
    pthread_t t;
    mmvl_init(&gShared);
    mmvl_client_reset(&gClient);
    gShared.blockFrames = 480;
    pthread_create(&t, 0, host_thread, 0);

    static float buf[2 * 480];
    int accepted = 0, refused = 0, used = 0, stale = 0, phase2used = 0;
    for (int b = 0; b < 400; b++) {
        float v = (float)(b + 1);
        for (int i = 0; i < 2 * 480; i++) buf[i] = v;
        int q = mmvl_submit(&gShared, &gClient, buf, 480, 2);
        if (q < 0) { refused++; mmvl_miss(&gClient); usleep(1000); continue; }
        if (q == 0) { printf("FAIL a normal block was refused for size\n"); fails++; break; }
        accepted++;
        /* wait the way the sound thread does: at most 1 ms, by polling */
        /* exactly what the filter does: poll for at most 1 ms, by the clock, with no sleep */
        struct timespec t0, tn; clock_gettime(CLOCK_MONOTONIC, &t0);
        int got = 0;
        for (;;) {
            if (gShared.doneSeq == q) { got = 1; break; }
            clock_gettime(CLOCK_MONOTONIC, &tn);
            if ((tn.tv_sec - t0.tv_sec) * 1000000000L + (tn.tv_nsec - t0.tv_nsec) >= 1000000L) break;
        }
        if (got) {
            /* the answer must be for this request, and it must carry this block's value */
            if (gShared.out[0] != v) stale++;
            if (mmvl_collect(&gShared, &gClient, q, buf, 480, 2)) used++;
        } else {
            mmvl_collect(&gShared, &gClient, q, buf, 480, 2);   /* counts the miss, keeps the sound */
        }
    }
    unsigned phase1Misses = gClient.totalMisses;
    /* second phase: the host keeps up now, and the answers must come back and be used again */
    gSlow = 0;
    mmvl_client_reset(&gClient);
    for (int b = 0; b < 100; b++) {
        float v = (float)(b + 1);
        for (int i = 0; i < 2 * 480; i++) buf[i] = v;
        int q = mmvl_submit(&gShared, &gClient, buf, 480, 2);
        if (q <= 0) { usleep(2000); continue; }
        struct timespec t0, tn; clock_gettime(CLOCK_MONOTONIC, &t0);
        for (;;) {
            if (gShared.doneSeq == q) break;
            clock_gettime(CLOCK_MONOTONIC, &tn);
            if ((tn.tv_sec - t0.tv_sec) * 1000000000L + (tn.tv_nsec - t0.tv_nsec) >= 1000000L) break;
        }
        if (mmvl_collect(&gShared, &gClient, q, buf, 480, 2)) phase2used++;
    }
    gStop = 1;
    pthread_join(t, 0);

    printf("  %d blocks accepted, %d refused while the host was busy, %d answers used, %d stale, host saw %d blocks\n",
           accepted, refused, used, stale, gBlocksHost);
    if (gTorn) { printf("FAIL the plugin was handed a torn block (two blocks mixed)\n"); fails++; }
    else printf("PASS the plugin never saw a torn block, even though the host was three times slower than the budget\n");
    if (refused > 0) printf("PASS %d blocks were refused while the host was still on the previous one, instead of overwriting it\n", refused);
    else { printf("FAIL no block was ever refused in flight, so the in-flight rule was never exercised\n"); fails++; }
    if (stale == 0) printf("PASS every used answer belonged to the block that asked for it\n");
    else { printf("FAIL %d answers did not belong to their block\n", stale); fails++; }
    if (phase1Misses > 0) printf("PASS the misses were counted (%u of them), so the give-up ladder still works\n", phase1Misses);
    else { printf("FAIL no miss was counted\n"); fails++; }
    if (phase2used > 0) printf("PASS once the host kept up again, %d of 100 blocks came back and were used: a late host recovers\n", phase2used);
    else { printf("FAIL nothing came back from the host even after it kept up again\n"); fails++; }
    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
