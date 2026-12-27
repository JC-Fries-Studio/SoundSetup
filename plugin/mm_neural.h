/* MicTune's built-in noise suppressor: RNNoise (BSD-3, vendored in plugin/rnnoise) run inside the filter itself,
   with no plugin host and no other process in the way. 1.7.3.49.

   Where it sits: inside the voice clean-up, after the high-pass, the de-click and the gate, and before the hum
   canceler, the equalizer and the dynamics. It replaces the spectral noise reducer when it is switched on; the two are
   not meant to run together (two suppressors in series eat consonants), so the app offers one or the other.

   No memory is allocated and nothing blocks on the sound path: the model states are created by mmnr_prepare() on a
   control thread, and mmnr_set(), mmnr_block() and mm_rnnoise_reset() only touch memory that is already there.

   The delay. The model is a windowed overlap-add at 50 percent, and the frame it hands back is the one before the frame
   just given to it: frame_synthesis() adds the first half of this frame's inverse transform to the second half of the
   previous one, and both halves carry the previous frame (denoise.c, frame_analysis / frame_synthesis). So the model
   itself delays the sound by exactly one frame, 480 samples at 48 kHz, 10 ms, whatever the block size is. Measured:
   an impulse comes out 480 samples late through the adapter at every block size tried (1 to 1024).
   A rate that is not 48 kHz is converted to 48 kHz and back with a polyphase resampler, which adds its own group
   delay (about 11.5 samples at each side).
   mmnr_latency() is the figure the filter reports to Windows, in samples at the stream rate.

   The model works on samples scaled like 16-bit audio (+/-32768), which is what rnnoise_process_frame expects; the
   scaling is done here at the edges. */
#ifndef MM_NEURAL_H
#define MM_NEURAL_H
#include <math.h>
#include <string.h>
#include <stdlib.h>
#include "rnnoise/rnnoise.h"

#ifdef __cplusplus
extern "C" {
#endif
/* plugin/rnnoise/rnnoise_all.c: a reset that does not allocate (rnnoise_init would calloc again and leak). */
void mm_rnnoise_reset(DenoiseState* st);
#ifdef __cplusplus
}
#endif

#define MMNR_MAX_CH 8
#define MMNR_FRAME 480        /* rnnoise_get_frame_size(): 480 samples at 48 kHz = 10 ms */
#define MMNR_TAPS 24          /* taps per phase of the rate converter */
#define MMNR_PHASES 128       /* coefficient phases: the position is quantised to 1/128 of a sample */
#define MMNR_RING 32          /* history ring: a power of two, at least MMNR_TAPS + 1 */
#define MMNR_FIFO 1024        /* samples a 48 kHz ring holds; a power of two, at least two model frames */
/* 1.7.3.51: the dry ring and the split. The model dulls sibilants (measured: 10 dB off a 5-9 kHz fricative with a fan
   at -38 dBFS in the room, and up to 35 dB with the stage alone), so the model keeps the sound below the corner and the
   original signal keeps it above, delayed by the stage's own delay so the two line up. MMNR_DRY must hold the longest
   delay this stage can have (3898 samples at 192 kHz) plus a block. */
#define MMNR_DRY 8192
#define MMNR_SPLIT_HZ 4500.0
#define MMNR_HALF 11          /* (MMNR_TAPS / 2) - 1: the newest input sample a tap set reads */
#define MMNR_PI 3.14159265358979323846
#define MMNR_CONV_OUT 16      /* the most samples one input sample can decide: L/M, 6 at 8 kHz */

typedef struct MMNrParams {
    int on;       /* 0: the stage is not in the path (it still fades out if it was on) */
    int split;    /* 1.7.3.51: 1 = the model below MMNR_SPLIT_HZ and the original signal above it, so the s survives */
    int mix_pct;  /* 1.7.3.51: 0..100, how much of the original signal is mixed back under the model's output */
} MMNrParams;

/* One second-order section, the same shape as the voice clean-up's (plugin/mm_voice.h). */
typedef struct MMNrBq { double b0, b1, b2, a1, a2, z1, z2; } MMNrBq;

/* One rate converter: 48000 = rate * L / M. Built by mmnr_conv_build(), used by mmnr_conv_push(). */
typedef struct MMNrConv {
    int L, M;
    float coef[MMNR_PHASES][MMNR_TAPS];
    float hist[MMNR_MAX_CH][MMNR_RING];
    unsigned hp[MMNR_MAX_CH];    /* write position in hist, wrapping with the mask */
    long long in[MMNR_MAX_CH];   /* samples pushed */
    long long k[MMNR_MAX_CH];    /* samples produced */
} MMNrConv;

typedef struct MMNr {
    int configured, on, rate, resample, aligned;
    int delay;                   /* samples at the stream rate, for GetLatency */
    float mix[MMNR_MAX_CH], mix_step;
    /* the model, one state per channel. Created by mmnr_prepare() on a control thread, never freed on the sound path. */
    DenoiseState* st[MMNR_MAX_CH];
    int nst;
    /* 48 kHz side: the frame being filled, and the model's output for it */
    float f48[MMNR_MAX_CH][MMNR_FIFO]; int f48h[MMNR_MAX_CH], f48n[MMNR_MAX_CH];
    float o48[MMNR_MAX_CH][MMNR_FIFO]; int o48h[MMNR_MAX_CH], o48n[MMNR_MAX_CH];
    /* the stream side, when the stream is not 48 kHz */
    float out[MMNR_MAX_CH][MMNR_FIFO]; int outh[MMNR_MAX_CH], outn[MMNR_MAX_CH];
    MMNrConv up, down;
    /* 1.7.3.51: the dry signal, kept so the split and the mix can have it in step with the model's output. Written once
       per stream sample, read n->delay samples back. */
    float dry[MMNR_MAX_CH][MMNR_DRY]; unsigned dryh[MMNR_MAX_CH];
    MMNrBq lo[MMNR_MAX_CH][2], hi[MMNR_MAX_CH][2];   /* Linkwitz-Riley 4th order at MMNR_SPLIT_HZ, two sections each */
    int split; float mixamt;
    /* what the stage did, for the log and the tests */
    unsigned long long frames, blocks, padded, model_frames, repinned;   /* 1.7.3.52: streams that had to re-pin the delay */
} MMNr;

/* Butterworth second order (Q = 1/sqrt2); two of them in series are a Linkwitz-Riley 4th order, whose low and high
   halves sum to an allpass: flat in magnitude, so the split cannot colour the sound. */
static void mmnr_bq_lp(MMNrBq* f, double fc, double rate)
{
    double w = 2.0 * MMNR_PI * fc / rate, c = cos(w), s = sin(w), q = 0.70710678118654752440, al = s / (2.0 * q);
    double a0 = 1.0 + al;
    f->b0 = (1.0 - c) * 0.5 / a0; f->b1 = (1.0 - c) / a0; f->b2 = f->b0;
    f->a1 = -2.0 * c / a0; f->a2 = (1.0 - al) / a0; f->z1 = f->z2 = 0.0;
}
static void mmnr_bq_hp(MMNrBq* f, double fc, double rate)
{
    double w = 2.0 * MMNR_PI * fc / rate, c = cos(w), s = sin(w), q = 0.70710678118654752440, al = s / (2.0 * q);
    double a0 = 1.0 + al;
    f->b0 = (1.0 + c) * 0.5 / a0; f->b1 = -(1.0 + c) / a0; f->b2 = f->b0;
    f->a1 = -2.0 * c / a0; f->a2 = (1.0 - al) / a0; f->z1 = f->z2 = 0.0;
}
static double mmnr_bq_run(MMNrBq* f, double x)
{
    double y = f->b0 * x + f->z1;
    f->z1 = f->b1 * x - f->a1 * y + f->z2;
    f->z2 = f->b2 * x - f->a2 * y;
    return y;
}

static double mmnr_sinc(double x)
{
    if (x == 0.0) return 1.0;
    x *= MMNR_PI;
    return sin(x) / x;
}

/* A windowed-sinc lowpass for one phase, normalised so every phase has exactly unity gain at DC: a gain that drifted
   from phase to phase would modulate the sound at the conversion rate. */
static void mmnr_conv_build(MMNrConv* v, int L, int M)
{
    int p, j;
    double wc = (double)(L < M ? L : M) / (2.0 * (double)M);   /* cutoff, cycles per input sample */
    v->L = L; v->M = M;
    for (p = 0; p < MMNR_PHASES; p++) {
        double frac = (double)p / (double)MMNR_PHASES, sum = 0.0;
        for (j = 0; j < MMNR_TAPS; j++) {
            double tau = (double)(MMNR_HALF - j) - frac + 0.5;   /* where tap j sits, in input samples, from the output position */
            double x = ((double)j + frac) / (double)MMNR_TAPS;   /* 0..1 across the taps */
            double w = 0.42 - 0.5 * cos(2.0 * MMNR_PI * x) + 0.08 * cos(4.0 * MMNR_PI * x);
            v->coef[p][j] = (float)(2.0 * wc * mmnr_sinc(2.0 * wc * tau) * w);
            sum += v->coef[p][j];
        }
        if (sum > 0.0 || sum < 0.0) for (j = 0; j < MMNR_TAPS; j++) v->coef[p][j] = (float)((double)v->coef[p][j] / sum);
    }
    memset(v->hp, 0, sizeof v->hp); memset(v->in, 0, sizeof v->in); memset(v->k, 0, sizeof v->k);
    memset(v->hist, 0, sizeof v->hist);
}

static int mmnr_gcd(int a, int b) { while (b) { int t = a % b; a = b; b = t; } return a > 0 ? a : 1; }

/* The delay this stage would add at this rate and block size, in samples at the stream rate. A pure function of the two,
   so the filter can report it to Windows before the stage has been built (GetLatency runs right after the lock). */
static int mmnr_delay_for(double rate, unsigned max_frames)
{
    int r = (int)(rate > 0.0 ? rate + 0.5 : 48000.0);
    int g, L, M, aligned;
    double conv = 0.0;
    if (r < 4000) r = 48000;
    g = mmnr_gcd(48000, r);
    L = 48000 / g; M = r / g;
    aligned = (L == M && max_frames > 0 && max_frames % (unsigned)MMNR_FRAME == 0);
    if (L != M) conv = ((double)MMNR_HALF + 0.5) * (1.0 + (double)M / (double)L);
    return (int)((double)(aligned ? MMNR_FRAME : 2 * MMNR_FRAME) * (double)M / (double)L + conv + 0.5);
}

/* Push one sample at the converter's input rate; appends the outputs that are now decided (0, 1 or 2 of them). */
static void mmnr_conv_push(MMNrConv* v, int c, float x, float* out, int* count)
{
    long long m, L = v->L, M = v->M;
    *count = 0;
    v->hist[c][v->hp[c] & (MMNR_RING - 1)] = x;
    v->hp[c]++;
    v->in[c]++;
    m = v->in[c] - 1;
    while (v->k[c] * M < (m - MMNR_HALF + 1) * L) {
        long long kM = v->k[c] * M;
        long long n = kM / L;
        int ph = (int)(kM - n * L);
        int pidx = (int)(((long long)ph * MMNR_PHASES + L / 2) / L);
        float y = 0.0f;
        int j;
        if (pidx >= MMNR_PHASES) pidx = MMNR_PHASES - 1;
        for (j = 0; j < MMNR_TAPS; j++) {
            long long off = m - (n - j + MMNR_HALF);   /* how far back from the newest input sample this tap reads */
            y += v->coef[pidx][j] * v->hist[c][(unsigned)((long long)v->hp[c] - 1 - off) & (MMNR_RING - 1)];
        }
        /* one input sample decides at most L/M outputs, which is at most 16 for any rate above 3 kHz */
        if (*count < MMNR_CONV_OUT) out[(*count)++] = y;
        v->k[c]++;
    }
}

/* ---- small sample rings: one sample in, one out, first in first out ---- */
static void mmnr_push(float* ring, int* head, int* count, float x)
{
    if (*count >= MMNR_FIFO) return;   /* cannot happen while the stage is fed one block at a time */
    ring[(*head + *count) & (MMNR_FIFO - 1)] = x;
    (*count)++;
}
static int mmnr_pop(float* ring, int* head, int* count, float* x)
{
    if (*count <= 0) return 0;
    *x = ring[*head & (MMNR_FIFO - 1)];
    *head = (*head + 1) & (MMNR_FIFO - 1);
    (*count)--;
    return 1;
}

/* The model states live as long as the filter object does: they are created once, on a control thread, and reset in
   place afterwards. Nothing here runs on the sound thread. */
static int mmnr_prepare(MMNr* n, int channels)
{
    int c;
    if (channels < 1) channels = 1;
    if (channels > MMNR_MAX_CH) channels = MMNR_MAX_CH;
    for (c = 0; c < channels; c++) {
        if (n->st[c]) continue;
        n->st[c] = rnnoise_create(0);
        if (!n->st[c]) return 0;
    }
    if (channels > n->nst) n->nst = channels;
    return 1;
}

static void mmnr_release(MMNr* n)
{
    int c;
    for (c = 0; c < MMNR_MAX_CH; c++) { if (n->st[c]) { rnnoise_destroy(n->st[c]); n->st[c] = 0; } }
    n->nst = 0;
}

static void mmnr_clear(MMNr* n)
{
    int c;
    for (c = 0; c < MMNR_MAX_CH; c++) {
        n->f48h[c] = n->f48n[c] = 0; n->o48h[c] = n->o48n[c] = 0; n->outh[c] = n->outn[c] = 0;
        n->mix[c] = 0.0f;
        n->dryh[c] = 0;
        memset(n->dry[c], 0, sizeof n->dry[c]);
        n->lo[c][0].z1 = n->lo[c][0].z2 = n->lo[c][1].z1 = n->lo[c][1].z2 = 0.0;
        n->hi[c][0].z1 = n->hi[c][0].z2 = n->hi[c][1].z1 = n->hi[c][1].z2 = 0.0;
        if (n->st[c]) mm_rnnoise_reset(n->st[c]);
    }
    memset(n->up.hist, 0, sizeof n->up.hist); memset(n->up.hp, 0, sizeof n->up.hp);
    memset(n->up.in, 0, sizeof n->up.in); memset(n->up.k, 0, sizeof n->up.k);
    memset(n->down.hist, 0, sizeof n->down.hist); memset(n->down.hp, 0, sizeof n->down.hp);
    memset(n->down.in, 0, sizeof n->down.in); memset(n->down.k, 0, sizeof n->down.k);
}

/* max_frames is the block size the engine registered (LockForProcess: u32MaxFrameCount). It decides whether the
   sound can be processed in place (no delay) or has to be buffered (one model frame). */
static void mmnr_set(MMNr* n, const MMNrParams* p, double rate, unsigned max_frames)
{
    int on = p && p->on ? 1 : 0;
    int r = (int)(rate > 0.0 ? rate + 0.5 : 48000.0);
    int fresh;
    if (r < 4000) r = 48000;
    fresh = !n->configured || r != n->rate;
    if (fresh) {
        int g = mmnr_gcd(48000, r);
        n->up.L = 48000 / g; n->up.M = r / g;
        n->down.L = r / g; n->down.M = 48000 / g;
        n->resample = !(n->up.L == n->up.M);
        if (n->resample) { mmnr_conv_build(&n->up, n->up.L, n->up.M); mmnr_conv_build(&n->down, n->down.L, n->down.M); }
        n->rate = r;
        mmnr_clear(n);
        n->configured = 1;
    }
    /* Switching it on starts the model from nothing: a state left over from an earlier stream would carry the noise
       estimate of another room into the first frames. */
    if (on && !n->on && !fresh) mmnr_clear(n);
    n->on = on;
    {
        /* The model hands a whole frame back at once, so the block size decides how much has to be held back. A block
           that is a whole number of model frames at 48 kHz takes the frame the model hands back and passes it straight
           on: one frame of delay. Any other block has to hold one more frame, because the frame it needs arrives part
           way through the block: two frames of delay, and no sample is ever lost. */
        n->aligned = (!n->resample && max_frames > 0 && max_frames % MMNR_FRAME == 0) ? 1 : 0;
        n->delay = mmnr_delay_for(rate, max_frames);
    }
    { double step = (double)n->delay + 0.010 * (double)r; n->mix_step = (float)(1.0 / (step > 1.0 ? step : 1.0)); }
    /* 1.7.3.51: the split and the mix. Both are pure settings: changing one does not restart the model, so he can move
       the mix while the microphone is open and hear it change. The corner is fixed at MMNR_SPLIT_HZ: it is where an s
       starts, and one number is easier to trust than a slider nobody can measure. */
    /* 1.7.3.51: at 8 kHz the Nyquist frequency is 4 kHz, below the corner, so there is nothing to split: a filter
       designed above Nyquist is not a filter. Below that the model keeps the whole band, as it did in 1.7.3.50. */
    n->split = (p && p->split && MMNR_SPLIT_HZ < 0.45 * (double)r) ? 1 : 0;
    { int pct = p ? p->mix_pct : 0; if (pct < 0) pct = 0; if (pct > 100) pct = 100; n->mixamt = (float)pct / 100.0f; }
    if (n->split) {
        int c;
        for (c = 0; c < MMNR_MAX_CH; c++) {
            mmnr_bq_lp(&n->lo[c][0], MMNR_SPLIT_HZ, (double)r); mmnr_bq_lp(&n->lo[c][1], MMNR_SPLIT_HZ, (double)r);
            mmnr_bq_hp(&n->hi[c][0], MMNR_SPLIT_HZ, (double)r); mmnr_bq_hp(&n->hi[c][1], MMNR_SPLIT_HZ, (double)r);
        }
    }
}

static int mmnr_active(const MMNr* n)
{
    int c;
    if (n->on) return 1;
    for (c = 0; c < MMNR_MAX_CH; c++) if (n->mix[c] > 0.0f) return 1;
    return 0;
}

static int mmnr_latency(const MMNr* n) { return n->delay; }

/* One sample in at the stream rate: straight into the 48 kHz frame when the stream is 48 kHz, through the resampler
   when it is not. */
static void mmnr_in_push(MMNr* n, int c, float x)
{
    if (!n->resample) { mmnr_push(n->f48[c], &n->f48h[c], &n->f48n[c], x); return; }
    {
        float o[MMNR_CONV_OUT]; int k, cnt = 0;
        mmnr_conv_push(&n->up, c, x, o, &cnt);
        for (k = 0; k < cnt; k++) mmnr_push(n->f48[c], &n->f48h[c], &n->f48n[c], o[k]);
    }
}

static void mmnr_out_push(MMNr* n, int c, float y)
{
    if (!n->resample) { mmnr_push(n->out[c], &n->outh[c], &n->outn[c], y); return; }
    {
        float o[MMNR_CONV_OUT]; int k, cnt = 0;
        mmnr_conv_push(&n->down, c, y, o, &cnt);
        for (k = 0; k < cnt; k++) mmnr_push(n->out[c], &n->outh[c], &n->outn[c], o[k]);
    }
}

/* 480 samples from the frame ring through the model and into the output ring. */
static void mmnr_run_model(MMNr* n, int c)
{
    float in[MMNR_FRAME], out[MMNR_FRAME];
    int i;
    for (i = 0; i < MMNR_FRAME; i++) {
        float x = 0.0f;
        mmnr_pop(n->f48[c], &n->f48h[c], &n->f48n[c], &x);
        in[i] = x * 32768.0f;
    }
    if (n->st[c]) rnnoise_process_frame(n->st[c], out, in);
    else memcpy(out, in, sizeof out);
    for (i = 0; i < MMNR_FRAME; i++) mmnr_push(n->o48[c], &n->o48h[c], &n->o48n[c], out[i] * (1.0f / 32768.0f));
    n->model_frames++;
}

/* The crossfade, the same shape as the voice clean-up's: the plain (undelayed) sound is blended with the suppressed
   one over the delay the stage adds plus 10 ms, so switching it never jumps the stream. */
static float mmnr_fade(MMNr* n, int c, float dry, float wet)
{
    float target = n->on ? 1.0f : 0.0f, m = n->mix[c], step = n->mix_step > 0.0f ? n->mix_step : 1.0f;
    if (target > m) { float d = target - m; m += d < step ? d : step; }
    else if (target < m) { float d = m - target; m -= d < step ? d : step; }
    n->mix[c] = m;
    if (m >= 1.0f) return wet;
    if (m <= 0.0f) return dry;
    return (1.0f - m) * dry + m * wet;
}

/* 1.7.3.51: what the stage hands on. It keeps the dry signal in a ring so it can have the original sample that lines up
   with the model's output (the model's frame comes back one frame late, and at another rate the resampler adds its
   own). Then, with the split on, the model keeps everything below MMNR_SPLIT_HZ and the original keeps everything
   above it, so an s survives; and the mix adds the original back under the model's output, which is the only knob that
   trades suppression for sibilance. Both are per sample and cost a handful of multiply-adds. */
static float mmnr_shape(MMNr* n, int c, float dry_now, float wet)
{
    unsigned r = n->dryh[c];
    float dry_d;
    n->dry[c][r] = dry_now;
    n->dryh[c] = (unsigned)((r + 1u) & (MMNR_DRY - 1u));
    { /* 1.7.3.52: a delay longer than the ring would wrap and read the wrong sample; clamp instead. Above about 384 kHz
         the stage would take the most recent sample rather than a wrapped one, which is wrong but not garbage. */
      unsigned d = (unsigned)(n->delay > 0 ? n->delay : 0);
      if (d > MMNR_DRY - 1u) d = MMNR_DRY - 1u;
      { unsigned back = (unsigned)(r + MMNR_DRY - d) & (MMNR_DRY - 1u);
        dry_d = n->dry[c][back]; } }
    if (n->split) {
        double lo = mmnr_bq_run(&n->lo[c][0], (double)wet);
        lo = mmnr_bq_run(&n->lo[c][1], lo);
        { double hi = mmnr_bq_run(&n->hi[c][0], (double)dry_d);
          hi = mmnr_bq_run(&n->hi[c][1], hi);
          wet = (float)(lo + hi); }
    }
    if (n->mixamt > 0.0f) wet = (1.0f - n->mixamt) * wet + n->mixamt * dry_d;
    return wet;
}

/* One channel, one block. The block goes in a frame at a time and comes back a frame at a time, which is what the
   model does; when the block is a whole number of frames, each frame is taken and passed straight on, so the sound is
   delayed by exactly one frame. When it is not, the samples are taken one per input sample from what the model has
   handed back, which holds one more frame (see mmnr_set) and never runs dry. */
static void mmnr_chan(MMNr* n, int c, float* buf, unsigned frames, unsigned stride)
{
    unsigned o;
    if (n->aligned && frames > 0 && (frames % MMNR_FRAME) != 0)
    {
        n->aligned = 0;
        n->delay = mmnr_delay_for((double)n->rate, frames);
        n->repinned++;
    }
    if (n->aligned) {
        unsigned at = 0;
        while (at < frames) {
            unsigned len = frames - at < (unsigned)MMNR_FRAME ? frames - at : (unsigned)MMNR_FRAME;
            for (o = 0; o < len; o++) {
                mmnr_in_push(n, c, buf[(size_t)(at + o) * stride + c]);
                while (n->f48n[c] >= MMNR_FRAME) mmnr_run_model(n, c);
            }
            for (o = 0; o < len; o++) {
                float dry = buf[(size_t)(at + o) * stride + c], y = 0.0f;
                /* the stream is 48 kHz here (see mmnr_set), so the model's own samples are the stream's samples */
                if (!mmnr_pop(n->o48[c], &n->o48h[c], &n->o48n[c], &y)) { y = 0.0f; n->padded++; }
                buf[(size_t)(at + o) * stride + c] = mmnr_fade(n, c, dry, mmnr_shape(n, c, dry, y));
            }
            at += len;
        }
        return;
    }
    for (o = 0; o < frames; o++) {
        float dry = buf[(size_t)o * stride + c], y = 0.0f;
        mmnr_in_push(n, c, dry);
        while (n->f48n[c] >= MMNR_FRAME) mmnr_run_model(n, c);
        /* take 48 kHz samples out until one at the stream rate is ready (the resampler decides how many that takes) */
        while (n->outn[c] <= 0 && n->o48n[c] > 0) {
            float s = 0.0f;
            mmnr_pop(n->o48[c], &n->o48h[c], &n->o48n[c], &s);
            mmnr_out_push(n, c, s);
        }
        /* nothing is due yet: the stream has just started, and this is the delay itself */
        if (!mmnr_pop(n->out[c], &n->outh[c], &n->outn[c], &y)) { y = 0.0f; n->padded++; }
        buf[(size_t)o * stride + c] = mmnr_fade(n, c, dry, mmnr_shape(n, c, dry, y));
    }
}

/* One block of the stream, in place. stride is the channel count, ch how many channels to work on (at most
   MMNR_MAX_CH), and same says every channel carries the same sound already (a mono stream), so one model pass does
   for all of them. */
static void mmnr_block(MMNr* n, float* buf, unsigned frames, unsigned stride, unsigned ch, int same)
{
    unsigned c;
    if (!frames || !buf || !n->configured) return;
    if (!mmnr_active(n)) return;
    if (ch > MMNR_MAX_CH) ch = MMNR_MAX_CH;
    n->frames += frames;
    n->blocks++;
    for (c = 0; c < ch; c++) {
        if (same && c > 0) { unsigned f; for (f = 0; f < frames; f++) buf[(size_t)f * stride + c] = buf[(size_t)f * stride]; }
        else mmnr_chan(n, (int)c, buf, frames, stride);
    }
}
#endif
