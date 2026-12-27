/* The sample loop of MicTune's APO, in one header so a host-side C test runs the very same code.
   Interleaved float32, in place. Order: mono mix-down, voice clean-up, hum canceler, equalizer, S-boost, compressor
   and limiter. */
/* 1.7.3.25: the hum stage is called here. Until 1.7.3.24 this loop ran the equalizer, the S-boost and the dynamics
   and never called the hum stage at all, so with the own mic filter method the hum notch was configured, reported
   as on, and never applied to a single sample (his recording: 60 Hz was the strongest peak with the notch on).
   apo_glue_test now measures the hum stage through this loop, which is the check that would have caught it. */
#ifndef MM_APO_GLUE_H
#define MM_APO_GLUE_H
#include "../plugin/mm_chain.h"
#include "../plugin/mm_voice.h"
#include "../plugin/mm_neural.h"

/* 1.7.3.30: gain is the app's volume (100 percent = 1.0).
   1.7.3.32: applied in one place only, after the voice clean-up and before the chain, in the mono path and the stereo
   path alike. Mono used to apply it to the mix before the voice clean-up, so the volume changed what the gate and the
   noise reducer saw and mono and stereo gave different sound at the same volume; the chain still sees the volume, so
   the limiter still sees everything that follows it. */
/* 1.7.3.31: the same soft knee as MonoMixer.SoftClip in the app. Without it the volume, which the filter now applies,
   hard-clipped: mono on, everything else off, 400 percent on a 0.40 input gave 1.600 through this loop against 1.000
   through the cable path. */
static float mm_softclip(float v)
{
    const float knee = 0.9f;
    float a = v < 0.0f ? -v : v;
    if (a <= knee) return v;
    {
        float over = (a - knee) / (1.0f - knee);
        float shaped = knee + (1.0f - knee) * tanhf(over);
        return v < 0.0f ? -shaped : shaped;
    }
}

/* 1.7.3.32: the chain always runs and the voice clean-up runs while it is on or fading (chain_on is gone with it).
   Both used to be skipped when they were switched off, so switching them on or off moved the sound in time by up to
   767 samples in a single block, with no fade, which is heard as a click. The chain's limiter looks 1.5 ms ahead
   whether or not it is working, so running it always costs nothing but the delay, and the delay never changes. */
/* 1.7.3.49: the neural noise suppressor is a stage of its own, after the voice clean-up and before the hum canceler.
   It works a block at a time (it is a frame model, 480 samples at 48 kHz), so when it is on the loop is split in two
   around it; when it is off nothing about this loop changes, which is what the shell null test checks. */
static void mma_process(float* buf, unsigned frames, unsigned channels, int mono_on, float wl, float wr, float gain,
                        const MMVoiceParams* vp, MMVoice* voice, MMChain* chain, MMNr* nr)
{
    unsigned stride = channels ? channels : 1;
    unsigned ch = stride < 8 ? stride : 8;
    int mono = mono_on && stride >= 2;
    int vrun = vp->on || mmv_active(&voice[0]);   /* on, or still fading out */
    int nrun = nr && mmnr_active(nr);
    if (!(gain > 0.0f)) gain = 1.0f;   /* 0 is the zero-initialised default: unity */
    /* 1.7.2.2: one garbage sample from the driver (NaN or a huge spike) would poison the filters' state and the
       microphone would stay broken until a stream restart. Clean it to silence instead. */
    {
        size_t n = (size_t)frames * stride;
        for (size_t i = 0; i < n; i++) { float v = buf[i]; if (v != v || v > 1000.0f || v < -1000.0f) buf[i] = 0.0f; }
    }
    if (nrun) {
        /* first half: the mono mix, the voice clean-up and the volume */
        for (unsigned f = 0; f < frames; f++) {
            float* fr = buf + (size_t)f * stride;
            if (mono) {
                float m = wl * fr[0] + wr * fr[1];
                if (vrun) m = mmv_process_mix(&voice[0], m);
                if (gain != 1.0f) m = mm_softclip(m * gain);
                for (unsigned c = 0; c < stride; c++) fr[c] = m;
            } else {
                if (vrun) { for (unsigned c = 0; c < ch; c++) fr[c] = mmv_process_mix(&voice[c], fr[c]); }
                if (gain != 1.0f) { for (unsigned c = 0; c < ch; c++) fr[c] = mm_softclip(fr[c] * gain); }
            }
        }
        mmnr_block(nr, buf, frames, stride, ch, mono);
        /* second half: the hum canceler, the equalizer, the S-boost and the dynamics */
        for (unsigned f = 0; f < frames; f++) {
            float* fr = buf + (size_t)f * stride;
            float x[MM_MAX_CH], y[MM_MAX_CH];
            int nc = (int)(ch < (unsigned)MM_MAX_CH ? ch : (unsigned)MM_MAX_CH);
            for (int k = 0; k < nc; k++) x[k] = fr[k];
            mm_chain_hum_sample(chain, x, nc);
            mm_eq_sample(&chain->eq, x, nc);
            mm_sib_sample(&chain->sib, x, nc);
            mm_dyn_sample(&chain->dyn, x, y, nc);
            for (int k = 0; k < nc; k++) fr[k] = y[k];
            if (mono) for (unsigned c = (unsigned)nc; c < stride; c++) fr[c] = fr[0];
        }
        return;
    }
    for (unsigned f = 0; f < frames; f++) {
        float* fr = buf + (size_t)f * stride;
        if (mono) {
            float m = wl * fr[0] + wr * fr[1];
            if (vrun) m = mmv_process_mix(&voice[0], m);
            if (gain != 1.0f) m = mm_softclip(m * gain);
            for (unsigned c = 0; c < stride; c++) fr[c] = m;
        } else {
            if (vrun) { for (unsigned c = 0; c < ch; c++) fr[c] = mmv_process_mix(&voice[c], fr[c]); }
            if (gain != 1.0f) { for (unsigned c = 0; c < ch; c++) fr[c] = mm_softclip(fr[c] * gain); }
        }
        {
            float x[MM_MAX_CH], y[MM_MAX_CH];
            int nc = (int)(ch < (unsigned)MM_MAX_CH ? ch : (unsigned)MM_MAX_CH);
            for (int k = 0; k < nc; k++) x[k] = fr[k];
            mm_chain_hum_sample(chain, x, nc);
            mm_eq_sample(&chain->eq, x, nc);
            mm_sib_sample(&chain->sib, x, nc);
            mm_dyn_sample(&chain->dyn, x, y, nc);
            for (int k = 0; k < nc; k++) fr[k] = y[k];
            /* the chain takes MM_MAX_CH channels; in mono every channel must carry the same processed sound */
            if (mono) for (unsigned c = (unsigned)nc; c < stride; c++) fr[c] = fr[0];
        }
    }
}
#endif
