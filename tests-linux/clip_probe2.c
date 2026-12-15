/* Scratch: his settings with and without the 80 Hz low cut that 1.7.3.27 removed from Less harsh, on a voice with
   rumble and plosives, to see what the low end does to the compressor and the limiter. */
#include <stdio.h>
#include <string.h>
#include <math.h>
#include "../apo/mm_apo_glue.h"

static float buf[48000 * 2 * 4];

static void voice(float* b, int frames, double amp, int seed, int rumble)
{
    unsigned s = (unsigned)seed;
    for (int i = 0; i < frames; i++) {
        double t = (double)i / 48000.0;
        double env = 0.5 + 0.5 * sin(2.0 * 3.14159265 * 1.8 * t);
        double v = 0.55 * sin(2.0 * 3.14159265 * 150.0 * t) + 0.25 * sin(2.0 * 3.14159265 * 300.0 * t)
                 + 0.12 * sin(2.0 * 3.14159265 * 900.0 * t) + 0.08 * sin(2.0 * 3.14159265 * 2400.0 * t);
        if (rumble) {
            v += 0.30 * sin(2.0 * 3.14159265 * 60.0 * t);            /* mains hum he has */
            v += 0.18 * sin(2.0 * 3.14159265 * 45.0 * t);            /* desk/room rumble */
            if (fmod(t, 0.9) < 0.05) v += 0.35 * sin(2.0 * 3.14159265 * 35.0 * t);  /* a plosive thump */
        }
        s = s * 1103515245u + 12345u;
        double n = ((double)((s >> 16) & 0x7fff) / 32768.0 - 0.5) * 0.01;
        float x = (float)(amp * env * v + n);
        b[2 * i] = x; b[2 * i + 1] = x;
    }
}

static void his(MMSettings* s, MMVoiceParams* vp, int low_cut, int hum)
{
    memset(s, 0, sizeof *s); memset(vp, 0, sizeof *vp);
    vp->on = 1; vp->highpass_hz = 50; vp->noise_db = 6.0; vp->gate_on = 1; vp->gate_db = -44.0; vp->gate_range_db = 25.0; vp->declick = 1;
    s->eq.on = 1; s->eq.low_cut_hz = low_cut; s->eq.preamp_db = 0;
    s->eq.bass_db = 0; s->eq.low_mid_db = 0; s->eq.presence_db = -3; s->eq.treble_db = -4;   /* his Less harsh bands */
    s->dyn.comp_on = 1; s->dyn.threshold_db = -24; s->dyn.ratio = 3; s->dyn.attack_ms = 10; s->dyn.release_ms = 150; s->dyn.makeup_db = 4;
    s->hum.on = hum; s->hum.base_hz = 60;
    s->limit_set = 1; s->limit_on = 1;
}

static void run(const char* what, MMSettings* s, MMVoiceParams* vp, double amp)
{
    MMChain ch; MMVoice vv[8]; unsigned i, b; double pk = 0, sum = 0; int n = 0; double comp = 0, lim = 0;
    memset(&ch, 0, sizeof ch); memset(vv, 0, sizeof vv);
    mm_chain_set(&ch, s, 48000.0f);
    for (i = 0; i < 8; i++) mmv_set(&vv[i], vp, 48000.0);
    for (b = 0; b < 4; b++) {
        voice(buf, 48000, amp, 3 + b, 1);
        mma_process(buf, 48000, 2, 1, 0.5f, 0.5f, 1.0f, vp, vv, &ch);
        if (b >= 2) for (i = 0; i < 48000; i++) { double v = fabs(buf[2 * i]); if (v > pk) pk = v; sum += v * v; n++; }
        if (b >= 2) { if (fabs(ch.dyn.reduction_db) > comp) comp = fabs(ch.dyn.reduction_db); if (fabs(ch.dyn.limiter_db) > lim) lim = fabs(ch.dyn.limiter_db); }
    }
    printf("%-44s peak %.3f  rms %.3f  compressor up to %.1f dB  limiter up to %.1f dB\n", what, pk, sqrt(sum / (n ? n : 1)), comp, lim);
}

int main(void)
{
    MMSettings s; MMVoiceParams vp;
    printf("his settings, a voice with his hum, rumble and a plosive, through the APO sample loop\n");
    his(&s, &vp, 80, 1); run("1.7.3.26: Less harsh with its 80 Hz low cut, hum on", &s, &vp, 0.55);
    his(&s, &vp, 0, 1);  run("1.7.3.27 and later: no low cut, hum on", &s, &vp, 0.55);
    his(&s, &vp, 0, 0);  run("no low cut, hum canceler off", &s, &vp, 0.55);
    his(&s, &vp, 0, 1);  run("no low cut, hum on, input 0.40", &s, &vp, 0.40);
    his(&s, &vp, 80, 1); run("80 Hz low cut, hum on, input 0.40", &s, &vp, 0.40);
    return 0;
}
