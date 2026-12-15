/* MicTune VST2 host core (1.7.0, EXPERIMENTAL). Our own minimal declarations of the VST 2.x plugin interface, written for MicTune from the
   public behaviour of the format. No Steinberg SDK file, header or logo is used or copied. The numbers below are the format's opcodes.
   No Windows calls in here: the host program loads the plugin file and gives this code the plugin's entry function, so the very same code is
   tested on Linux with a fake plugin (tests-linux/vst2_test.c) and runs in MicTuneVstHost.exe. */
#ifndef MM_VST2_H
#define MM_VST2_H
#include <stdint.h>
#include <string.h>
#include <stdio.h>
#include <stdlib.h>

#define MMV2_MAGIC 0x56737450  /* 'VstP' */
#if defined(__GNUC__)
#define MMV2_FN static __attribute__((unused))
#else
#define MMV2_FN static
#endif
#if defined(__GNUC__)
#define MMV2_ALIGN __attribute__((aligned(64)))
#else
#define MMV2_ALIGN
#endif
#define MMV2_MAXF  4096
#define MMV2_MAXCH 8

typedef struct MMAEffect MMAEffect;
typedef intptr_t (*MMV2Master)(MMAEffect*, int32_t op, int32_t index, intptr_t value, void* ptr, float opt);
typedef intptr_t (*MMV2Dispatch)(MMAEffect*, int32_t op, int32_t index, intptr_t value, void* ptr, float opt);
struct MMAEffect {
    int32_t magic;
    MMV2Dispatch dispatcher;
    void (*process)(MMAEffect*, float**, float**, int32_t);
    void (*setParameter)(MMAEffect*, int32_t, float);
    float (*getParameter)(MMAEffect*, int32_t);
    int32_t numPrograms, numParams, numInputs, numOutputs, flags;
    intptr_t resvd1, resvd2;    /* 1.7.0b: these two are pointer-sized in the format. In 1.7.0 they were 4 bytes, which moved every field after them on 64-bit Windows */
    int32_t initialDelay, realQualities, offQualities;
    float ioRatio;
    void* object; void* user;
    int32_t uniqueID, version;
    void (*processReplacing)(MMAEffect*, float**, float**, int32_t);
    void (*processDoubleReplacing)(MMAEffect*, double**, double**, int32_t);
    char future[56];
};
typedef MMAEffect* (*MMV2Entry)(MMV2Master);
/* what the host was doing last, for the crash log (1.7.0b): every call into the plugin sets this first */
static const char* volatile mmv2_step = "none";
#define MMV2_STEP(x) (mmv2_step = (x))
/* The 64-bit layout of the effect record, as real plugins are built. A wrong offset here is exactly what crashed the host in 1.7.0 (processReplacing was read from the wrong place). */
#include <stddef.h>
#if INTPTR_MAX == INT64_MAX
_Static_assert(offsetof(MMAEffect, dispatcher) == 8 && offsetof(MMAEffect, getParameter) == 32 && offsetof(MMAEffect, numParams) == 44 &&
    offsetof(MMAEffect, numInputs) == 48 && offsetof(MMAEffect, flags) == 56 && offsetof(MMAEffect, initialDelay) == 80 && offsetof(MMAEffect, ioRatio) == 92 &&
    offsetof(MMAEffect, object) == 96 && offsetof(MMAEffect, uniqueID) == 112 && offsetof(MMAEffect, processReplacing) == 120 && sizeof(MMAEffect) == 192,
    "MMAEffect must match the 64-bit VST2 layout");
#endif

/* plugin opcodes */
enum { MMV2_OPEN = 0, MMV2_CLOSE = 1, MMV2_SETPROGRAM = 2, MMV2_GETPROGRAM = 3, MMV2_GETPARAMLABEL = 6, MMV2_GETPARAMDISPLAY = 7, MMV2_GETPARAMNAME = 8,
       MMV2_SETRATE = 10, MMV2_SETBLOCK = 11, MMV2_MAINS = 12, MMV2_GETCHUNK = 23, MMV2_SETCHUNK = 24, MMV2_GETEFFECTNAME = 45,
       MMV2_GETVENDOR = 47, MMV2_GETPRODUCT = 48, MMV2_GETPARAMPROPS = 56, MMV2_STARTPROC = 71, MMV2_STOPPROC = 72 };
/* flags */
enum { MMV2_FLAG_EDITOR = 1, MMV2_FLAG_REPLACING = 16, MMV2_FLAG_CHUNKS = 32, MMV2_FLAG_SYNTH = 256 };

/* 1.7.3.41: VST2's VstParameterProperties, copied field for field from the SDK's aeffectx.h (VST 2.4,
   pluginterfaces/vst2.x/aeffectx.h, the struct effGetParameterProperties points at). The 92-byte layout 1.7.3.39 used is
   not this struct at all: the real one is 152 bytes and flags sits at 76. A plugin that filled the real struct wrote 60
   bytes past the host's stack local in MicTuneVstHost.exe, which reads as a host crash, and flags was read out of the
   label text so nothing was ever a switch. Every field and offset is asserted below; vst2_test.c has the test plugin
   write the struct at these offsets as raw bytes, and keeps a canary after the host's buffer. */
typedef struct {
    float stepFloat;                    /* 0   float step */
    float smallStepFloat;               /* 4   small float step */
    float largeStepFloat;               /* 8   large float step */
    char label[64];                     /* 12  parameter label */
    int32_t flags;                      /* 76  VstParameterFlags */
    int32_t minInteger;                 /* 80  integer minimum */
    int32_t maxInteger;                 /* 84  integer maximum */
    int32_t stepInteger;                /* 88  integer step */
    int32_t largeStepInteger;           /* 92  large integer step */
    char shortLabel[8];                 /* 96  short label, 6 + delimiter recommended */
    int16_t displayIndex;               /* 104 index where this parameter should be displayed */
    int16_t category;                   /* 106 0: no category, else group index + 1 */
    int16_t numParametersInCategory;    /* 108 number of parameters in the category */
    int16_t reserved;                   /* 110 zero */
    char categoryLabel[24];             /* 112 category label, e.g. "Osc 1" */
    char future[16];                    /* 136 reserved for future use */
} MMV2ParamProps;
enum { MMV2_PP_SWITCH = 1, MMV2_PP_INTEGER = 2, MMV2_PP_FLOATSTEP = 4, MMV2_PP_INTSTEP = 8, MMV2_PP_DISPLAYINDEX = 16, MMV2_PP_CATEGORY = 32, MMV2_PP_RAMP = 64 };
_Static_assert(sizeof(MMV2ParamProps) == 152, "MMV2ParamProps must be VST2's VstParameterProperties: 152 bytes");
_Static_assert(offsetof(MMV2ParamProps, stepFloat) == 0 && offsetof(MMV2ParamProps, smallStepFloat) == 4 &&
               offsetof(MMV2ParamProps, largeStepFloat) == 8 && offsetof(MMV2ParamProps, label) == 12 &&
               offsetof(MMV2ParamProps, flags) == 76 && offsetof(MMV2ParamProps, minInteger) == 80 &&
               offsetof(MMV2ParamProps, maxInteger) == 84 && offsetof(MMV2ParamProps, stepInteger) == 88 &&
               offsetof(MMV2ParamProps, largeStepInteger) == 92 && offsetof(MMV2ParamProps, shortLabel) == 96 &&
               offsetof(MMV2ParamProps, displayIndex) == 104 && offsetof(MMV2ParamProps, category) == 106 &&
               offsetof(MMV2ParamProps, numParametersInCategory) == 108 && offsetof(MMV2ParamProps, reserved) == 110 &&
               offsetof(MMV2ParamProps, categoryLabel) == 112 && offsetof(MMV2ParamProps, future) == 136,
               "MMV2ParamProps must match aeffectx.h's VstParameterProperties field for field");

/* what the host answers to the plugin */
typedef struct { float rate; int blockMax; } MMV2Env;
static MMV2Env mmv2_env = { 48000.0f, MMV2_MAXF };

/* which host calls the plugin made (bit n = opcode n, for n below 64): the host prints this so a plugin that wants something we do not give shows up in the log */
static unsigned long long mmv2_seen = 0;
/* the time record a plugin gets from audioMasterGetTime (op 7): sample rate, 120 bpm, 4/4, "playing". Position fields stay 0. */
typedef struct { double samplePos, sampleRate, nanoSeconds, ppqPos, tempo, barStartPos, cycleStartPos, cycleEndPos;
                 int32_t timeSigNum, timeSigDen, smpteOffset, smpteFrameRate, samplesToNextClock, flags; } MMV2Time;
static MMV2Time mmv2_time;

MMV2_FN intptr_t mmv2_master(MMAEffect* fx, int32_t op, int32_t index, intptr_t value, void* ptr, float opt) {
    (void)fx; (void)index; (void)value; (void)opt;
    if (op >= 0 && op < 64) mmv2_seen |= 1ULL << op;
    switch (op) {
    case 0:  return 0;                            /* automate: the plugin changed a parameter itself; MicTune reads parameters when asked */
    case 1:  return 2400;                         /* audioMasterVersion: we speak VST 2.4 */
    case 2:  return 0;                            /* current unique id (shell plugins): none */
    case 3:  return 0;                            /* idle */
    case 7:                                       /* get time: a real record, never a null pointer (some plugins use it without checking) */
        mmv2_time.sampleRate = mmv2_env.rate; mmv2_time.tempo = 120.0; mmv2_time.timeSigNum = 4; mmv2_time.timeSigDen = 4;
        mmv2_time.flags = 2 | 1024 | 8192;        /* playing, tempo valid, time signature valid */
        return (intptr_t)&mmv2_time;
    case 13: return 1;                            /* inputs/outputs changed: accepted, ignored */
    case 14: return 0;                            /* need idle */
    case 15: return 1;                            /* size window: accepted, no window is shown */
    case 16: return (intptr_t)(mmv2_env.rate + 0.5f);   /* get sample rate */
    case 17: return mmv2_env.blockMax;            /* get block size */
    case 18: case 19: return 0;                   /* input / output latency */
    case 22: return 1;                            /* the host replaces (does not add) the output */
    case 23: return 2;                            /* process level: realtime */
    case 24: return 0;                            /* automation state: off */
    case 30: case 49: return 0;                   /* speaker arrangement of the host: none given (the plugin keeps its own stereo) */
    case 32: if (ptr) strcpy((char*)ptr, "MicTune"); return 1;           /* vendor string */
    case 33: if (ptr) strcpy((char*)ptr, "MicTuneVstHost"); return 1;    /* product string */
    case 34: return 1701;                          /* vendor version */
    case 37: return 0;                             /* can-do: none of the optional host features is offered */
    case 38: return 1;                             /* language: English */
    case 42: return 0;                             /* update display */
    case 43: case 44: return 1;                    /* begin / end edit */
    default: return 0;                             /* anything else: not supported */
    }
}

typedef struct {
    MMAEffect* fx;
    int active;                 /* 1 after a good open */
    int nIn, nOut;
    float rate;
    /* 1.7.0.3: 64-byte aligned, as plugins that use SSE/AVX aligned loads expect */
    float inb[MMV2_MAXCH][MMV2_MAXF] MMV2_ALIGN, outb[MMV2_MAXCH][MMV2_MAXF] MMV2_ALIGN;
    int blockFrames;   /* 1.7.3.33: the block size the plugin was told */
} MMV2;

/* open the plugin. 0 = ok, otherwise: 1 no entry, 2 entry returned nothing, 3 not a VST plugin (bad magic), 4 synth/no processReplacing,
   5 needs more than 8 channels. The plugin is left closed on failure. */
/* 1.7.3.33: the block size the plugin is told. A look-ahead limiter sizes its own buffer from it, so telling a plugin
   4096 while the stream runs 480-frame blocks is what made LoudMax's delay long. 0 means "no idea", which falls back to
   MMV2_MAXF as before. */
MMV2_FN int mmv2_open_ex(MMV2* h, MMV2Entry entry, float rate, int blockFrames) {
    int bf = blockFrames > 0 ? blockFrames : MMV2_MAXF;
    if (bf > MMV2_MAXF) bf = MMV2_MAXF;
    if (bf < 1) bf = 1;
    memset(h->inb, 0, sizeof h->inb); h->active = 0; h->fx = 0; h->blockFrames = bf;
    if (!entry) return 1;
    mmv2_env.rate = rate; mmv2_env.blockMax = (float)bf; h->rate = rate;
    MMV2_STEP("plugin entry function (VSTPluginMain)");
    MMAEffect* fx = entry(mmv2_master);
    if (!fx) return 2;
    if (fx->magic != MMV2_MAGIC) return 3;
    if (!(fx->flags & MMV2_FLAG_REPLACING) || !fx->processReplacing || (fx->flags & MMV2_FLAG_SYNTH)) return 4;
    if (fx->numInputs > MMV2_MAXCH || fx->numOutputs > MMV2_MAXCH) return 5;
    MMV2_STEP("effOpen"); fx->dispatcher(fx, MMV2_OPEN, 0, 0, 0, 0);
    MMV2_STEP("set sample rate"); fx->dispatcher(fx, MMV2_SETRATE, 0, 0, 0, rate);
    MMV2_STEP("set block size"); fx->dispatcher(fx, MMV2_SETBLOCK, 0, bf, 0, 0);
    MMV2_STEP("mains on"); fx->dispatcher(fx, MMV2_MAINS, 0, 1, 0, 0);
    MMV2_STEP("start processing"); fx->dispatcher(fx, MMV2_STARTPROC, 0, 0, 0, 0);
    MMV2_STEP("open done");
    h->fx = fx; h->nIn = fx->numInputs; h->nOut = fx->numOutputs; h->active = 1;
    return 0;
}

MMV2_FN int mmv2_open(MMV2* h, MMV2Entry entry, float rate) { return mmv2_open_ex(h, entry, rate, 0); }

/* 1.7.3.33: tell a running plugin a new block size, for a stream whose blocks changed or a plugin loaded before the APO
   said how big its blocks are. Returns 1 when the size changed and the plugin was told. */
MMV2_FN int mmv2_setblock(MMV2* h, int blockFrames) {
    int bf = blockFrames > 0 ? blockFrames : MMV2_MAXF;
    if (bf > MMV2_MAXF) bf = MMV2_MAXF;
    if (bf < 1) bf = 1;
    if (!h->fx || bf == h->blockFrames) return 0;
    h->blockFrames = bf; mmv2_env.blockMax = (float)bf;
    MMV2_STEP("set block size (changed)"); h->fx->dispatcher(h->fx, MMV2_SETBLOCK, 0, bf, 0, 0);
    return 1;
}

MMV2_FN void mmv2_close(MMV2* h) {
    if (!h->fx) return;
    MMV2_STEP("stop processing"); h->fx->dispatcher(h->fx, MMV2_STOPPROC, 0, 0, 0, 0);
    h->fx->dispatcher(h->fx, MMV2_MAINS, 0, 0, 0, 0);
    MMV2_STEP("effClose"); h->fx->dispatcher(h->fx, MMV2_CLOSE, 0, 0, 0, 0);
    h->fx = 0; h->active = 0;
}

/* One block, interleaved in and out (may be the same buffer or not). Channels 0 and 1 go through the plugin (a mono block is fed to both inputs
   and the left output comes back); any further channels pass unchanged. Without a good plugin the sound is copied unchanged. */
MMV2_FN void mmv2_process(MMV2* h, const float* in, float* out, unsigned frames, unsigned ch) {
    if (!h->active || !h->fx || ch < 1 || ch > MMV2_MAXCH) { if (out != in) memcpy(out, in, sizeof(float) * (size_t)frames * ch); return; }
    unsigned done = 0;
    while (done < frames) {
        unsigned n = frames - done;
        if (h->blockFrames > 0 && n > (unsigned)h->blockFrames) n = (unsigned)h->blockFrames;   /* never more than the plugin was told */
        if (n > MMV2_MAXF) n = MMV2_MAXF;
        const float* src = in + (size_t)done * ch; float* dst = out + (size_t)done * ch;
        float* ip[MMV2_MAXCH]; float* op[MMV2_MAXCH];
        int nin = h->nIn, nout = h->nOut; if (nin < 1) nin = 1; if (nout < 1) nout = 1;
        for (int c = 0; c < MMV2_MAXCH; c++) { ip[c] = h->inb[c]; op[c] = h->outb[c]; }
        for (unsigned i = 0; i < n; i++) {
            float l = src[(size_t)i * ch], r = ch >= 2 ? src[(size_t)i * ch + 1] : l;
            h->inb[0][i] = l; if (nin >= 2) h->inb[1][i] = r;
        }
        for (int c = 0; c < nout; c++) memset(h->outb[c], 0, sizeof(float) * n);
        MMV2_STEP("processReplacing (sound block)"); h->fx->processReplacing(h->fx, ip, op, (int32_t)n); MMV2_STEP("after processReplacing");
        for (unsigned i = 0; i < n; i++) {
            float l = h->outb[0][i], r = nout >= 2 ? h->outb[1][i] : l;
            for (unsigned c = 2; c < ch; c++) dst[(size_t)i * ch + c] = src[(size_t)i * ch + c];
            dst[(size_t)i * ch] = l; if (ch >= 2) dst[(size_t)i * ch + 1] = r;
        }
        done += n;
    }
}

MMV2_FN int mmv2_text(MMV2* h, int op, int index, char* out, size_t cap) {
    char buf[300]; memset(buf, 0, sizeof buf);
    MMV2_STEP(op == MMV2_GETPARAMNAME ? "read parameter name" : op == MMV2_GETPARAMDISPLAY ? "read parameter value text" : op == MMV2_GETPARAMLABEL ? "read parameter unit" : "read plugin name/vendor text");
    if (h->fx) h->fx->dispatcher(h->fx, op, index, 0, buf, 0);
    buf[255] = 0; strncpy(out, buf, cap - 1); out[cap - 1] = 0;
    for (char* p = out; *p; p++) if (*p == '|' || *p == '\r' || *p == '\n' || (unsigned char)*p < 32) *p = ' ';
    return (int)strlen(out);
}
/* 1.7.3.37: one parameter's own properties. Returns 1 when the plugin filled them in, 0 when it does not describe its
   parameters (then everything reads as continuous, which is what it was before). */
MMV2_FN int mmv2_paramprops(MMV2* h, int i, MMV2ParamProps* out) {
    memset(out, 0, sizeof *out);
    if (!h->fx || !h->fx->dispatcher || i < 0 || i >= h->fx->numParams) return 0;
    MMV2_STEP("read parameter properties");
    intptr_t r = h->fx->dispatcher(h->fx, MMV2_GETPARAMPROPS, i, 0, out, 0);
    return r != 0 || out->flags != 0;
}
MMV2_FN float mmv2_getparam(MMV2* h, int i) { MMV2_STEP("read parameter"); return h->fx && h->fx->getParameter ? h->fx->getParameter(h->fx, i) : 0.0f; }
MMV2_FN void mmv2_setparam(MMV2* h, int i, float v) {
    if (!h->fx || !h->fx->setParameter || i < 0 || i >= h->fx->numParams) return;
    if (!(v == v)) return;
    if (v < 0) v = 0;
    if (v > 1) v = 1;
    MMV2_STEP("set parameter"); h->fx->setParameter(h->fx, i, v);
}
/* the plugin's whole saved state (what its own "preset" holds), or 0 when it has none. The memory belongs to the plugin. */
MMV2_FN int mmv2_getchunk(MMV2* h, void** data) {
    *data = 0; if (!h->fx || !(h->fx->flags & MMV2_FLAG_CHUNKS)) return 0;
    MMV2_STEP("get saved state (chunk)"); intptr_t n = h->fx->dispatcher(h->fx, MMV2_GETCHUNK, 0, 0, data, 0);
    if (n <= 0 || !*data) { *data = 0; return 0; }
    return (int)n;
}
MMV2_FN int mmv2_setchunk(MMV2* h, const void* data, int size) {
    if (!h->fx || !(h->fx->flags & MMV2_FLAG_CHUNKS) || size <= 0) return 0;
    MMV2_STEP("set saved state (chunk)"); h->fx->dispatcher(h->fx, MMV2_SETCHUNK, 0, size, (void*)data, 0); return 1;
}

/* ----- text helpers shared by host and tests ----- */
static const char mmv2_b64t[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
MMV2_FN size_t mmv2_b64_enc(const unsigned char* d, size_t n, char* o) {
    size_t k = 0;
    for (size_t i = 0; i < n; i += 3) {
        unsigned v = (unsigned)d[i] << 16 | (i + 1 < n ? (unsigned)d[i + 1] << 8 : 0) | (i + 2 < n ? d[i + 2] : 0);
        o[k++] = mmv2_b64t[v >> 18 & 63]; o[k++] = mmv2_b64t[v >> 12 & 63];
        o[k++] = i + 1 < n ? mmv2_b64t[v >> 6 & 63] : '='; o[k++] = i + 2 < n ? mmv2_b64t[v & 63] : '=';
    }
    o[k] = 0; return k;
}
/* returns the byte count, or -1 on bad text */
MMV2_FN long mmv2_b64_dec(const char* s, unsigned char* o, size_t cap) {
    long k = 0; unsigned acc = 0; int bits = 0;
    for (; *s; s++) {
        const char* p; if (*s == '=' || *s == '\r' || *s == '\n' || *s == ' ') continue;
        p = strchr(mmv2_b64t, *s); if (!p || !*s) return -1;
        acc = acc << 6 | (unsigned)(p - mmv2_b64t); bits += 6;
        if (bits >= 8) { bits -= 8; if ((size_t)k >= cap) return -1; o[k++] = (unsigned char)(acc >> bits & 255); }
    }
    return k;
}
/* "3=0.5;7=0.25" : apply each pair. Returns how many were applied. */
MMV2_FN int mmv2_apply_params(MMV2* h, const char* text) {
    int n = 0; const char* p = text;
    while (*p) {
        char* end; long i = strtol(p, &end, 10);
        if (end == p || *end != '=') break;
        p = end + 1; float v = (float)strtod(p, &end); if (end == p) break;
        mmv2_setparam(h, (int)i, v); n++; p = end; while (*p == ';' || *p == ' ') p++;
    }
    return n;
}
#endif
