/* Host-side test of apo/mm_vst_link.h: the same code MicTuneAPO.dll and MicTuneVstHost.exe run. */
#include <stdio.h>
#include <math.h>
#include "../apo/mm_vst_link.h"
static int fails = 0;
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }
int main(void) {
    static MMVLShared s; MMVLClient c; float g = mmvl_db_to_gain(-12.0f);
    mmvl_init(&s); mmvl_client_reset(&c);
    Check(mmvl_valid(&s) && fabsf(g - 0.2512f) < 0.001f, "-12 dB is a gain of about 0.251");
    float a[2 * 100], r[2 * 100];
    for (int i = 0; i < 200; i++) a[i] = r[i] = (float)sin(i * 0.05) * 0.7f;
    int q = mmvl_submit(&s, &c, a, 100, 2);
    Check(mmvl_host_step(&s, mmvl_gain_plugin, &g) == 1 && mmvl_collect(&s, &c, q, a, 100, 2) == 1, "round trip: host answers, APO takes the result");
    int m = 1; for (int i = 0; i < 200; i++) if (fabsf(a[i] - r[i] * g) > 1e-6f) m = 0;
    Check(m, "result is the input times the gain");
    Check(mmvl_host_step(&s, mmvl_gain_plugin, &g) == 0, "no new request: host does nothing");
    /* late host */
    for (int i = 0; i < 200; i++) a[i] = r[i];
    q = mmvl_submit(&s, &c, a, 100, 2);
    Check(mmvl_collect(&s, &c, q, a, 100, 2) == 0, "host has not answered: collect fails");
    m = 1; for (int i = 0; i < 200; i++) if (a[i] != r[i]) m = 0;
    Check(m, "late host: the dry sound is untouched");
    /* 1.7.3.39: while a request is unanswered, a new block is refused instead of overwriting the one the host is on */
    mmvl_client_reset(&c);
    s.doneSeq = s.reqSeq;                  /* the host has caught up with the block the test above left in flight */
    q = mmvl_submit(&s, &c, a, 100, 2);
    int q2 = mmvl_submit(&s, &c, a, 100, 2);
    Check(q2 == -1 && c.inFlight == 1, "a block is refused while the host is still on the previous one, so the plugin never sees a torn block");
    Check(mmvl_host_step(&s, mmvl_gain_plugin, &g) == 1 && mmvl_collect(&s, &c, q, a, 100, 2) == 1, "the block that was in flight still comes back and is used");
    int q3 = mmvl_submit(&s, &c, a, 100, 2);
    Check(q3 > 0 && q3 != q && mmvl_host_step(&s, mmvl_gain_plugin, &g) == 1 && mmvl_collect(&s, &c, q3, a, 100, 2) == 1, "once it is answered, the next block goes through as normal");
    /* give up after MMVL_MAX_MISSES in a row, and a good block resets the count */
    mmvl_client_reset(&c);
    for (unsigned k = 0; k < MMVL_MAX_MISSES - 1; k++) { int qq = mmvl_submit(&s, &c, a, 100, 2); if (qq < 0) { mmvl_miss(&c); s.doneSeq = s.reqSeq; continue; } s.doneSeq = qq - 1; mmvl_collect(&s, &c, qq, a, 100, 2); }
    Check(!c.failed && c.misses == MMVL_MAX_MISSES - 1, "7 misses in a row: still trying");
    s.doneSeq = s.reqSeq;
    q = mmvl_submit(&s, &c, a, 100, 2); mmvl_host_step(&s, mmvl_gain_plugin, &g); mmvl_collect(&s, &c, q, a, 100, 2);
    Check(c.misses == 0 && !c.failed, "a good block resets the miss count");
    for (unsigned k = 0; k < MMVL_MAX_MISSES; k++) { int qq = mmvl_submit(&s, &c, a, 100, 2); if (qq < 0) { mmvl_miss(&c); s.doneSeq = s.reqSeq; continue; } s.doneSeq = qq - 1; mmvl_collect(&s, &c, qq, a, 100, 2); }
    Check(c.failed, "8 misses in a row: the APO gives up on the host");
    /* oversize and bad channel count: stay dry */
    static float big[MMVL_MAX_FLOATS + 64];
    Check(mmvl_submit(&s, &c, big, MMVL_MAX_FRAMES + 1, 2) == 0 && mmvl_submit(&s, &c, big, 100, 9) == 0 && mmvl_submit(&s, &c, big, 0, 2) == 0, "too many frames or channels: not sent");
    /* a plugin that returns garbage is not used */
    float nanbuf[200]; for (int i = 0; i < 200; i++) nanbuf[i] = 0.1f;
    mmvl_client_reset(&c); q = mmvl_submit(&s, &c, nanbuf, 100, 2); mmvl_host_step(&s, mmvl_gain_plugin, &g); s.out[5] = NAN;
    Check(mmvl_collect(&s, &c, q, nanbuf, 100, 2) == 0 && nanbuf[5] == 0.1f, "NaN from the host: dry sound kept");
    /* a bad request (frames 0 written by a broken APO): host still answers, never hangs the APO */
    s.frames = 0; s.channels = 2; s.reqSeq = 12345;
    Check(mmvl_host_step(&s, mmvl_gain_plugin, &g) == -1 && s.doneSeq == 12345, "bad request is answered with out = in, not left hanging");
    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
