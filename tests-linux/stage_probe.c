/* Probe: what each stage that cannot be switched off does to a clean voice at his levels, looking for the kind of
   damage a listener would call clipping or grit rather than just peak level.

   His settings from the diagnose: gate on at -44 dB with a 25 dB range, de-clicker on, noise reducer 6 dB, hum
   canceler on at 60 Hz, limiter on, equalizer and compressor off (and also measured with the compressor Gentle).
   His chain peaks at 0.208, so nothing here is anywhere near full scale: a fault that shows up is a fault in a stage,
   not a level.

   Metrics, all relative to the input:
     peak        the largest sample
     flat        longest run of samples within 1% of the peak (a clipped top)
     jump        the largest sample-to-sample step, against the input's own largest step (a click)
     dev         the largest deviation of the output from a plain scaled copy of the input, in dB: anything a linear
                 stage does shows as nothing here, anything nonlinear shows as its distortion
*/
#include <stdio.h>
#include <math.h>
#include <string.h>
#include "../plugin/mm_chain.h"
#include "../plugin/mm_voice.h"

#define RATE 44100
#define N (RATE * 2)
static float in[N], out[N];

static void voice(float* buf, int n, double amp)
{
    unsigned sd = 12345u;
    double lp = 0.0, ph = 0.0;
    for (int i = 0; i < n; i++) {
        double t = (double)i / RATE;
        /* a voice: gliding fundamental with harmonics, amplitude in syllables, one plosive at 0.60 s and one "s" at 1.20 s */
        double f0 = 120.0 + 25.0 * sin(6.283185307179586 * 0.7 * t);
        ph += 6.283185307179586 * f0 / RATE;
        double v = 0.0;
        for (int k = 1; k <= 12; k++) v += (1.0 / k) * sin(k * ph);
        v *= 0.22;
        double env = 0.55 + 0.45 * sin(6.283185307179586 * 3.0 * t);
        v *= env;
        sd = sd * 1103515245u + 12345u;
        double nn = ((sd >> 8) & 0xFFFF) / 32768.0 - 1.0;
        lp += 0.06 * (nn - lp);
        double fric = 0.0;
        if (t > 0.58 && t < 0.62) fric = 0.55 * (nn - lp);          /* the "p" */
        if (t > 1.18 && t < 1.30) fric = 0.10 * (nn - lp);          /* the "s" */
        buf[i] = (float)(amp * (v + fric));
    }
}

static double peak(const float* x, int n) { double p = 0; for (int i = 0; i < n; i++) if (fabs(x[i]) > p) p = fabs(x[i]); return p; }
static int flatrun(const float* x, int n)
{
    double p = peak(x, n); int best = 0, run = 0;
    for (int i = 0; i < n; i++) { if (fabs(x[i]) > p * 0.99) { if (++run > best) best = run; } else run = 0; }
    return best;
}
static double jump(const float* x, int n)
{
    double m = 0; for (int i = 1; i < n; i++) { double d = fabs((double)x[i] - x[i - 1]); if (d > m) m = d; } return m;
}

int main(void)
{
    static const char* names[] = {
        "all off (chain bypassed)",
        "gate only",
        "de-clicker only",
        "noise reducer 6 dB only",
        "hum canceler only",
        "limiter only",
        "his settings (gate, de-click, NR 6, hum, limiter)",
        "his settings + compressor Gentle",
        "his settings + compressor Strong"
    };
    int nst = 9;
    for (int s = 0; s < nst; s++) {
        MMSettings st; memset(&st, 0, sizeof st);
        MMVoiceParams vp; memset(&vp, 0, sizeof vp);
        MMVoice vst; memset(&vst, 0, sizeof vst);
        MMChain ch;
        int use_chain = 0;
        switch (s) {
        case 0: break;
        case 1: vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; break;
        case 2: vp.on = 1; vp.declick = 1; break;
        case 3: vp.on = 1; vp.noise_db = 6; break;
        case 4: st.hum.on = 1; st.hum.base_hz = 60; use_chain = 1; break;
        case 5: st.eq.on = 1; use_chain = 1; break;   /* the limiter runs whenever the equalizer is on; bands flat */
        case 6:
            vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; vp.declick = 1;
            vp.noise_db = 6; st.hum.on = 1; st.hum.base_hz = 60; st.eq.on = 1; use_chain = 1;
            break;
        case 7:
            vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; vp.declick = 1;
            vp.noise_db = 6; st.hum.on = 1; st.hum.base_hz = 60; st.eq.on = 1; use_chain = 1;
            st.dyn.comp_on = 1; st.dyn.threshold_db = -18; st.dyn.ratio = 2.0f; st.dyn.attack_ms = 10; st.dyn.release_ms = 150;
            break;
        case 8:
            vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; vp.declick = 1;
            vp.noise_db = 6; st.hum.on = 1; st.hum.base_hz = 60; st.eq.on = 1; use_chain = 1;
            st.dyn.comp_on = 1; st.dyn.threshold_db = -24; st.dyn.ratio = 6.0f; st.dyn.attack_ms = 5; st.dyn.release_ms = 120;
            break;
        }
        voice(in, N, 1.0);
        memcpy(out, in, sizeof(float) * N);
        if (use_chain) mm_chain_set(&ch, &st, (float)RATE);
        if (vp.on) mmv_set(&vst, &vp, (double)RATE);
        for (int i = 0; i < N; i++) {
            float x = out[i];
            if (vp.on) x = mmv_process(&vst, x);
            if (use_chain) { float b[1]; b[0] = x; mm_chain_process(&ch, (float*[]){ b }, (float*[]){ b }, 1, 1); x = b[0]; }
            out[i] = x;
        }
        /* a linear stage scales every sample by the same number: find that number and report what is left */
        double sp = 0, so = 0, g, dev = 0;
        for (int i = 0; i < N; i++) { sp += (double)in[i] * in[i]; so += (double)out[i] * out[i]; }
        g = sp > 1e-20 ? sqrt(so / sp) : 1.0;
        for (int i = 0; i < N; i++) { double d = fabs((double)out[i] - g * in[i]); if (d > dev) dev = d; }
        printf("%-48s gain %+5.1f dB  peak %.3f  flat %2d  jump x%.2f  dev %.1f dB\n",
               names[s], 20.0 * log10(g > 1e-9 ? g : 1e-9), peak(out, N), flatrun(out, N),
               jump(out, N) / (jump(in, N) > 1e-9 ? jump(in, N) : 1e-9),
               20.0 * log10((dev > 1e-9 ? dev : 1e-9) / (peak(out, N) > 1e-9 ? peak(out, N) : 1e-9)));
    }
    printf("input: peak %.3f, largest step %.4f, longest flat run %d\n", peak(in, N), jump(in, N), flatrun(in, N));

    /* the distortion test proper: a clean 400 Hz tone at his level, and how much energy appears at its harmonics.
       A transparent stage leaves only the numerical floor; anything that bends the waveform puts energy there. */
    printf("\n400 Hz tone at 0.30 peak (his level), harmonics 2 to 10 against the fundamental:\n");
    for (int s2 = 0; s2 < nst; s2++) {
        MMSettings st; memset(&st, 0, sizeof st);
        MMVoiceParams vp; memset(&vp, 0, sizeof vp);
        MMVoice vst2; memset(&vst2, 0, sizeof vst2);
        MMChain ch; int use_chain = 0;
        switch (s2) {
        case 1: vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; break;
        case 2: vp.on = 1; vp.declick = 1; break;
        case 3: vp.on = 1; vp.noise_db = 6; break;
        case 4: st.hum.on = 1; st.hum.base_hz = 60; use_chain = 1; break;
        case 5: st.eq.on = 1; use_chain = 1; break;
        case 6: vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; vp.declick = 1; vp.noise_db = 6;
                st.hum.on = 1; st.hum.base_hz = 60; st.eq.on = 1; use_chain = 1; break;
        case 7: vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; vp.declick = 1; vp.noise_db = 6;
                st.hum.on = 1; st.hum.base_hz = 60; st.eq.on = 1; use_chain = 1;
                st.dyn.comp_on = 1; st.dyn.threshold_db = -18; st.dyn.ratio = 2.0f; st.dyn.attack_ms = 10; st.dyn.release_ms = 150; break;
        case 8: vp.on = 1; vp.gate_on = 1; vp.gate_db = -44; vp.gate_range_db = 25; vp.declick = 1; vp.noise_db = 6;
                st.hum.on = 1; st.hum.base_hz = 60; st.eq.on = 1; use_chain = 1;
                st.dyn.comp_on = 1; st.dyn.threshold_db = -24; st.dyn.ratio = 6.0f; st.dyn.attack_ms = 5; st.dyn.release_ms = 120; break;
        }
        for (int i = 0; i < N; i++) in[i] = (float)(0.30 * sin(6.283185307179586 * 400.0 * (double)i / RATE));
        memcpy(out, in, sizeof(float) * N);
        if (use_chain) mm_chain_set(&ch, &st, (float)RATE);
        if (vp.on) mmv_set(&vst2, &vp, (double)RATE);
        for (int i = 0; i < N; i++) {
            float x = out[i];
            if (vp.on) x = mmv_process(&vst2, x);
            if (use_chain) { float b[1]; b[0] = x; mm_chain_process(&ch, (float*[]){ b }, (float*[]){ b }, 1, 1); x = b[0]; }
            out[i] = x;
        }
        {   /* measure the last half second, where everything has settled */
            int st3 = N - RATE / 2, w = RATE / 2;
            double f1 = 0.0, worst = -999.0; int wf = 0;
            { double re = 0, im = 0; for (int i = 0; i < w; i++) { double t = 6.283185307179586 * 400.0 * (double)(st3 + i) / RATE; re += out[st3 + i] * cos(t); im += out[st3 + i] * sin(t); } f1 = 2.0 * sqrt(re * re + im * im) / w; }
            for (int h = 2; h <= 10; h++) {
                double f = 400.0 * h, re = 0, im = 0;
                for (int i = 0; i < w; i++) { double t = 6.283185307179586 * f * (double)(st3 + i) / RATE; re += out[st3 + i] * cos(t); im += out[st3 + i] * sin(t); }
                double a = 2.0 * sqrt(re * re + im * im) / w;
                double d = 20.0 * log10((a > 1e-15 ? a : 1e-15) / (f1 > 1e-15 ? f1 : 1e-15));
                if (d > worst) { worst = d; wf = h; }
            }
            printf("%-48s worst harmonic %+6.1f dB at %d x 400 Hz\n", names[s2], worst, wf);
        }
    }
    return 0;
}
