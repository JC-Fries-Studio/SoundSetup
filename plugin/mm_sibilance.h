/*
 * MicTune sibilance booster ("s-boost") by JC Fries Studio: lifts only the "s" band, and only while
 * an "s" is actually heard. A plain treble boost would make the whole voice brighter all the time;
 * this one listens first. It compares the energy around the s band with the energy of the low band
 * (the body of the voice). Only when the s band stands out does it add that band back, louder.
 * Quiet background hiss is below a gate, so the boost never turns the hiss up.
 *
 * Plain C, no allocations and no system calls, so it is safe on the real-time audio thread.
 * Settings changes never click: the added gain glides over about 20 ms and the boost itself
 * always moves with its attack and release times.
 *
 * 1.2.0+sboost: added for MicTune, from the S-Booster idea (dynamic sibilance lift).
 */
#ifndef MM_SIBILANCE_H
#define MM_SIBILANCE_H
#include <math.h>
#include <string.h>

#ifndef MM_MAX_CH
#define MM_MAX_CH 2
#endif

typedef struct MMSibParams {
    int    on;          /* 1 = s-boost on */
    double boost_db;    /* the most it adds while an s is heard, 0..12 dB */
    int    freq_hz;     /* middle of the s band, 3000..10000 Hz */
    double sens_db;     /* how far the s band must stand out before it acts, -22..-2 dB; lower hears a weaker s */
    double release_ms;  /* how fast the boost lets go after the s, 5..100 ms */
    /* 1.7.3.32: the linear gain in front of this stage (the equalizer's preamp), divided out of the detector only.
       Without it the preamp moved the hiss gate: +12 dB preamp turned a 12 dB s-boost on for a -60 dBFS hiss, and the
       hiss came out 23 dB louder. The boost itself still runs on the real signal; the chain sets this from the
       equalizer's preamp. 0 (the zero-initialised default) means 1.0, so older callers and tests keep their sound. */
    double det_gain;
} MMSibParams;

typedef struct MMBiq { double b0, b1, b2, a1, a2, z1, z2; } MMBiq;

typedef struct MMSib {
    MMSibParams p;
    double rate;
    MMBiq det_bp[MM_MAX_CH];    /* hears the s band */
    MMBiq det_lp[MM_MAX_CH];    /* hears the low band, the body of the voice */
    MMBiq boost_bp[MM_MAX_CH];  /* the band that is added back, louder */
    double eH[MM_MAX_CH], eL[MM_MAX_CH]; /* smoothed band energies */
    double ind;                 /* 0..1: how sure it is that an s is sounding right now */
    double g, g_want;           /* extra gain now and wanted (linear, already minus 1) */
    double c_env, c_att, c_rel, c_glide;
    double last_db;             /* the boost right now, for Status */
    int has;
} MMSib;

#define MM_SIB_ENV_MS 4.0
#define MM_SIB_ATTACK_MS 2.0
#define MM_SIB_GLIDE_MS 20.0
#define MM_SIB_GATE_DB -52.0    /* below this level it is only hiss: do nothing */
#define MM_SIB_LOW_HZ 2000.0

static double mm_sib_clamp(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }

static double mm_sib_coef(double ms, double rate)
{
    if (ms < 0.01) ms = 0.01;
    return 1.0 - exp(-1.0 / (ms * 0.001 * rate));
}

/* Robert Bristow-Johnson's cookbook, the same source as the equalizer's biquads. */
static MMBiq mm_sib_bandpass(double fc, double q, double rate)
{
    MMBiq f;
    double w0, sw, cw, alpha, a0;
    if (fc > rate * 0.45) fc = rate * 0.45;
    w0 = 2.0 * 3.14159265358979323846 * fc / rate; cw = cos(w0); sw = sin(w0);
    alpha = sw / (2.0 * q); a0 = 1.0 + alpha;
    f.b0 = alpha / a0; f.b1 = 0.0; f.b2 = -alpha / a0; f.a1 = -2.0 * cw / a0; f.a2 = (1.0 - alpha) / a0;
    f.z1 = 0.0; f.z2 = 0.0;
    return f;
}

static MMBiq mm_sib_lowpass(double fc, double rate)
{
    MMBiq f;
    double w0, sw, cw, alpha, a0;
    if (fc > rate * 0.45) fc = rate * 0.45;
    w0 = 2.0 * 3.14159265358979323846 * fc / rate; cw = cos(w0); sw = sin(w0);
    alpha = sw / (2.0 * 0.7071); a0 = 1.0 + alpha;
    f.b0 = (1.0 - cw) / 2.0 / a0; f.b1 = (1.0 - cw) / a0; f.b2 = f.b0; f.a1 = -2.0 * cw / a0; f.a2 = (1.0 - alpha) / a0;
    f.z1 = 0.0; f.z2 = 0.0;
    return f;
}

static double mm_sib_run(MMBiq* f, double x)
{
    double y = f->b0 * x + f->z1;
    f->z1 = f->b1 * x - f->a1 * y + f->z2;
    f->z2 = f->b2 * x - f->a2 * y;
    return y;
}

/* New settings or sample rate. Filters are rebuilt only when the band moves; the gain always glides. */
static void mm_sib_set(MMSib* s, const MMSibParams* p, double rate)
{
    MMSibParams q = *p;
    int rebuild;
    if (rate <= 1000.0) rate = 48000.0;
    q.boost_db = mm_sib_clamp(q.boost_db, 0.0, 12.0);
    if (q.freq_hz < 3000) q.freq_hz = 3000;
    if (q.freq_hz > 10000) q.freq_hz = 10000;
    q.sens_db = mm_sib_clamp(q.sens_db, -22.0, -2.0);
    q.release_ms = mm_sib_clamp(q.release_ms, 5.0, 100.0);
    if (!(q.det_gain > 0.0)) q.det_gain = 1.0;
    q.det_gain = mm_sib_clamp(q.det_gain, 0.01, 100.0);
    rebuild = !s->has || s->rate != rate || s->p.freq_hz != q.freq_hz;
    if (rebuild) {
        int c;
        for (c = 0; c < MM_MAX_CH; c++) {
            s->det_bp[c] = mm_sib_bandpass((double)q.freq_hz, 0.8, rate);
            s->det_lp[c] = mm_sib_lowpass(MM_SIB_LOW_HZ, rate);
            s->boost_bp[c] = mm_sib_bandpass((double)q.freq_hz, 1.0, rate);
            s->eH[c] = 0.0; s->eL[c] = 0.0;
        }
        s->ind = 0.0;
    }
    s->c_env = mm_sib_coef(MM_SIB_ENV_MS, rate);
    s->c_att = mm_sib_coef(MM_SIB_ATTACK_MS, rate);
    s->c_rel = mm_sib_coef(q.release_ms, rate);
    s->c_glide = mm_sib_coef(MM_SIB_GLIDE_MS, rate);
    s->g_want = q.on ? pow(10.0, q.boost_db / 20.0) - 1.0 : 0.0;
    s->p = q; s->rate = rate; s->has = 1;
}

/* One frame of nc channels, in place. */
static void mm_sib_sample(MMSib* s, float* x, int nc)
{
    int c;
    double eh = 0.0, el = 0.0, rdb, target, ss, gate;
    for (c = 0; c < nc; c++) {
        double xd = (double)x[c] * s->p.det_gain;   /* the detector hears the sound as it was before the preamp */
        double h = mm_sib_run(&s->det_bp[c], xd);
        double l = mm_sib_run(&s->det_lp[c], xd);
        s->eH[c] += s->c_env * (h * h - s->eH[c]);
        s->eL[c] += s->c_env * (l * l - s->eL[c]);
        if (s->eH[c] < 1e-25) s->eH[c] = 0.0;
        if (s->eL[c] < 1e-25) s->eL[c] = 0.0;
        if (s->eH[c] > eh) eh = s->eH[c];
        if (s->eL[c] > el) el = s->eL[c];
    }
    /* How far the s band stands out from the voice body, in dB. Full boost 3 dB above the
     * sensitivity, none 3 dB below it, and nothing at all under the hiss gate. */
    rdb = 10.0 * log10((eh + 1e-12) / (el + 1e-12));
    gate = pow(10.0, MM_SIB_GATE_DB / 20.0);
    target = (sqrt(eh) > gate) ? mm_sib_clamp((rdb - (s->p.sens_db - 3.0)) / 6.0, 0.0, 1.0) : 0.0;
    s->ind += (target > s->ind ? s->c_att : s->c_rel) * (target - s->ind);
    if (fabs(s->ind) < 1e-12) s->ind = 0.0;
    ss = s->ind * s->ind * (3.0 - 2.0 * s->ind);      /* smoothstep: soft start and end */
    s->g += s->c_glide * (s->g_want - s->g);          /* settings changes glide, never click */
    if (fabs(s->g) < 1e-12) s->g = 0.0;
    for (c = 0; c < nc; c++)
        x[c] = (float)(x[c] + s->g * ss * mm_sib_run(&s->boost_bp[c], x[c]));
    s->last_db = 20.0 * log10(1.0 + s->g * ss);
}

#endif
