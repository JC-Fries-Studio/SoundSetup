/* Probe: does the app's volume in the S-boost detector change whether the boost engages? Prints the S-boost gain for
   several input levels with the volume divided out (1.7.3.41) and without it (the 1.7.3.40 behaviour). */
#include <stdio.h>
#include <string.h>
#include <math.h>
#include "../apo/mm_apo_glue.h"

static unsigned g_n = 12345u;
static float noise(float amp) { g_n = g_n * 1103515245u + 12345u; return ((float)((g_n >> 16) & 0xFFFF) / 32768.0f - 1.0f) * amp; }

int main(void)
{
    static float buf[48000 * 2];
    double amps[] = { 0.001, 0.002, 0.0056, 0.01, 0.02 };
    for (int k = 0; k < 5; k++) {
        double got[2];
        for (int variant = 0; variant < 2; variant++) {
            MMChain ch; MMVoice vv[8]; MMSettings s; MMVoiceParams off; unsigned i, b;
            memset(&ch, 0, sizeof ch); memset(&vv, 0, sizeof vv); memset(&s, 0, sizeof s); memset(&off, 0, sizeof off);
            s.sib.on = 1; s.sib.boost_db = 12; s.sib.freq_hz = 6000; s.sib.sens_db = -18; s.sib.release_ms = 35;
            s.gain = 4.0f;
            mm_chain_set(&ch, &s, 48000.0f);
            if (variant == 1) ch.sib.p.det_gain = 1.0;   /* 1.7.3.40: the volume is not divided out */
            for (i = 0; i < 8; i++) mmv_set(&vv[i], &off, 48000.0);
            for (b = 0; b < 6; b++) {
                for (i = 0; i < 48000; i++) { float v = noise((float)amps[k]); buf[2 * i] = v; buf[2 * i + 1] = v; }
                mma_process(buf, 48000, 2, 1, 0.5f, 0.5f, 4.0f, &off, vv, &ch);
            }
            got[variant] = ch.sib.last_db;
        }
        printf("input %+.1f dBFS at 400 percent: S-boost %+.2f dB with the volume divided out, %+.2f dB without\n",
               20.0 * log10(amps[k]), got[0], got[1]);
    }
    return 0;
}
