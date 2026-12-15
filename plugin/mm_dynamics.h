/*
 * MicTune dynamics by JC Fries Studio: compressor, output gain and a safety limiter.
 * Plain C, no allocations, no system calls, no library calls but logf/expf/fabsf, so it is safe
 * on the real-time audio thread. The same math is in src/Enhance.cs (Dynamics class) for the
 * Virtual cable method and for the Test, and the tests check that both give the same samples.
 *
 * 1.1.1, rewritten so every setting sounds clean (1.1.0 crackled, "like frying"):
 *  - The compressor measures loudness (RMS over about 10 ms), not every single sample. 1.1.0 followed
 *    each sample's height, so its gain wobbled inside every wave of the voice and distorted it.
 *  - Its gain moves smoothly in dB, with at least 3 ms attack and 40 ms release whatever is chosen.
 *  - The safety limiter looks 1.5 ms ahead and fades its gain down in a straight line before a peak
 *    arrives, then releases over 120 ms. 1.1.0 cut each loud sample on its own, which is clipping.
 *  - The makeup gain fades out in pauses, so the compressor never turns the background hiss up.
 *  - Tiny numbers are set to zero (no slow denormal maths in silence).
 */
#ifndef MM_DYNAMICS_H
#define MM_DYNAMICS_H
#include <math.h>

#ifndef MM_MAX_CH
#define MM_MAX_CH 2
#endif
#define MM_MAX_LOOKAHEAD 1024   /* samples; 1.5 ms needs 72 at 48 kHz, 288 at 192 kHz */

typedef struct MMDynParams {
    int   comp_on;        /* 1 = compressor on (the limiter always runs) */
    float threshold_db;   /* e.g. -24 */
    float ratio;          /* e.g. 2.5 */
    float attack_ms;      /* e.g. 10 */
    float release_ms;     /* e.g. 200 */
    float makeup_db;      /* e.g. 2 */
    float output_db;      /* output gain, after the compressor */
    int   limit_on;       /* 1 = safety limiter on. Off only when the equalizer and the compressor are both off. */
} MMDynParams;

typedef struct MMDyn {
    MMDynParams p;
    float rate;
    int   la;                /* lookahead in samples (the delay) */
    int   win;               /* la + 1 */
    int   pos;
    float ms;                /* mean square level */
    float gain_db;           /* smoothed compressor gain (reduction plus makeup) */
    float hold;              /* limiter gain before the straight-line fade */
    float c_rms, a_att, a_rel, a_lim, out_lin;
    float buf[MM_MAX_CH][MM_MAX_LOOKAHEAD];
    float hist[MM_MAX_LOOKAHEAD];  /* limiter gain per frame, for the straight-line fade */
    double sum;                    /* running sum of hist */
    float dq_val[MM_MAX_LOOKAHEAD]; /* sliding minimum of the gain each frame needs (monotonic queue) */
    int   dq_age[MM_MAX_LOOKAHEAD];
    int   dq_head, dq_count, age;
    /* For Status: how hard it works right now (positive dB). */
    float reduction_db;
    float limiter_db;
} MMDyn;

#define MM_KNEE_DB 6.0f
#define MM_CEILING 0.891251f      /* -1 dBFS: the loudest sample that ever leaves */
#define MM_RMS_MS 10.0f
#define MM_LOOKAHEAD_MS 1.5f
#define MM_LIMIT_RELEASE_MS 120.0f
#define MM_MIN_ATTACK_MS 3.0f
#define MM_MIN_RELEASE_MS 40.0f
#define MM_GUARD_DB 30.0f         /* makeup fully off this far below the threshold */
#define MM_GUARD_WIDTH_DB 10.0f   /* and fully on 10 dB above that */

static float mm_db_to_lin(float db) { return expf(db * 0.115129255f); } /* 10^(db/20) */

static float mm_coef(float ms, float rate)
{
    if (ms < 0.01f) ms = 0.01f;
    return expf(-1.0f / (ms * 0.001f * rate));
}

static void mm_dyn_reset(MMDyn* d)
{
    d->pos = 0; d->ms = 0.0f; d->gain_db = 0.0f; d->hold = 1.0f;
    d->reduction_db = 0.0f; d->limiter_db = 0.0f;
    d->dq_head = 0; d->dq_count = 0; d->age = 0;
    d->sum = (double)(d->win > 0 ? d->win : 1);
    for (int i = 0; i < MM_MAX_LOOKAHEAD; i++) {
        d->hist[i] = 1.0f; d->dq_val[i] = 1.0f; d->dq_age[i] = 0;
        for (int c = 0; c < MM_MAX_CH; c++) d->buf[c][i] = 0.0f;
    }
}

/* Settings and sample rate. Call mm_dyn_reset once before the first sound. */
static void mm_dyn_configure(MMDyn* d, const MMDynParams* p, float rate)
{
    int la;
    d->p = *p;
    if (d->p.ratio < 1.0f) d->p.ratio = 1.0f;
    if (d->p.attack_ms < MM_MIN_ATTACK_MS) d->p.attack_ms = MM_MIN_ATTACK_MS;
    if (d->p.release_ms < MM_MIN_RELEASE_MS) d->p.release_ms = MM_MIN_RELEASE_MS;
    d->rate = rate > 1000.0f ? rate : 48000.0f;
    d->c_rms = 1.0f - expf(-1.0f / (MM_RMS_MS * 0.001f * d->rate));
    d->a_att = mm_coef(d->p.attack_ms, d->rate);
    d->a_rel = mm_coef(d->p.release_ms, d->rate);
    d->a_lim = mm_coef(MM_LIMIT_RELEASE_MS, d->rate);
    d->out_lin = mm_db_to_lin(d->p.output_db);
    la = (int)(d->rate * MM_LOOKAHEAD_MS * 0.001f + 0.5f);
    if (la < 1) la = 1;
    if (la > MM_MAX_LOOKAHEAD - 1) la = MM_MAX_LOOKAHEAD - 1;
    if (la != d->la) { d->la = la; d->win = la + 1; mm_dyn_reset(d); }
}

/* Gain change in dB the compressor wants for an input level in dB (soft knee). 0 or below. */
static float mm_gain_computer(float x_db, float t, float r)
{
    float over = x_db - t, y;
    if (2.0f * over < -MM_KNEE_DB) y = x_db;
    else if (2.0f * over > MM_KNEE_DB) y = t + over / r;
    else { float k = over + MM_KNEE_DB * 0.5f; y = x_db + (1.0f / r - 1.0f) * k * k / (2.0f * MM_KNEE_DB); }
    return y - x_db;
}

/* Makeup gain at this level: full for speech, none in pauses, so hiss is never made louder. */
static float mm_makeup_at(float x_db, float t, float makeup_db)
{
    float f = (x_db - (t - MM_GUARD_DB)) / MM_GUARD_WIDTH_DB;
    if (f < 0.0f) f = 0.0f;
    if (f > 1.0f) f = 1.0f;
    return makeup_db * f;
}

/* One frame of nc channels (nc <= MM_MAX_CH): x in, y out (may be the same array). */
static void mm_dyn_sample(MMDyn* d, const float* x, float* y, int nc)
{
    int c, k;
    float sq = 0.0f, g, peak = 0.0f, r, t, gl;
    int pos = d->pos, win = d->win, idx;

    /* 1.7.3.32: a chain that was never configured used to hang here (win 0 made the sliding-minimum loop run forever)
       and would have silenced the microphone if it had not. An unconfigured stage now passes the sound through. */
    if (win < 1 || d->la < 1) { for (c = 0; c < nc; c++) y[c] = x[c]; return; }

    /* 1. Loudness, from the louder channel (linked, so the voice does not move left and right). */
    for (c = 0; c < nc; c++) { float v = x[c]; v *= v; if (v > sq) sq = v; }
    d->ms += d->c_rms * (sq - d->ms);
    if (d->ms < 1e-20f) d->ms = 0.0f;

    /* 2. Compressor gain, smoothed in dB. */
    if (d->p.comp_on) {
        float x_db = 4.34294482f * logf(d->ms + 1e-12f) + 3.0103f; /* RMS level read like a peak level */
        float gr = mm_gain_computer(x_db, d->p.threshold_db, d->p.ratio);
        float target = gr + mm_makeup_at(x_db, d->p.threshold_db, d->p.makeup_db);
        float a = target < d->gain_db ? d->a_att : d->a_rel;
        d->gain_db = target + (d->gain_db - target) * a;
        if (fabsf(d->gain_db - target) < 1e-6f) d->gain_db = target;
        d->reduction_db = -gr;
    } else {
        /* Off: glide back to no change, so turning the compressor off never clicks. */
        d->gain_db *= d->a_rel;
        if (fabsf(d->gain_db) < 1e-4f) d->gain_db = 0.0f;
        d->reduction_db = 0.0f;
    }
    g = mm_db_to_lin(d->gain_db) * d->out_lin;

    /* 3. Into the lookahead line, and what the limiter must do for this frame. */
    for (c = 0; c < nc; c++) {
        float v = x[c] * g, a = fabsf(v);
        d->buf[c][pos] = v;
        if (a > peak) peak = a;
    }
    r = (d->p.limit_on && peak > MM_CEILING) ? MM_CEILING / peak : 1.0f;

    /* 4. Limiter: the lowest gain needed anywhere in the window (sliding minimum) ... */
    d->age++;
    if (d->age > 1000000000) { /* keep the frame counter small; ages are only compared within the window */
        for (k = 0; k < d->dq_count; k++) { idx = (d->dq_head + k) % MM_MAX_LOOKAHEAD; d->dq_age[idx] -= 999000000; }
        d->age -= 999000000;
    }
    while (d->dq_count > 0) {
        idx = (d->dq_head + d->dq_count - 1) % MM_MAX_LOOKAHEAD;
        if (d->dq_val[idx] >= r) d->dq_count--; else break;
    }
    idx = (d->dq_head + d->dq_count) % MM_MAX_LOOKAHEAD;
    d->dq_val[idx] = r; d->dq_age[idx] = d->age; d->dq_count++;
    while (d->dq_age[d->dq_head] <= d->age - win) { d->dq_head = (d->dq_head + 1) % MM_MAX_LOOKAHEAD; d->dq_count--; }
    t = d->dq_val[d->dq_head];
    /* ... held down at once, released slowly ... */
    if (t < d->hold) d->hold = t;
    else d->hold = t + (d->hold - t) * d->a_lim;
    /* ... then averaged over the window: a straight-line fade that is all the way down when the peak leaves. */
    d->sum += (double)d->hold - (double)d->hist[pos];
    d->hist[pos] = d->hold;
    if (pos == 0) { double s2 = 0.0; for (k = 0; k < win; k++) s2 += d->hist[k]; d->sum = s2; }
    gl = (float)(d->sum / (double)win);
    if (gl > 1.0f) gl = 1.0f;
    d->limiter_db = gl < 0.999f ? -8.68588964f * logf(gl) : 0.0f;

    /* 5. Out: the frame that went in la frames ago (the oldest one in the window). */
    idx = pos + 1; if (idx >= win) idx = 0;
    for (c = 0; c < nc; c++) y[c] = d->buf[c][idx] * gl;
    d->pos = idx;
}

#endif
