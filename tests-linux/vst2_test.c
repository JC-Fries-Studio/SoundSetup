/* Host-side test of apo/mm_vst2.h with MicTune's test plugin, loaded the way the host loads a real plugin file. */
#include <stdio.h>
#include <stdlib.h>
#include <math.h>
#include <dlfcn.h>
#include "../apo/mm_vst2.h"
static int fails = 0;
static size_t mm2_sizeof_props(void) { return sizeof(MMV2ParamProps); }
/* 1.7.3.41: aeffectx.h's own offsets, written out here so the test states them independently of the struct. */
static size_t mm2_off_label(void) { return offsetof(MMV2ParamProps, label); }
static size_t mm2_off_flags(void) { return offsetof(MMV2ParamProps, flags); }
static size_t mm2_off_step(void) { return offsetof(MMV2ParamProps, stepInteger); }
static size_t mm2_off_largestep(void) { return offsetof(MMV2ParamProps, largeStepInteger); }
static size_t mm2_off_short(void) { return offsetof(MMV2ParamProps, shortLabel); }
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }
static MMAEffect* bad_entry(MMV2Master m) { (void)m; static MMAEffect fx; memset(&fx, 0, sizeof fx); fx.magic = 1234; return &fx; }
static MMAEffect* null_entry(MMV2Master m) { (void)m; return 0; }
/* 1.7.3.33: a look-ahead limiter that sizes its buffer from the block size it was told, which is what LoudMax does.
   It delays the sound by exactly that many samples and reports it as initialDelay. */
static int g_toldBlock;
static float g_ring[8192];
static int g_pos;
static intptr_t fake_dispatch(MMAEffect* fx, int32_t op, int32_t index, intptr_t value, void* ptr, float opt) {
    (void)index; (void)ptr; (void)opt;
    if (op == MMV2_SETBLOCK) {
        g_toldBlock = (int)value; if (g_toldBlock > 8192) g_toldBlock = 8192; if (g_toldBlock < 1) g_toldBlock = 1;
        memset(g_ring, 0, sizeof g_ring); g_pos = 0;
        fx->initialDelay = g_toldBlock;
    }
    return 0;
}
static void fake_process(MMAEffect* fx, float** in, float** out, int32_t n) {
    (void)fx;
    for (int32_t i = 0; i < n; i++) {
        float x = in[0][i], y = g_ring[g_pos];
        g_ring[g_pos] = x; g_pos = (g_pos + 1) % g_toldBlock;
        out[0][i] = y; out[1][i] = y;
    }
}
static MMAEffect* delay_entry(MMV2Master m) {
    (void)m; static MMAEffect fx; memset(&fx, 0, sizeof fx);
    fx.magic = MMV2_MAGIC; fx.flags = MMV2_FLAG_REPLACING; fx.numInputs = 2; fx.numOutputs = 2;
    fx.dispatcher = fake_dispatch; fx.processReplacing = fake_process; fx.initialDelay = 0;
    return &fx;
}
/* an impulse in, the sample it comes out at: the whole delay of the plugin as it was configured */
static int delay_of(MMV2* h) {
    float a[2 * 480], o[2 * 480]; int at = -1;
    for (int b = 0; b < 24; b++) {
        memset(a, 0, sizeof a); if (b == 1) a[0] = 1.0f;
        mmv2_process(h, a, o, 480, 2);
        for (int i = 0; i < 480; i++) if (fabsf(o[2 * i]) > 0.5f) { at = b * 480 + i; break; }
        if (at >= 0) break;
    }
    return at;
}

int main(int argc, char** argv) {
    static MMV2 h; char t[300];
    void* lib = dlopen(argc > 1 ? argv[1] : "./MicTuneTestVst.so", RTLD_NOW);
    Check(lib != 0, "plugin file loads");
    if (!lib) return 1;
    MMV2Entry entry = (MMV2Entry)dlsym(lib, "VSTPluginMain");
    Check(mmv2_open(&h, entry, 48000.0f) == 0 && h.active, "plugin opens");
    Check(mmv2_open(&h, bad_entry, 48000.0f) == 3 && !h.active, "a file that is not a VST plugin (bad magic) is refused");
    Check(mmv2_open(&h, null_entry, 48000.0f) == 2 && mmv2_open(&h, 0, 48000.0f) == 1, "no entry or an entry that returns nothing is refused");
    Check(mmv2_open(&h, entry, 44100.0f) == 0, "re-open after failures");
    mmv2_text(&h, MMV2_GETEFFECTNAME, 0, t, sizeof t); Check(strcmp(t, "MicTune test plugin") == 0, "effect name read");
    mmv2_text(&h, MMV2_GETPARAMNAME, 0, t, sizeof t); Check(strcmp(t, "Level") == 0, "parameter name read");
    Check(h.fx->numParams == 2 && fabsf(mmv2_getparam(&h, 0) - 0.5f) < 1e-6f, "2 parameters, Level starts at 0.5");
    float a[2 * 480], o[2 * 480];
    for (int i = 0; i < 480; i++) { a[2*i] = 0.2f; a[2*i+1] = -0.1f; }
    mmv2_process(&h, a, o, 480, 2);
    Check(fabsf(o[0] - 0.2f) < 1e-6f && fabsf(o[1] + 0.1f) < 1e-6f, "Level 0.5 leaves stereo unchanged");
    Check(mmv2_apply_params(&h, "0=0.25;1=1") == 2, "two parameters applied from text");
    mmv2_process(&h, a, o, 480, 2);
    Check(fabsf(o[0] - (-0.05f)) < 1e-6f && fabsf(o[1] - 0.1f) < 1e-6f, "Level 0.25 halves, Swap swaps left and right");
    mmv2_apply_params(&h, "1=0;0=0.5");
    float m[480], mo[480]; for (int i = 0; i < 480; i++) m[i] = 0.3f;
    mmv2_process(&h, m, mo, 480, 1); Check(fabsf(mo[10] - 0.3f) < 1e-6f, "mono block goes through (left output returns)");
    float s6[6 * 100], o6[6 * 100]; for (int i = 0; i < 600; i++) s6[i] = (float)(i % 6) * 0.1f;
    mmv2_process(&h, s6, o6, 100, 6); Check(fabsf(o6[4] - s6[4]) < 1e-6f && fabsf(o6[5] - s6[5]) < 1e-6f, "channels 3 to 6 pass unchanged");
    static float big[2 * 10000], bo[2 * 10000]; for (int i = 0; i < 20000; i++) big[i] = 0.1f;
    mmv2_apply_params(&h, "0=1"); mmv2_process(&h, big, bo, 10000, 2);
    Check(fabsf(bo[19999] - 0.2f) < 1e-6f && fabsf(bo[0] - 0.2f) < 1e-6f, "a block longer than 4096 frames is processed in pieces");
    mmv2_process(&h, big, big, 10000, 2); Check(fabsf(big[5] - 0.2f) < 1e-6f, "in place works");
    /* parameter input validation */
    mmv2_setparam(&h, 5, 0.9f); mmv2_setparam(&h, -1, 0.9f); mmv2_setparam(&h, 0, NAN); mmv2_setparam(&h, 0, 7.0f);
    Check(fabsf(mmv2_getparam(&h, 0) - 1.0f) < 1e-6f, "bad parameter index and NaN ignored, value limited to 1");
    /* chunk round trip and base64 */
    mmv2_apply_params(&h, "0=0.8;1=1");
    void* d; int n = mmv2_getchunk(&h, &d); Check(n == 8, "plugin state (chunk) read");
    char b64[100]; unsigned char back[16]; unsigned char copy[8]; memcpy(copy, d, 8);
    mmv2_b64_enc(copy, 8, b64); long bn = mmv2_b64_dec(b64, back, sizeof back);
    Check(bn == 8 && memcmp(back, copy, 8) == 0, "base64 round trip of the state");
    mmv2_apply_params(&h, "0=0.1;1=0"); mmv2_setchunk(&h, back, 8);
    Check(fabsf(mmv2_getparam(&h, 0) - 0.8f) < 1e-6f && fabsf(mmv2_getparam(&h, 1) - 1.0f) < 1e-6f, "saved state restored into the plugin");
    Check(mmv2_b64_dec("@@@@", back, sizeof back) == -1, "bad base64 refused");
    mmv2_close(&h); mmv2_process(&h, a, o, 480, 2);
    Check(o[0] == a[0] && o[1] == a[1], "closed plugin: sound copied unchanged");
    /* 1.7.3.33: the block size the plugin is told, and the delay that follows from it */
    { static MMV2 d;
      Check(mmv2_open_ex(&d, delay_entry, 48000.0f, 480) == 0 && g_toldBlock == 480,
            "the plugin is told the block size the stream really uses (480), not 4096");
      int at = delay_of(&d) - 480;   /* minus where the impulse went in: what the plugin itself added */
      printf("  a limiter that sizes its look-ahead from the block size: told 480 frames, it adds %d samples of delay (%.1f ms at 48 kHz)\n", at, at * 1000.0 / 48000.0);
      Check(at == 480, "and its delay is that block size, not eight times it");
      Check(mmv2_setblock(&d, 960) == 1 && g_toldBlock == 960 && mmv2_setblock(&d, 960) == 0,
            "a stream whose blocks change re-tells the plugin, and telling it the same size twice does nothing");
      mmv2_close(&d);
      Check(mmv2_open(&d, delay_entry, 48000.0f) == 0 && g_toldBlock == MMV2_MAXF,
            "without a block size from the APO it still falls back to the old 4096");
      int at2 = delay_of(&d) - 480;
      printf("  the same limiter with no block size from the APO: it adds %d samples of delay (%.1f ms at 48 kHz)\n", at2, at2 * 1000.0 / 48000.0);
      Check(at2 == MMV2_MAXF, "which is the 4096 it used to be told, 8.5 times the real block");
      mmv2_close(&d); }

    /* 1.7.3.39: the parameter description, read from the plugin itself. 1.7.3.37 had the struct layout wrong, so every
       real plugin's flags came back as its first float and nothing was ever a switch.
       1.7.3.41: 1.7.3.39's layout was still not VST2's struct (92 bytes with flags at 20, where aeffectx.h has 152 with
       flags at 76), so a plugin filling the real struct wrote 60 bytes past the host's local. The test plugin now writes
       raw bytes at the SDK's offsets, and a canary follows the host's buffer. */
    {
        struct { MMV2ParamProps pp; unsigned char guard[24]; } buf;
        static MMV2 hp;
        Check(mmv2_open(&hp, entry, 48000.0f) == 0, "1.7.3.39: the plugin opens for the parameter description");
        memset(&buf, 0xA5, sizeof buf);
        int r0 = mmv2_paramprops(&hp, 0, &buf.pp);
        Check(r0 && (buf.pp.flags & MMV2_PP_FLOATSTEP) && !(buf.pp.flags & MMV2_PP_SWITCH) &&
              strncmp(buf.pp.label, "Level", 5) == 0 && strncmp(buf.pp.shortLabel, "Level", 5) == 0,
              "1.7.3.39: a continuous parameter is described by the plugin itself, flags read from VST2's own offset");
        int r1 = mmv2_paramprops(&hp, 1, &buf.pp);
        Check(r1 && (buf.pp.flags & MMV2_PP_SWITCH) && buf.pp.stepInteger == 2 && buf.pp.largeStepInteger == 1 &&
              strncmp(buf.pp.shortLabel, "Swap", 4) == 0,
              "1.7.3.39: a switch is seen as a switch, with its step count, from the same plugin");
        int guard = 1;
        for (int i = 0; i < 24; i++) if (buf.guard[i] != 0xA5) guard = 0;
        Check(guard, "1.7.3.41: the plugin's 152-byte write stays inside the host's struct, so the stack local is not overrun");
        Check(mm2_sizeof_props() == 152, "1.7.3.41: the struct is aeffectx.h's VstParameterProperties, 152 bytes, not the 92 it was");
        Check(mm2_off_label() == 12 && mm2_off_flags() == 76 && mm2_off_step() == 88 && mm2_off_largestep() == 92 && mm2_off_short() == 96,
              "1.7.3.41: every field is where aeffectx.h puts it (label 12, flags 76, step 88, large step 92, short label 96)");
        mmv2_close(&hp);
    }
    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
