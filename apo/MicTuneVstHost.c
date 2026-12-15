/* MicTuneVstHost.exe (1.7.0.3, EXPERIMENTAL). The plugin side of MicTune's VST hosting. It runs in its own process, so a plugin that crashes can never
   take the Windows audio service down. Started by MicTuneAPO.dll with three inherited handles (shared memory, request event, done event).
   It loads ONE VST2 plugin file the user imported (kept in C:\ProgramData\MicTune\plugins), and passes the sound through it. If anything is wrong the APO keeps the dry sound.
   Settings come from MicTune's registry key (OwnApo): VstPlugin, VstParams/VstParamSeq, VstChunk/VstChunkSeq, VstRefreshSeq. It writes
   C:\ProgramData\MicTune\vst-info.txt (state, parameters, saved state) for the MicTune app, and vst-host.log.
   --selftest: the built-in gain through the link. --probe FILE: loads a plugin file by hand and prints what it is (no sound). */
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <wchar.h>
#include <math.h>
#include "mm_vst_link.h"
#include "mm_vst2.h"
#include "mm_version.h"   /* 1.7.3.43: the build string, the same one the filter reports */

#define DATA_DIR  L"C:\\ProgramData\\MicTune"
#define PLUG_DIR  L"C:\\ProgramData\\MicTune\\plugins"
#define REG_KEY   L"SOFTWARE\\JCFriesStudio\\MicTune\\OwnApo"

static void Log(const char* msg) {
    CreateDirectoryW(DATA_DIR, 0);
    HANDLE f = CreateFileW(DATA_DIR L"\\vst-host.log", FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
    if (f == INVALID_HANDLE_VALUE) return;
    LARGE_INTEGER sz; if (GetFileSizeEx(f, &sz) && sz.QuadPart > 200000) { SetFilePointer(f, 0, 0, FILE_BEGIN); SetEndOfFile(f); }
    char line[400]; SYSTEMTIME t; GetLocalTime(&t);
    int n = _snprintf(line, sizeof line - 2, "%04d-%02d-%02d %02d:%02d:%02d pid=%lu %s\r\n", t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, GetCurrentProcessId(), msg);
    DWORD w; if (n > 0) WriteFile(f, line, (DWORD)n, &w, 0);
    CloseHandle(f);
}

/* ---------- 1.7.0.3: where was the host when it crashed? Every call into the plugin sets g_step first; an unhandled crash writes it to vst-host.log ---------- */
static void ConfirmCrash(void);
#define STEP(x) MMV2_STEP(x)
#define g_step mmv2_step
static LONG WINAPI CrashFilter(EXCEPTION_POINTERS* ep) {
    char m[420]; HMODULE mod = 0; char mn[200] = "no module (the address is not inside any loaded file)";
    DWORD64 a = (DWORD64)(UINT_PTR)ep->ExceptionRecord->ExceptionAddress;
    if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)(UINT_PTR)a, &mod) && mod) {
        wchar_t w[MAX_PATH]; if (GetModuleFileNameW(mod, w, MAX_PATH)) { const wchar_t* b = wcsrchr(w, L'\\'); WideCharToMultiByte(CP_UTF8, 0, b ? b + 1 : w, -1, mn, sizeof mn, 0, 0); }
        _snprintf(mn + strlen(mn), sizeof mn - strlen(mn) - 1, " +0x%llx", (unsigned long long)(a - (DWORD64)(UINT_PTR)mod));
    }
    _snprintf(m, sizeof m, "CRASH code 0x%08lx at address 0x%llx in %s; the host was in step: %s", ep->ExceptionRecord->ExceptionCode, (unsigned long long)a, mn, g_step);
    Log(m);
    if (ep->ExceptionRecord->ExceptionCode == EXCEPTION_ACCESS_VIOLATION && ep->ExceptionRecord->NumberParameters >= 2) {
        _snprintf(m, sizeof m, "CRASH detail: the code tried to %s memory at 0x%llx", ep->ExceptionRecord->ExceptionInformation[0] == 0 ? "read" : (ep->ExceptionRecord->ExceptionInformation[0] == 1 ? "write" : "run code at"), (unsigned long long)ep->ExceptionRecord->ExceptionInformation[1]);
        Log(m);
    }
    ConfirmCrash();   /* 1.7.2.0: only a real crash is counted (two in a row block the plugin) */
    return EXCEPTION_CONTINUE_SEARCH;   /* Windows still records the crash */
}

static int SelfTest(void) {
    static MMVLShared s; MMVLClient c; float g = 0.25f; int fails = 0;
    mmvl_init(&s); mmvl_client_reset(&c);
    float buf[2 * 480], ref[2 * 480];
    for (int i = 0; i < 480; i++) { buf[2*i] = ref[2*i] = (float)sin(i * 0.1) * 0.5f; buf[2*i+1] = ref[2*i+1] = 0.3f; }
    int q = mmvl_submit(&s, &c, buf, 480, 2);
    int h = mmvl_host_step(&s, mmvl_gain_plugin, &g);
    int ok = mmvl_collect(&s, &c, q, buf, 480, 2);
    int match = 1; for (int i = 0; i < 960; i++) if (fabsf(buf[i] - ref[i] * g) > 1e-6f) match = 0;
    printf("gain through the link: host answered=%d, collected=%d, samples times 0.25=%s\n", h, ok, match ? "yes" : "NO");
    if (!(h == 1 && ok == 1 && match)) fails++;
    for (int i = 0; i < 960; i++) buf[i] = ref[i];
    for (unsigned k = 0; k < MMVL_MAX_MISSES; k++) { int q2 = mmvl_submit(&s, &c, buf, 480, 2); s.doneSeq = q2 - 1; if (mmvl_collect(&s, &c, q2, buf, 480, 2)) fails++; }
    int dry = 1; for (int i = 0; i < 960; i++) if (buf[i] != ref[i]) dry = 0;
    printf("host silent for %u blocks: sound stayed dry=%s, link gave up=%s\n", MMVL_MAX_MISSES, dry ? "yes" : "NO", c.failed ? "yes" : "NO");
    if (!dry || !c.failed) fails++;
    printf(fails ? "FAIL\n" : "PASS\n");
    return fails ? 1 : 0;
}

/* ---------- registry (read only) ---------- */
static int RegStr(const wchar_t* name, wchar_t* out, DWORD capChars) {
    DWORD sz = capChars * sizeof(wchar_t); out[0] = 0;
    return RegGetValueW(HKEY_LOCAL_MACHINE, REG_KEY, name, RRF_RT_REG_SZ, 0, out, &sz) == ERROR_SUCCESS;
}
static DWORD RegDw(const wchar_t* name) {
    DWORD v = 0, sz = sizeof v; if (RegGetValueW(HKEY_LOCAL_MACHINE, REG_KEY, name, RRF_RT_REG_DWORD, 0, &v, &sz) != ERROR_SUCCESS) return 0; return v;
}

/* 1.7.3.35: the chain. Each slot is its own host process and its own registry values: VstPlugin2, VstParams2 and so on.
   Slot 1 falls back to the old unsuffixed names when its own are missing, so settings written by 1.7.3.34 and earlier
   (or by an older app after a rollback) keep working. */
static int g_slot = 1;
static const wchar_t* SlotName(wchar_t* buf, const wchar_t* base) { _snwprintf(buf, 40, L"%s%d", base, g_slot); return buf; }
static int RegStrSlot(const wchar_t* base, wchar_t* out, DWORD capChars) {
    wchar_t n[40];
    if (RegStr(SlotName(n, base), out, capChars)) return 1;
    return g_slot == 1 ? RegStr(base, out, capChars) : 0;
}
static DWORD RegDwSlot(const wchar_t* base) {
    wchar_t n[40];
    if (g_slot == 1) { DWORD v = RegDw(SlotName(n, base)); if (v) return v; return RegDw(base); }
    return RegDw(SlotName(n, base));
}
/* 1.7.3.35: this slot's own info file and crash marker. Slot 1 also writes the old unsuffixed vst-info.txt, so the
   app of 1.7.3.34 still reads something if it is put back. */
static const wchar_t* InfoFile(wchar_t* buf, DWORD cap) { _snwprintf(buf, cap, DATA_DIR L"\\vst-info-%d.txt", g_slot); return buf; }
static const wchar_t* CrashFile(wchar_t* buf, DWORD cap) {
    if (g_slot == 1) { wcscpy(buf, DATA_DIR L"\\vst-crash.txt"); return buf; }
    _snwprintf(buf, cap, DATA_DIR L"\\vst-crash-%d.txt", g_slot); return buf;
}
/* 1.7.3.43: is cleanExit inside the block this host mapped? Only then may it be written. */
static int g_cleanExitWritable = 0;

static void ToUtf8(const wchar_t* w, char* o, int cap) { if (!WideCharToMultiByte(CP_UTF8, 0, w, -1, o, cap, 0, 0)) o[0] = 0; }

/* ---------- crash guard: a plugin that brought the host down twice is not loaded again until MicTune clears it (import, or the Try again button).
   1.7.0.3: MicTune can start two hosts at once (two audio streams). The marker is "file|crashes|owner pid". A host only adds one when the owner
   is not alive any more, so two hosts that start together and die together count once. A named lock keeps the read-and-write whole. ---------- */
static HANDLE g_lock = 0;
static void Lock(void) { if (!g_lock) g_lock = CreateMutexW(0, FALSE, L"Global\\MicTuneVstHostMarker"); if (g_lock) WaitForSingleObject(g_lock, 3000); }
static void Unlock(void) { if (g_lock) ReleaseMutex(g_lock); }
static int ReadMarker(const wchar_t* file, int* count, DWORD* pid) {
    *count = 0; *pid = 0;
    wchar_t p[MAX_PATH]; CrashFile(p, MAX_PATH);
    /* 1.7.2.0: a marker written before the last restart of Windows is ignored. A host that was only killed by the shutdown is not a crash. */
    { WIN32_FILE_ATTRIBUTE_DATA d; if (GetFileAttributesExW(p, GetFileExInfoStandard, &d)) {
        ULARGE_INTEGER w; w.LowPart = d.ftLastWriteTime.dwLowDateTime; w.HighPart = d.ftLastWriteTime.dwHighDateTime;
        FILETIME nf; GetSystemTimeAsFileTime(&nf); ULARGE_INTEGER n; n.LowPart = nf.dwLowDateTime; n.HighPart = nf.dwHighDateTime;
        ULONGLONG up = (ULONGLONG)GetTickCount64() * 10000ULL;
        if (n.QuadPart > up + 100000000ULL && w.QuadPart + 100000000ULL < n.QuadPart - up) return 0;
    } }
    FILE* f = _wfopen(p, L"rb"); if (!f) return 0;
    char buf[400]; size_t n = fread(buf, 1, sizeof buf - 1, f); fclose(f); buf[n] = 0;
    char want[300]; ToUtf8(file, want, sizeof want);
    char* bar2 = strrchr(buf, '|'); if (!bar2) return 0; *bar2 = 0;
    char* bar1 = strrchr(buf, '|');
    if (bar1) { *bar1 = 0; if (strcmp(buf, want) != 0) return 0; *count = atoi(bar1 + 1); *pid = (DWORD)strtoul(bar2 + 1, 0, 10); return 1; }
    if (strcmp(buf, want) != 0) return 0;      /* an older marker without a pid: "file|count" */
    *count = atoi(bar2 + 1); return 1;
}
static int PidAlive(DWORD pid) {
    if (!pid || pid == GetCurrentProcessId()) return 0;
    HANDLE h = OpenProcess(SYNCHRONIZE, FALSE, pid); if (!h) return 0;
    int alive = WaitForSingleObject(h, 0) == WAIT_TIMEOUT; CloseHandle(h); return alive;
}
static void WriteMarker(const wchar_t* file, int n, DWORD pid) {
    wchar_t p[MAX_PATH]; CrashFile(p, MAX_PATH);
    if (n <= 0) { DeleteFileW(p); return; }
    FILE* f = _wfopen(p, L"wb"); if (!f) return;
    char want[300]; ToUtf8(file, want, sizeof want); fprintf(f, "%s|%d|%lu", want, n, (unsigned long)pid); fclose(f);
}
static int CrashCount(const wchar_t* file) { int c; DWORD pid; Lock(); ReadMarker(file, &c, &pid); Unlock(); return c; }
static void ClearMarker(const wchar_t* file) { Lock(); WriteMarker(file, 0, 0); (void)file; Unlock(); }
/* called as a load starts. Returns the count after this start. */
static int MarkLoadStart(const wchar_t* file) {
    int c; DWORD pid; Lock();
    ReadMarker(file, &c, &pid);
    if (c > 0 && PidAlive(pid)) { Unlock(); return c; }     /* another live host owns the marker: share it, add nothing */
    c++; WriteMarker(file, c, GetCurrentProcessId()); Unlock(); return c;
}
/* a clean end: remove the marker only when this host owns it (or its owner is gone) */
static void MarkCleanEnd(const wchar_t* file) {
    int c; DWORD pid; Lock();
    if (ReadMarker(file, &c, &pid) && (pid == GetCurrentProcessId() || !PidAlive(pid))) WriteMarker(file, 0, 0);
    Unlock();
}

static wchar_t g_file[260];          /* file name now loaded or tried */
static int g_prior = 0;
static void SettleMarker(void) {
    int c; DWORD pid; if (!g_file[0]) return; Lock();
    if (ReadMarker(g_file, &c, &pid) && (pid == GetCurrentProcessId() || !PidAlive(pid))) WriteMarker(g_file, g_prior, 0);
    Unlock();
}
static void ConfirmCrash(void) { if (!g_file[0]) return; Lock(); WriteMarker(g_file, g_prior + 1, 0); Unlock(); }
/* 1.7.2.0: the crash count before this load started. Works for any plugin file. After the plugin has opened and read its settings
   (or returned its first sound), a later kill (restart, stream restart) is not counted; a real crash is counted by CrashFilter. */
/* ---------- the plugin ---------- */
static MMV2 g_h;           /* big (about 260 KB): static */
static HMODULE g_lib = 0;
static char g_state[200] = "none";   /* none | loaded | failed: reason | blocked: reason */
static float g_rate = 48000.0f;
static volatile LONG g_loading = 0;
static DWORD g_seenReload = 0; static int g_started = 0;   /* the reload number at the first load is not a "Try again" */

static void FreePlugin(void) {
    if (g_h.fx) mmv2_close(&g_h);
    if (g_lib) { FreeLibrary(g_lib); g_lib = 0; }
}
static int SafeName(const wchar_t* f) {
    if (!f[0] || wcslen(f) > 200) return 0;
    for (const wchar_t* p = f; *p; p++) if (*p == L'\\' || *p == L'/' || *p == L':' || *p < 32) return 0;
    return wcsstr(f, L"..") == 0;
}
static void SetState(const char* s) { strncpy(g_state, s, sizeof g_state - 1); g_state[sizeof g_state - 1] = 0; }

static void WriteInfo(MMV2Entry unused) {
    (void)unused;
    size_t cap = 200000; char* o = (char*)malloc(cap); if (!o) return; size_t n = 0;
#define ADD(...) do { if (n < cap - 1000) n += (size_t)_snprintf(o + n, cap - n - 1, __VA_ARGS__); } while (0)
    char fn[600]; ToUtf8(g_file, fn, sizeof fn);
    SYSTEMTIME t; GetLocalTime(&t);
    ADD("state=%s\n", g_state); ADD("file=%s\n", fn);
    ADD("updated=%04d-%02d-%02d %02d:%02d:%02d\n", t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond);
    if (g_h.fx && g_h.active) {
        char b[300];
        mmv2_text(&g_h, MMV2_GETEFFECTNAME, 0, b, sizeof b); if (!b[0]) mmv2_text(&g_h, MMV2_GETPRODUCT, 0, b, sizeof b); ADD("name=%s\n", b);
        mmv2_text(&g_h, MMV2_GETVENDOR, 0, b, sizeof b); ADD("vendor=%s\n", b);
        ADD("rate=%d\n", (int)(g_rate + 0.5f));
        ADD("inputs=%d\noutputs=%d\ndelay=%d\nchunks=%d\neditor=%d\n", g_h.fx->numInputs, g_h.fx->numOutputs, g_h.fx->initialDelay, (g_h.fx->flags & MMV2_FLAG_CHUNKS) ? 1 : 0, (g_h.fx->flags & MMV2_FLAG_EDITOR) ? 1 : 0);
        int np = g_h.fx->numParams; if (np > 128) np = 128; if (np < 0) np = 0;
        ADD("params=%d\n", np);
        for (int i = 0; i < np; i++) {
            char nm[300], dp[300], lb[300];
            mmv2_text(&g_h, MMV2_GETPARAMNAME, i, nm, sizeof nm); mmv2_text(&g_h, MMV2_GETPARAMDISPLAY, i, dp, sizeof dp); mmv2_text(&g_h, MMV2_GETPARAMLABEL, i, lb, sizeof lb);
            /* 1.7.3.37: the plugin's own description of the parameter, after the four fields the app has always read, so an
               older app still parses this line. flags/step/largestep say whether it is a switch, stepped or continuous. */
            MMV2ParamProps pp; mmv2_paramprops(&g_h, i, &pp);
            ADD("p%d=%s|%s|%s|%.6f|%d|%d|%d\n", i, nm, dp, lb, mmv2_getparam(&g_h, i), (int)pp.flags, (int)pp.stepInteger, (int)pp.largeStepInteger);
        }
        void* d = 0; int cn = mmv2_getchunk(&g_h, &d);
        if (cn > 0 && cn <= 60000) {
            char* b64 = (char*)malloc((size_t)cn * 4 / 3 + 8);
            if (b64) { mmv2_b64_enc((const unsigned char*)d, (size_t)cn, b64); ADD("chunk=%s\n", b64); free(b64); }
        }
    }
#undef ADD
    wchar_t tmp[MAX_PATH], fin[MAX_PATH]; _snwprintf(tmp, MAX_PATH, DATA_DIR L"\\vst-info-%lu.tmp", GetCurrentProcessId()); InfoFile(fin, MAX_PATH);
    Lock();
    FILE* f = _wfopen(tmp, L"wb");
    if (f) {
        fwrite(o, 1, n, f); fclose(f);
        int ok = 0; for (int tr = 0; tr < 5 && !ok; tr++) { ok = MoveFileExW(tmp, fin, MOVEFILE_REPLACE_EXISTING) != 0; if (!ok) Sleep(20); }
        if (!ok) { char m[100]; _snprintf(m, sizeof m, "could not write vst-info.txt (error %lu)", GetLastError()); Log(m); DeleteFileW(tmp); }
    }
    Unlock();
    free(o);
}

/* apply "3=0.5;7=0.25". 1.7.0.3: one summary line, plus a line only for a parameter the plugin reads back differently (a plugin may apply a value later or snap it). */
static void ApplyAndLog(const char* text, const char* where) {
    int n = mmv2_apply_params(&g_h, text);
    const char* p = text; int diff = 0; char lines[600]; lines[0] = 0;
    while (*p) {
        char* end; long i = strtol(p, &end, 10);
        if (end == p || *end != '=') break;
        p = end + 1; double v = strtod(p, &end); if (end == p) break;
        if (i >= 0 && g_h.fx && i < g_h.fx->numParams) {
            double rb = (double)mmv2_getparam(&g_h, (int)i);
            if (fabs(rb - v) > 0.001) { diff++; size_t l = strlen(lines); if (l < 450) _snprintf(lines + l, sizeof lines - l - 1, " [%ld: set %.3f, reads back %.3f]", i, v, rb); }
        }
        p = end; while (*p == ';' || *p == ' ') p++;
    }
    char m[900]; _snprintf(m, sizeof m, "applied %d saved parameter(s) %s; %d read back differently%s", n, where, diff, lines); Log(m);
}

/* load the plugin named in the registry. Sets g_state. */
static int g_blocksLogged = 0;
static void LoadPlugin(MMVLShared* s) {
    InterlockedExchange(&g_loading, 1);
    s->hostReady = 0;
    FreePlugin();
    wchar_t file[260]; RegStrSlot(L"VstPlugin", file, 260);
    wcscpy(g_file, file);
    if (RegDwSlot(L"VstReloadSeq") != g_seenReload) { g_seenReload = RegDwSlot(L"VstReloadSeq"); if (g_seenReload != 0 && g_started) ClearMarker(file); }
    g_started = 1;
    if (!file[0]) { SetState("none"); WriteInfo(0); InterlockedExchange(&g_loading, 0); return; }
    if (!SafeName(file)) { SetState("failed: bad file name"); Log("plugin: bad file name in settings, ignored"); WriteInfo(0); InterlockedExchange(&g_loading, 0); return; }
    g_prior = CrashCount(file);
    if (g_prior >= 2) { SetState("blocked: this plugin stopped the host twice in a row, so MicTune stopped loading it. Press Try again to allow it again. If the host was only ended by a restart or a microphone switch, this is a false alarm"); Log("plugin blocked after two crashes"); WriteInfo(0); InterlockedExchange(&g_loading, 0); return; }
    wchar_t path[MAX_PATH]; _snwprintf(path, MAX_PATH, PLUG_DIR L"\\%ls", file);
    if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES) { SetState("failed: the plugin file is not in C:\\ProgramData\\MicTune\\plugins"); Log("plugin file missing"); WriteInfo(0); InterlockedExchange(&g_loading, 0); return; }
    STEP("LoadLibrary of the plugin file");
    SetDllDirectoryW(PLUG_DIR);
    g_lib = LoadLibraryExW(path, 0, LOAD_WITH_ALTERED_SEARCH_PATH);   /* the slow disk part: not counted as a suspect load, a crash in it is still caught */
    if (!g_lib) { char m[200]; _snprintf(m, sizeof m, "failed: Windows could not load the file (error %lu). It must be a 64-bit VST2 .dll", GetLastError()); SetState(m); Log(m); MarkCleanEnd(file); WriteInfo(0); InterlockedExchange(&g_loading, 0); return; }
    MarkLoadStart(file);   /* the plugin code starts to run: until it is ready, a kill counts as a suspect load */
    STEP("find the plugin entry");
    MMV2Entry entry = (MMV2Entry)GetProcAddress(g_lib, "VSTPluginMain");
    if (!entry) entry = (MMV2Entry)GetProcAddress(g_lib, "main");
    s->hostReady = 0;
    g_rate = s->sampleRate >= 8000.0f && s->sampleRate <= 384000.0f ? s->sampleRate : 48000.0f;
    int rc = mmv2_open_ex(&g_h, entry, g_rate, (int)s->blockFrames);
    if (rc) {
        static const char* why[] = { "", "no VSTPluginMain entry: not a VST2 plugin (VST3 is not supported yet)", "the plugin did not start", "not a VST2 plugin", "an instrument or a plugin without processReplacing is not supported", "more than 8 channels is not supported" };
        char m[240]; _snprintf(m, sizeof m, "failed: %s", why[rc < 6 ? rc : 2]); SetState(m); Log(m);
        if (g_lib) { FreeLibrary(g_lib); g_lib = 0; } MarkCleanEnd(file); WriteInfo(0); InterlockedExchange(&g_loading, 0); return;
    }
    /* 1.7.3.33: the delay the plugin reports, for the APO's GetLatency and the app's readout. initialDelay is only
       valid after setSampleRate and resume, which mmv2_open has just done. */
    s->pluginDelay = g_h.fx ? (int)g_h.fx->initialDelay : -1;
    SetState("loaded"); { char m[260]; char fn[260]; ToUtf8(file, fn, sizeof fn); _snprintf(m, sizeof m, "plugin loaded: %s (rate %.0f, in %d, out %d, params %d, delay %d, flags 0x%x)", fn, g_rate, g_h.nIn, g_h.nOut, g_h.fx->numParams, g_h.fx->initialDelay, (unsigned)g_h.fx->flags); Log(m); }
    { char m[120]; _snprintf(m, sizeof m, "host calls the plugin made while opening (bit mask of opcodes): 0x%llx", mmv2_seen); Log(m); }
    /* saved state first, then single parameters */
    wchar_t* wc = (wchar_t*)malloc(120000 * sizeof(wchar_t));
    if (wc) {
        if (RegStrSlot(L"VstChunk", wc, 120000) && wc[0]) {
            char* a = (char*)malloc(120000); unsigned char* b = (unsigned char*)malloc(90000);
            if (a && b) { ToUtf8(wc, a, 120000); long bn = mmv2_b64_dec(a, b, 90000); if (bn > 0) mmv2_setchunk(&g_h, b, (int)bn); }
            free(a); free(b);
        }
        if (RegStrSlot(L"VstParams", wc, 120000) && wc[0]) { char* a = (char*)malloc(120000); if (a) { ToUtf8(wc, a, 120000); ApplyAndLog(a, "at load"); free(a); } } else Log("no saved parameters at load (the plugin keeps its own defaults)");
        free(wc);
    }
    STEP("write vst-info.txt (reads the plugin's parameters)");
    WriteInfo(0);
    STEP("ready, waiting for sound");
    Log("plugin ready: parameters read, waiting for the first sound block");
    SettleMarker();   /* 1.7.2.0: it opened and read its settings: a later kill is not a crash */
    g_blocksLogged = 0;
    s->hostReady = 1;
    InterlockedExchange(&g_loading, 0);
}


static void Probe(const wchar_t* path) {
    HMODULE lib = LoadLibraryExW(path, 0, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!lib) { printf("could not load the file, error %lu\n", GetLastError()); return; }
    MMV2Entry e = (MMV2Entry)GetProcAddress(lib, "VSTPluginMain"); if (!e) e = (MMV2Entry)GetProcAddress(lib, "main");
    int rc = mmv2_open(&g_h, e, 48000.0f);
    printf("open result %d (0 = ok)\n", rc);
    if (rc == 0) {
        char b[300]; mmv2_text(&g_h, MMV2_GETEFFECTNAME, 0, b, sizeof b); printf("name: %s\n", b);
        mmv2_text(&g_h, MMV2_GETVENDOR, 0, b, sizeof b); printf("vendor: %s\n", b);
        printf("inputs %d outputs %d params %d delay %d chunks %d\n", g_h.fx->numInputs, g_h.fx->numOutputs, g_h.fx->numParams, g_h.fx->initialDelay, (g_h.fx->flags & MMV2_FLAG_CHUNKS) ? 1 : 0);
        for (int i = 0; i < g_h.fx->numParams && i < 64; i++) { char nm[300], dp[300]; mmv2_text(&g_h, MMV2_GETPARAMNAME, i, nm, sizeof nm); mmv2_text(&g_h, MMV2_GETPARAMDISPLAY, i, dp, sizeof dp); printf("  p%d %s = %s (%.3f)\n", i, nm, dp, mmv2_getparam(&g_h, i)); }
        static float a[2 * 480], o[2 * 480]; for (int i = 0; i < 480; i++) { a[2*i] = (float)sin(i * 0.1) * 0.3f; a[2*i+1] = a[2*i]; }
        mmv2_process(&g_h, a, o, 480, 2); printf("one block processed, first output samples %.4f %.4f\n", o[100], o[101]);
        mmv2_close(&g_h);
    }
    FreeLibrary(lib);
}

static void PlayPlugin(const MMVLShared* s, MMVLShared* sm, void* ctx) { (void)s; (void)sm; (void)ctx; }

static void ProcessFn(const float* in, float* out, unsigned frames, unsigned ch, void* ctx) {
    if (g_blocksLogged < 3) { char m[120]; _snprintf(m, sizeof m, "first sound blocks: block %d, %u frames, %u channels", g_blocksLogged + 1, frames, ch); Log(m); }
    mmv2_process((MMV2*)ctx, in, out, frames, ch);
    if (g_blocksLogged < 3) { g_blocksLogged++; if (g_blocksLogged == 1) { Log("first sound block came back from the plugin without a crash"); SettleMarker(); } }
}

int wmain(int argc, wchar_t** argv) {
    if (argc >= 2 && wcscmp(argv[1], L"--selftest") == 0) return SelfTest();
    if (argc >= 3 && wcscmp(argv[1], L"--probe") == 0) { Probe(argv[2]); return 0; }
    if (argc < 5 || wcscmp(argv[1], L"--link") != 0) { printf("MicTuneVstHost 1.7.0.3: started by MicTune, not by hand. Use --selftest to check it, or --probe plugin.dll to see what a plugin file is.\n"); return 2; }
    (void)PlayPlugin;
    if (argc >= 6) { int sl = _wtoi(argv[5]); if (sl >= 1 && sl <= 4) g_slot = sl; }   /* 1.7.3.35: which chain slot this is */
    HANDLE map = (HANDLE)(UINT_PTR)_wcstoui64(argv[2], 0, 10), reqEv = (HANDLE)(UINT_PTR)_wcstoui64(argv[3], 0, 10), doneEv = (HANDLE)(UINT_PTR)_wcstoui64(argv[4], 0, 10);
    /* 1.7.3.43: the whole section is mapped, not sizeof(MMVLShared), so a filter from an older build (a smaller block)
       still maps and can be named in the log instead of a bare exit 3. What this host may write beyond the old block is
       decided below by how much of the section the view really covers. */
    MMVLShared* s = (MMVLShared*)MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, 0);
    if (!s) { Log("link: the shared memory section could not be mapped, so this host cannot run (error)"); return 3; }
    if (!mmvl_valid_any(s)) {
        char m[200];
        _snprintf(m, sizeof m, "link: version mismatch: this host speaks %u, the filter's block says %u (magic %08x), so this host cannot run",
                  (unsigned)MMVL_VERSION, s ? (unsigned)s->version : 0u, s ? (unsigned)s->magic : 0u);
        Log(m);
        return 4;
    }
    /* 1.7.3.43: may this host write cleanExit? Only when the block really is this build's layout. The first version with
       the field is 4, and the version is a number the filter writes, not a guess from the mapped size: VirtualQuery's
       RegionSize is page-rounded, so an older, smaller block would have looked big enough and the write would have gone
       past the end of the section. */
    g_cleanExitWritable = s->version == MMVL_VERSION;
    /* 0 straight away: from here on a 0 in cleanExit means "the filter asked me to start", not "an old filter". */
    if (g_cleanExitWritable) s->cleanExit = 0;
    SetUnhandledExceptionFilter(CrashFilter);
    Log("host " MM_BUILD_VERSION " started");   /* 1.7.3.43: the real build, from apo/mm_version.h, so diagnose can compare it with the filter's */
    wchar_t lastFile[260]; DWORD lastReload = 0, lastParam = 0, lastChunk = 0, lastRefresh = 0;
    RegStrSlot(L"VstPlugin", lastFile, 260); lastReload = RegDwSlot(L"VstReloadSeq");
    lastParam = RegDwSlot(L"VstParamSeq"); lastChunk = RegDwSlot(L"VstChunkSeq"); lastRefresh = RegDwSlot(L"VstRefreshSeq");
    LoadPlugin(s);
    int lastBeat = s->apoBeat; DWORD lastChange = GetTickCount(), lastPoll = GetTickCount();
    for (;;) {
        DWORD w = WaitForSingleObject(reqEv, 250);
        if (s->shutdown) { Log("host exit: APO asked it to stop"); break; }
        int r = s->hostReady ? mmvl_host_step(s, ProcessFn, &g_h) : 0;
        if (r != 0) SetEvent(doneEv);
        if (r < 0) Log("bad request (frames/channels out of range), returned the sound unchanged");
        s->hostBeat++;
        int b = s->apoBeat;
        if (b != lastBeat) { lastBeat = b; lastChange = GetTickCount(); }
        else if (w == WAIT_TIMEOUT && GetTickCount() - lastChange > 4000) { Log("host exit: no heartbeat from the APO for 4 s"); break; }
        if (GetTickCount() - lastPoll >= 500) {   /* settings are checked twice a second */
            lastPoll = GetTickCount();
            wchar_t file[260]; RegStrSlot(L"VstPlugin", file, 260);
            DWORD rl = RegDwSlot(L"VstReloadSeq");
            if (wcscmp(file, lastFile) != 0 || rl != lastReload) {
                wcscpy(lastFile, file); lastReload = rl; LoadPlugin(s);
                lastParam = RegDwSlot(L"VstParamSeq"); lastChunk = RegDwSlot(L"VstChunkSeq"); lastRefresh = RegDwSlot(L"VstRefreshSeq");
                continue;
            }
            if (g_h.active && (int)s->blockFrames != g_h.blockFrames) {   /* 1.7.3.33: the stream's blocks changed */
                char m[160];
                if (mmv2_setblock(&g_h, (int)s->blockFrames)) {
                    s->pluginDelay = g_h.fx ? (int)g_h.fx->initialDelay : -1;
                    _snprintf(m, sizeof m, "block size now %d, plugin delay now %d samples", g_h.blockFrames, s->pluginDelay);
                    Log(m); WriteInfo(0);
                }
            }
            DWORD pq = RegDwSlot(L"VstParamSeq"), cq = RegDwSlot(L"VstChunkSeq"), fq = RegDwSlot(L"VstRefreshSeq");
            if ((pq != lastParam || cq != lastChunk || fq != lastRefresh) && g_h.active) {
                s->hostReady = 0;     /* the APO keeps the dry sound for these few milliseconds */
                wchar_t* wc = (wchar_t*)malloc(120000 * sizeof(wchar_t)); char* a = (char*)malloc(120000);
                if (wc && a) {
                    if (cq != lastChunk && RegStrSlot(L"VstChunk", wc, 120000) && wc[0]) {
                        unsigned char* bb = (unsigned char*)malloc(90000); ToUtf8(wc, a, 120000);
                        if (bb) { long bn = mmv2_b64_dec(a, bb, 90000); if (bn > 0) mmv2_setchunk(&g_h, bb, (int)bn); free(bb); }
                    }
                    if (pq != lastParam && RegStrSlot(L"VstParams", wc, 120000) && wc[0]) { ToUtf8(wc, a, 120000); ApplyAndLog(a, "after a change in MicTune"); }
                }
                free(wc); free(a);
                lastParam = pq; lastChunk = cq; lastRefresh = fq;
                WriteInfo(0);
                s->hostReady = 1;
            }
        }
    }
    s->hostReady = 0;
    FreePlugin();
    if (g_file[0]) MarkCleanEnd(g_file);   /* a clean exit: not a crash */
    /* 1.7.3.43: the filter reads this to tell "the host ended itself" from "a plugin called exit(0)". Set last, after
       everything else is closed, so a fault in the teardown still looks like a fault. */
    if (g_cleanExitWritable) s->cleanExit = 1;
    return 0;
}
