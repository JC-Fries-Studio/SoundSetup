/* The Stages field, in one place so the filter and the tests apply the same rule.
   1.7.3.41: bit 4 used to clear s->chainOn, and 1.7.3.32 made the sample loop run the chain whether or not that flag
   is set (so switching the chain cannot move the sound in time). From then on the bit gated nothing: with Stages 4 the
   equalizer, the S-boost, the compressor and the hum canceler all still acted on the sound, and the field's own comment
   ("0 = the filter only passes the sound through") was false. Clearing the stage switches themselves restores the bit
   and keeps the delay exactly where it was, because the chain still runs.
   apo_glue_test drives this rule and then the real sample loop, so the bit is checked by what it does to the sound. */
#ifndef MM_STAGES_H
#define MM_STAGES_H
#include "../plugin/mm_chain.h"
#include "../plugin/mm_voice.h"

/* Bit 1 mono, bit 2 voice clean-up, bit 4 equalizer / S-boost / compressor / hum canceler. Any other bit is ignored.
   The app's own volume is not one of these stages: it still applies with every bit clear, as it has since 1.7.3.31. */
/* 1.7.3.49: neural is the voice clean-up's other noise mode (1 = the built-in suppressor instead of the spectral
   reducer). 1.7.3.51, his rule (Telegram 23 Dec): the neural stage runs ONLY while the voice clean-up is Off. Any
   clean-up that is on means no neural stage, whatever the preset's dB says, so two suppressors can never run on one
   signal. He hit the opposite in 1.7.3.50, which turned his preset into Custom to force the clean-up on; the stage
   never touches a preset. NULL is allowed for a caller that has none. */
static void mm_stages_apply(unsigned stages, int* mono, MMVoiceParams* vp, MMSettings* set, int* neural)
{
    if (mono && !(stages & 1)) *mono = 0;
    if (vp && !(stages & 2)) vp->on = 0;
    /* 1.7.3.51: any clean-up that is on means no neural stage (his rule). 1.7.3.52: this is the second guard, not the
       first: MicTuneAPO.cpp already computes s->neural from the registry's On before this runs, so a Stages bit that
       clears the clean-up does NOT free the neural stage. Only the clean-up's own On does, which is what the window
       enforces. (Reachable only by hand-editing Stages.) */
    if (neural && vp && vp->on) *neural = 0;
    if (!(stages & 4)) {
        set->eq.on = 0;
        set->sib.on = 0;
        set->dyn.comp_on = 0;
        set->hum.on = 0;
    }
}
/* 1.7.3.50: the noise amount the filter really runs. The neural stage and the spectral reducer are one or the other,
   never both, because two suppressors in series eat the consonants: the amount is zero while the neural stage is on,
   and the app's value otherwise. A pure function, so the test drives the rule the filter applies. 1.7.3.51 keeps it as
   the second guard behind mm_stages_apply's rule, so a stale NeuralNoise=1 with a clean-up that is on still cannot put
   two suppressors on one signal. */
static double mm_stages_noise_db(int neural, double noise_db)
{
    if (neural) return 0.0;
    return noise_db;
}
#endif
