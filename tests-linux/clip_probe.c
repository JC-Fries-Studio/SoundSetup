/* Scratch measurement for the clipping report: his settings through the APO loop, to see what raises peaks. */
#include <stdio.h>
#include <string.h>
#include <math.h>
#include "../apo/mm_apo_glue.h"

static float buf[48000 * 2 * 4];

/* speech-like: a 180 Hz fundamental with harmonics, amplitude modulated in bursts, plus a little noise */
static void speech(float* b, int frames, double amp, int seed)
{
    unsigned s = (unsigned)seed;
    for (int i = 0; i < frames; i++) {
        double t = (double)i / 48000.0;
        double env = 0.55 + 0.45 * sin(2.0 * 3.14159265 * 2.5 * t);
        double v = 0.6 * sin(2.0 * 3.14159265 * 180.0 * t) + 0.3 * sin(2.0 * 3.14159265 * 360.0 * t) + 0.1 * sin(2.0 * 3.14159265 * 720.0 * t);
        s = s * 1103515245u + 12345u;
        double n = ((double)((s >> 16) & 0x7fff) / 32768.0 - 0.5) * 0.02;
        float x = (float)(amp * env * v + n);
        b[2 * i] = x; b[2 * i + 1] = x;
    }
}

static void his_settings(MMSettings* s, MMVoiceParams* vp, int hum, int eq, int comp, int limit)
{
    memset(s, 0, sizeof *s);
    memset(vp, 0, sizeof *vp);
    vp->on = 1; vp->highpass_hz = 50; vp->noise_db = 6.0; vp->gate_on = 1; vp->gate_db = -44.0; vp->gate_range_db = 25.0; vp->declick = 1;
    s->eq.on = eq; s->eq.preamp_db = 0; s->eq.bass_db = 0; s->eq.low_mid_db = 0; s->eq.presence_db = -3; s->eq.treble_db = -4;
    s->dyn.comp_on = comp; s->dyn.threshold_db = -24; s->dyn.ratio = 3; s->dyn.attack_ms = 10; s->dyn.release_ms = 150; s->dyn.makeup_db = 4;
    s->hum.on = hum; s->hum.base_hz = 60;
    s->limit_set = 1; s->limit_on = limit;
    s->gain = 0;
}

static double run(const char* what, MMSettings* s, MMVoiceParams* vp, float gain, double amp, int hum)
{
    MMChain ch; MMVoice vv[8]; unsigned i, b; double pk = 0, sum = 0; int n = 0;
    memset(&ch, 0, sizeof ch); memset(vv, 0, sizeof vv);
    mm_chain_set(&ch, s, 48000.0f);
    for (i = 0; i < 8; i++) mmv_set(&vv[i], vp, 48000.0);
    for (b = 0; b < 4; b++) {
        speech(buf, 48000, amp, 7 + b);
        if (hum) for (i = 0; i < 48000; i++) {
            double t = (double)(b * 48000 + i) / 48000.0, h = 0;
            for (int k = 1; k <= 10; k++) h += (0.02 / k) * sin(2.0 * 3.14159265 * 60.0 * k * t);
            buf[2 * i] += (float)h; buf[2 * i + 1] += (float)h;
        }
        mma_process(buf, 48000, 2, 1, 0.5f, 0.5f, gain, vp, vv, &ch);
        if (b >= 2) for (i = 0; i < 48000; i++) { double v = fabs(buf[2 * i]); if (v > pk) pk = v; sum += v * v; n++; }
    }
    printf("%-46s peak %.3f  rms %.3f  limiter %.1f dB\n", what, pk, sqrt(sum / (n ? n : 1)), ch.dyn.limiter_db);
    return pk;
}

int main(void)
{
    MMSettings s; MMVoiceParams vp;
    printf("his settings, 0.55 input, mono on, through the APO sample loop\n");
    his_settings(&s, &vp, 0, 1, 1, 1); run("everything as 1.7.3.29/30, hum off, 100 percent", &s, &vp, 1.0f, 0.55, 0);
    his_settings(&s, &vp, 1, 1, 1, 1); run("hum canceler ON at 60 Hz, 100 percent", &s, &vp, 1.0f, 0.55, 1);
    his_settings(&s, &vp, 0, 1, 1, 1); run("hum off, 200 percent (if the slider were 200)", &s, &vp, 2.0f, 0.55, 0);
    his_settings(&s, &vp, 0, 1, 1, 1); run("hum off, 400 percent (if the slider were 400)", &s, &vp, 4.0f, 0.55, 0);
    his_settings(&s, &vp, 0, 1, 1, 0); run("limiter row OFF with eq+comp on (new rule keeps it on)", &s, &vp, 1.0f, 0.55, 0);
    his_settings(&s, &vp, 0, 0, 0, 1); run("eq and comp OFF, limiter row on, 100 percent", &s, &vp, 1.0f, 0.55, 0);
    his_settings(&s, &vp, 0, 1, 1, 1); run("hum off, 100 percent, louder input 0.90", &s, &vp, 1.0f, 0.90, 0);
    return 0;
}
