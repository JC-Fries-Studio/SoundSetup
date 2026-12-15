/* Checks plugin/mm_voice.h (C) against src/VoiceClean.cs (C#): reads the input and the C# output that the C# tests dump
 * (MICTUNE_DUMP=dir dotnet run in tests/), runs the C version with the same numbers and compares sample by sample.
 *
 * 1.7.3.31: the C side used to be run with 80 Hz and 10 dB, the numbers the Voice preset carried before 1.7.3.22, while
 * the app's preset had moved to 50 Hz and 6 dB. Two different settings, so the two outputs differed by what looked like
 * 20 samples of delay and 1.9 percent of level, and the comparison was quarantined for it. The numbers now come from
 * voice_params.txt, which the C# side writes into the same folder, so the two can no longer be tested against
 * different settings. Each stage is compared on its own as well, so a real difference names the stage that made it.
 *
 * Usage: voice_test DIR   Build: gcc -O2 -o voice_test voice_test.c -lm */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include "../plugin/mm_voice.h"

static int fails = 0;
static void check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }
static double rms(const float* a, int from, int to) { double s = 0; int i; for (i = from; i < to; i++) s += (double)a[i] * a[i]; return sqrt(s / (to - from)); }
static unsigned seed = 99;
static double rnd(void) { seed = seed * 1664525u + 1013904223u; return (seed >> 8) / (double)(1 << 24) * 2 - 1; }

static MMVoice vox;

/* the numbers the C# side rendered with, from the file it writes next to its dumps */
static void read_params(const char* dir, MMVoiceParams* p, int* rate)
{
    char path[512], line[256];
    FILE* f;
    snprintf(path, sizeof path, "%s/voice_params.txt", dir);
    f = fopen(path, "r");
    if (!f) { printf("  (no voice_params.txt: using the numbers in this file)\n"); return; }
    while (fgets(line, sizeof line, f)) {
        int v; double d;
        if (sscanf(line, "highpass=%d", &v) == 1) p->highpass_hz = v;
        else if (sscanf(line, "noise=%lf", &d) == 1) p->noise_db = d;
        else if (sscanf(line, "gate=%d", &v) == 1) p->gate_on = v;
        else if (sscanf(line, "gate_db=%lf", &d) == 1) p->gate_db = d;
        else if (sscanf(line, "gate_range=%lf", &d) == 1) p->gate_range_db = d;
        else if (sscanf(line, "declick=%d", &v) == 1) p->declick = v;
        else if (sscanf(line, "rate=%d", &v) == 1) *rate = v;
    }
    fclose(f);
    printf("  C# rendered with: high-pass %d Hz, noise %g dB, gate %d (%g dB, %g dB range), de-click %d, %d Hz\n",
           p->highpass_hz, p->noise_db, p->gate_on, p->gate_db, p->gate_range_db, p->declick, *rate);
}

int main(int argc, char** argv)
{
    MMVoiceParams p;
    int n = 0, i, R = 48000;
    static float in[48000 * 4], cs[48000 * 4], out[48000 * 4];
    static float st[4][48000 * 4], csst[4][48000 * 4];
    static const char* stName[4] = { "voice_cs_1_hp.f32", "voice_cs_2_declick.f32", "voice_cs_3_nr.f32", "voice_cs_4_gate.f32" };
    static const char* stLabel[4] = { "high-pass", "de-click", "noise reduction", "gate" };
    char path[512];
    FILE* f;
    memset(&p, 0, sizeof p);
    p.on = 1; p.highpass_hz = 80; p.noise_db = 10; p.gate_on = 1; p.gate_db = -52; p.gate_range_db = 15; p.declick = 1;

    if (argc > 1) {
        read_params(argv[1], &p, &R);
        snprintf(path, sizeof path, "%s/voice_in.f32", argv[1]); f = fopen(path, "rb");
        if (!f) { printf("FAIL cannot open %s\n", path); return 1; }
        n = (int)fread(in, 4, 48000 * 4, f); fclose(f);
        snprintf(path, sizeof path, "%s/voice_cs_out.f32", argv[1]); f = fopen(path, "rb");
        if (!f) { printf("FAIL cannot open %s\n", path); return 1; }
        i = (int)fread(cs, 4, 48000 * 4, f); fclose(f);
        check(i == n && n > 0, "C# input and output files have the same length");
        memset(&vox, 0, sizeof vox);
        mmv_set(&vox, &p, R);
        /* stage by stage, so a difference names the stage that made it */
        for (i = 0; i < n; i++) {
            double h = in[i];
            if (p.highpass_hz > 0) { h = mmv_bq_run(&vox.hp[0], h); h = mmv_bq_run(&vox.hp[1], h); }
            st[0][i] = (float)h;
            st[1][i] = p.declick ? mmv_click(&vox, (float)h) : (float)h;
            st[2][i] = mmv_nr(&vox, st[1][i]);
            st[3][i] = mmv_gate(&vox, st[2][i]);
            out[i] = st[3][i];
        }
        for (int k = 0; k < 4; k++) {
            snprintf(path, sizeof path, "%s/%s", argv[1], stName[k]);
            f = fopen(path, "rb");
            if (!f) continue;
            int m = (int)fread(csst[k], 4, 48000 * 4, f);
            fclose(f);
            if (m != n) { check(0, "a C# stage dump has the wrong length"); continue; }
            double md = 0; int at = 0;
            for (i = 0; i < n; i++) { double d = fabs((double)st[k][i] - csst[k][i]); if (d > md) { md = d; at = i; } }
            printf("  stage %-16s largest difference %.3g at sample %d\n", stLabel[k], md, at);
            check(md < 1e-6, "C and C# agree on the stage output (largest difference under 1e-6)");
        }
        {
            double md = 0, ref = 0; int worst = 0;
            for (i = 0; i < n; i++) { double d = fabs((double)out[i] - cs[i]); if (d > md) { md = d; worst = i; } ref += (double)cs[i] * cs[i]; }
            printf("  C against C#: largest difference %.3g at sample %d; C# output rms %.4f\n", md, worst, sqrt(ref / n));
            check(md < 1e-6, "C voice clean-up gives the same samples as the C# one (largest difference under 1e-6)");
            check(vox.repaired >= 1, "C: the click in the test signal was repaired");
        }
    }
    /* stand-alone checks */
    {
        int N = 48000 * 3;
        static float hiss[48000 * 3], o[48000 * 3];
        MMVoiceParams q = p; q.noise_db = 12; q.gate_on = 0; q.declick = 0; q.highpass_hz = 0;
        for (i = 0; i < N; i++) hiss[i] = (float)(0.003 * rnd() * 1.7320508);
        memset(&vox, 0, sizeof vox); mmv_set(&vox, &q, 48000);
        for (i = 0; i < N; i++) o[i] = mmv_process(&vox, hiss[i]);
        { double b = 20 * log10(rms(hiss, 2 * 48000, N)), a = 20 * log10(rms(o, 2 * 48000, N)); printf("  hiss %.1f dB to %.1f dB\n", b, a); check(b - a >= 8, "C noise reduction 12 dB lowers steady hiss by at least 8 dB"); }
        q.noise_db = 0;
        memset(&vox, 0, sizeof vox); mmv_set(&vox, &q, 48000);
        for (i = 0; i < N; i++) o[i] = mmv_process(&vox, hiss[i]);
        { double md = 1; int dd, d = 511 + vox.gate_la;
          for (dd = d - 1; dd <= d + 1; dd++) { double m2 = 0; for (i = 3000; i < N; i++) { double e = fabs((double)o[i] - hiss[i - dd]); if (e > m2) m2 = e; } if (m2 < md) md = m2; }
          check(md < 1e-5, "C: with every stage at 0 the sound only comes out delayed, unchanged"); }
    }
    printf(fails ? "%d FAILED\n" : "ALL PASSED\n", fails);
    return fails;
}
