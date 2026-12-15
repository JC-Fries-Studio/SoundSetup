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
static void mm_stages_apply(unsigned stages, int* mono, MMVoiceParams* vp, MMSettings* set)
{
    if (mono && !(stages & 1)) *mono = 0;
    if (vp && !(stages & 2)) vp->on = 0;
    if (!(stages & 4)) {
        set->eq.on = 0;
        set->sib.on = 0;
        set->dyn.comp_on = 0;
        set->hum.on = 0;
    }
}
#endif
