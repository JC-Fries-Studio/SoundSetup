/* Linux test helper: runs mm_chain.h (equalizer, compressor, limiter: the same code as MicTuneDynamics.dll) on raw float32
 * interleaved stereo, so the tests can check that the C plugin and the C# code give the same sound.
 * Usage: dyn_reference rate eq_on lowcut bass lowmid presence treble preamp comp_on threshold ratio attack release makeup output
 *        [switch_frame eq_on lowcut bass lowmid presence treble preamp comp_on threshold ratio attack release makeup output]
 *        < in.f32 > out.f32
 * With the second set, the settings change at switch_frame (to test the fade).
 * 1.2.0+sboost: five more numbers per set turn the s-boost on: sib_on boost_db freq_hz sens_db release_ms.
 * With one set they come right after output (21 arguments in all). With two sets they come after both
 * sets: the five for the first set, then the five for the second (41 arguments in all).
 * Leave them out and the s-boost is off, exactly as before. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "mm_chain.h"

static void parse_sib(MMSettings* s, char** a)
{
    s->sib.on = atoi(a[0]); s->sib.boost_db = atof(a[1]); s->sib.freq_hz = atoi(a[2]);
    s->sib.sens_db = atof(a[3]); s->sib.release_ms = atof(a[4]);
}

static void parse(MMSettings* s, char** a)
{
    memset(s, 0, sizeof *s);
    s->eq.on = atoi(a[0]); s->eq.low_cut_hz = atoi(a[1]);
    s->eq.bass_db = atof(a[2]); s->eq.low_mid_db = atof(a[3]); s->eq.presence_db = atof(a[4]); s->eq.treble_db = atof(a[5]); s->eq.preamp_db = atof(a[6]);
    s->dyn.comp_on = atoi(a[7]); s->dyn.threshold_db = (float)atof(a[8]); s->dyn.ratio = (float)atof(a[9]);
    s->dyn.attack_ms = (float)atof(a[10]); s->dyn.release_ms = (float)atof(a[11]); s->dyn.makeup_db = (float)atof(a[12]); s->dyn.output_db = (float)atof(a[13]);
}

int main(int argc, char** argv)
{
    static MMChain ch;
    MMSettings s1, s2;
    long sw = -1, n = 0;
    float rate;
    if (argc < 16) return 2;
    rate = (float)atof(argv[1]);
    parse(&s1, argv + 2);
    if (argc >= 31) { sw = atol(argv[16]); parse(&s2, argv + 17); }
    if (argc == 21) parse_sib(&s1, argv + 16);
    if (argc >= 41) { parse_sib(&s1, argv + 31); parse_sib(&s2, argv + 36); }
    memset(&ch, 0, sizeof ch);
    mm_chain_set(&ch, &s1, rate);
    float fr[2];
    while (fread(fr, sizeof(float), 2, stdin) == 2) {
        if (n == sw) mm_chain_set(&ch, &s2, rate);
        float* io[2] = { &fr[0], &fr[1] };
        mm_chain_process(&ch, io, io, 2, 1);
        fwrite(fr, sizeof(float), 2, stdout);
        n++;
    }
    return 0;
}
