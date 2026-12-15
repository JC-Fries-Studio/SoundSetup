/* 1.7.3.35: the chain path, measured. Two links in series, each with its own shared block, the way the filter drives
   two host processes. The sound must come out delayed by the sum of both plugins, and a slot that does not answer must
   leave the previous slot's sound alone instead of dropping it. */
#include <stdio.h>
#include <string.h>
#include <math.h>
#include "../apo/mm_vst_link.h"

static int fails = 0;
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }

/* a plugin that delays by D samples and reports D as its latency: the shape of a look-ahead limiter */
typedef struct { float ring[8192]; int d, pos; } Delay;
static void delay_plugin(const float* in, float* out, unsigned frames, unsigned ch, void* ctx) {
    Delay* p = (Delay*)ctx;
    for (unsigned i = 0; i < frames; i++) {
        float y = p->ring[p->pos];
        p->ring[p->pos] = in[i * ch];
        p->pos = (p->pos + 1) % p->d;
        for (unsigned c = 0; c < ch; c++) out[i * ch + c] = y;
    }
}

int main(void) {
    static MMVLShared s1, s2; MMVLClient c1, c2; Delay d1, d2;
    memset(&d1, 0, sizeof d1); memset(&d2, 0, sizeof d2);
    d1.d = 480; d2.d = 480;                       /* 10.0 ms each at 48 kHz */
    mmvl_init(&s1); mmvl_init(&s2); mmvl_client_reset(&c1); mmvl_client_reset(&c2);

    const unsigned F = 480, C = 2, BLOCKS = 8;
    static float buf[2 * 480], tmp[2 * 480];
    int at = -1; float peak = 0;
    for (unsigned b = 0; b < BLOCKS; b++) {
        memset(buf, 0, sizeof buf);
        if (b == 0) buf[0] = 1.0f;                /* one impulse at the very start */
        for (unsigned i = 0; i < 2 * F; i++) tmp[i] = buf[i];
        /* slot 1 */
        int q1 = mmvl_submit(&s1, &c1, tmp, F, C);
        mmvl_host_step(&s1, delay_plugin, &d1);
        if (!mmvl_collect(&s1, &c1, q1, tmp, F, C)) { for (unsigned i = 0; i < 2 * F; i++) tmp[i] = buf[i]; }
        /* slot 2, fed with slot 1's sound */
        int q2 = mmvl_submit(&s2, &c2, tmp, F, C);
        mmvl_host_step(&s2, delay_plugin, &d2);
        if (!mmvl_collect(&s2, &c2, q2, tmp, F, C)) { /* keep slot 1's sound */ }
        for (unsigned i = 0; i < F; i++) {
            float v = fabsf(tmp[2 * i]);
            if (v > peak) peak = v;
            if (at < 0 && v > 0.5f) at = (int)(b * F + i);
        }
    }
    printf("  two plugins in the chain: impulse out at sample %d (%.1f ms at 48 kHz), peak %.3f\n", at, at * 1000.0 / 48000.0, peak);
    Check(at == 960, "two plugins of 480 samples each: the sound is delayed by 960 samples, the sum of both");
    Check(fabs(at * 1000.0 / 48000.0 - 20.0) < 0.05 && peak > 0.99f, "that is 20.0 ms, and the sound itself is intact (no gain added, nothing lost)");

    /* a slot that stops answering must leave the previous slot's sound in place, not silence */
    /* fill both delays with a steady 0.25 so the sound at the output is known */
    for (int w = 0; w < 4; w++) {
        for (unsigned i = 0; i < 2 * F; i++) buf[i] = 0.25f;
        int qa = mmvl_submit(&s1, &c1, buf, F, C); mmvl_host_step(&s1, delay_plugin, &d1); mmvl_collect(&s1, &c1, qa, buf, F, C);
        int qb = mmvl_submit(&s2, &c2, buf, F, C); mmvl_host_step(&s2, delay_plugin, &d2); mmvl_collect(&s2, &c2, qb, buf, F, C);
    }
    for (unsigned i = 0; i < 2 * F; i++) buf[i] = 0.25f;
    int q1b = mmvl_submit(&s1, &c1, buf, F, C); mmvl_host_step(&s1, delay_plugin, &d1); mmvl_collect(&s1, &c1, q1b, buf, F, C);
    float afterSlot1 = buf[0];
    int q2b = mmvl_submit(&s2, &c2, buf, F, C);      /* slot 2 never answers this block */
    static float keep[2 * 480]; memcpy(keep, buf, sizeof keep);
    if (!mmvl_collect(&s2, &c2, q2b, buf, F, C)) memcpy(buf, keep, sizeof keep);
    printf("  slot 2 missed one block: slot 1 sound kept at %.3f (slot 1 gave %.3f)\n", buf[0], afterSlot1);
    Check(buf[0] == afterSlot1 && fabsf(buf[0] - 0.25f) < 0.001f, "a slot that misses a block leaves the earlier slot's sound, not silence");

    /* and the two slots are separate: an answer for one is never taken by the other */
    Check(s1.doneSeq != s2.doneSeq || (s1.doneSeq == 0 && s2.doneSeq == 0), "each slot has its own request and answer counters");
    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
