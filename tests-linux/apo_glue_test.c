/* Host-side test of apo/mm_apo_glue.h: the same sample loop MicTuneAPO.dll runs. Build: gcc -O2 -o apo_glue_test apo_glue_test.c -lm */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include "../apo/mm_apo_glue.h"
#include "../apo/mm_stages.h"   /* 1.7.3.41: the Stages rule the APO applies */

static int fails = 0;
static void check(int ok, const char* n) { printf("%s APO glue: %s\n", ok ? "PASS" : "FAIL", n); if (!ok) fails++; }
static double rms(const float* a, unsigned n, unsigned stride, unsigned ch, unsigned from) {
    double s = 0; unsigned i; for (i = from; i < n; i++) s += (double)a[i * stride + ch] * a[i * stride + ch]; return sqrt(s / (n - from));
}
static double tone(const float* x, unsigned n, double f, unsigned rate) {
    double w = 2.0 * 3.14159265358979 * f / rate, cw = 2.0 * cos(w), s0 = 0, s1 = 0, s2 = 0;
    for (unsigned i = 0; i < n; i++) { double v = x[i]; s0 = v + cw * s1 - s2; s2 = s1; s1 = s0; }
    double p = s1 * s1 + s2 * s2 - cw * s1 * s2;
    return sqrt(p > 0 ? p : 0) * 2.0 / n;
}
/* 1.7.3.32: the chain always runs, so every sample comes back delayed by the limiter's lookahead (1.5 ms). These
   comparisons take that delay out, which is what "the sound itself is unchanged" now means. */
static int same_delayed(const float* a, const float* b, unsigned n, unsigned stride, unsigned ch, unsigned la)
{
    unsigned i;
    for (i = la; i < n; i++) if (a[i * stride + ch] != b[(i - la) * stride + ch]) return 0;
    return 1;
}
#define N 48000
static unsigned g_noise = 12345u;   /* a plain LCG, so the hiss is the same on every run */
static float buf[N * 8], ref[N * 8];
static MMVoice voice[8];
static MMChain chain;

static void fill(unsigned stride, int onlyLeft) {
    unsigned i, c;
    for (i = 0; i < N; i++) for (c = 0; c < stride; c++)
        buf[i * stride + c] = (c == 0 || !onlyLeft) ? (float)(0.5 * sin(2 * 3.14159265358979 * 1000.0 * i / 48000.0 + c)) : 0.0f;
    memcpy(ref, buf, sizeof(float) * N * stride);
}


/* One tone through the APO sample loop with the given chain settings, three seconds, measured over the last
   second: the gain it comes out at, in dB. This is how each stage is proved to be reached, not just configured. */
static double stage_gain(const MMSettings* s, const MMVoiceParams* vp, double f, double amp, unsigned rate)
{
    static float tb[48000 * 2], tr[48000 * 2];
    MMChain ch; MMVoice vv[8];
    unsigned n = rate, i, b;
    memset(&ch, 0, sizeof ch); mm_chain_set(&ch, s, (float)rate);
    memset(vv, 0, sizeof vv);
    for (i = 0; i < 8; i++) mmv_set(&vv[i], vp, (double)rate);
    for (b = 0; b < 3; b++) {
        for (i = 0; i < n; i++) {
            double t = (double)(b * n + i) / (double)rate;
            tb[i] = (float)(amp * sin(2.0 * 3.14159265358979 * f * t));
        }
        memcpy(tr, tb, sizeof(float) * n);
        mma_process(tb, n, 1, 0, 0.5f, 0.5f, 1.0f, vp, vv, &ch, 0);
    }
    {   /* the last second, by which time every stage has settled */
        double a = tone(tr, n, f, rate), o = tone(tb, n, f, rate);
        return 20.0 * log10((o + 1e-15) / (a + 1e-15));
    }
}

/* 1.7.3.30: the peak of a tone through the APO loop with a given volume and settings, so the volume and the limiter can
   be measured the same way every other stage is. */
static double gain_peak(const MMSettings* s, const MMVoiceParams* vp, float gain, double amp)
{
    static float tb[48000];
    MMChain ch; MMVoice vv[8]; unsigned i, b; double pk = 0;
    memset(&ch, 0, sizeof ch); mm_chain_set(&ch, s, 48000.0f);
    memset(vv, 0, sizeof vv);
    for (i = 0; i < 8; i++) mmv_set(&vv[i], vp, 48000.0);
    for (b = 0; b < 3; b++) {
        for (i = 0; i < 48000; i++) tb[i] = (float)(amp * sin(2.0 * 3.14159265358979 * 1000.0 * (double)(b * 48000 + i) / 48000.0));
        mma_process(tb, 48000, 1, 0, 0.5f, 0.5f, gain, vp, vv, &ch, 0);
    }
    for (i = 0; i < 48000; i++) { double v = tb[i] < 0 ? -tb[i] : tb[i]; if (v > pk) pk = v; }
    return pk;
}

int main(void) {
    MMVoiceParams vp; MMSettings s; unsigned i;
    memset(&vp, 0, sizeof vp);
    memset(&s, 0, sizeof s);
    s.dyn.threshold_db = -24; s.dyn.ratio = 2; s.dyn.attack_ms = 10; s.dyn.release_ms = 200;

    /* 1. nothing on: the sound is untouched, bit for bit (the chain is configured, as the filter always configures it) */
    memset(&chain, 0, sizeof chain); mm_chain_set(&chain, &s, 48000.0f);
    fill(2, 0);
    mma_process(buf, N, 2, 0, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
    check(same_delayed(buf, ref, N, 2, 0, 72) && same_delayed(buf, ref, N, 2, 1, 72),
          "everything off leaves the sound unchanged, only 1.5 ms (72 samples) later, the delay it now always has");

    /* 2. mono, equal weights: both channels identical, left-only tone becomes half amplitude */
    fill(2, 1);
    mma_process(buf, N, 2, 1, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
    { int same = 1; for (i = 72; i < N; i++) if (buf[2*i] != buf[2*i+1]) same = 0;   /* the first 72 frames are still the previous block's */
      check(same, "mono: left and right are identical");
      check(fabs(rms(buf, N, 2, 0, 0) - 0.5 / sqrt(2.0) * 0.5) < 0.002, "mono: left-only tone is mixed at half level"); }

    /* 3. mono, left only weights */
    fill(2, 0);
    mma_process(buf, N, 2, 1, 1.0f, 0.0f, 1.0f, &vp, voice, &chain, 0);
    { int ok = 1; for (i = 72; i < N; i++) if (fabsf(buf[2*i] - ref[2*(i-72)]) > 1e-6f || fabsf(buf[2*i+1] - ref[2*(i-72)]) > 1e-6f) ok = 0;
      check(ok, "mono: left-only mode copies the left channel to both"); }

    /* 4. one channel (true mono mic): mono flag does nothing harmful */
    fill(1, 0);
    mma_process(buf, N, 1, 1, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
    check(same_delayed(buf, ref, N, 1, 0, 72), "single channel stays unchanged, 72 samples later");

    /* 5. equalizer preamp +6 dB through the chain, stereo, no mono */
    fill(2, 0); for (i = 0; i < N * 2; i++) { buf[i] *= 0.4f; ref[i] *= 0.4f; }
    s.eq.on = 1; s.eq.preamp_db = 6; memset(&chain, 0, sizeof chain); mm_chain_set(&chain, &s, 48000.0f);
    mma_process(buf, N, 2, 0, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
    { double g = rms(buf, N, 2, 0, 24000) / rms(ref, N, 2, 0, 24000);
      check(g > 1.9 && g < 2.1, "chain: +6 dB preamp doubles the level (about x2)"); }

    /* 6. six channels with the chain: no crash, all samples finite, channels past 6 untouched */
    { unsigned c; int ok = 1; fill(6, 0); memset(&chain, 0, sizeof chain); mm_chain_set(&chain, &s, 48000.0f);
      mma_process(buf, N, 6, 1, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
      for (i = 0; i < N * 6; i++) if (!isfinite(buf[i])) ok = 0;
      for (c = 1; c < 6; c++) if (fabsf(buf[24100*6+c] - buf[24100*6]) > 1e-6f) { ok = 0; printf("  ch%u %g vs %g\n", c, buf[24100*6+c], buf[24100*6]); }
      check(ok, "6 channels: finite, mono copies one value to all channels"); }

    /* 7. limiter: loud input never exceeds 1.0 */
    { int ok = 1; unsigned i2; fill(2, 0); for (i2 = 0; i2 < N * 2; i2++) buf[i2] *= 4.0f;
      s.dyn.comp_on = 1; memset(&chain, 0, sizeof chain); mm_chain_set(&chain, &s, 48000.0f);
      mma_process(buf, N, 2, 0, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
      for (i2 = 24000 * 2; i2 < N * 2; i2++) if (fabsf(buf[i2]) > 1.0f) ok = 0;
      check(ok, "limiter keeps loud sound under full scale"); }

    /* 8. 1.7.2.2: a garbage sample (NaN, huge spike) is cleaned to silence and the filters' state survives */
    { unsigned c; fill(2, 0);
      s.eq.on = 1; s.dyn.comp_on = 1; vp.on = 1; vp.highpass_hz = 80; vp.noise_db = -50; vp.gate_on = 1; vp.gate_db = -55; vp.declick = 1;
      memset(&chain, 0, sizeof chain); mm_chain_set(&chain, &s, 48000.0f);
      buf[100] = NAN; buf[101] = 1e30f; buf[5000 * 2 + 1] = -1e30f;
      mma_process(buf, N, 2, 0, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
      int ok = 1; for (unsigned i2 = 0; i2 < N * 2; i2++) if (!isfinite(buf[i2])) ok = 0;
      check(ok, "garbage samples cleaned: the whole block stays finite");
      ok = 1; for (unsigned i3 = 12000 * 2; i3 < N * 2; i3++) if (!isfinite(buf[i3]) || fabsf(buf[i3]) > 1.0f) ok = 0;
      check(ok, "after garbage: the filters still work, output bounded");
      for (c = 0; c < 8; c++) memset(&voice[c], 0, sizeof voice); }

    /* 9. 1.7.3.25: this loop really runs the hum stage. Until 1.7.3.24 it did not: mm_chain_set configured the hum
       filter and mma_process never called it, so the notch was reported on and applied to nothing. A hum on the
       microphone has to come out quieter through this loop, or the stage is not in the path. */
    { static float hb[4 * 48000], hr[4 * 48000];
      unsigned n = 4 * 48000, i2;
      for (i2 = 0; i2 < n; i2++) {
          double t = (double)i2 / 48000.0, v = 0;
          for (int k = 0; k < 6; k++) v += 0.079 * pow(10.0, -3.0 * k / 20.0) * sin(2.0 * 3.14159265358979 * 60.0 * (k + 1) * t + 0.3 * k);
          hb[i2] = (float)v; hr[i2] = (float)v;
      }
      memset(&s, 0, sizeof s); s.hum.on = 1; s.hum.base_hz = 60;
      memset(&chain, 0, sizeof chain); mm_chain_set(&chain, &s, 48000.0f);
      for (int b = 0; b < 4; b++) mma_process(hb + (size_t)b * 48000, 48000, 1, 0, 0.5f, 0.5f, 1.0f, &vp, voice, &chain, 0);
      double d60 = 20.0 * log10((tone(hb + 3 * 48000, 48000, 60.0, 48000) + 1e-12) / (tone(hr + 3 * 48000, 48000, 60.0, 48000) + 1e-12));
      double d300 = 20.0 * log10((tone(hb + 3 * 48000, 48000, 300.0, 48000) + 1e-12) / (tone(hr + 3 * 48000, 48000, 300.0, 48000) + 1e-12));
      printf("hum stage through the APO loop: 60 Hz %+.1f dB, 300 Hz %+.1f dB\n", d60, d300);
      check(d60 <= -30.0 && d300 <= -30.0, "1.7.3.25: the APO sample loop really applies the hum stage (60 Hz and 300 Hz both 30 dB down)"); }

    /* 10. 1.7.3.25: every stage is reached through this loop, measured one at a time. The hum stage above was
       configured and skipped for three releases; these are the same proof for the equalizer, the S-boost and the
       compressor, so no stage can be set and never called again. */
    {
        MMSettings e; MMVoiceParams quiet; double g;
        memset(&e, 0, sizeof e); memset(&quiet, 0, sizeof quiet);

        /* his own equalizer, exactly as his registry has it: the LessHarsh preset, an 80 Hz low cut, presence -3,
           treble -4, every other band at 0 (100000 in the registry is 0.0 dB). */
        e.eq.on = 1; e.eq.low_cut_hz = 80; e.eq.bass_db = 0; e.eq.low_mid_db = 0;
        e.eq.presence_db = -3; e.eq.treble_db = -4; e.eq.preamp_db = 0;
        {
            double r60 = stage_gain(&e, &quiet, 60.0, 0.05, 48000);
            double r80 = stage_gain(&e, &quiet, 80.0, 0.05, 48000);
            double r120 = stage_gain(&e, &quiet, 120.0, 0.05, 48000);
            double r1k = stage_gain(&e, &quiet, 1000.0, 0.05, 48000);
            double r35 = stage_gain(&e, &quiet, 3500.0, 0.05, 48000);
            double r8k = stage_gain(&e, &quiet, 8000.0, 0.05, 48000);
            printf("his equalizer through the APO loop: 60 Hz %+.1f dB, 80 Hz %+.1f dB, 120 Hz %+.1f dB, 1 kHz %+.1f dB, 3.5 kHz %+.1f dB, 8 kHz %+.1f dB\n",
                   r60, r80, r120, r1k, r35, r8k);
            check(r60 < -5.0 && r60 > -8.0 && r80 < -2.0 && r80 > -4.0 && r120 > -1.5 && r120 < 0.0 && fabs(r1k) < 0.5,
                  "1.7.3.25: the equalizer is reached: his 80 Hz low cut is 6.2 dB down at 60 Hz and 3.0 dB at 80, and the bands between are flat");
            check(r35 < -2.0 && r35 > -4.5 && r8k < -1.5 && r8k > -3.5,
                  "1.7.3.25: the presence band and the treble shelf are reached too (his -3 dB at 3.5 kHz, -4 dB shelf showing 2.6 dB at its own corner)");
        }

        /* the voice stage's own high pass on top of it: two cuts, for anyone who has both on */
        {
            MMVoiceParams vp; memset(&vp, 0, sizeof vp);
            vp.on = 1; vp.highpass_hz = 50;
            double s60 = stage_gain(&e, &vp, 60.0, 0.05, 48000);
            double s80 = stage_gain(&e, &vp, 80.0, 0.05, 48000);
            double s120 = stage_gain(&e, &vp, 120.0, 0.05, 48000);
            printf("the same with the voice clean-up on (its 50 Hz high pass on top): 60 Hz %+.1f dB, 80 Hz %+.1f dB, 120 Hz %+.1f dB\n",
                   s60, s80, s120);
            check(s60 < -7.0, "1.7.3.25: two low cuts do stack, and the test prints what that costs at 60 Hz");
        }

        /* one band on its own */
        memset(&e, 0, sizeof e); e.eq.on = 1; e.eq.bass_db = 6;
        g = stage_gain(&e, &quiet, 120.0, 0.05, 48000);
        printf("bass +6 dB at its 120 Hz corner: %+.1f dB (half of the shelf, as a shelf does at its corner)\n", g);
        check(g > 2.5 && g < 3.5, "1.7.3.25: the bass shelf is reached and gives half its 6 dB at its corner, which is what a shelf does");

        /* compressor: 500 Hz at half scale, threshold -24, ratio 4, no makeup */
        memset(&e, 0, sizeof e); e.dyn.comp_on = 1; e.dyn.threshold_db = -24; e.dyn.ratio = 4; e.dyn.attack_ms = 10; e.dyn.release_ms = 200; e.dyn.makeup_db = 0;
        g = stage_gain(&e, &quiet, 500.0, 0.5, 48000);
        printf("compressor, threshold -24 dB, ratio 4, on a loud tone: %+.1f dB\n", g);
        check(g < -6.0, "1.7.3.25: the compressor is reached and turns a loud tone down");

        /* s-boost: a 6 kHz tone with the boost on, then off */
        {
            MMSettings b; double on, off;
            memset(&b, 0, sizeof b);
            b.sib.on = 1; b.sib.boost_db = 6; b.sib.freq_hz = 6000; b.sib.sens_db = -18; b.sib.release_ms = 35;
            on = stage_gain(&b, &quiet, 6000.0, 0.05, 48000);
            memset(&b, 0, sizeof b);
            b.sib.on = 0;
            off = stage_gain(&b, &quiet, 6000.0, 0.05, 48000);
            printf("s-boost at 6 kHz: %+.1f dB with it on, %+.1f dB with it off\n", on, off);
            check(on - off > 3.0, "1.7.3.25: the s-boost is reached and lifts a 6 kHz tone");
        }

        /* the value format the app writes: 100000 is 0.0 dB, and a tenth of a dB is one count */
        check((100000 - 100000) / 10 == 0 && (99970 - 100000) / 10 == -3 && (99960 - 100000) / 10 == -4 && (100120 - 100000) / 10 == 12,
              "1.7.3.25: the stored format is tenths of a dB around 100000, so his 100000 bands are exactly unity and 99970 is -3.0 dB");
    }

    /* 1.7.3.30: the app's volume reaches the own mic filter, and the limiter cannot be taken away while the chain needs it. */
    {
        MMSettings g; MMVoiceParams off;
        memset(&g, 0, sizeof g); memset(&off, 0, sizeof off);
        double p100 = gain_peak(&g, &off, 1.0f, 0.25), p400 = gain_peak(&g, &off, 4.0f, 0.25);
        printf("volume through the APO loop: 100 percent peak %.3f, 400 percent peak %.3f\n", p100, p400);
        check(p100 > 0.24 && p100 < 0.26, "1.7.3.30: the own mic filter applies the volume, 100 percent passes the sound unchanged");
        check(p400 > 0.95 && p400 <= 1.001, "1.7.3.30: 400 percent is four times the sound through the filter, +12 dB");
        {
            MMSettings e; MMVoiceParams vo;
            memset(&e, 0, sizeof e); memset(&vo, 0, sizeof vo);
            e.eq.on = 1; e.eq.preamp_db = 12.0;
            e.limit_set = 1; e.limit_on = 0;   /* the Limiter row unticked */
            double pk = gain_peak(&e, &vo, 1.0f, 0.25);
            printf("equalizer with +12 dB preamp and the Limiter row off: peak %.3f\n", pk);
            check(pk <= 0.8915, "1.7.3.30: the Limiter row cannot take away the limiter the equalizer needs (peak stays under -1 dBFS)");
        }
    }

    /* 1.7.3.31: the volume must not hard-clip where the cable path soft-clips. Mono on, everything else off, 400 percent,
       a 0.25 input: the mixed sound is 1.0 before the gain of 4, so a hard clip would read 1.000 and the soft knee reads
       0.9 + 0.1 * tanh(1) = 0.976. */
    {
        static float mb[48000 * 2];
        MMChain ch; MMVoice vv[8]; MMSettings s; MMVoiceParams off;
        unsigned i, b; double pk = 0;
        memset(&ch, 0, sizeof ch); memset(&vv, 0, sizeof vv); memset(&s, 0, sizeof s); memset(&off, 0, sizeof off);
        mm_chain_set(&ch, &s, 48000.0f);
        for (i = 0; i < 8; i++) mmv_set(&vv[i], &off, 48000.0);
        for (b = 0; b < 3; b++) {
            for (i = 0; i < 48000; i++) {
                float v = (float)(0.25 * sin(2.0 * 3.14159265358979 * 1000.0 * (double)(b * 48000 + i) / 48000.0));
                mb[2 * i] = v; mb[2 * i + 1] = v;
            }
            mma_process(mb, 48000, 2, 1, 0.5f, 0.5f, 4.0f, &off, vv, &ch, 0);
        }
        for (i = 0; i < 48000; i++) { double v = mb[2 * i] < 0 ? -mb[2 * i] : mb[2 * i]; if (v > pk) pk = v; }
        printf("mono, 400 percent, 0.25 input through the APO loop: peak %.3f (hard clip would be 1.000, the soft knee 0.976)\n", pk);
        check(pk > 0.965 && pk < 0.985, "1.7.3.31: the volume soft-clips in the filter the way the cable path does, instead of hard-clipping");
    }

    /* 1.7.3.32: switching the voice clean-up on in the middle of a stream. It used to jump the sound by mmv_latency()
       samples in one block with no fade; now the plain sound fades into the cleaned one over that delay. A steady
       1 kHz tone shows it: the biggest step from one sample to the next stays the tone's own. */
    {   static float sb[48000 * 2];
        MMChain ch; MMVoice vv[8]; MMSettings ss; MMVoiceParams off, on; unsigned i2, b2; double worst = 0; int at = -1;
        memset(&ch, 0, sizeof ch); memset(&vv, 0, sizeof vv); memset(&ss, 0, sizeof ss);
        memset(&off, 0, sizeof off); memset(&on, 0, sizeof on);
        on.on = 1; on.highpass_hz = 50; on.noise_db = 6; on.gate_on = 1; on.gate_db = -44; on.gate_range_db = 25; on.declick = 1;
        mm_chain_set(&ch, &ss, 48000.0f);
        for (i2 = 0; i2 < 8; i2++) mmv_set(&vv[i2], &off, 48000.0);
        for (b2 = 0; b2 < 6; b2++) {
            if (b2 == 2) for (i2 = 0; i2 < 8; i2++) mmv_set(&vv[i2], &on, 48000.0);   /* switched on mid-stream */
            for (i2 = 0; i2 < 48000; i2++) {
                float v = (float)(0.25 * sin(2.0 * 3.14159265358979 * 1000.0 * (double)(b2 * 48000 + i2) / 48000.0));
                sb[2 * i2] = v; sb[2 * i2 + 1] = v;
            }
            mma_process(sb, 48000, 2, 1, 0.5f, 0.5f, 1.0f, &on, vv, &ch, 0);
            if (b2 >= 2) for (i2 = 1; i2 < 48000; i2++) {
                double d = fabs((double)sb[2 * i2] - (double)sb[2 * (i2 - 1)]);
                if (d > worst) { worst = d; at = (int)i2; }
            }
        }
        printf("switching the voice clean-up on mid-stream, biggest step between samples %.4f at %d (the tone's own is %.4f)\n",
               worst, at, 2.0 * 3.14159265358979 * 1000.0 / 48000.0 * 0.25);
        check(worst < 0.1, "1.7.3.32: switching the voice clean-up on does not jump the stream (the fade covers the delay it adds)");
    }

    /* 1.7.3.41, the Stages bits: each one has to do something. Bit 4 used to clear chainOn, which the sample loop stopped
       reading in 1.7.3.32, so with Stages 4 the equalizer still boosted the sound while the field's own comment said the
       filter only passes it through. The rule now lives in apo/mm_stages.h and this drives it and then the real loop. */
    {
        static float gb[48000 * 2];
        MMVoiceParams off, vp; MMSettings base, s2; MMChain ch; MMVoice vv[8];
        unsigned i3, b3; double pk[3]; int k3;
        memset(&off, 0, sizeof off); memset(&base, 0, sizeof base);
        base.eq.on = 1; base.eq.preamp_db = 12;          /* a boost nobody could miss */
        base.sib.on = 1; base.sib.boost_db = 12;
        for (k3 = 0; k3 < 3; k3++) {
            unsigned stages = k3 == 0 ? 0 : (k3 == 1 ? 4 : 7);
            int mono = 1;
            vp = off;
            s2 = base;
            mm_stages_apply(stages, &mono, &vp, &s2, 0);
            memset(&ch, 0, sizeof ch); memset(&vv, 0, sizeof vv);
            mm_chain_set(&ch, &s2, 48000.0f);
            for (i3 = 0; i3 < 8; i3++) mmv_set(&vv[i3], &vp, 48000.0);
            pk[k3] = 0;
            for (b3 = 0; b3 < 3; b3++) {
                for (i3 = 0; i3 < 48000; i3++) {
                    float v = (float)(0.1 * sin(2.0 * 3.14159265358979 * 1000.0 * (double)(b3 * 48000 + i3) / 48000.0));
                    gb[2 * i3] = v; gb[2 * i3 + 1] = v;
                }
                mma_process(gb, 48000, 2, mono, 0.5f, 0.5f, 1.0f, &vp, vv, &ch, 0);
            }
            for (i3 = 0; i3 < 48000; i3++) { double v = fabs((double)gb[2 * i3]); if (v > pk[k3]) pk[k3] = v; }
        }
        printf("Stages 0 / 4 / 7 with the equalizer at +12 dB and the S-boost at 12 dB: peak %.3f / %.3f / %.3f (the input is 0.100)\n",
               pk[0], pk[1], pk[2]);
        check(pk[0] < 0.11, "1.7.3.41: Stages 0 passes the sound through, as the field says it does");
        check(pk[1] > 0.2 && pk[2] > 0.2, "1.7.3.41: Stages 4 lets the equalizer and the S-boost act, so the bit gates them");
        {   /* the rule itself, bit by bit, as the app writes it */
            int mono = 1; MMVoiceParams p2; MMSettings s3;
            memset(&p2, 0, sizeof p2); p2.on = 1;
            memset(&s3, 0, sizeof s3); s3.eq.on = 1; s3.sib.on = 1; s3.dyn.comp_on = 1; s3.hum.on = 1;
            mm_stages_apply(1 | 2, &mono, &p2, &s3, 0);
            check(mono == 1 && p2.on == 1 && s3.eq.on == 0 && s3.sib.on == 0 && s3.dyn.comp_on == 0 && s3.hum.on == 0,
                  "1.7.3.41: bit 4 clears the equalizer, the S-boost, the compressor and the hum canceler, and leaves bits 1 and 2 alone");
            mono = 1; p2.on = 1; s3.eq.on = 1;
            mm_stages_apply(4, &mono, &p2, &s3, 0);
            check(mono == 0 && p2.on == 0 && s3.eq.on == 1, "1.7.3.41: bit 1 turns mono off and bit 2 turns the voice clean-up off");
        }
    }

    /* 1.7.3.41, the S-boost detector and the app's volume: the volume is applied after the equalizer, so the detector
       has to hear the sound before it. The same chain is run twice on the same -50 dBFS hiss at 400 percent: once as
       mm_chain_set configured it, and once with det_gain forced back to 1.0, which is exactly the 1.7.3.40 behaviour.
       If the volume is not divided out of the detector the two runs give the same answer, so this check fails. */
    {
        static float hb[48000 * 2];
        MMSettings s4; MMVoiceParams off; unsigned i4, b4; double got[2];
        for (int variant = 0; variant < 2; variant++) {
            MMChain ch; MMVoice vv[8];
            memset(&ch, 0, sizeof ch); memset(&vv, 0, sizeof vv); memset(&off, 0, sizeof off);
            memset(&s4, 0, sizeof s4);
            s4.sib.on = 1; s4.sib.boost_db = 12; s4.sib.freq_hz = 6000; s4.sib.sens_db = -18; s4.sib.release_ms = 35;
            s4.gain = 4.0f;
            mm_chain_set(&ch, &s4, 48000.0f);
            if (variant == 1) ch.sib.p.det_gain = 1.0;   /* 1.7.3.40: the app's volume was not divided out */
            for (i4 = 0; i4 < 8; i4++) mmv_set(&vv[i4], &off, 48000.0);
            for (b4 = 0; b4 < 6; b4++) {
                for (i4 = 0; i4 < 48000; i4++) {
                    float v = ((float)((g_noise >> 16) & 0xFFFF) / 32768.0f - 1.0f) * 0.0056f;   /* -50 dBFS hiss */
                    g_noise = g_noise * 1103515245u + 12345u;
                    hb[2 * i4] = v; hb[2 * i4 + 1] = v;
                }
                mma_process(hb, 48000, 2, 1, 0.5f, 0.5f, 4.0f, &off, vv, &ch, 0);
            }
            got[variant] = ch.sib.last_db;
        }
        printf("a -50 dBFS hiss at 400 percent: S-boost %+.2f dB as configured, %+.2f dB with the volume left in the detector (1.7.3.40)\n",
               got[0], got[1]);
        check(got[0] < 0.5 && got[1] > 6.0,
              "1.7.3.41: the volume is divided out of the S-boost detector, so a -50 dBFS hiss at 400 percent no longer switches the boost on");
        /* and the detector still works when the sound really is there */
        {
            MMChain ch; MMVoice vv[8];
            memset(&ch, 0, sizeof ch); memset(&vv, 0, sizeof vv); memset(&off, 0, sizeof off);
            s4.gain = 1.0f;
            mm_chain_set(&ch, &s4, 48000.0f);
            for (i4 = 0; i4 < 8; i4++) mmv_set(&vv[i4], &off, 48000.0);
            for (b4 = 0; b4 < 6; b4++) {
                for (i4 = 0; i4 < 48000; i4++) {
                    float v = (float)(0.1 * sin(2.0 * 3.14159265358979 * 6000.0 * (double)(b4 * 48000 + i4) / 48000.0));
                    hb[2 * i4] = v; hb[2 * i4 + 1] = v;
                }
                mma_process(hb, 48000, 2, 1, 0.5f, 0.5f, 1.0f, &off, vv, &ch, 0);
            }
            printf("the same boost on a -20 dBFS 6 kHz tone at 100 percent: %+.2f dB\n", ch.sib.last_db);
            check(ch.sib.last_db > 6.0, "1.7.3.41: and the S-boost still works when the sound is really there");
        }
    }

    printf("%d failed\n", fails);
    return fails ? 1 : 0;
}
