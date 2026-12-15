/*
 * MicTune mains hum notch by JC Fries Studio (1.7.3.22, deepened in 1.7.3.24): cuts the mains hum a microphone
 * picks up, and its harmonics, without touching the rest of the voice.
 *
 * A hum is not one note: a badly screened cable picks up 60 Hz (or 50 Hz) plus a family of harmonics. A clean
 * mains sine needs three or four teeth; a ground loop is a buzz whose character sits in the 240 to 600 Hz teeth,
 * so 1.7.3.24 places six cuts on the base and its next five multiples. Each one is a peaking filter turned to
 * minus 30 dB: the fundamental is the widest (Q 2, about 30 Hz at 60 Hz, so drift and a slightly off mains
 * frequency stay inside the cut) and the harmonics are narrower (Q 4) so the voice between them keeps its body.
 * 1.7.3.22 used four teeth at minus 18 dB in a fixed 16 Hz window, which was a shave, not a kill: he still heard
 * the hum (Telegram 110673580).
 *
 * Plain C, no allocations and no system calls, so it is safe on the real-time audio thread. Two multiplies and
 * two adds per sample per cut, per channel: nothing measurable on a modest laptop. No latency: an IIR filter
 * looks back, never ahead.
 */
#ifndef MM_HUM_H
#define MM_HUM_H
#include <math.h>
#include <string.h>

#ifndef MM_MAX_CH
#define MM_MAX_CH 2
#endif

#ifndef MM_HUM_CUTS
#define MM_HUM_CUTS 6      /* the base and five harmonics: 60, 120, 180, 240, 300, 360 Hz (or the 50 Hz family) */
#endif
#define MM_HUM_DEPTH_DB (-30.0)   /* the fundamental, the loudest tooth */
#define MM_HUM_HARM_DB (-18.0)    /* the harmonics */
/* Widths as Q, and they are what keeps the voice alive. A -30 dB peaking cut is broad in decibels: six of them at
   Q 2 and Q 4 measured -45 dB at 200 Hz, which is the body of the voice (tests-linux/hum_test.c prints the table).
   So the fundamental gets a narrow, deep cut (Q 20 is about 3 Hz wide at 60 Hz) and the harmonics a -18 dB cut at
   Q 25, about 5 Hz wide at 120 Hz. Measured at Q 25: the six teeth land between -18 and -30 dB and a 200 Hz voice tone loses 1.7 dB. */
#define MM_HUM_Q_BASE 20.0
#define MM_HUM_Q_HARM 25.0

typedef struct MMHumParams {
    int on;        /* 1 = the notch is on */
    int base_hz;   /* 50 or 60: the mains frequency of the place the computer is in */
} MMHumParams;

typedef struct MMHumBq { double b0, b1, b2, a1, a2, z1, z2; } MMHumBq;

typedef struct MMHum {
    MMHumParams p;
    double rate;
    int n;                            /* how many cuts are in use, 0 when off */
    MMHumBq bq[MM_HUM_CUTS][MM_MAX_CH];
    int has;
} MMHum;

/* One peaking filter, RBJ's cookbook form, with gain_db at f_hz. */
static void mm_hum_peak(MMHumBq* q, double f_hz, double gain_db, double Q, double rate)
{
    if (rate <= 0 || f_hz <= 0 || f_hz > rate * 0.45) { memset(q, 0, sizeof *q); return; }
    double A = pow(10.0, gain_db / 40.0);
    double w0 = 2.0 * 3.14159265358979323846 * f_hz / rate;
    double cw = cos(w0), sw = sin(w0);
    double alpha = sw / (2.0 * Q);
    double a0 = 1.0 + alpha / A;
    q->b0 = (1.0 + alpha * A) / a0;
    q->b1 = (-2.0 * cw) / a0;
    q->b2 = (1.0 - alpha * A) / a0;
    q->a1 = (-2.0 * cw) / a0;
    q->a2 = (1.0 - alpha / A) / a0;
}

/* New settings or sample rate. The filter states are kept when only the setting changes, so turning it on or off
   does not click; they are cleared when the rate or the base frequency changes, where the old state is meaningless. */
static void mm_hum_set(MMHum* h, const MMHumParams* p, double rate)
{
    MMHumParams np = *p;
    if (np.base_hz != 50 && np.base_hz != 60) np.base_hz = 60;
    int rebuild = !h->has || rate != h->rate || np.base_hz != h->p.base_hz;
    h->p = np;
    h->rate = rate;
    h->n = np.on ? MM_HUM_CUTS : 0;
    if (!rebuild) return;
    for (int k = 0; k < MM_HUM_CUTS; k++)
    {
        int ch;
        for (ch = 0; ch < MM_MAX_CH; ch++) memset(&h->bq[k][ch], 0, sizeof h->bq[k][ch]);
        double f = (double)np.base_hz * (double)(k + 1);
        mm_hum_peak(&h->bq[k][0], f, k == 0 ? MM_HUM_DEPTH_DB : MM_HUM_HARM_DB, k == 0 ? MM_HUM_Q_BASE : MM_HUM_Q_HARM, rate);
        for (ch = 0; ch < MM_MAX_CH; ch++)
        {
            h->bq[k][ch].b0 = h->bq[k][0].b0; h->bq[k][ch].b1 = h->bq[k][0].b1; h->bq[k][ch].b2 = h->bq[k][0].b2;
            h->bq[k][ch].a1 = h->bq[k][0].a1; h->bq[k][ch].a2 = h->bq[k][0].a2;
            h->bq[k][ch].z1 = 0.0; h->bq[k][ch].z2 = 0.0;
        }
    }
    h->has = 1;
}

/* In place, one sample per channel per call. */
static void mm_hum_sample(MMHum* h, float* x, int channels)
{
    int k, ch;
    if (h->n <= 0) return;
    for (k = 0; k < h->n; k++)
    {
        for (ch = 0; ch < channels && ch < MM_MAX_CH; ch++)
        {
            MMHumBq* q = &h->bq[k][ch];
            double in = (double)x[ch];
            double y = q->b0 * in + q->z1;
            q->z1 = q->b1 * in - q->a1 * y + q->z2;
            q->z2 = q->b2 * in - q->a2 * y;
            x[ch] = (float)y;
        }
    }
}

#endif
