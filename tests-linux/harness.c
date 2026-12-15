/* Drives MicTuneDynamics.c through its VST entry points on Linux (win32 shim). */
#include <windows.h>
#include <stdio.h>
struct regval* g_reg = NULL;
#include "../merged/plugin/MicTuneDynamics.c"

#define RATE 48000
#define FRAMES 4800
static float inbuf[2][FRAMES], outbuf[2][FRAMES];

static double band_db(int s0, int s1, double f0) {
    double w = 2 * 3.14159265358979 * f0 / RATE, coeff = 2 * cos(w), q1 = 0, q2 = 0;
    for (int i = s0; i < s1; i++) { double q0 = coeff * q1 - q2 + outbuf[0][i]; q2 = q1; q1 = q0; }
    return 10 * log10(q1 * q1 + q2 * q2 - coeff * q1 * q2 + 1e-30);
}

static AEffect* fx;
static Plugin* pl;
static void process(void) { float* ip[2] = { inbuf[0], inbuf[1] }; float* op[2] = { outbuf[0], outbuf[1] }; fx->processReplacing(fx, ip, op, FRAMES); }
static void settle_dsp(void) { for (int i = 0; i < 10; i++) process(); } /* reach steady state (envelopes, comp gain) */
static void settle(void) { usleep(1500 * 1000); } /* helper polls once a second */
static void show(const char* what) {
    MMSettings* s = &pl->live;
    printf("  [%s] applied: sib on=%d boost=%.1f freq=%d sens=%.1f | eq on=%d treble=%.1f | live sboost_db=%.2f\n",
        what, s->sib.on, s->sib.boost_db, s->sib.freq_hz, s->sib.sens_db, s->eq.on, s->eq.treble_db, pl->sboost_db);
}

#define SNDKEY L"SOFTWARE\\JCFriesStudio\\MicTune\\Sound"
#define LIVEKEY L"SOFTWARE\\JCFriesStudio\\MicTune\\Live"

int main(void)
{
    int fails = 0;
    reg_put(LIVEKEY, L"Heartbeat", REG_QWORD, 0);   /* the app setup creates these keys */
    reg_put(SNDKEY, L"EqOn", REG_DWORD, 0);
    reg_put(SNDKEY, L"CompOn", REG_DWORD, 0);

    fx = VSTPluginMain(NULL);
    if (!fx || fx->magic != 0x56737450) { printf("FAIL create\n"); return 1; }
    pl = (Plugin*)fx->object;
    char nm[64]; fx->dispatcher(fx, 45, 0, 0, nm, 0);
    long vv = (long)fx->dispatcher(fx, 49, 0, 0, 0, 0);
    printf("effect name: %s, vendorVersion: %ld\n", nm, vv);
    if (vv != 1201) { printf("FAIL vendorVersion\n"); fails++; }
    fx->dispatcher(fx, 10, 0, 0, 0, RATE);

    for (int c = 0; c < 2; c++)
        for (int i = 0; i < FRAMES; i++) {
            double t = (double)i / RATE;
            double v = 0.09*sin(2*3.14159265*180*t) + 0.05*sin(2*3.14159265*360*t);
            if ((t - (int)(t / 0.4) * 0.4) < 0.08) v += 0.02 * sin(2*3.14159265*6500*t);
            inbuf[c][i] = (float)v;
        }

    /* 1. No SBoost values: defaults must be ON (6 dB, 6000 Hz, -18 dB sens). */
    settle(); show("defaults");
    settle_dsp();
    if (!pl->live.sib.on || pl->live.sib.boost_db != 6 || pl->live.sib.freq_hz != 6000) { printf("FAIL default sib settings\n"); fails++; }
    else printf("defaults applied: on=1 boost=6.0 freq=6000 sens=-18 OK\n");
    double s_def = band_db(480, 3840, 6500);

    /* 2. SBoostOn=0: boost must be gone. */
    reg_put(SNDKEY, L"SBoostOn", REG_DWORD, 0);
    settle(); show("sboost off");
    settle_dsp();
    double s_off = band_db(480, 3840, 6500);
    printf("defaults vs SBoostOn=0: %+.2f dB\n", s_def - s_off);
    if (s_def - s_off < 2.5) { printf("FAIL defaults s-boost\n"); fails++; }

    /* 3. SBoost=12 dB at 6500 Hz. */
    reg_put(SNDKEY, L"SBoostOn", REG_DWORD, 1);
    reg_put(SNDKEY, L"SBoost", REG_DWORD, 100120);
    reg_put(SNDKEY, L"SBoostFreq", REG_DWORD, 6500);
    settle(); show("sboost 12 dB @6500");
    settle_dsp();
    double s_12 = band_db(480, 3840, 6500);
    printf("12 dB setting vs off: %+.2f dB\n", s_12 - s_off);
    if (s_12 - s_off < 8.0 || s_12 - s_off < s_def - s_off + 3.0) { printf("FAIL 12 dB boost\n"); fails++; }

    /* 4. EQ through the wrapper: EqOn=1, EqTreble=+6 -> a 10 kHz sine rises; SBoost off. */
    reg_put(SNDKEY, L"EqOn", REG_DWORD, 1);
    reg_put(SNDKEY, L"EqTreble", REG_DWORD, 100060);
    reg_put(SNDKEY, L"SBoostOn", REG_DWORD, 0);
    for (int c = 0; c < 2; c++) for (int i = 0; i < FRAMES; i++) inbuf[c][i] = (float)(0.05 * sin(2*3.14159265*10000.0*i/RATE));
    settle(); show("eq treble +6");
    settle_dsp();
    double hf_eq = band_db(480, FRAMES, 10000);
    reg_put(SNDKEY, L"EqTreble", REG_DWORD, 100000);
    settle(); show("eq treble 0");
    settle_dsp();
    double hf_flat = band_db(480, FRAMES, 10000);
    printf("EQ treble +6 at 10 kHz: %+.2f dB\n", hf_eq - hf_flat);
    if (hf_eq - hf_flat < 3.8) { printf("FAIL eq treble\n"); fails++; }
    for (int c = 0; c < 2; c++)   /* back to the voice signal */
        for (int i = 0; i < FRAMES; i++) {
            double t = (double)i / RATE;
            double v = 0.09*sin(2*3.14159265*180*t) + 0.05*sin(2*3.14159265*360*t);
            if ((t - (int)(t / 0.4) * 0.4) < 0.08) v += 0.02 * sin(2*3.14159265*6500*t);
            inbuf[c][i] = (float)v;
        }

    /* 5. Compressor through the wrapper: CompOn with low threshold -> voice band drops. */
    reg_put(SNDKEY, L"CompOn", REG_DWORD, 1);
    reg_put(SNDKEY, L"CompThreshold", REG_DWORD, 99760); /* -24 dB */
    reg_put(SNDKEY, L"CompRatio", REG_DWORD, 100040);    /* 4.0 */
    settle(); show("comp on");
    settle_dsp();
    double v_comp = band_db(480, FRAMES, 360);
    reg_put(SNDKEY, L"CompOn", REG_DWORD, 0);
    settle();
    settle_dsp();
    double v_off = band_db(480, FRAMES, 360);
    printf("compressor thr -24 ratio 4, voice band: %+.2f dB\n", v_comp - v_off);
    if (v_off - v_comp < 3.0) { printf("FAIL compressor\n"); fails++; }

    /* 6. Live key written by the plugin itself. */
    struct regval* live = reg_find(LIVEKEY, L"Version");
    printf("Live Version: %lld (expect 1201)\n", live ? (long long)live->data : -1LL);
    if (!live || live->data != 1201) { printf("FAIL live version\n"); fails++; }
    if (!reg_find(LIVEKEY, L"SBoostOn") || !reg_find(LIVEKEY, L"SBoostNow")) { printf("FAIL live sboost values missing\n"); fails++; }

    fx->dispatcher(fx, 1, 0, 0, 0, 0);
    printf(fails ? "FAILURES: %d\n" : "ALL WRAPPER TESTS PASS\n", fails);
    return fails;
}
