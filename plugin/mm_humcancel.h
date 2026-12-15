/*
 * MicTune adaptive mains hum canceler by JC Fries Studio (1.7.3.25): takes the mains hum a microphone picks up
 * out of the sound by learning it, instead of cutting a band out of the voice.
 *
 * Why not a notch. The 1.7.3.22-1.7.3.24 notch put six -30/-18 dB peaking cuts on 60 Hz and its first five
 * harmonics. Two things were wrong with that. Six teeth stop at 360 Hz while his hum, measured on his own
 * recording, runs out to about 700 Hz (60 Hz 0 dB, 120 -2.9, 180 -5.1, 240 -11.4, 300 -16.6, 360 -14.9,
 * 420-480 -22 to -24, 540-620 -19 to -22, 700 -25.6). And a notch has to be wide enough to stay on the hum while
 * it drifts, so it takes a slice of the voice with it, and the deep ones ring.
 *
 * What this does instead. A mains hum is a family of sines locked to one fundamental. So the filter learns each
 * one and subtracts it: for every harmonic k it keeps a pair of coefficients (a cosine one and a sine one) and
 * drives them with a reference pair generated from the mains phase, e^(j k phase). Each pair is the running average
 * of the INPUT multiplied by its own reference (twice it, so the average of A*cos^2 gives A), which is the
 * least-squares fit of that harmonic to the input: it converges to exactly the hum at that frequency and nothing
 * else. This is not a gradient (LMS) update: nothing is fed back from the error that is left after the subtraction,
 * so there is no step size to tune and no instability from one. (1.7.3.32: earlier versions of this comment said
 * "the error drives the coefficients (least mean squares)", which is not what the code does.) A sine that is learned and subtracted is infinitely narrow: 200 Hz sits between the
 * 180 and 240 Hz teeth and is untouched, where the notch lost 1.7 dB there.
 *
 * Locked to the mains, not to a guess. The fundamental is tracked, not assumed: the phase of the 60 Hz coefficient
 * pair rotates at the difference between the real hum frequency and the reference, so that rotation is measured
 * and fed back into the reference frequency (a frequency-locked loop, at most 2 percent of drift). A hum that
 * sits at 60.02 Hz or wanders a fraction of a hertz stays locked; a fixed 60 Hz reference would slowly drift out
 * of phase with it and the cancellation would come and go.
 *
 * How far up. MM_HC_MAX harmonics: 16, which is 960 Hz at a 60 Hz base and 800 Hz at 50 Hz, so the whole series
 * he has is inside it. The count is not a guess about where the hum stops: a harmonic with no hum in it converges
 * to nothing and costs only its own small fixed work, so the filter adapts to however far up the series reaches.
 *
 * Stable by construction, slow on purpose. Each coefficient is a running average over MM_HC_TAU (0.35 s), and
 * because it averages the input against a reference of unit size, the result is the hum's amplitude at any input
 * level: a quiet and a loud microphone behave the same and there is no gain that can run away. (1.7.3.32: this
 * paragraph used to say the step was "normalised by the running input power", which described a different algorithm.) It is slow enough that a second or two of speech cannot pull
 * the coefficients: speech has almost no energy locked to a mains harmonic, and what little it has averages away.
 * The coefficients leak (they decay towards zero on their own, so a hum that stops is forgotten instead of being
 * subtracted forever), they are clamped per harmonic, and the tracked frequency is clamped to 2 percent.
 *
 * The honest limit (1.7.3.32): the estimate can only be learned while the hum is on its own. With continuous speech
 * and no gaps at all the canceler has nothing to learn from and cancels only about 3.6 dB of hum while someone talks
 * without pausing. Every normal conversation has gaps between phrases, and those are enough.
 *
 * Speech is not learned, and the cancellation still holds through it (1.7.3.31). Freezing the update is not enough:
 * the level that says "speech" is a 20 ms average, so the estimate keeps learning for about 15 ms after a word starts,
 * and that alone rotated it by nearly two degrees, which is 21 dB of cancellation lost at 120 Hz and 27 dB at 180 Hz
 * for the whole sentence. So the estimate as it was at the last quiet moment is kept and restored when the words
 * start, the subtraction runs on that held estimate at full strength for as long as they last, and nothing is learned
 * for 200 ms after they stop (the gap between two syllables is only 80 ms, and resuming the update in it taught the
 * estimate the decaying tail of the voice). The hum stopping is detected from the hum's own half-second level, never
 * from the 300 ms level: that one sits at speech level while he talks, so the first syllable gap looks like the hum
 * stopping, and wiping the estimate there is the hum coming back at full level while he is still talking.
 *
 * Real-time safe: every array is inside the struct, so all the state is allocated when the caller declares it (in
 * MicTuneAPO that is Initialize/LockForProcess, off the audio thread). No allocation, no locks, no logging and no
 * system calls in mm_hc_sample; the work per sample is a fixed count of multiplies and adds per harmonic per
 * channel, independent of the signal.
 *
 * Plain C, no dependencies beyond libm, so the same header runs in MicTuneAPO.dll, in the plugin and in the Linux
 * tests that measure it (tests-linux/hum_test.c).
 */
#ifndef MM_HUMCANCEL_H
#define MM_HUMCANCEL_H
#include <math.h>
#include <string.h>

#ifndef MM_MAX_CH
#define MM_MAX_CH 2
#endif

#define MM_HC_PI2 6.28318530717958647692

#ifndef MM_HC_MAX
#define MM_HC_MAX 16              /* harmonics: 60 Hz to 960 Hz, or 50 Hz to 800 Hz */
#endif
#ifndef MM_HC_SPAN_HZ
#define MM_HC_SPAN_HZ 1000.0      /* no harmonic is placed above this, whatever the base */
#endif
#ifndef MM_HC_TAU
#define MM_HC_TAU 0.35            /* seconds: how long the estimate of each harmonic averages over (sets the notch width) */
#endif
#ifndef MM_HC_MAX_AMP
#define MM_HC_MAX_AMP 4.0         /* clamp on one harmonic's amplitude (+12 dBFS): cannot run away */
#endif
#ifndef MM_HC_DRIFT
#define MM_HC_DRIFT 0.02          /* the tracker may pull the fundamental this far (1.2 Hz at 60 Hz) */
#endif
#ifndef MM_HC_TRACK
#define MM_HC_TRACK 1.0e-5        /* how fast the tracked frequency follows the phase error */
#endif
#ifndef MM_HC_RECENTRE_HZ
#define MM_HC_RECENTRE_HZ 0.1     /* Hz per second: how fast a frequency that is not cancelling walks back to nominal */
#endif
#ifndef MM_HC_SLEW_HZ
#define MM_HC_SLEW_HZ 0.5         /* the tracked frequency never moves faster than this, in Hz per second */
#endif
#ifndef MM_HC_TICK
#define MM_HC_TICK 8              /* housekeeping (leak, clamp, tracking, meters) every this many samples */
#endif
#ifndef MM_HC_QUIET_DB
#define MM_HC_QUIET_DB 6.0        /* input this far above the quiet level is speech, and speech is never learned */
#endif
#ifndef MM_HC_QUIET_RISE
#define MM_HC_QUIET_RISE 2.0e-5   /* how fast the quiet level may creep up per tick (about 1 dB a second) */
#endif
#ifndef MM_HC_TRACK_SPEECH
#define MM_HC_TRACK_SPEECH 0.1    /* how much of the frequency trim runs while the words are over the hum */
#endif
#ifndef MM_HC_HOLD_MS
#define MM_HC_HOLD_MS 200.0       /* ms of quiet after the words stop before the estimate is allowed to move again */
#endif
#ifndef MM_HC_WARM_MS
#define MM_HC_WARM_MS 500.0       /* ms over which the step ramps back to full after the words stop */
#endif
#ifndef MM_HC_LAG_MS
#define MM_HC_LAG_MS 50.0         /* ms between the estimate that is held and the one that is kept as the fallback */
#endif

typedef struct MMHumCancelParams {
    int on;        /* 1 = the canceler is on */
    int base_hz;   /* 50 or 60: the mains frequency of the place the computer is in */
} MMHumCancelParams;

typedef struct MMHumCancel {
    MMHumCancelParams p;
    double rate;
    int has;
    int n;                              /* harmonics in use, 0 when off */
    double f0;                          /* tracked fundamental, Hz */
    double dphase;                      /* radians per sample at f0 */
    double cosd, sind;                  /* cos and sin of dphase, kept for the per-sample rotation */
    double phase;                       /* reference phase, 0..2pi */
    double zr, zi;                      /* the reference itself: e^(j phase) */
    double cr[MM_HC_MAX + 1], ci[MM_HC_MAX + 1];              /* e^(j k phase) for k = 0..n */
    double wr[MM_HC_MAX][MM_MAX_CH], wi[MM_HC_MAX][MM_MAX_CH]; /* what is learned: cosine and sine part per harmonic per channel */
    double kr[MM_HC_MAX][MM_MAX_CH], ki[MM_HC_MAX][MM_MAX_CH]; /* the same as it was at the last quiet moment: what is subtracted while the words are over it */
    double lr[MM_HC_MAX][MM_MAX_CH], li[MM_HC_MAX][MM_MAX_CH]; /* and the same, one MM_HC_LAG_MS older: the one that is restored */
    int keep;                           /* 1 once kr/ki hold a quiet estimate worth keeping */
    int lkeep;                          /* 1 once lr/li hold one */
    int lag;                            /* ticks since lr/li were last refreshed from kr/ki */
    double pow;                         /* running mean square of the input (first channel), about 20 ms */
    double a_pow;                       /* one-pole coefficient for it */
    double quiet;                       /* the quiet level: the hum between phrases. Follows the input down at once, up slowly */
    int speech;                         /* 1 while the input is above the quiet level: speech, not learned */
    int hold;                           /* ticks left of "just after speech": still not learned */
    int warm;                           /* ticks left of the ramp back up to full learning speed */
    int settle;                         /* ticks left in which the quiet level simply follows the input (the start) */
    int steady;                         /* ticks the input has been above the quiet level without moving */
    int fade;                           /* ticks left of the fast decay used when the hum disappears */
    double prev_pow;                    /* the power at the last tick, to tell a steady hum from speech */
    double slow, a_slow;                /* the level over about 300 ms: what the hum was before it stopped */
    double lvl, a_lvl;                  /* the hum's own level, averaged over about half a second: what "still at the hum" means */
    double alpha;                       /* one-pole weight of the correlation that estimates each harmonic */
    int bad;                            /* ticks in a row with no useful cancellation (the recentre below) */
    double a_meter;                     /* one-pole coefficient for the meters */
    int tick;
    double last_x, last_y, last_e;      /* the last sample's input, estimate and error, for the meters */
    double em, a_em, a_em_fast;                    /* running mean square of the leftover error, in the quiet: a jump above it means "not hum" */
    double resr[MM_HC_MAX], resi[MM_HC_MAX]; /* the correlation of the leftover with each harmonic reference, averaged */
    double est;                         /* running mean square of the hum that is being subtracted */
    double res;                         /* running mean square of what is left at those frequencies */
    double atten_db;                    /* 10*log10(est/res): what the canceler is taking out, in dB */
    int converged;                      /* 1 once it is taking out 10 dB or more, back to 0 below 6 dB */
} MMHumCancel;

/* Everything back to the start: no hum learned, reference at the nominal mains frequency. */
static void mm_hc_reset(MMHumCancel* h)
{
    h->n = h->p.on ? MM_HC_MAX : 0;
    while (h->n > 1 && (double)h->p.base_hz * h->n > MM_HC_SPAN_HZ) h->n--;
    h->f0 = (double)h->p.base_hz;
    h->dphase = MM_HC_PI2 * h->f0 / (h->rate > 0 ? h->rate : 48000.0);
    h->cosd = cos(h->dphase);
    h->sind = sin(h->dphase);
    h->phase = 0.0;
    h->zr = 1.0;
    h->zi = 0.0;
    memset(h->wr, 0, sizeof h->wr);
    memset(h->wi, 0, sizeof h->wi);
    memset(h->resr, 0, sizeof h->resr);
    memset(h->resi, 0, sizeof h->resi);
    memset(h->kr, 0, sizeof h->kr);
    memset(h->ki, 0, sizeof h->ki);
    h->keep = 0;
    memset(h->lr, 0, sizeof h->lr);
    memset(h->li, 0, sizeof h->li);
    h->lkeep = 0;
    h->lag = 0;
    h->pow = 0.0;
    h->tick = 0;
    h->last_x = 0.0;
    h->last_y = 0.0;
    h->last_e = 0.0;
    h->est = 0.0;
    h->em = 0.0;
    h->res = 0.0;
    h->atten_db = 0.0;
    h->converged = 0;
    h->bad = 0;
    h->quiet = 0.0;
    h->speech = 0;
    h->settle = 200;   /* about 35 ms: long enough for the hum to establish the quiet level */
    h->steady = 0;
    h->fade = 0;
    h->hold = 0;
    h->warm = 0;
    h->prev_pow = 0.0;
    h->slow = 0.0;
    h->lvl = 0.0;
}

/* New settings or sample rate. The learned hum is kept when only something else changed, so a slider moving in
   the app does not throw away a lock that is already there; it is dropped when the rate, the mains frequency or
   on/off changes, where the old state means nothing. */
static void mm_hc_set(MMHumCancel* h, const MMHumCancelParams* p, double rate)
{
    MMHumCancelParams np = *p;
    if (np.base_hz != 50 && np.base_hz != 60) np.base_hz = 60;
    if (rate <= 0) rate = 48000.0;
    int rebuild = !h->has || rate != h->rate || np.base_hz != h->p.base_hz || ((np.on != 0) != (h->p.on != 0));
    h->p = np;
    h->rate = rate;
    if (rebuild) {
        /* the estimate of each harmonic averages over MM_HC_TAU seconds; the meters over a third of a second */
        h->alpha = 1.0 - exp(-1.0 / (MM_HC_TAU * rate));
        h->a_meter = 1.0 - exp(-1.0 / (0.33 * rate / (double)MM_HC_TICK));
        h->a_pow = 1.0 - exp(-1.0 / (0.02 * rate / (double)MM_HC_TICK));
        h->a_slow = 1.0 - exp(-1.0 / (0.3 * rate / (double)MM_HC_TICK));
        h->a_lvl = 1.0 - exp(-1.0 / (0.5 * rate / (double)MM_HC_TICK));
        h->a_em = 1.0 - exp(-1.0 / (0.05 * rate));
        h->a_em_fast = 1.0 - exp(-1.0 / (0.002 * rate));
        mm_hc_reset(h);
    }
    h->has = 1;
}

/* The meters, the leak, the clamp and the frequency tracker: once every MM_HC_TICK samples. */
static void mm_hc_housekeep(MMHumCancel* h, int nc)
{
    int k, ch;

    /* Running power of the input, about 20 ms. */
    {
        double x = h->last_x;
        h->pow += h->a_pow * (x * x - h->pow);
        if (h->slow <= 0.0) h->slow = h->pow;
        h->slow += h->a_slow * (h->pow - h->slow);
    }

    /* The hum's own level, averaged over half a second, which is what "the input is still just the hum" is measured
       against. The 20 ms power ripples (it is a periodic signal), and the quiet level below sits at the bottom of
       that ripple, about 1.5 dB under the mean, so it cannot answer this question. */
    if (h->settle > 0 || h->lvl <= 0.0) h->lvl = h->pow;
    else if (!h->speech && h->hold <= 0) h->lvl += h->a_lvl * (h->pow - h->lvl);

    /* The quiet level, and whether what we are hearing is speech.
       The estimate is for the hum, and it must never be allowed to learn speech: a burst of speech correlates a
       little with every harmonic reference, so a burst leaves a spurious estimate behind, and that estimate is then
       subtracted from the near-silence after the burst, which is heard as a tail or an echo. So the quiet level
       follows the input down at once and creeps up only while the input is quiet, and while the input is more than
       MM_HC_QUIET_DB above it the coefficients are frozen. A steady hum sits at the quiet level and is learned as
       before; speech, which is 10 to 20 dB above it, is not. */
    if (h->settle > 0) {
        /* just started, or the device changed: the quiet level simply follows the input for a few tens of
           milliseconds, so a steady hum is established before the test below starts comparing against it */
        h->settle--;
        h->quiet = h->pow > 1.0e-12 ? h->pow : 1.0e-12;
        h->speech = 0;
    } else {
        int was_speech = h->speech;
        double limit = h->quiet * pow(10.0, MM_HC_QUIET_DB / 10.0) + 1.0e-10;
        h->speech = h->pow > limit ? 1 : 0;
        if (h->pow < h->quiet) h->quiet = h->pow;                        /* down at once */
        else if (!h->speech) h->quiet += MM_HC_QUIET_RISE * h->quiet;     /* up slowly, and only in the quiet */
        /* A hum arriving from silence is steady; speech is not. 150 ms of a level that barely moves is a hum, and
           the quiet level accepts it instead of calling it speech and freezing forever. */
        if (h->speech) {
            if (fabs(h->pow - h->prev_pow) < 0.05 * h->pow) {
                if (++h->steady > (int)(0.5 * h->rate / (double)MM_HC_TICK)) { h->quiet = h->pow; h->speech = 0; h->steady = 0; h->hold = 0; h->warm = 0; }
            } else {
                h->steady = 0;
            }
        } else {
            h->steady = 0;
        }
        /* Nothing is learned for MM_HC_HOLD_MS after the words stop either. The gap between two syllables is only
           80 ms and the level in it is still a couple of dB above the hum, so resuming the update there taught the
           estimate the decaying tail of the voice: measured on a voice 15 dB above the hum, that alone took the
           cancellation during a sentence from -40 dB to -26 dB. Waiting for a real quiet before letting the estimate
           move again costs nothing, because the pause between phrases is seconds long. */
        if (h->speech) h->hold = (int)(MM_HC_HOLD_MS * 0.001 * h->rate / (double)MM_HC_TICK);
        else if (h->hold > 0) h->hold--;

        /* What is subtracted while the words are over the hum is the estimate exactly as it was at the last quiet
           moment, and not a version of it that the first few milliseconds of the voice have already moved. Those few
           milliseconds matter more than they look: the level the detector compares against is a 20 ms average, so
           the estimate keeps learning for about 15 ms after a word starts, and 15 ms of a voice 15 dB above the hum
           is enough to rotate it by nearly two degrees. Measured, that alone cost 21 dB of cancellation at 120 Hz
           and 27 dB at 180 Hz for the whole sentence, which is the hum he hears coming back while he talks. So the
           quiet estimate is kept, restored when the words start, and held there until MM_HC_HOLD_MS of quiet after
           they stop. The subtraction itself never stops: it runs on that held estimate, at full strength.

           The copy is only taken while the input really is at the hum's own level (within 1.8 dB of it),
           because the first millisecond of a word is still below the 4x the detector needs: taking the copy there
           would save the contaminated estimate instead of the clean one, which is exactly what a first attempt at
           this did. */
        if (h->speech && !was_speech) {
            if (h->lkeep) { memcpy(h->wr, h->lr, sizeof h->wr); memcpy(h->wi, h->li, sizeof h->wi); }
            else if (h->keep) { memcpy(h->wr, h->kr, sizeof h->wr); memcpy(h->wi, h->ki, sizeof h->wi); }
        }
        if (!h->speech && h->hold <= 0 && h->fade <= 0 && h->lvl > 1.0e-12 && h->pow < h->lvl * 1.5) {
            memcpy(h->kr, h->wr, sizeof h->kr);
            memcpy(h->ki, h->wi, sizeof h->ki);
            h->keep = 1;
            if (++h->lag >= (int)(MM_HC_LAG_MS * 0.001 * h->rate / (double)MM_HC_TICK)) {
                memcpy(h->lr, h->kr, sizeof h->lr);
                memcpy(h->li, h->ki, sizeof h->li);
                h->lag = 0;
                h->lkeep = 1;
            }
        }
        /* The hum disappearing: the level has collapsed below the hum's own level, which is the quiet level. Let the
           estimate go quickly, or it goes on subtracting what is no longer there, which is heard as a ring after
           the hum stops.

           1.7.3.31: this used to compare against the 300 ms level, and that is what he heard. The 300 ms level sits
           at speech level while he talks, so the first gap between two syllables dropped the input 6 dB below it
           and looked like the hum stopping: the estimate was wiped in 180 ms and the hum came back at full level
           DURING the sentence, then took a second and a half to be learned again. Measured on a voice 15 dB above
           the hum: cancellation was -40 dB before he spoke, 0 dB from the first syllable gap, -0.5 dB for the
           second after he stopped. The hum stopping is a drop below the level the hum itself sits at, not a drop
           from speech back to hum, and the hum's own half-second level (lvl) is the only one that says which one
           happened: the quiet level cannot, because it follows the input down at once and so it collapses with the
           hum it is supposed to be compared against. */
        /* Back up to full speed over MM_HC_WARM_MS rather than in one step. Coming out of the hold the held estimate is
           a couple of dB from where the loop wants it, and stepping straight back to full speed walks the estimate the
           wrong way for about a tenth of a second before it settles: measured, the hum got 8 dB louder in the first
           fifth of a second after he stopped talking than it was while he was talking. */
        if (h->speech || h->hold > 0) h->warm = (int)(MM_HC_WARM_MS * 0.001 * h->rate / (double)MM_HC_TICK);
        else if (h->warm > 0) h->warm--;
        if (!h->speech && h->hold <= 0 && h->lvl > 1.0e-12 && h->pow < h->lvl * 0.25) h->fade = 1000;   /* the hum has stopped, not the words */
    }

    /* Fast decay after the hum disappears (about 180 ms to nothing). */
    if (h->fade > 0) {
        h->fade--;
        for (k = 0; k < h->n; k++)
            for (ch = 0; ch < nc; ch++) { h->wr[k][ch] *= 0.99; h->wi[k][ch] *= 0.99; }
    }

    /* clamp: one harmonic can never be more than MM_HC_MAX_AMP loud */
    for (k = 0; k < h->n; k++)
        for (ch = 0; ch < nc; ch++) {
            double re = h->wr[k][ch], im = h->wi[k][ch];
            double amp = sqrt(re * re + im * im);
            if (amp > MM_HC_MAX_AMP) { h->wr[k][ch] = re * MM_HC_MAX_AMP / amp; h->wi[k][ch] = im * MM_HC_MAX_AMP / amp; }
        }

    /* 1.7.3.32: the denormal guard. In silence every one of these numbers decays towards zero, and once a double is
       below about 2e-308 (and a float far sooner) the arithmetic on it costs a hundred times more on x86, which is a
       click in the middle of a quiet passage. Nothing here is audible at -400 dBFS, so it is flushed to a clean zero.
       Run every 16th pass of this function, which is every 128 samples: about 1.5 comparisons per sample. */
    if ((h->tick & 15) == 0) {
        for (k = 0; k < h->n; k++)
            for (ch = 0; ch < nc; ch++) {
                if (fabs(h->wr[k][ch]) < 1e-20) h->wr[k][ch] = 0.0;
                if (fabs(h->wi[k][ch]) < 1e-20) h->wi[k][ch] = 0.0;
                if (fabs(h->kr[k][ch]) < 1e-20) h->kr[k][ch] = 0.0;
                if (fabs(h->ki[k][ch]) < 1e-20) h->ki[k][ch] = 0.0;
                if (fabs(h->lr[k][ch]) < 1e-20) h->lr[k][ch] = 0.0;
                if (fabs(h->li[k][ch]) < 1e-20) h->li[k][ch] = 0.0;
            }
        for (k = 0; k < h->n; k++) {
            if (fabs(h->resr[k]) < 1e-20) h->resr[k] = 0.0;
            if (fabs(h->resi[k]) < 1e-20) h->resi[k] = 0.0;
        }
        if (h->em < 1e-30) h->em = 0.0;
        if (h->res < 1e-30) h->res = 0.0;
        if (h->est < 1e-30) h->est = 0.0;
    }

    /* the frequency tracker. If the reference is behind the real hum by an angle d, the error left is about
       -d * dy/dphase, so the error times that slope says which way the phase has to move and by how much; the
       slope squared (the weights, weighted by harmonic number) makes the answer independent of how loud the hum
       is. A small gain turns it into a slow frequency trim, and the trim is clamped to the base either way. */
    {
        double slope = 0.0, den = 0.0;
        for (k = 0; k < h->n; k++) {
            double kk = (double)(k + 1);
            double re = h->wr[k][0], im = h->wi[k][0];
            slope += kk * (im * h->cr[k + 1] - re * h->ci[k + 1]);
            den += kk * kk * (re * re + im * im);
        }
        if (den > 1.0e-10) {
            /* Only steer the frequency while the canceler is actually taking the hum out: when the error is much
               bigger than what it is subtracting (a burst of speech, a door, a cough), the phase error says more
               about that than about the mains, and following it would rotate the reference off the hum. */
            double coh = h->est / (h->est + h->res + 1.0e-12);
            double delta = MM_HC_TRACK * coh * h->last_e * slope / den;
            if (h->speech || h->hold > 0) delta *= MM_HC_TRACK_SPEECH;
            /* the frequency may not move faster than the slew limit, whatever the phase error says */
            double slew = MM_HC_PI2 * MM_HC_SLEW_HZ * (double)MM_HC_TICK / (h->rate * h->rate);
            if (delta > slew) delta = slew;
            if (delta < -slew) delta = -slew;
            double lo = MM_HC_PI2 * (double)h->p.base_hz * (1.0 - MM_HC_DRIFT) / h->rate;
            double hi = MM_HC_PI2 * (double)h->p.base_hz * (1.0 + MM_HC_DRIFT) / h->rate;
            h->dphase += delta;
            if (h->dphase < lo) h->dphase = lo;
            if (h->dphase > hi) h->dphase = hi;
            h->f0 = h->dphase * h->rate / MM_HC_PI2;
            h->cosd = cos(h->dphase);
            h->sind = sin(h->dphase);
        }
    }
    h->prev_pow = h->pow;

    /* keep the reference exactly on the unit circle (a rotation accumulates a little length error) */
    {
        double len = sqrt(h->zr * h->zr + h->zi * h->zi);
        if (len > 1.0e-12) { h->zr /= len; h->zi /= len; }
    }

    /* meters: the hum that is being subtracted, and what is left at those frequencies. For a tone of amplitude B
       at harmonic k, e*cos and e*sin have mean square B*B/4 each, so the sum over the pair is B*B/2, the power of
       the residual tone; est is the power of the estimate itself.

       Not while the input is speech. The error then carries the voice, so the residual reads as loud as the hum and
       the meter would report "nothing is being taken out" for as long as he talks, which is the opposite of what is
       happening, and it would also walk the frequency back to nominal below (the recentre runs on the same number).
       The last quiet reading is held instead, so the window and the diagnose keep reporting what the canceler is
       doing to the hum rather than what the voice is doing to the meter. */
    if (!h->speech && h->hold <= 0) {
        double e = h->last_e, res_now = 0.0;
        /* 1.7.3.31: correlate first, then square. Summing |e*cr|^2 + |e*ci|^2 over the harmonics is n times e^2,
           because |cr|^2+|ci|^2 is 1 for every harmonic, so it reported the whole broadband error times the harmonic
           count instead of the hum that is left at those frequencies: measured, 198 times the true residual power.
           Every published number and the locked state came from it, so a microphone with ordinary room noise read
           "not locked", and the recentre below then walked the tracked frequency away from the hum and cost up to
           40 dB of cancellation. The one-pole per harmonic takes the correlation over about a third of a second,
           and for a residual tone of amplitude B the pair sums to B*B/2, which is its power. */
        for (k = 0; k < h->n; k++) {
            h->resr[k] += h->a_meter * (e * h->cr[k + 1] - h->resr[k]);
            h->resi[k] += h->a_meter * (e * h->ci[k + 1] - h->resi[k]);
            res_now += h->resr[k] * h->resr[k] + h->resi[k] * h->resi[k];
        }
        /* the average of e*cos for a residual tone of amplitude B is B/2*cos(phase), so the pair sums to B*B/4 and the
           power of that tone is B*B/2: the factor of two is the difference between the two */
        res_now *= 2.0;
        h->est += h->a_meter * (h->last_y * h->last_y - h->est);
        h->res += h->a_meter * (res_now - h->res);
        if (h->est > 1.0e-12 && h->res > 1.0e-14) {
            h->atten_db = 10.0 * log10(h->est / h->res);
        } else if (h->est > 1.0e-12) {
            /* 1.7.3.29: there is a hum in the estimate and almost nothing left at those frequencies, which is the best
               case there is. It used to be reported as 0 dB, which reads like nothing is being taken out. */
            h->atten_db = 60.0;
        } else {
            h->atten_db = 0.0;   /* no hum heard at all: nothing to take out, nothing to report */
        }
        if (h->atten_db >= 10.0) h->converged = 1;
        else if (h->atten_db < 6.0) h->converged = 0;

        /* Recentre. If the canceler has taken nothing out for two seconds, the tracked frequency is not on the
           hum: walk it back towards the nominal mains frequency instead of staying wherever it landed. A lock
           that is working is never touched. */
        if (h->atten_db < 3.0) {
            if (h->bad < 1000000) h->bad++;
        } else {
            h->bad = 0;
        }
        if (h->bad > (int)(2.0 * h->rate / (double)MM_HC_TICK)) {
            double nominal = MM_HC_PI2 * (double)h->p.base_hz / h->rate;
            double step = MM_HC_PI2 * MM_HC_RECENTRE_HZ * (double)MM_HC_TICK / (h->rate * h->rate);
            if (h->dphase > nominal) { h->dphase -= step; if (h->dphase < nominal) h->dphase = nominal; }
            else if (h->dphase < nominal) { h->dphase += step; if (h->dphase > nominal) h->dphase = nominal; }
            h->f0 = h->dphase * h->rate / MM_HC_PI2;
            h->cosd = cos(h->dphase);
            h->sind = sin(h->dphase);
        }
    }
}

/* In place, one sample per channel per call. */
static void mm_hc_sample(MMHumCancel* h, float* x, int channels)
{
    int k, ch;
    int nc;
    if (h->n <= 0) return;
    nc = channels < MM_MAX_CH ? channels : MM_MAX_CH;

    /* advance the reference by one sample: z1 = e^(j phase) */
    {
        double zr = h->zr, zi = h->zi, c = h->cosd, s = h->sind;
        double nr = zr * c - zi * s;
        double ni = zr * s + zi * c;
        h->zr = nr; h->zi = ni;
        h->phase += h->dphase;
        if (h->phase >= MM_HC_PI2) h->phase -= MM_HC_PI2;
        /* the harmonics: e^(j k phase) by repeated multiplication of the reference */
        h->cr[0] = 1.0; h->ci[0] = 0.0;
        for (k = 1; k <= h->n; k++) {
            h->cr[k] = h->cr[k - 1] * nr - h->ci[k - 1] * ni;
            h->ci[k] = h->cr[k - 1] * ni + h->ci[k - 1] * nr;
        }
    }

    for (ch = 0; ch < nc; ch++) {
        double xin = (double)x[ch];
        double y = 0.0;
        for (k = 0; k < h->n; k++) y += h->wr[k][ch] * h->cr[k + 1] + h->wi[k][ch] * h->ci[k + 1];
        double e = xin - y;
        /* Frozen during speech, for MM_HC_HOLD_MS after it, and on any sample where the leftover error jumps far
           above what the hum leaves behind. That last test is the one that catches the start of a word within a
           single sample: the level detector below compares a 20 ms average, so it needs about 14 ms to notice, and
           14 ms of a voice at full learning speed rotates the estimate by a couple of degrees, which is 20 dB of
           cancellation lost at 120 Hz and 25 dB at 180 Hz for the whole sentence. The error has no such delay: it
           is large on the first loud sample, and it is tiny on a hum that is being cancelled. */
        int jump = h->em > 0.0 && e * e > h->em * 100.0;
        double a;
        if (h->speech || h->hold > 0) a = 0.0;   /* frozen: see mm_hc_housekeep */
        else if (h->warm > 0) a = h->alpha * (double)((int)(MM_HC_WARM_MS * 0.001 * h->rate / (double)MM_HC_TICK) - h->warm) / (double)(int)(MM_HC_WARM_MS * 0.001 * h->rate / (double)MM_HC_TICK);
        else if (jump) a = 0.0;                                     /* a click or a plosive: not hum, not learned */
        else a = h->alpha;
        h->em += (jump ? h->a_em_fast : h->a_em) * (e * e - h->em);
        for (k = 0; k < h->n; k++) {
            h->wr[k][ch] += a * (2.0 * xin * h->cr[k + 1] - h->wr[k][ch]);
            h->wi[k][ch] += a * (2.0 * xin * h->ci[k + 1] - h->wi[k][ch]);
        }
        x[ch] = (float)e;
        /* 1.7.3.31: the level detector and the meters follow the LOUDER channel. They used to read channel 0 only, so a
           quiet or dead first channel let the estimate learn the voice from the other one and eat its partials by 45
           to 53 dB. */
        if (ch == 0 || fabs(xin) > fabs(h->last_x)) { h->last_y = y; h->last_e = e; h->last_x = xin; }
    }

    if (++h->tick >= MM_HC_TICK) { h->tick = 0; mm_hc_housekeep(h, nc); }
}

#endif
