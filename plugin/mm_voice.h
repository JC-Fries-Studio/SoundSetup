/*
 * MicTune voice clean-up by JC Fries Studio, in C: high-pass, de-click, noise reduction and noise gate.
 * It mirrors src/VoiceClean.cs (VoiceParams, Biquad.HighPass, DeClicker, NoiseReducer, NoiseGate), same math in double
 * precision, so the app (Virtual cable) and the future Windows audio plugin sound the same.
 * No memory is allocated and nothing blocks: safe to call from the audio thread. One MMVoice per channel.
 * The equalizer, s-boost, compressor and the final limiter come after this, from mm_chain.h and mm_dynamics.h.
 */
#ifndef MM_VOICE_H
#define MM_VOICE_H
#include <math.h>
#include <string.h>

#define MMV_N 512
#define MMV_H 256
#define MMV_BINS (MMV_N / 2 + 1)
#define MMV_CLICK_LEN 24
#define MMV_CLICK_LOOKAHEAD 16
#define MMV_CLICK_MAX 12
#define MMV_GATE_MAX 4096
/* 1.7.3.32: how long the noise reducer passes the sound at unity from the start of a stream, in seconds. The noise
   estimate is seeded from the first frame, and the first frame of a stream is as likely to be speech as noise: seeded
   from a sentence, the reducer pulled the first 0.4 s of that sentence down to its floor before the estimate could
   fall to the real noise. For this long nothing is reduced while the estimate is learned, so the start of a sentence
   is never eaten. It is the same 0.4 s the defect lasted, and a stream that starts in real noise gets its reduction
   from then on, which is 0.4 s into a microphone that has just opened. */
#define MMV_NR_GRACE_S 0.4

typedef struct MMVoiceParams {
    int on;               /* 0: the sound is not touched */
    int highpass_hz;      /* 0 = off, up to 300 */
    double noise_db;      /* 0 = off, 0..20 */
    int gate_on;
    double gate_db;       /* -70..-25 */
    double gate_range_db; /* 3..40 */
    int declick;
} MMVoiceParams;

typedef struct MMVBq { double b0, b1, b2, a1, a2, z1, z2; } MMVBq;

typedef struct MMVoice {
    MMVoiceParams p;
    int rate, configured, last_hp;
    MMVBq hp[2];
    /* de-click */
    float click_buf[MMV_CLICK_LEN];
    long long click_n;
    double click_avg;
    long long click_skip;
    int repaired;
    /* noise reduction */
    double win[MMV_N], re[MMV_N], im[MMV_N];
    double in_ring[MMV_N], ola[2 * MMV_N];
    double smooth[MMV_BINS], noise[MMV_BINS], gain[MMV_BINS], target[MMV_BINS];
    long long nr_n;
    int nr_init;
    double floor_gain, over, rise;
    /* gate */
    float gate_line[MMV_GATE_MAX + 1];
    int gate_la, gate_pos, gate_open, gate_hold_left, gate_hold_samples;
    double gate_env, gate_gain, gate_open_lin, gate_close_lin, gate_range_lin, gate_c_env, gate_c_open, gate_c_close;
    /* 1.7.3.32: 0 = the plain sound, 1 = the cleaned sound. Switching the clean-up on or off used to jump the stream by
       up to mmv_latency() samples in one block, which is heard as a click and a gap; now the fade moves by mix_step
       (one over the latency plus 10 ms) so the change is spread over the delay it adds, as src/VoiceClean.cs does. */
    double mix, mix_step;
} MMVoice;

static void mmv_fft(double* re, double* im, int inverse)
{
    int n = MMV_N, i, j, bit, len, k;
    for (i = 1, j = 0; i < n; i++) {
        bit = n >> 1;
        for (; j & bit; bit >>= 1) j ^= bit;
        j ^= bit;
        if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
    }
    for (len = 2; len <= n; len <<= 1) {
        double ang = 2.0 * 3.14159265358979323846 / len * (inverse ? 1 : -1);
        double wr = cos(ang), wi = sin(ang);
        for (i = 0; i < n; i += len) {
            double cr = 1, ci = 0;
            for (k = 0; k < len / 2; k++) {
                int a = i + k, b = i + k + len / 2;
                double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr, ncr;
                re[b] = re[a] - tr; im[b] = im[a] - ti;
                re[a] += tr; im[a] += ti;
                ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
            }
        }
    }
    if (inverse) for (i = 0; i < n; i++) { re[i] /= n; im[i] /= n; }
}

static MMVBq mmv_highpass(double fc, double q, double rate)
{
    MMVBq o;
    double w0, cw, sw, alpha, a0;
    if (fc > rate * 0.45) fc = rate * 0.45;
    w0 = 2 * 3.14159265358979323846 * fc / rate; cw = cos(w0); sw = sin(w0); alpha = sw / (2 * q);
    a0 = 1 + alpha;
    o.b0 = (1 + cw) / 2 / a0; o.b1 = -(1 + cw) / a0; o.b2 = (1 + cw) / 2 / a0;
    o.a1 = -2 * cw / a0; o.a2 = (1 - alpha) / a0; o.z1 = o.z2 = 0;
    return o;
}

static double mmv_bq_run(MMVBq* f, double x)
{
    double y = f->b0 * x + f->z1;
    f->z1 = f->b1 * x - f->a1 * y + f->z2;
    f->z2 = f->b2 * x - f->a2 * y;
    return y;
}

static void mmv_clamp_params(MMVoiceParams* p)
{
    if (p->highpass_hz < 0) p->highpass_hz = 0;
    if (p->highpass_hz > 300) p->highpass_hz = 300;
    if (p->noise_db < 0) p->noise_db = 0;
    if (p->noise_db > 20) p->noise_db = 20;
    if (p->gate_db < -70) p->gate_db = -70;
    if (p->gate_db > -25) p->gate_db = -25;
    if (p->gate_range_db < 3) p->gate_range_db = 3;
    if (p->gate_range_db > 40) p->gate_range_db = 40;
}

static void mmv_reset_nr(MMVoice* v)
{
    int k;
    memset(v->in_ring, 0, sizeof v->in_ring); memset(v->ola, 0, sizeof v->ola);
    memset(v->smooth, 0, sizeof v->smooth); memset(v->noise, 0, sizeof v->noise);
    for (k = 0; k < MMV_BINS; k++) v->gain[k] = 1.0;
    v->nr_n = 0; v->nr_init = 0;
}

static void mmv_reset_click(MMVoice* v)
{
    memset(v->click_buf, 0, sizeof v->click_buf);
    v->click_n = 0; v->click_avg = 0.002; v->click_skip = -1; v->repaired = 0;
}

/* The delay of the clean-up in samples while it is on (the limiter and equalizer path add their own). */
static int mmv_latency(const MMVoice* v)
{
    /* 1.7.3.32: the de-click stage's lookahead only counts while de-click is on; with it off the stage passes the
       sample straight through, so the old sum was 16 samples too long. */
    return (MMV_N - 1) + (v->p.declick ? MMV_CLICK_LOOKAHEAD : 0) + v->gate_la;
}

static void mmv_set(MMVoice* v, const MMVoiceParams* params, double rate)
{
    MMVoiceParams p = *params;
    int i, fresh, la;
    mmv_clamp_params(&p);
    if (rate <= 1000) rate = 48000;
    fresh = !v->configured || (int)rate != v->rate;
    if (fresh) {
        memset(v, 0, sizeof *v);
        for (i = 0; i < MMV_N; i++) v->win[i] = sin(3.14159265358979323846 * i / MMV_N);
        mmv_reset_nr(v); mmv_reset_click(v);
        v->gate_gain = 1.0; v->last_hp = -1;
    }
    if (p.on && !v->p.on && !fresh) { mmv_reset_click(v); mmv_reset_nr(v); }
    if (p.highpass_hz != v->last_hp || fresh) {
        if (p.highpass_hz > 0) {
            for (i = 0; i < 2; i++) { MMVBq nb = mmv_highpass(p.highpass_hz, 0.7071, rate); nb.z1 = v->hp[i].z1; nb.z2 = v->hp[i].z2; v->hp[i] = nb; }
        }
        v->last_hp = p.highpass_hz;
    }
    v->floor_gain = pow(10.0, -p.noise_db / 20.0);
    v->rise = pow(10.0, 0.1 / (rate / MMV_H));
    v->over = 1.2 + (p.noise_db / 16.0 > 1.0 ? 1.0 : p.noise_db / 16.0) * 2.6;
    v->gate_open_lin = pow(10.0, p.gate_db / 20.0);
    v->gate_close_lin = pow(10.0, (p.gate_db - 4) / 20.0);
    v->gate_range_lin = pow(10.0, -fabs(p.gate_range_db) / 20.0);
    v->gate_c_env = exp(-1.0 / (0.020 * rate));
    v->gate_c_open = 1 - exp(-1.0 / (0.004 * rate));
    v->gate_c_close = 1 - exp(-1.0 / (0.120 * rate));
    v->gate_hold_samples = (int)(0.150 * rate);
    la = (int)(0.005 * rate); if (la < 1) la = 1; if (la > MMV_GATE_MAX) la = MMV_GATE_MAX;
    if (la != v->gate_la) { v->gate_la = la; memset(v->gate_line, 0, sizeof v->gate_line); v->gate_pos = 0; }
    v->p = p; v->rate = (int)rate; v->configured = 1;
    {   /* one fade step, over the delay the stage adds plus 10 ms, exactly as VoiceClean.cs sets mixStep */
        double n = (double)mmv_latency(v) + 0.010 * rate;
        v->mix_step = 1.0 / (n > 1.0 ? n : 1.0);
    }
}

static float mmv_click(MMVoice* v, float x)
{
    #define CB(i) (v->click_buf[(int)((((i) % MMV_CLICK_LEN) + MMV_CLICK_LEN) % MMV_CLICK_LEN)])
    long long k, o;
    v->click_buf[(int)(v->click_n % MMV_CLICK_LEN)] = x;
    v->click_n++;
    k = v->click_n - 1 - MMV_CLICK_MAX;
    if (k >= 2) {
        double d = fabs((double)CB(k) - CB(k - 1));
        v->click_avg += (v->click_n < 4800 ? 0.01 : 0.0005) * (d - v->click_avg);
        {
            double thr = 10 * v->click_avg; if (thr < 0.04) thr = 0.04;
            if (v->click_n >= 4800 && k > v->click_skip && d > thr) {
                double calm = fabs((double)CB(k - 1) - CB(k - 2));
                double jump = (double)CB(k) - CB(k - 1), aj = fabs(jump);
                if (calm < 0.5 * aj) {
                    int j;
                    for (j = 1; j <= MMV_CLICK_MAX - 2; j++) {
                        double a = CB(k - 1);
                        double back = fabs((double)CB(k + j) - a);
                        double back2 = fabs((double)CB(k + j + 1) - CB(k + j));
                        if (back < 0.35 * aj && back2 < 0.35 * aj && fabs((double)CB(k + j + 1) - a) < 0.5 * aj + 0.01) {
                            double b = CB(k + j);
                            int m;
                            for (m = 0; m < j; m++) v->click_buf[(int)((k + m) % MMV_CLICK_LEN)] = (float)(a + (b - a) * (m + 1) / (j + 1));
                            v->repaired++;
                            v->click_skip = k + j + 2;
                            break;
                        }
                    }
                }
            }
        }
    }
    o = v->click_n - 1 - MMV_CLICK_LOOKAHEAD;
    return o >= 0 ? CB(o) : 0.0f;
    #undef CB
}

static void mmv_nr_frame(MMVoice* v)
{
    int i, k;
    int active = v->floor_gain < 0.9999;
    int first = !v->nr_init;   /* 1.7.3.32: the very first frame, when the estimate is only a guess */
    for (i = 0; i < MMV_N; i++) {
        long long idx = v->nr_n - MMV_N + i;
        v->re[i] = v->in_ring[idx % MMV_N] * v->win[i]; v->im[i] = 0;
    }
    mmv_fft(v->re, v->im, 0);
    if (active) {
        for (k = 0; k < MMV_BINS; k++) {
            double p = v->re[k] * v->re[k] + v->im[k] * v->im[k], pg, g;
            if (!v->nr_init) { v->smooth[k] = p; v->noise[k] = p; }
            else {
                v->smooth[k] += 0.2 * (p - v->smooth[k]);
                if (v->smooth[k] < v->noise[k]) v->noise[k] = v->smooth[k]; else v->noise[k] *= v->rise;
            }
            pg = 0.35 * p + 0.65 * v->smooth[k];
            g = 1.0 - v->over * v->noise[k] / (pg + 1e-18);
            v->target[k] = g < v->floor_gain ? v->floor_gain : (g > 1.0 ? 1.0 : g);
        }
        v->nr_init = 1;
        /* 1.7.3.32: the startup grace. Until MMV_NR_GRACE_S of sound has gone by, the estimate is still only a guess
           made from the first frames, so the sound passes at unity: a stream that starts mid-sentence is not pulled
           down while the guess is wrong. */
        if (first || v->nr_n < (long long)(MMV_NR_GRACE_S * (double)v->rate)) {
            for (k = 0; k < MMV_BINS; k++) v->gain[k] = 1.0;
        } else for (k = 0; k < MMV_BINS; k++) {
            int km = k > 0 ? k - 1 : 0, kp = k < MMV_BINS - 1 ? k + 1 : MMV_BINS - 1;
            double t = (v->target[km] + 2 * v->target[k] + v->target[kp]) * 0.25;
            v->gain[k] = t >= v->gain[k] ? t : v->gain[k] + 0.4 * (t - v->gain[k]);
        }
    } else for (k = 0; k < MMV_BINS; k++) v->gain[k] = 1.0;
    for (k = 0; k < MMV_BINS; k++) {
        v->re[k] *= v->gain[k]; v->im[k] *= v->gain[k];
        if (k > 0 && k < MMV_N / 2) { v->re[MMV_N - k] = v->re[k]; v->im[MMV_N - k] = -v->im[k]; }
    }
    v->im[0] = 0; v->im[MMV_N / 2] = 0;
    mmv_fft(v->re, v->im, 1);
    for (i = 0; i < MMV_N; i++) {
        long long idx = v->nr_n - MMV_N + i;
        v->ola[(int)(idx % (2 * MMV_N))] += v->re[i] * v->win[i];
    }
}

static float mmv_nr(MMVoice* v, float x)
{
    long long e;
    double y = 0;
    v->in_ring[v->nr_n % MMV_N] = x;
    v->nr_n++;
    if (v->nr_n % MMV_H == 0 && v->nr_n >= MMV_N) mmv_nr_frame(v);
    e = v->nr_n - MMV_N;
    if (e >= 0) { int k = (int)(e % (2 * MMV_N)); y = v->ola[k]; v->ola[k] = 0; }
    return (float)y;
}

static float mmv_gate(MMVoice* v, float x)
{
    double a = fabs((double)x), want;
    int rd;
    v->gate_env = a > v->gate_env ? a : v->gate_env * v->gate_c_env;
    if (v->p.gate_on) {
        if (v->gate_env >= v->gate_open_lin) { v->gate_open = 1; v->gate_hold_left = v->gate_hold_samples; }
        else if (v->gate_open && v->gate_env < v->gate_close_lin) { if (v->gate_hold_left > 0) v->gate_hold_left--; else v->gate_open = 0; }
        else if (v->gate_open && v->gate_hold_left > 0 && v->gate_env < v->gate_open_lin) v->gate_hold_left--;
    } else v->gate_open = 1;
    want = v->gate_open ? 1.0 : v->gate_range_lin;
    v->gate_gain += (want > v->gate_gain ? v->gate_c_open : v->gate_c_close) * (want - v->gate_gain);
    v->gate_line[v->gate_pos] = x;
    rd = v->gate_pos - v->gate_la; if (rd < 0) rd += v->gate_la + 1;
    v->gate_pos++; if (v->gate_pos >= v->gate_la + 1) v->gate_pos = 0;
    return (float)(v->gate_line[rd] * v->gate_gain);
}

/* 1.7.3.32: 1 while the clean-up is on or still fading out, so the caller keeps running the path until it has faded. */
static int mmv_active(const MMVoice* v) { return v->p.on || v->mix > 0.0; }

/* One mono sample through high-pass, de-click, noise reduction and gate. Output is delayed by mmv_latency(). */
static float mmv_process(MMVoice* v, float x)
{
    double h = x;
    float c, r;
    if (v->p.highpass_hz > 0) { h = mmv_bq_run(&v->hp[0], h); h = mmv_bq_run(&v->hp[1], h); }
    c = v->p.declick ? mmv_click(v, (float)h) : (float)h;
    r = mmv_nr(v, c);
    return mmv_gate(v, r);
}

/* 1.7.3.32: the same path, crossfaded against the plain sound so turning the clean-up on or off never jumps the
   stream. While the fade runs, the plain (undelayed) sound is blended with the cleaned (delayed) one, the way
   MicChain.Process in src/VoiceClean.cs does it. */
static float mmv_process_mix(MMVoice* v, float x)
{
    float g = mmv_process(v, x);
    double target = v->p.on ? 1.0 : 0.0;
    double step = v->mix_step > 0.0 ? v->mix_step : 1.0;
    if (target > v->mix) { double d = target - v->mix; v->mix += d < step ? d : step; }
    else if (target < v->mix) { double d = v->mix - target; v->mix -= d < step ? d : step; }
    if (v->mix >= 1.0) return g;
    if (v->mix <= 0.0) return x;
    return (float)((1.0 - v->mix) * (double)x + v->mix * (double)g);
}

#endif
