/* The built-in neural noise suppressor (plugin/mm_neural.h over the vendored RNNoise), measured.
   1.7.3.49.

   What this test is for, in the order it runs:
     1. switched off, the stage does not touch a single sample;
     2. what it does to noise (it has to take a real amount of it away) and to speech (it has to leave it alone),
        measured on generated signals, and on speech with noise under it;
     3. the frame adapter, for every block size and every rate the filter can meet: the delay it reports to Windows
        is the delay it really adds, no sample is lost or repeated once the stream is running, and nothing becomes a
        NaN or an infinity;
     4. switching it on and off mid-stream does not jump the sound (the crossfade), which is the check that fails if
        the fade is removed;
     5. the reset helper gives exactly the output a brand-new model state gives, which is what lets the filter reset
        it on the sound thread without allocating.
   Every check is a measurement with a threshold, so each one fails if the code it covers is removed. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include <time.h>
#include "mm_neural.h"

static int g_fail = 0, g_pass = 0;

static void check(int ok, const char* what, double value, const char* unit)
{
    if (ok) { g_pass++; printf("PASS %s: %.2f %s\n", what, value, unit); }
    else { g_fail++; printf("FAIL %s: %.2f %s\n", what, value, unit); }
}

static unsigned long long g_rng = 88172645463325252ULL;
static double rnd(void)
{
    g_rng ^= g_rng << 13; g_rng ^= g_rng >> 7; g_rng ^= g_rng << 17;
    return (double)((g_rng >> 11) & ((1ULL << 53) - 1)) / (double)(1ULL << 53) * 2.0 - 1.0;
}

/* Steady room noise: three one-pole lowpasses summed, which is the shape of a fan or a room (pink-ish), not white. */
static double g_pa, g_pb, g_pc;
static double pink(void)
{
    double w = rnd();
    g_pa = 0.995 * g_pa + 0.05 * w;
    g_pb = 0.98 * g_pb + 0.12 * w;
    g_pc = 0.9 * g_pc + 0.4 * w;
    return g_pa * 3.0 + g_pb * 1.2 + g_pc * 0.4;
}

static double rms(const float* x, int from, int n)
{
    double e = 0.0; int i;
    for (i = from; i < from + n; i++) e += (double)x[i] * (double)x[i];
    return sqrt(e / (n > 0 ? n : 1));
}
static double db(double v) { return 20.0 * log10(v > 1e-12 ? v : 1e-12); }

/* A speech-like signal: a 120 Hz pulse train through three formants (700, 1220, 2600 Hz), in syllables of 0.35 s
   with 0.15 s between them, scaled to the RMS asked for. Not a recording, but it has the two things the model works
   on: a harmonic structure with formants, and pauses. */
static void speech(float* x, int n, int rate, double amp)
{
    static double z[3][2];
    int i, k;
    for (k = 0; k < 3; k++) z[k][0] = z[k][1] = 0.0;
    {
        double ph = 0.0;
        for (i = 0; i < n; i++) {
            double t = (double)i / (double)rate, g, y, p;
            double s = fmod(t, 0.5);
            g = s < 0.35 ? sin(3.14159265358979323846 * s / 0.35) : 0.0;
            ph += 120.0 / (double)rate; if (ph >= 1.0) ph -= 1.0;
            p = ph < 0.1 ? 1.0 - ph / 0.1 : 0.0;
            y = p;
            { double f[3] = {700.0, 1220.0, 2600.0};
              for (k = 0; k < 3; k++) {
                  double w = 2.0 * 3.14159265358979323846 * f[k] / (double)rate, r = 0.97;
                  double o = y + 2.0 * r * cos(w) * z[k][0] - r * r * z[k][1];
                  z[k][1] = z[k][0]; z[k][0] = o; y = o;
              }
            }
            x[i] = (float)(g * y);
        }
    }
    { double e = 0.0, r;
      for (i = 0; i < n; i++) e += (double)x[i] * (double)x[i];
      r = sqrt(e / (double)n);
      if (r > 0.0) for (i = 0; i < n; i++) x[i] = (float)((double)x[i] * amp / r);
    }
}

/* run a buffer through the stage in blocks */
static void run(MMNr* n, float* buf, int total, int block, int ch)
{
    int b;
    for (b = 0; b + block <= total; b += block) mmnr_block(n, buf + b, (unsigned)block, (unsigned)ch, (unsigned)ch, ch == 1);
}

static int nan_or_inf(const float* x, int n)
{
    int i;
    for (i = 0; i < n; i++) if (!(x[i] == x[i]) || x[i] > 1e6f || x[i] < -1e6f) return 1;
    return 0;
}

static void stage_init(MMNr* n, int on, int rate, int block)
{
    MMNrParams p;
    memset(n, 0, sizeof *n);
    memset(&p, 0, sizeof p);   /* 1.7.3.51: the split and the mix start at 0 here, so the numbers below are the model's own */
    p.on = on;
    mmnr_prepare(n, MMNR_MAX_CH);
    mmnr_set(n, &p, rate, (unsigned)block);
}

/* ---------- 1. switched off ---------- */
static void test_off(void)
{
    enum { N = 48000 };
    static MMNr n; static float in[N], out[N];
    int i;
    stage_init(&n, 0, 48000, 480);
    for (i = 0; i < N; i++) { in[i] = (float)(0.1 * sin(2.0 * 3.14159265358979323846 * 440.0 * i / 48000.0) + 0.02 * rnd()); out[i] = in[i]; }
    run(&n, out, N, 480, 1);
    { int same = memcmp(in, out, sizeof in) == 0;
      check(same, "switched off, the stage changes not one sample (1 = identical)", same ? 1.0 : 0.0, ""); }
}

/* ---------- 2. noise and speech ---------- */
static void test_quality(void)
{
    enum { N = 3 * 48000 };
    static MMNr n;
    static float in[N], out[N], sp[N], spout[N], mix[N], mixout[N];
    int i, block = 480, rate = 48000;
    double in_db, out_db, red;

    /* steady room noise (pink) at about -28 dBFS, the thing he wants gone */
    g_pa = g_pb = g_pc = 0.0;
    for (i = 0; i < N; i++) { in[i] = (float)(0.03 * pink()); out[i] = in[i]; }
    stage_init(&n, 1, rate, block);
    run(&n, out, N, block, 1);
    in_db = db(rms(in, rate, 2 * rate)); out_db = db(rms(out, rate, 2 * rate)); red = in_db - out_db;
    printf("measured: steady room noise at %.1f dBFS comes out at %.1f dBFS\n", in_db, out_db);
    check(red >= 20.0, "steady room noise taken away (dB, at least 20)", red, "dB");
    check(!nan_or_inf(out, N), "the noise case has no NaN or infinity", 0.0, "");

    /* speech at -20 dBFS */
    speech(sp, N, rate, 0.1);
    memcpy(spout, sp, sizeof sp);
    stage_init(&n, 1, rate, block);
    run(&n, spout, N, block, 1);
    { double ch = db(rms(spout, rate, 2 * rate)) - db(rms(sp, rate, 2 * rate));
      printf("measured: speech at %.1f dBFS comes out at %.1f dBFS\n", db(rms(sp, rate, 2 * rate)), db(rms(spout, rate, 2 * rate)));
      check(ch > -2.0 && ch < 2.0, "speech left alone (dB change, within 2)", ch, "dB"); }

    /* speech with noise under it: how much of the noise is left */
    { double left, innoise = db(0.0316 / sqrt(2.0));
      for (i = 0; i < N; i++) mix[i] = (float)((double)sp[i] + 0.0316 * rnd());
      memcpy(mixout, mix, sizeof mix);
      stage_init(&n, 1, rate, block);
      run(&n, mixout, N, block, 1);
      { double e = 0.0; int k = 0;
        for (i = rate; i < N; i++) { double r = (double)mixout[i] - (double)spout[i]; e += r * r; k++; }
        left = 10.0 * log10(e / k + 1e-30);
      }
      printf("measured: noise under speech at %.1f dBFS, %.1f dBFS of it left\n", innoise, left);
      check(innoise - left >= 6.0, "noise under speech taken away (dB, at least 6)", innoise - left, "dB");
    }
}

/* ---------- 3. the frame adapter, every block size and rate ---------- */
static void test_adapter(void)
{
    static const int rates[] = {8000, 16000, 22050, 32000, 44100, 48000, 96000, 192000};
    static const int blocks[] = {1, 2, 3, 16, 48, 64, 96, 160, 240, 441, 480, 481, 960, 1024};
    static MMNr n;
    static float in[96000], out[96000];
    int r, bl, bad = 0, tested = 0;
    double worst_err = 0.0;

    for (r = 0; r < (int)(sizeof rates / sizeof rates[0]); r++) {
        for (bl = 0; bl < (int)(sizeof blocks / sizeof blocks[0]); bl++) {
            int rate = rates[r], block = blocks[bl], total, i, expect, peak = -1;
            double best = 0.0;
            unsigned long long padded_at_one, padded_at_two;
            total = rate > 96000 ? 96000 : rate;
            total = (total / block) * block;
            stage_init(&n, 1, rate, block);
            n.mix[0] = 1.0f;   /* the fade is measured on its own below; here the stage is fully in */
            for (i = 0; i < total; i++) in[i] = (float)(0.002 * rnd());
            for (i = 0; i < 8; i++) in[total / 2 + i] = 0.5f;
            memcpy(out, in, (size_t)total * sizeof(float));
            run(&n, out, total, block, 1);
            expect = mmnr_latency(&n);
            for (i = total / 2 - 64; i < total / 2 + 64 + 4096 && i < total; i++)
                if (fabs(out[i]) > best) { best = fabs(out[i]); peak = i; }
            /* the padded count after one second must not grow any more: a mid-stream underrun would show there */
            { int half = (total / 2 / block) * block;
              MMNr m2; int b;
              stage_init(&m2, 1, rate, block); m2.mix[0] = 1.0f;
              for (i = 0; i < total; i++) out[i] = in[i];
              for (b = 0; b < half; b += block) mmnr_block(&m2, out + b, (unsigned)block, 1, 1, 1);
              padded_at_one = m2.padded;
              for (; b + block <= total; b += block) mmnr_block(&m2, out + b, (unsigned)block, 1, 1, 1);
              padded_at_two = m2.padded;
              mmnr_release(&m2);
            }
            tested++;
            { int err = (peak - total / 2) - expect;
              double ae = fabs((double)err);
              if (ae > worst_err) worst_err = ae;
              if (ae > 6.0 || padded_at_two != padded_at_one || nan_or_inf(out, total) || best <= 0.0) {
                  bad++;
                  printf("FAIL adapter: rate %d block %d: reported %d samples, measured %d, padded %llu then %llu, peak %.3f\n",
                         rate, block, expect, peak - total / 2, padded_at_one, padded_at_two, best);
              }
            }
        }
    }
    printf("adapter: %d rate and block size combinations, worst reported against measured %d samples\n", tested, (int)(worst_err + 0.5));
    check(bad == 0, "every rate and block size: the reported delay is the real one, nothing lost, nothing NaN (failures)", (double)bad, "");
    check(worst_err <= 6.0, "worst difference between reported and measured delay (samples, at most 6)", worst_err, "");
    /* the case the app is built for, stated on its own: 48 kHz, 10 ms blocks */
    { MMNr m3; stage_init(&m3, 1, 48000, 480); check(mmnr_latency(&m3) == 480, "48 kHz with 480-sample blocks: the delay is one model frame (samples, 480)", (double)mmnr_latency(&m3), "samples"); mmnr_release(&m3); }
}

/* ---------- 4. switching it on and off does not jump the sound ---------- */
static void test_switch(void)
{
    enum { N = 96000 };
    static MMNr n; static float buf[N];
    int i, block = 480, at_on = 48000, at_off = 72000;
    double worst = 0.0, slope;
    stage_init(&n, 0, 48000, block);
    for (i = 0; i < N; i++) buf[i] = (float)(0.5 * sin(2.0 * 3.14159265358979323846 * 1000.0 * i / 48000.0));
    slope = 2.0 * 0.5 * sin(3.14159265358979323846 * 1000.0 / 48000.0);
    for (i = 0; i + block <= N; i += block) {
        if (i == at_on) { MMNrParams p; p.on = 1; mmnr_set(&n, &p, 48000, 480); }
        if (i == at_off) { MMNrParams p; p.on = 0; mmnr_set(&n, &p, 48000, 480); }
        mmnr_block(&n, buf + i, (unsigned)block, 1, 1, 1);
    }
    for (i = 1; i < N; i++) { double d = fabs((double)buf[i] - (double)buf[i - 1]); if (d > worst) worst = d; }
    printf("measured: largest sample-to-sample step across two switches %.3f, a 1 kHz sine's own step %.3f\n", worst, slope);
    check(worst < 4.0 * slope, "switching on and off does not jump the sound (largest step / the sine's own step, under 4)", worst / slope, "x");
    check(!nan_or_inf(buf, N), "the switch case has no NaN or infinity", 0.0, "");
}

/* ---------- 5. the reset helper ---------- */
static void test_reset(void)
{
    enum { N = 20 * MMNR_FRAME };
    static float in[N], a[N], b[N];
    DenoiseState* fresh = rnnoise_create(0);
    DenoiseState* reused = rnnoise_create(0);
    int i, f;
    for (i = 0; i < N; i++) in[i] = (float)(3000.0 * rnd() + 8000.0 * sin(2.0 * 3.14159265358979323846 * 300.0 * i / 48000.0));
    /* put the reused state through something first, so it is not already in its fresh condition */
    for (f = 0; f < 10; f++) { float o[MMNR_FRAME]; rnnoise_process_frame(reused, o, in + f * MMNR_FRAME); }
    mm_rnnoise_reset(reused);
    for (f = 0; f < 20; f++) {
        rnnoise_process_frame(fresh, a + f * MMNR_FRAME, in + f * MMNR_FRAME);
        rnnoise_process_frame(reused, b + f * MMNR_FRAME, in + f * MMNR_FRAME);
    }
    check(memcmp(a, b, sizeof a) == 0, "a reset state gives exactly the output of a new one (1 = identical)", memcmp(a, b, sizeof a) == 0 ? 1.0 : 0.0, "");
    rnnoise_destroy(fresh); rnnoise_destroy(reused);
}

/* ---------- how long it takes, for the report ---------- */
static void report_cost(void)
{
    enum { N = 48000 };
    static MMNr n; static float buf[N];
    int i, rep;
    clock_t t0;
    double us;
    stage_init(&n, 1, 48000, 480); n.mix[0] = 1.0f;
    for (i = 0; i < N; i++) buf[i] = (float)(0.05 * rnd());
    t0 = clock();
    for (rep = 0; rep < 4; rep++) run(&n, buf, N, 480, 1);
    us = (double)(clock() - t0) * 1e6 / (double)CLOCKS_PER_SEC / (4.0 * (double)(N / 480));
    printf("measured: %.1f microseconds per 480-sample block (%.2f percent of one core at 100 blocks a second)\n", us, us / 100.0);
}

/* ---------- 1.7.3.52: a block smaller than the registered maximum ----------
   The engine registers a maximum and may then deliver shorter blocks (a 5 ms period against a 10 ms maximum). The
   aligned path assumed every block was a whole number of model frames, so the samples queued up: measured, block 240
   against a maximum of 480 gave 720 samples of real delay against 480 reported, and a notch at the split corner. The
   test drives that pair and the reported delay has to be the real one. */
static void test_mismatch(void)
{
    struct { int block, maxf; } cases[] = { { 240, 480 }, { 441, 480 }, { 160, 480 } };
    int k;
    for (k = 0; k < 3; k++) {
        enum { N = 48000 };
        static MMNr n; static float buf[N];
        int i, peak = 0; double best = 0.0, expect;
        MMNrParams p; int b;
        memset(&n, 0, sizeof n); memset(&p, 0, sizeof p); p.on = 1;
        mmnr_prepare(&n, 1);
        mmnr_set(&n, &p, 48000, (unsigned)cases[k].maxf);
        for (i = 0; i < N; i++) buf[i] = (float)(0.002 * rnd());
        for (i = 0; i < 8; i++) buf[N / 2 + i] = 0.5f;
        for (b = 0; b + cases[k].block <= N; b += cases[k].block) mmnr_block(&n, buf + b, (unsigned)cases[k].block, 1, 1, 1);
        expect = mmnr_latency(&n);
        for (i = N / 2 - 64; i < N / 2 + 64 + 4096 && i < N; i++) if (fabs(buf[i]) > best) { best = fabs(buf[i]); peak = i; }
        { double err = fabs((double)((peak - N / 2) - (int)expect));
          printf("  block %d against a maximum of %d: reported %.0f samples, measured %d\n", cases[k].block, cases[k].maxf, expect, peak - N / 2);
          check(err <= 6.0 && best > 0.0, "a block shorter than the registered maximum still reports the delay it really adds", err, "samples"); }
        mmnr_release(&n);
    }
}


int main(void)
{
    printf("MicTune built-in neural suppressor (RNNoise v0.1.1), measured\n");
    printf("model frame %d samples, state %d bytes\n", rnnoise_get_frame_size(), rnnoise_get_size());
    test_off();
    test_quality();
    test_adapter();
    test_mismatch();
    test_switch();
    test_reset();
    report_cost();
    printf("%d passed, %d failed\n", g_pass, g_fail);
    printf(g_fail ? "NEURAL TEST FAILED\n" : "NEURAL TEST PASSED\n");
    return g_fail ? 1 : 0;
}
