/*
 * MicTuneDynamics.dll: a tiny VST 2 effect by JC Fries Studio, written for MicTune.
 * Equalizer APO loads it on the microphone (capture stage) right after the mono step.
 * Since 1.1.1 it does the equalizer too, then the compressor and the safety limiter.
 * 1.2.0+sboost adds the s-boost between the equalizer and the compressor: it lifts the "s" band
 * only while an "s" is heard. Its settings are five more values in the same Sound key
 * (SBoostOn, SBoost, SBoostFreq, SBoostSens, SBoostRelease), with working defaults when they are absent.
 *
 * It has no window and no parameters of its own. Its settings are in the registry key
 * HKLM\SOFTWARE\JCFriesStudio\MicTune\Sound, which MicTune changes without administrator rights.
 * Equalizer APO does not watch that key, so a change never makes Equalizer APO reload (a reload restarts
 * the sound and can click). A helper thread of this plugin waits for changes there and hands them to the
 * sound thread without locks; the sound thread never touches the registry. Equalizer changes fade over
 * 30 ms and compressor changes glide, so changing a setting while you talk is clean.
 * About once a second the helper thread writes what the plugin is really doing to ...\MicTune\Live,
 * so MicTune can show it in Status.
 *
 * Written from scratch against the plain VST 2 binary layout (no Steinberg SDK files are used).
 */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>
#include <string.h>
#include <stdlib.h>
#include "mm_chain.h"

typedef struct AEffect AEffect;
typedef intptr_t (*audioMasterCallback)(AEffect*, int32_t, int32_t, intptr_t, void*, float);

struct AEffect {
    int32_t magic;
    intptr_t (*dispatcher)(AEffect*, int32_t, int32_t, intptr_t, void*, float);
    void (*process)(AEffect*, float**, float**, int32_t);
    void (*setParameter)(AEffect*, int32_t, float);
    float (*getParameter)(AEffect*, int32_t);
    int32_t numPrograms;
    int32_t numParams;
    int32_t numInputs;
    int32_t numOutputs;
    int32_t flags;
    intptr_t resvd1;
    intptr_t resvd2;
    int32_t initialDelay;
    int32_t realQualities;
    int32_t offQualities;
    float ioRatio;
    void* object;
    void* user;
    int32_t uniqueID;
    int32_t version;
    void (*processReplacing)(AEffect*, float**, float**, int32_t);
    void (*processDoubleReplacing)(AEffect*, double**, double**, int32_t);
    char future[56];
};

#define MAGIC_VSTP 0x56737450 /* 'VstP' */
#define FLAG_CAN_REPLACING (1 << 4)

enum {
    effOpen = 0, effClose = 1, effGetParamLabel = 6, effGetParamDisplay = 7, effGetParamName = 8,
    effSetSampleRate = 10, effSetBlockSize = 11, effMainsChanged = 12,
    effGetPlugCategory = 35, effGetEffectName = 45, effGetVendorString = 47, effGetProductString = 48,
    effGetVendorVersion = 49, effCanDo = 51, effGetTailSize = 52, effGetVstVersion = 58,
};

#define CHANNELS 2
#define REG_PATH L"SOFTWARE\\JCFriesStudio\\MicTune"
#define REG_SOUND L"SOFTWARE\\JCFriesStudio\\MicTune\\Sound"
#define REG_LIVE L"SOFTWARE\\JCFriesStudio\\MicTune\\Live"
#define VALUE_OFFSET 100000
#define PLUGIN_VERSION 1201

typedef struct Plugin {
    AEffect fx;
    MMChain chain;
    float rate;
    /* Settings handed from the helper thread to the sound thread (sequence lock, no waiting). */
    MMSettings shared;
    volatile LONG seq;          /* odd while the helper writes */
    volatile LONG published;    /* bumps with every new set of settings */
    LONG applied;               /* last one the sound thread used */
    volatile LONG rate_changed;
    /* What the sound thread is doing, for Status. */
    volatile LONG frames_lo;    /* frames processed (wraps) */
    volatile LONG channels;
    volatile float reduction_db, limiter_db, peak, sboost_db;
    MMSettings live;            /* the settings in use (written only by the sound thread) */
    volatile LONG live_seq;
    /* Helper thread. */
    HANDLE thread, stop;
    int source;                 /* 2 = Sound key, 1 = main key (older setup), 0 = nothing found */
} Plugin;

static int read_dword(HKEY k, const wchar_t* name, DWORD* v)
{
    DWORD size = sizeof(DWORD), type = 0;
    return RegQueryValueExW(k, name, NULL, &type, (BYTE*)v, &size) == ERROR_SUCCESS && type == REG_DWORD;
}

/* Tenths stored with an offset, so negative values fit in a DWORD. Same as ApoSetup.EncodeTenths in MicTune. */
static double tenths(DWORD v) { return ((double)(int32_t)v - VALUE_OFFSET) / 10.0; }

static double clampd(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }

/* Helper thread only. Reads the Sound key, or the main key of an older setup. */
static int read_settings(MMSettings* s)
{
    HKEY k;
    DWORD v;
    int src = 0;
    memset(s, 0, sizeof *s);
    s->dyn.threshold_db = -24; s->dyn.ratio = 2; s->dyn.attack_ms = 10; s->dyn.release_ms = 200;
    /* The s-boost works out of the box: these defaults apply while the Sound key has no SBoost values yet. */
    s->sib.on = 1; s->sib.boost_db = 6; s->sib.freq_hz = 6000; s->sib.sens_db = -18; s->sib.release_ms = 35;
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, REG_SOUND, 0, KEY_QUERY_VALUE | KEY_WOW64_64KEY, &k) == ERROR_SUCCESS) {
        if (read_dword(k, L"EqOn", &v) || read_dword(k, L"CompOn", &v)) src = 2; else { RegCloseKey(k); k = NULL; }
    } else k = NULL;
    if (!k && RegOpenKeyExW(HKEY_LOCAL_MACHINE, REG_PATH, 0, KEY_QUERY_VALUE | KEY_WOW64_64KEY, &k) == ERROR_SUCCESS) src = 1;
    else if (!k) return 0;
    if (read_dword(k, L"EqOn", &v)) s->eq.on = v == 1;
    if (read_dword(k, L"EqLowCut", &v)) s->eq.low_cut_hz = (int)(v > 300 ? 300 : v);
    if (read_dword(k, L"EqBass", &v)) s->eq.bass_db = clampd(tenths(v), -12, 12);
    if (read_dword(k, L"EqLowMid", &v)) s->eq.low_mid_db = clampd(tenths(v), -12, 12);
    if (read_dword(k, L"EqPresence", &v)) s->eq.presence_db = clampd(tenths(v), -12, 12);
    if (read_dword(k, L"EqTreble", &v)) s->eq.treble_db = clampd(tenths(v), -12, 12);
    if (read_dword(k, L"EqPreamp", &v)) s->eq.preamp_db = clampd(tenths(v), -12, 12);
    if (read_dword(k, L"CompOn", &v)) s->dyn.comp_on = v == 1;
    if (read_dword(k, L"CompThreshold", &v)) s->dyn.threshold_db = (float)clampd(tenths(v), -60, 0);
    if (read_dword(k, L"CompRatio", &v)) s->dyn.ratio = (float)clampd(tenths(v), 1, 20);
    if (read_dword(k, L"CompAttack", &v)) s->dyn.attack_ms = (float)clampd(tenths(v), 0.1, 200);
    if (read_dword(k, L"CompRelease", &v)) s->dyn.release_ms = (float)clampd(tenths(v), 10, 2000);
    if (read_dword(k, L"CompMakeup", &v)) s->dyn.makeup_db = (float)clampd(tenths(v), 0, 24);
    if (read_dword(k, L"OutputGain", &v)) s->dyn.output_db = (float)clampd(tenths(v), -24, 24);
    if (read_dword(k, L"SBoostOn", &v)) s->sib.on = v == 1;
    if (read_dword(k, L"SBoost", &v)) s->sib.boost_db = clampd(tenths(v), 0, 12);
    if (read_dword(k, L"SBoostFreq", &v)) s->sib.freq_hz = (int)(v < 3000 ? 3000 : v > 10000 ? 10000 : v);
    if (read_dword(k, L"SBoostSens", &v)) s->sib.sens_db = clampd(tenths(v), -22, -2);
    if (read_dword(k, L"SBoostRelease", &v)) s->sib.release_ms = (int)(v < 5 ? 5 : v > 100 ? 100 : v);
    RegCloseKey(k);
    return src;
}

static void publish(Plugin* p, const MMSettings* s)
{
    InterlockedIncrement(&p->seq);          /* odd: writing */
    p->shared = *s;
    InterlockedIncrement(&p->seq);          /* even: done */
    InterlockedIncrement(&p->published);
}

/* Sound thread: takes new settings if there are any. Never waits; if the helper is writing right now, it tries next block. */
static void take_settings(Plugin* p)
{
    LONG pub = p->published, a, b;
    MMSettings s;
    int rc = InterlockedExchange(&p->rate_changed, 0);
    if (pub == p->applied && !rc) return;
    a = InterlockedCompareExchange(&p->seq, 0, 0);
    if (a & 1) { if (rc) InterlockedExchange(&p->rate_changed, 1); return; }
    s = p->shared;
    MemoryBarrier();
    b = p->seq;
    if (a != b) { if (rc) InterlockedExchange(&p->rate_changed, 1); return; }
    mm_chain_set(&p->chain, &s, p->rate);
    p->applied = pub;
    InterlockedIncrement(&p->live_seq);
    p->live = s;
    InterlockedIncrement(&p->live_seq);
}

static void write_live(Plugin* p)
{
    HKEY k;
    MMSettings s;
    LONG a, b;
    FILETIME ft;
    ULONGLONG now;
    DWORD v;
    int tries = 0;
    do { a = p->live_seq; s = p->live; MemoryBarrier(); b = p->live_seq; } while ((a != b || (a & 1)) && ++tries < 10);
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, REG_LIVE, 0, KEY_SET_VALUE | KEY_WOW64_64KEY, &k) != ERROR_SUCCESS) return;
    GetSystemTimeAsFileTime(&ft);
    now = ((ULONGLONG)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
    RegSetValueExW(k, L"Heartbeat", 0, REG_QWORD, (const BYTE*)&now, sizeof now);
#define PUT(name, val) do { v = (DWORD)(val); RegSetValueExW(k, name, 0, REG_DWORD, (const BYTE*)&v, sizeof v); } while (0)
#define T10(x) (VALUE_OFFSET + (int32_t)floor((x) * 10.0 + 0.5))
    PUT(L"Version", PLUGIN_VERSION);
    PUT(L"Source", p->source);
    PUT(L"Rate", (DWORD)(p->rate + 0.5f));
    PUT(L"Channels", p->channels);
    PUT(L"Frames", p->frames_lo);
    PUT(L"EqOn", s.eq.on);
    PUT(L"EqLowCut", s.eq.low_cut_hz);
    PUT(L"EqBass", T10(s.eq.bass_db));
    PUT(L"EqLowMid", T10(s.eq.low_mid_db));
    PUT(L"EqPresence", T10(s.eq.presence_db));
    PUT(L"EqTreble", T10(s.eq.treble_db));
    PUT(L"EqPreamp", T10(s.eq.preamp_db));
    PUT(L"CompOn", s.dyn.comp_on);
    PUT(L"CompThreshold", T10(s.dyn.threshold_db));
    PUT(L"CompRatio", T10(s.dyn.ratio));
    PUT(L"CompAttack", T10(s.dyn.attack_ms));
    PUT(L"CompRelease", T10(s.dyn.release_ms));
    PUT(L"CompMakeup", T10(s.dyn.makeup_db));
    PUT(L"SBoostOn", s.sib.on);
    PUT(L"SBoost", T10(s.sib.boost_db));
    PUT(L"SBoostNow", T10(p->sboost_db));
    PUT(L"ReductionTenths", T10(p->reduction_db));
    PUT(L"LimiterTenths", T10(p->limiter_db));
    PUT(L"PeakTenths", T10(p->peak > 1e-6f ? 20.0 * log10(p->peak) : -120.0));
#undef PUT
#undef T10
    RegCloseKey(k);
}

/* Helper thread: waits for changes in the Sound key (or checks every second), and writes Live once a second. */
static DWORD WINAPI helper(LPVOID arg)
{
    Plugin* p = (Plugin*)arg;
    HANDLE ev = CreateEventW(NULL, FALSE, FALSE, NULL);
    HKEY watch = NULL;
    MMSettings last, s;
    int have = 0;
    for (;;) {
        HANDLE hs[2];
        DWORD w;
        if (!watch && ev && RegOpenKeyExW(HKEY_LOCAL_MACHINE, REG_SOUND, 0, KEY_NOTIFY | KEY_WOW64_64KEY, &watch) != ERROR_SUCCESS) watch = NULL;
        if (watch && RegNotifyChangeKeyValue(watch, FALSE, REG_NOTIFY_CHANGE_LAST_SET, ev, TRUE) != ERROR_SUCCESS) { RegCloseKey(watch); watch = NULL; }
        p->source = read_settings(&s);
        if (!have || memcmp(&s, &last, sizeof s) != 0) { publish(p, &s); last = s; have = 1; }
        write_live(p);
        hs[0] = p->stop; hs[1] = ev;
        w = WaitForMultipleObjects(ev ? 2 : 1, hs, FALSE, 1000);
        if (w == WAIT_OBJECT_0) break;
        if (w == WAIT_OBJECT_0 + 1) Sleep(20); /* let MicTune finish writing a whole preset */
    }
    if (watch) RegCloseKey(watch);
    if (ev) CloseHandle(ev);
    return 0;
}

static void start_helper(Plugin* p)
{
    MMSettings s;
    if (p->thread) return;
    /* First settings right away, before any sound, so the very first block already has them. */
    p->source = read_settings(&s);
    publish(p, &s);
    p->stop = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (p->stop) p->thread = CreateThread(NULL, 0, helper, p, 0, NULL);
}

static void stop_helper(Plugin* p)
{
    if (p->thread) { SetEvent(p->stop); WaitForSingleObject(p->thread, 5000); CloseHandle(p->thread); p->thread = NULL; }
    if (p->stop) { CloseHandle(p->stop); p->stop = NULL; }
}

static void copy_str(void* dst, const char* s, size_t max)
{
    if (!dst) return;
    strncpy((char*)dst, s, max - 1);
    ((char*)dst)[max - 1] = 0;
}

static intptr_t dispatcher(AEffect* fx, int32_t op, int32_t index, intptr_t value, void* ptr, float opt)
{
    Plugin* p = (Plugin*)fx->object;
    (void)index;
    switch (op) {
    case effOpen: start_helper(p); return 0;
    case effClose: stop_helper(p); free(p); return 1;
    case effSetSampleRate: p->rate = opt > 1000.0f ? opt : 48000.0f; InterlockedExchange(&p->rate_changed, 1); return 0;
    case effSetBlockSize: return 0;
    case effMainsChanged: if (value) { start_helper(p); InterlockedExchange(&p->rate_changed, 1); } return 0;
    case effGetPlugCategory: return 1; /* effect */
    case effGetEffectName: copy_str(ptr, "MicTune Sound", 32); return 1;
    case effGetProductString: copy_str(ptr, "MicTune Sound", 64); return 1;
    case effGetVendorString: copy_str(ptr, "JC Fries Studio", 64); return 1;
    case effGetVendorVersion: return PLUGIN_VERSION;
    case effGetVstVersion: return 2400;
    case effGetTailSize: return 1;
    case effCanDo: return 0;
    default: return 0;
    }
}

static void run(Plugin* p, float** in, float** out, int32_t frames)
{
    take_settings(p);
    if (!p->chain.configured) {
        /* No settings yet (should not happen): pass the sound through untouched. */
        for (int c = 0; c < CHANNELS; c++) if (in[c] != out[c]) memcpy(out[c], in[c], sizeof(float) * (size_t)frames);
        return;
    }
    /* 1.7.2.2: one garbage sample (NaN or a huge spike) would poison the filter state for good. Clean it into
       the output buffers and process those in place, so the host's input buffers are never written. */
    for (int c = 0; c < CHANNELS; c++) {
        if (in[c] != out[c]) memcpy(out[c], in[c], sizeof(float) * (size_t)frames);
        for (int32_t i = 0; i < frames; i++) { float v = out[c][i]; if (v != v || v > 1000.0f || v < -1000.0f) out[c][i] = 0.0f; }
    }
    mm_chain_process(&p->chain, out, out, CHANNELS, frames);
    p->channels = CHANNELS;
    p->frames_lo += frames;
    p->reduction_db = p->chain.dyn.reduction_db;
    p->limiter_db = p->chain.dyn.limiter_db;
    p->sboost_db = (float)p->chain.sib.last_db;
    {
        float pk = 0.0f;
        for (int c = 0; c < CHANNELS; c++) for (int32_t i = 0; i < frames; i++) { float a = fabsf(out[c][i]); if (a > pk) pk = a; }
        p->peak = pk > p->peak ? pk : p->peak * 0.9f + pk * 0.1f;
    }
}

static void process_replacing(AEffect* fx, float** in, float** out, int32_t frames) { run((Plugin*)fx->object, in, out, frames); }

/* Old accumulating call: adds to the output. Hosts today use processReplacing. */
static void process_accumulating(AEffect* fx, float** in, float** out, int32_t frames)
{
    float tmp0[512], tmp1[512];
    int32_t done = 0;
    while (done < frames) {
        int32_t n = frames - done > 512 ? 512 : frames - done;
        float* i2[2] = { in[0] + done, in[1] + done };
        float* o2[2] = { tmp0, tmp1 };
        run((Plugin*)fx->object, i2, o2, n);
        for (int32_t j = 0; j < n; j++) { out[0][done + j] += tmp0[j]; out[1][done + j] += tmp1[j]; }
        done += n;
    }
}

static void set_parameter(AEffect* fx, int32_t i, float v) { (void)fx; (void)i; (void)v; }
static float get_parameter(AEffect* fx, int32_t i) { (void)fx; (void)i; return 0.0f; }

AEffect* VSTPluginMain(audioMasterCallback master)
{
    (void)master;
    Plugin* p = (Plugin*)calloc(1, sizeof(Plugin));
    if (!p) return NULL;
    p->fx.magic = MAGIC_VSTP;
    p->fx.dispatcher = dispatcher;
    p->fx.process = process_accumulating;
    p->fx.setParameter = set_parameter;
    p->fx.getParameter = get_parameter;
    p->fx.numPrograms = 0;
    p->fx.numParams = 0;
    p->fx.numInputs = CHANNELS;
    p->fx.numOutputs = CHANNELS;
    p->fx.flags = FLAG_CAN_REPLACING;
    p->fx.ioRatio = 1.0f;
    p->fx.object = p;
    p->fx.uniqueID = 0x4D544479; /* 'MTDy' */
    p->fx.version = PLUGIN_VERSION;
    p->fx.initialDelay = 0;
    p->fx.processReplacing = process_replacing;
    p->rate = 48000.0f;
    start_helper(p);
    return &p->fx;
}

/* Some older hosts look for "main": the .def file exports VSTPluginMain under that name too. */
