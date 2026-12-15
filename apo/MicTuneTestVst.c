/* MicTuneTestVst.dll (1.7.0): MicTune's own tiny VST2 test plugin, to try the VST host without any third-party plugin.
   Two parameters: Level (0 to 1, 0.5 is unchanged sound, 1 is twice as loud) and Swap (above 0.5 swaps left and right).
   Written for MicTune with MicTune's own declarations (mm_vst2.h). GPL v2 or later, like the rest of MicTune. */
#include "mm_vst2.h"
#ifdef _WIN32
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif
typedef struct { float p[2]; float chunk[2]; } TS;
static TS g_ts;
static void ts_set(MMAEffect* fx, int32_t i, float v) { (void)fx; if (i >= 0 && i < 2) g_ts.p[i] = v; }
static float ts_get(MMAEffect* fx, int32_t i) { (void)fx; return i >= 0 && i < 2 ? g_ts.p[i] : 0.0f; }
static void ts_proc(MMAEffect* fx, float** in, float** out, int32_t n) {
    (void)fx; float g = g_ts.p[0] * 2.0f; int sw = g_ts.p[1] > 0.5f;
    for (int32_t i = 0; i < n; i++) { float l = in[0][i] * g, r = in[1][i] * g; out[0][i] = sw ? r : l; out[1][i] = sw ? l : r; }
}
static intptr_t ts_disp(MMAEffect* fx, int32_t op, int32_t idx, intptr_t val, void* ptr, float opt) {
    (void)fx; (void)opt;
    switch (op) {
    case MMV2_GETPARAMNAME: strcpy((char*)ptr, idx == 0 ? "Level" : "Swap"); return 0;
    case MMV2_GETPARAMDISPLAY: sprintf((char*)ptr, "%.2f", g_ts.p[idx & 1]); return 0;
    case MMV2_GETPARAMLABEL: strcpy((char*)ptr, idx == 0 ? "x" : ""); return 0;
    /* 1.7.3.39: the plugin describes its own two parameters the way a real one does, so the host's reading of
       VstParameterProperties can be tested against a plugin instead of a hand-built struct: Level is continuous,
       Swap is a switch.
       1.7.3.41: filled as raw bytes at aeffectx.h's own offsets, not through our struct, so a wrong layout in
       apo/mm_vst2.h fails the test instead of being shared by both sides and hiding. The real struct is 152 bytes, so
       this is also what the host's buffer has to be. */
    case MMV2_GETPARAMPROPS: {
        unsigned char b[152];
        if (!ptr) return 0;
        memset(b, 0, sizeof b);
        if (idx == 0) { memcpy(b + 12, "Level", 6); *(int32_t*)(b + 76) = MMV2_PP_FLOATSTEP; memcpy(b + 96, "Level", 6); }
        else if (idx == 1) { memcpy(b + 12, "Swap", 5); *(int32_t*)(b + 76) = MMV2_PP_SWITCH | MMV2_PP_INTEGER;
                             *(int32_t*)(b + 88) = 2; *(int32_t*)(b + 92) = 1; memcpy(b + 96, "Swap", 5); }
        else return 0;
        memcpy(ptr, b, sizeof b);
        return 1;
    }
    case MMV2_GETEFFECTNAME: case MMV2_GETPRODUCT: strcpy((char*)ptr, "MicTune test plugin"); return 1;
    case MMV2_GETVENDOR: strcpy((char*)ptr, "MicTune"); return 1;
    case MMV2_GETCHUNK: g_ts.chunk[0] = g_ts.p[0]; g_ts.chunk[1] = g_ts.p[1]; *(void**)ptr = g_ts.chunk; return (intptr_t)sizeof g_ts.chunk;
    case MMV2_SETCHUNK: if (val == (intptr_t)sizeof g_ts.chunk) { memcpy(g_ts.chunk, ptr, sizeof g_ts.chunk); g_ts.p[0] = g_ts.chunk[0]; g_ts.p[1] = g_ts.chunk[1]; } return 0;
    default: return 0;
    }
}
EXPORT MMAEffect* VSTPluginMain(MMV2Master master) {
    static MMAEffect fx; (void)master;
    memset(&fx, 0, sizeof fx);
    g_ts.p[0] = 0.5f; g_ts.p[1] = 0.0f;
    fx.magic = MMV2_MAGIC; fx.dispatcher = ts_disp; fx.setParameter = ts_set; fx.getParameter = ts_get; fx.processReplacing = ts_proc;
    fx.numPrograms = 1; fx.numParams = 2; fx.numInputs = 2; fx.numOutputs = 2; fx.flags = MMV2_FLAG_REPLACING | MMV2_FLAG_CHUNKS; fx.uniqueID = 0x4D545456; fx.version = 1;
    return &fx;
}
