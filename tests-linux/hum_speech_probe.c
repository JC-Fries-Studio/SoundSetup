/* Probe: what the adaptive hum canceler does when a voice starts and stops on top of a steady hum.
   Reproduces what he hears ("when I speak, after a short delay the hum becomes audible again") and prints
   the hum level at 60, 120 and 180 Hz in every 200 ms window, together with the canceler's own state at the
   end of that window (speech flag, fade counter, quiet level, input power, first coefficient, its meter).

   The "voice" is a set of amplitude-modulated tones at 250, 550, 1000 and 1750 Hz: none of them sits on a
   mains harmonic, so a projection at 60/120/180 sees the hum and nothing else, while the level step is the
   one a real voice makes (about 15 dB above the hum) so the detector is exercised the way it is in the app.

   usage: hum_speech_probe [start] [end] [amp per tone] */
#include <stdio.h>
#include <stdlib.h>
#include <math.h>
#include <string.h>
#include "../plugin/mm_humcancel.h"

#define RATE 44100
#define PI2 6.283185307179586
#define NH 13
static const double rel_db[NH] = { 0, -2.9, -5.1, -11.4, -16.6, -14.9, -22.0, -24.0, -19.0, -22.0, -23.0, -25.6, -36.0 };
static const double FUND = 0.079;

#define NLEN (RATE * 8)
#define WIN (RATE / 5)
#define NWIN (NLEN / WIN)
static float in[NLEN], out[NLEN];
static int st_speech[NWIN], st_fade[NWIN];
static double st_wk[NWIN][4];
static double st_kk[NWIN][4];
static int st_keep[NWIN];
static double st_lvl[NWIN];
static double st_w0[NWIN], st_quiet[NWIN], st_pow[NWIN], st_est[NWIN], st_res[NWIN], st_meter[NWIN], st_f0[NWIN];

static void add_hum(float* buf, int n)
{
    for (int i = 0; i < n; i++) {
        double t = (double)i / RATE, v = 0.0;
        for (int k = 0; k < NH; k++) v += FUND * pow(10.0, rel_db[k] / 20.0) * sin(PI2 * 60.0 * (k + 1) * t + 0.37 * k);
        buf[i] = (float)v;
    }
}

/* syllable-enveloped tone burst: 120 ms on, 80 ms off, raised-cosine edges */
static double g_per = 0.2;   /* syllable period; 0 = continuous */
static void add_voice(float* buf, int n, double t_start, double t_end, double amp)
{
    static const double f[4] = { 250.0, 550.0, 1000.0, 1750.0 };
    for (int i = 0; i < n; i++) {
        double t = (double)i / RATE;
        if (t < t_start || t >= t_end) continue;
        double tt = t - t_start, per = g_per, ph = per > 0 ? fmod(tt, per) : 0.0, env = per > 0 ? 0.0 : 1.0;
        if (per > 0 && ph < 0.12) {
            env = 1.0;
            if (ph < 0.02) env = 0.5 - 0.5 * cos(PI2 * ph / 0.04);
            if (ph > 0.10) env = 0.5 - 0.5 * cos(PI2 * (0.12 - ph) / 0.04);
        }
        double v = 0.0;
        for (int k = 0; k < 4; k++) v += amp * env * sin(PI2 * f[k] * t + k);
        buf[i] = (float)(buf[i] + v);
    }
}

/* amplitude of one frequency in a block, Hann window (sidelobes far enough down that a neighbouring
   harmonic cannot leak into the bin) */
static double tone(const float* x, int n, double f)
{
    double re = 0.0, im = 0.0, ws = 0.0, w = PI2 * f / RATE;
    for (int i = 0; i < n; i++) {
        double g = 0.5 - 0.5 * cos(PI2 * (double)i / (double)(n - 1));
        re += g * (double)x[i] * cos(w * i);
        im += g * (double)x[i] * sin(w * i);
        ws += g;
    }
    return 2.0 * sqrt(re * re + im * im) / ws;
}
static double db(double a, double b) { return 20.0 * log10((b > 1e-12 ? b : 1e-12) / (a > 1e-12 ? a : 1e-12)); }
static double dbs(double a) { return 10.0 * log10(a > 1e-20 ? a : 1e-20); }

int main(int argc, char** argv)
{
    double t0 = 2.0, t1 = 3.0, amp = 0.25;
    if (argc > 1) t0 = atof(argv[1]);
    if (argc > 2) t1 = atof(argv[2]);
    if (argc > 3) amp = atof(argv[3]);
    if (argc > 4) g_per = atof(argv[4]);
    int off = (argc > 5 && argv[5][0] == 'o');

    MMHumCancel h;
    MMHumCancelParams p; memset(&p, 0, sizeof p); p.on = off ? 0 : 1; p.base_hz = 60;
    memset(&h, 0, sizeof h); h.has = 0; mm_hc_set(&h, &p, RATE);
    add_hum(in, NLEN);
    add_voice(in, NLEN, t0, t1, amp);
    memcpy(out, in, sizeof(float) * NLEN);

    printf("hum %.1f dBFS rms; voice tones 250/550/1000/1750 Hz, syllables 120 ms on 80 ms off, %.2f-%.2f s at %.2f per tone\n",
           10.0 * log10(0.006198), t0, t1, amp);

    int prev_speech = -1, prev_fade = 0;
    for (int i = 0; i < NLEN; i++) {
        float x = in[i];
        mm_hc_sample(&h, &x, 1);
        out[i] = x;
        if (h.speech != prev_speech) {
            printf("  t=%6.3f s  speech -> %d  (input %.1f dB, quiet %.1f dB)\n", (double)i / RATE, h.speech, dbs(h.pow), dbs(h.quiet));
            prev_speech = h.speech;
        }
        if ((h.fade > 0) != (prev_fade > 0)) {
            printf("  t=%6.3f s  fade   -> %d  (input %.1f dB, slow %.1f dB, quiet %.1f dB)\n", (double)i / RATE, h.fade > 0, dbs(h.pow), dbs(h.slow), dbs(h.quiet));
            prev_fade = h.fade;
        }
        if ((i + 1) % WIN == 0) {
            int w = (i + 1) / WIN - 1;
            st_speech[w] = h.speech; st_fade[w] = h.fade;
            st_w0[w] = sqrt(h.wr[0][0] * h.wr[0][0] + h.wi[0][0] * h.wi[0][0]);
            for (int kk = 0; kk < 4; kk++) { st_wk[w][kk] = sqrt(h.wr[kk][0]*h.wr[kk][0] + h.wi[kk][0]*h.wi[kk][0]); st_kk[w][kk] = sqrt(h.kr[kk][0]*h.kr[kk][0] + h.ki[kk][0]*h.ki[kk][0]); }
            st_keep[w] = h.keep;
            st_quiet[w] = dbs(h.quiet); st_pow[w] = dbs(h.pow); st_lvl[w] = dbs(h.lvl);
            st_est[w] = dbs(h.est); st_res[w] = dbs(h.res);
            st_meter[w] = h.atten_db; st_f0[w] = h.f0;
        }
    }

    printf("\nwindow(s)   | 60 Hz in / out / att | 120 Hz in / out / att | 180 Hz in / out / att | spk fade |w0|    quiet  input  est    res    meter  f0  | |w1|   |w2|   |w3|\n");
    for (int w = 0; w < NWIN; w++) {
        int s = w * WIN;
        double i60 = tone(in + s, WIN, 60.0), i120 = tone(in + s, WIN, 120.0), i180 = tone(in + s, WIN, 180.0);
        double o60 = tone(out + s, WIN, 60.0), o120 = tone(out + s, WIN, 120.0), o180 = tone(out + s, WIN, 180.0);
        printf("%5.2f-%-5.2f | %6.1f %6.1f %+6.1f | %6.1f %6.1f %+6.1f | %6.1f %6.1f %+6.1f |  %d   %4d %.4f %6.1f %6.1f %6.1f %6.1f %+6.1f %6.3f\n",
               (double)s / RATE, (double)(s + WIN) / RATE,
               dbs(i60 * i60 / 2), dbs(o60 * o60 / 2), db(i60, o60),
               dbs(i120 * i120 / 2), dbs(o120 * o120 / 2), db(i120, o120),
               dbs(i180 * i180 / 2), dbs(o180 * o180 / 2), db(i180, o180),
               st_speech[w], st_fade[w], st_w0[w], st_quiet[w], st_pow[w], st_est[w], st_res[w], st_meter[w], st_f0[w]);
        printf("            |  lvl %.1f quiet %.1f pow %.1f  ratio pow/lvl %.2f  |  w: %.5f %.5f %.5f   keep(%d): %.5f %.5f %.5f   hum: %.5f %.5f %.5f\n", st_lvl[w], st_quiet[w], st_pow[w], pow(10.0,(st_pow[w]-st_lvl[w])/10.0), st_wk[w][0], st_wk[w][1], st_wk[w][2], st_keep[w], st_kk[w][0], st_kk[w][1], st_kk[w][2], FUND, FUND*0.716, FUND*0.556);
    }
    return 0;
}
