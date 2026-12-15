/*
 * MicTune sound chain by JC Fries Studio: hum stage, equalizer, then the s-boost, then compressor and safety limiter.
 * Used by MicTuneDynamics.dll (Equalizer APO) and by dyn_reference (tests). The equalizer and dynamics are mirrored
 * by the Enhancer class in src/Enhance.cs (the Virtual cable method). The s-boost has no C# mirror yet: it runs in the plugin only.
 */
#ifndef MM_CHAIN_H
#define MM_CHAIN_H
#include "mm_dynamics.h"
#include "mm_eq.h"
#include "mm_sibilance.h"
#include "mm_humcancel.h"

/* 1.7.3.25: the hum stage is the adaptive canceler (plugin/mm_humcancel.h) instead of the notch. The notch is kept
   behind this switch so the two can still be measured side by side (tests-linux/hum_test.c builds both, and the
   canceler wins everywhere it was measured: 37 to 56 dB against 9 dB, and a 200 Hz voice tone within 0.1 dB
   instead of 1.7 dB down). */
#ifndef MM_CHAIN_HUM_MODE
#define MM_CHAIN_HUM_MODE 2   /* 2 = adaptive canceler, 1 = the 1.7.3.22 notch */
#endif
#if MM_CHAIN_HUM_MODE == 1
#include "mm_hum.h"   /* the 1.7.3.22-1.7.3.24 notch, only built when it is asked for */
#endif

typedef struct MMSettings {
    MMHumCancelParams hum;   /* 1.7.3.22: mains hum, before the equalizer. on + base_hz; the canceler and the notch read the same two fields */
    MMEqParams eq;
    MMSibParams sib;
    MMDynParams dyn;   /* limit_on comes from limit_on/limit_set below, or from eq.on and dyn.comp_on when unset */
    /* 1.7.3.29: the voice clean-up's limiter switch. limit_set 0 = not written by the app, so the old rule applies
       (limiter on whenever the equalizer or the compressor is on). Zero-initialised settings keep the old rule.
       1.7.3.30: the switch can add the limiter, never take it away while the chain needs it. */
    int limit_set, limit_on;
    /* 1.7.3.30: the app's volume, linear. 0 (the zero-initialised default) means unity, so every older caller and test
       keeps the sound it had. */
    float gain;
} MMSettings;

typedef struct MMChain {
#if MM_CHAIN_HUM_MODE == 1
    MMHum hum;
#else
    MMHumCancel hum;
#endif
    MMEq eq;
    MMSib sib;
    MMDyn dyn;
    int configured;
} MMChain;

/* New settings or sample rate. Equalizer changes fade over 30 ms; compressor changes glide; nothing restarts. */
static void mm_chain_set(MMChain* c, const MMSettings* s, float rate)
{
    MMDynParams dp = s->dyn;
    /* 1.7.3.31: the S-boost is in this rule too. It is a boost of up to 12 dB on the s band, and with everything else
       off it took the sound to 3.18 (18,000 samples over full scale); even the default 6 dB on an ordinary "s" reached
       1.15. Any stage that can add level belongs here, which is why the rule now names every one of them.
       1.7.3.30: the limiter runs whenever the equalizer or the compressor is on, because their boosts can clip, and the
       voice clean-up's own switch can only add it. Making the switch authoritative removed the limiter the chain needs:
       with the equalizer on and +12 dB preamp, LimitOn 0 let the sound reach 2.787 (clipped) where it used to stay at
       0.891. Now the row can turn the limiter on but never off while the chain needs it. */
    dp.limit_on = ((s->limit_set && s->limit_on) || s->eq.on || s->dyn.comp_on || s->sib.on) ? 1 : 0;
#if MM_CHAIN_HUM_MODE == 1
    { MMHumParams hp; hp.on = s->hum.on; hp.base_hz = s->hum.base_hz; mm_hum_set(&c->hum, &hp, rate); }
#else
    mm_hc_set(&c->hum, &s->hum, rate);
#endif
    mm_eq_set(&c->eq, &s->eq, rate, c->configured);
    if (!c->configured) { memset(&c->sib, 0, sizeof c->sib); memset(&c->dyn, 0, sizeof c->dyn); }
    {   /* 1.7.3.32: the equalizer's preamp is divided out of the s-boost's detector, so the preamp cannot turn the
           hiss gate on (a +12 dB preamp used to switch a 12 dB boost on for a -60 dBFS hiss, 23 dB louder).
           1.7.3.41: the app's volume belongs in that divisor too. It is applied after the equalizer, so without this a
           400 percent volume lifted a -60 dBFS hiss to -48 dBFS at the detector, above the -52 dBFS gate, and the boost
           switched on for room noise. The detector now hears the sound as it arrives, before the preamp and the volume. */
        double vol = s->gain > 0.0f ? (double)s->gain : 1.0;
        MMSibParams sb = s->sib;
        sb.det_gain = 1.0 / (c->eq.cur.pre * vol);
        mm_sib_set(&c->sib, &sb, rate);
    }
    mm_dyn_configure(&c->dyn, &dp, rate);
    if (!c->configured) mm_dyn_reset(&c->dyn);
    c->configured = 1;
}

/* The hum stage on its own, one sample per channel. Both sample loops (this one and apo/mm_apo_glue.h) call it,
   so the hum stage can never be configured and then skipped by one of them again. */
static void mm_chain_hum_sample(MMChain* c, float* x, int channels)
{
#if MM_CHAIN_HUM_MODE == 1
    mm_hum_sample(&c->hum, x, channels);
#else
    mm_hc_sample(&c->hum, x, channels);
#endif
}

/* Planar buffers, in place or out of place. */
static void mm_chain_process(MMChain* c, float** in, float** out, int channels, int frames)
{
    float x[MM_MAX_CH], y[MM_MAX_CH];
    int i, k, nc = channels < MM_MAX_CH ? channels : MM_MAX_CH;
    for (i = 0; i < frames; i++) {
        for (k = 0; k < nc; k++) x[k] = in[k][i];
        mm_chain_hum_sample(c, x, nc);
        mm_eq_sample(&c->eq, x, nc);
        mm_sib_sample(&c->sib, x, nc);
        mm_dyn_sample(&c->dyn, x, y, nc);
        for (k = 0; k < nc; k++) out[k][i] = y[k];
        for (k = nc; k < channels; k++) out[k][i] = in[k][i];
    }
}

#endif
