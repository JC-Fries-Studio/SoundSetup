/*
 * MicTune equalizer by JC Fries Studio: low cut, bass, low-mid, presence and treble, plus a preamp.
 * Plain C, no allocations and no system calls, so it is safe on the real-time audio thread.
 * The same filters are in src/Enhance.cs (Biquad and Enhancer) for the Virtual cable method and the Test,
 * and the tests check that both give the same samples.
 *
 * 1.1.1: the equalizer runs here, inside the MicTune plugin, instead of as Equalizer APO "Filter:" lines.
 * A change of settings fades from the old filters to the new ones over 30 ms, so it never clicks,
 * and Equalizer APO does not have to reload anything.
 */
#ifndef MM_EQ_H
#define MM_EQ_H
#include <math.h>
#include <string.h>

#ifndef MM_MAX_CH
#define MM_MAX_CH 2
#endif
#define MM_EQ_BANDS 5
#define MM_EQ_FADE_MS 30.0

/* Where each band sits. Same numbers as EnhanceParams in src/Enhance.cs. */
#define MM_BASS_HZ 120.0
#define MM_LOWMID_HZ 300.0
#define MM_PRESENCE_HZ 3500.0
#define MM_TREBLE_HZ 8000.0
#define MM_SHELF_Q 0.7071
#define MM_PEAK_Q 1.0

typedef struct MMEqParams {
    int    on;           /* 0 = equalizer off (sound passes untouched) */
    int    low_cut_hz;   /* 0 = no low cut */
    double bass_db, low_mid_db, presence_db, treble_db, preamp_db;
} MMEqParams;

typedef struct MMBiquad { double b0, b1, b2, a1, a2; } MMBiquad;

typedef struct MMEqDesign {
    MMBiquad f[MM_EQ_BANDS];
    int n;        /* how many filters are used */
    int has_hp;   /* 1 when the first one is the low cut */
    double pre;   /* preamp, linear */
} MMEqDesign;

typedef struct MMEq {
    MMEqDesign cur, old;
    double z[2][MM_MAX_CH][MM_EQ_BANDS][2]; /* [0] = cur, [1] = old (fading out) */
    int fade, fade_len;
    int has;
    MMEqParams p;
    double rate;
} MMEq;

/* Robert Bristow-Johnson's cookbook, as in Biquad.Make in src/Enhance.cs. kind: 0 high-pass, 1 low shelf, 2 peak, 3 high shelf. */
static MMBiquad mm_bq_make(int kind, double fc, double gain_db, double q, double rate)
{
    MMBiquad r;
    double w0, cw, sw, alpha, A, b0, b1, b2, a0, a1, a2, s;
    if (fc > rate * 0.45) fc = rate * 0.45;
    w0 = 2.0 * 3.14159265358979323846 * fc / rate; cw = cos(w0); sw = sin(w0);
    alpha = sw / (2.0 * q); A = pow(10.0, gain_db / 40.0);
    switch (kind) {
    case 0:
        b0 = (1 + cw) / 2; b1 = -(1 + cw); b2 = (1 + cw) / 2; a0 = 1 + alpha; a1 = -2 * cw; a2 = 1 - alpha; break;
    case 1:
        s = 2 * sqrt(A) * alpha;
        b0 = A * ((A + 1) - (A - 1) * cw + s); b1 = 2 * A * ((A - 1) - (A + 1) * cw); b2 = A * ((A + 1) - (A - 1) * cw - s);
        a0 = (A + 1) + (A - 1) * cw + s; a1 = -2 * ((A - 1) + (A + 1) * cw); a2 = (A + 1) + (A - 1) * cw - s; break;
    case 2:
        b0 = 1 + alpha * A; b1 = -2 * cw; b2 = 1 - alpha * A; a0 = 1 + alpha / A; a1 = -2 * cw; a2 = 1 - alpha / A; break;
    default:
        s = 2 * sqrt(A) * alpha;
        b0 = A * ((A + 1) + (A - 1) * cw + s); b1 = -2 * A * ((A - 1) + (A + 1) * cw); b2 = A * ((A + 1) + (A - 1) * cw - s);
        a0 = (A + 1) - (A - 1) * cw + s; a1 = 2 * ((A - 1) - (A + 1) * cw); a2 = (A + 1) - (A - 1) * cw - s; break;
    }
    r.b0 = b0 / a0; r.b1 = b1 / a0; r.b2 = b2 / a0; r.a1 = a1 / a0; r.a2 = a2 / a0;
    return r;
}

static void mm_eq_design(MMEqDesign* d, const MMEqParams* p, double rate)
{
    d->n = 0; d->has_hp = 0; d->pre = 1.0;
    if (!p->on) return;
    if (p->low_cut_hz > 0) { d->f[d->n++] = mm_bq_make(0, p->low_cut_hz, 0, MM_SHELF_Q, rate); d->has_hp = 1; }
    d->f[d->n++] = mm_bq_make(1, MM_BASS_HZ, p->bass_db, MM_SHELF_Q, rate);
    d->f[d->n++] = mm_bq_make(2, MM_LOWMID_HZ, p->low_mid_db, MM_PEAK_Q, rate);
    d->f[d->n++] = mm_bq_make(2, MM_PRESENCE_HZ, p->presence_db, MM_PEAK_Q, rate);
    d->f[d->n++] = mm_bq_make(3, MM_TREBLE_HZ, p->treble_db, MM_SHELF_Q, rate);
    d->pre = pow(10.0, p->preamp_db / 20.0);
}

static int mm_eq_same(const MMEqParams* a, const MMEqParams* b)
{
    if (a->on != b->on) return 0;
    if (!a->on) return 1;
    return a->low_cut_hz == b->low_cut_hz && a->bass_db == b->bass_db && a->low_mid_db == b->low_mid_db
        && a->presence_db == b->presence_db && a->treble_db == b->treble_db && a->preamp_db == b->preamp_db;
}

/* New settings or sample rate. The first call (or smooth = 0) starts clean; later calls fade over 30 ms. */
static void mm_eq_set(MMEq* e, const MMEqParams* p, double rate, int smooth)
{
    MMEqDesign nd;
    if (rate <= 1000.0) rate = 48000.0;
    if (e->has && e->rate == rate && mm_eq_same(&e->p, p)) return;
    mm_eq_design(&nd, p, rate);
    if (!e->has || !smooth || e->rate != rate) {
        memset(e->z, 0, sizeof e->z);
        e->cur = nd; e->fade = 0;
    } else {
        /* The old filters keep running and fade out; the new ones start from the old filters' state when they line up. */
        e->old = e->cur;
        memcpy(e->z[1], e->z[0], sizeof e->z[0]);
        if (nd.n != e->cur.n || nd.has_hp != e->cur.has_hp) memset(e->z[0], 0, sizeof e->z[0]);
        e->cur = nd;
        e->fade_len = (int)(rate * MM_EQ_FADE_MS * 0.001);
        if (e->fade_len < 1) e->fade_len = 1;
        e->fade = e->fade_len;
    }
    e->p = *p; e->rate = rate; e->has = 1;
}

static double mm_eq_run(const MMEqDesign* d, double (*z)[2], double x)
{
    int k;
    double v = x * d->pre;
    for (k = 0; k < d->n; k++) {
        const MMBiquad* f = &d->f[k];
        double y = f->b0 * v + z[k][0];
        z[k][0] = f->b1 * v - f->a1 * y + z[k][1];
        z[k][1] = f->b2 * v - f->a2 * y;
        v = y;
    }
    return v;
}

/* One frame of nc channels, in place. */
static void mm_eq_sample(MMEq* e, float* x, int nc)
{
    int c;
    if (e->fade > 0) {
        double f = 1.0 - (double)e->fade / (double)e->fade_len;
        for (c = 0; c < nc; c++) {
            double yn = mm_eq_run(&e->cur, e->z[0][c], x[c]);
            double yo = mm_eq_run(&e->old, e->z[1][c], x[c]);
            x[c] = (float)(yo + (yn - yo) * f);
        }
        e->fade--;
    } else if (e->cur.n > 0 || e->cur.pre != 1.0) {
        for (c = 0; c < nc; c++) x[c] = (float)mm_eq_run(&e->cur, e->z[0][c], x[c]);
    }
    /* Tiny numbers to zero, so silence costs no slow denormal maths.
       1.7.3.32: the filters that are fading OUT keep running too (z[1]), and they were never flushed, so during the
       30 ms after a settings change the old filters' state could sit in the denormal range and cost far more than
       the flush does. Both sets are flushed now, and the check runs while a fade is in progress as well. */
    if ((e->fade & 63) == 0) {
        int k, set;
        for (set = 0; set < 2; set++) {
            if (set == 1 && e->fade <= 0) break;   /* nothing is fading out */
            for (c = 0; c < nc; c++) for (k = 0; k < MM_EQ_BANDS; k++) {
                if (fabs(e->z[set][c][k][0]) < 1e-25) e->z[set][c][k][0] = 0;
                if (fabs(e->z[set][c][k][1]) < 1e-25) e->z[set][c][k][1] = 0;
            }
        }
    }
}

#endif
