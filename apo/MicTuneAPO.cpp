// MicTune APO - the COM/APO shell around MicTune's own sound chain.
// Written for MicTune from Microsoft's audio processing object documentation: the IAudioProcessingObject,
// IAudioProcessingObjectRT, IAudioProcessingObjectConfiguration and IAudioSystemEffects2 contracts, and the COM
// aggregation rules an audio processing object is created under. The sound is MicTune's own code: plugin/mm_chain.h,
// plugin/mm_voice.h and mm_apo_glue.h, the same code the C# app and the C tests run.
#include <windows.h>
#include <mmreg.h>
#include <audioenginebaseapo.h>
#include <propsys.h>
#include <AudioAPOTypes.h>
#include <new>
#include <stdio.h>
#include <wchar.h>
#include <string.h>
#include "../plugin/mm_chain.h"  // equalizer, S-boost, compressor and limiter (same code as MicTuneDynamics.dll)
#include "../plugin/mm_voice.h"
#include "mm_apo_glue.h"  // the same DSP the C# app and the C tests verified
#include "mm_vst_link.h"  // 1.6.0: shared-memory link to MicTuneVstHost.exe (stage a: a built-in gain test plugin)
#include "mm_vst_chain.h"  // 1.7.3.41: the chain's time budget and its verdicts, tested in tests-linux/chain_logic_test.c
#include "mm_slot_guard.h"  // 1.7.3.40: the rule that keeps the sound thread out of a slot being torn down
#include "mm_stages.h"      // 1.7.3.41: the Stages bits, the same rule the tests apply
#include "mm_host_pick.h"   // 1.7.3.43: which host can load a plugin, the same rule the tests apply
#include "mm_vst_slot.h"    // 1.7.3.43: the slot retry and give-up rule, tested as a branch in tests-linux/vst_slot_test.c
#include "mm_vst_stats.h"   // 1.7.3.47: the answer-time histogram the worker publishes
#include "mm_scratch_pub.h" // 1.7.3.43: how a block takes the published channel count and safety buffer, shared with scratch_triple_test.c
#include "mm_version.h"    // 1.7.3.43: the build string the VST host logs too, so diagnose can compare them

// MicTune APO class id: {A3F1C2E4-7B5D-4A96-8E2C-1D0F9B8A7C65}
static const GUID CLSID_MicTuneAPO =
    {0xA3F1C2E4, 0x7B5D, 0x4A96, {0x8E,0x2C,0x1D,0x0F,0x9B,0x8A,0x7C,0x65}};
// MicTune effect id: {B4E2D3F5-8C6E-4B07-9F3D-2E1A0C9B8D76}
static const GUID MicTuneEffectGuid =
    {0xB4E2D3F5, 0x8C6E, 0x4B07, {0x9F,0x3D,0x2E,0x1A,0x0C,0x9B,0x8D,0x76}};

// The SDK header declares these EXTERN_C without defining them; mingw's libuuid lacks them.
extern "C" {
const IID IID_IAudioProcessingObject = {0xFD7F2B29,0x24D0,0x4B5C,{0xB1,0x77,0x59,0x2C,0x39,0xF9,0xCA,0x10}};
const IID IID_IAudioProcessingObjectRT = {0x9E1D6A6D,0xDDBC,0x4E95,{0xA4,0xC7,0xAD,0x64,0xBA,0x37,0x84,0x6C}};
const IID IID_IAudioProcessingObjectConfiguration = {0x0E5ED805,0xABA6,0x49C3,{0x8F,0x9A,0x2B,0x8C,0x88,0x9C,0x4F,0xA8}};
const IID IID_IAudioSystemEffects = {0x5FA00F27,0xADD6,0x499A,{0x8A,0x9D,0x6B,0x98,0x52,0x1F,0xA7,0x5B}};
const IID IID_IAudioMediaType_local = {0x4E997F73,0xB71F,0x4798,{0x87,0x3B,0xED,0x7D,0xFC,0xF1,0x5B,0x4D}};
const IID IID_IAudioSystemEffects2 = {0xBAFE99D2,0x7436,0x44CE,{0x9E,0x0E,0x4D,0x89,0xAF,0xBF,0xFF,0x56}};
}

static const GUID IeeeFloatSubtype = {0x00000003, 0x0000, 0x0010, {0x80,0x00,0x00,0xaa,0x00,0x38,0x9b,0x71}};
static long g_locks = 0;
static const int APO_VALUE_OFFSET = 100000; // tenths are stored with this offset, as in ApoSetup.EncodeTenths
static double ReadTenths(const wchar_t* name, double fallback, double lo, double hi);

static const wchar_t* OWNAPO_KEY = L"SOFTWARE\\JCFriesStudio\\MicTune\\OwnApo";
// PKEY_AudioEndpoint_GUID from mmdeviceapi.h: the endpoint property store hands the filter its own microphone id (1.5.8).
static const PROPERTYKEY MT_PKEY_AudioEndpointGUID = { {0x1da5d803, 0xd492, 0x4edd, {0x8c, 0x23, 0xe0, 0xc0, 0xff, 0xee, 0x7f, 0x0e}}, 4 };

// One DWORD from a settings key. Called from Initialize and the worker thread only, never on the audio path.
static DWORD ReadDwordFrom(const wchar_t* sub, const wchar_t* name, DWORD fallback) {
    DWORD v = fallback, cb = sizeof v;
    if (RegGetValueW(HKEY_LOCAL_MACHINE, sub, name, RRF_RT_REG_DWORD, 0, &v, &cb) != ERROR_SUCCESS)
        return fallback;
    return v;
}
static DWORD ReadApoDword(const wchar_t* name, DWORD fallback) { return ReadDwordFrom(OWNAPO_KEY, name, fallback); }
// 1.7.3.35: the VST chain's order and each slot's plugin file are text values.
static int ReadApoStr(const wchar_t* name, wchar_t* out, DWORD cap) {
    DWORD sz = cap * sizeof(wchar_t); if (out && cap) out[0] = 0;
    return RegGetValueW(HKEY_LOCAL_MACHINE, OWNAPO_KEY, name, RRF_RT_REG_SZ, 0, out, &sz) == ERROR_SUCCESS;
}
// a registry string (ActiveEndpoint, the microphone the user picked in the app); false when absent
static bool ReadStrFrom(const wchar_t* sub, const wchar_t* name, wchar_t* buf, DWORD chars) {
    DWORD sz = chars * sizeof(wchar_t);
    if (RegGetValueW(HKEY_LOCAL_MACHINE, sub, name, RRF_RT_REG_SZ, 0, buf, &sz) != ERROR_SUCCESS) return false;
    buf[chars - 1] = 0; return true;
}
static void LowerW(wchar_t* s) { for (; *s; s++) if (*s >= L'A' && *s <= L'Z') *s = (wchar_t)(*s + 32); }
// true when hay (any form: bare guid, {guid}, or a full device id) contains the bare lowercase guid
static bool ContainsGuidText(const wchar_t* hay, const wchar_t* bareGuidLower) {
    if (!hay || !bareGuidLower || !*bareGuidLower) return false;
    wchar_t low[300]; size_t n = 0;
    for (; hay[n] && n < 299; n++) low[n] = hay[n];
    low[n] = 0; LowerW(low);
    size_t g = 0; while (bareGuidLower[g]) g++;
    if (!g || n < g) return false;
    for (size_t i = 0; i + g <= n; i++) { size_t k = 0; while (k < g && low[i + k] == bareGuidLower[k]) k++; if (k == g) return true; }
    return false;
}

// Diagnostics for the app and for bug reports: what this DLL did inside the Windows audio service. Never on the hot path except
// once per ~200 blocks. A failed write is ignored.
static void LiveSet(const wchar_t* name, DWORD v) {
    RegSetKeyValueW(HKEY_LOCAL_MACHINE, OWNAPO_KEY, name, REG_DWORD, &v, sizeof v);
}
// 1.7.3.22: which build of this DLL is loaded. Written once at Initialize, so the app can say it out loud and a bug
// report can name the filter that was running.
#define MT_FILTER_VERSION MM_BUILD_VERSION_W   /* 1.7.3.43: apo/mm_version.h, the same string the VST host logs */
static void LiveSetStr(const wchar_t* name, const wchar_t* text) {
    RegSetKeyValueW(HKEY_LOCAL_MACHINE, OWNAPO_KEY, name, REG_SZ, text, (DWORD)((wcslen(text) + 1) * sizeof(wchar_t)));
}


// File log (EXPERIMENTAL diagnostics): C:\ProgramData\MicTune\apo-load.log, written when Windows loads and uses this DLL.
// The folder is made by the MicTune installer. Never called per block (only on load, init, lock, and the first block). A failed write is ignored.
static volatile LONG g_logLines = 0;
static void ApoLogG2(const char* what, DWORD a, DWORD b, DWORD c, DWORD d, const GUID* g, int showValues) {
    // never flood: at most 400 lines per process run (a retrying audio engine made 1.5.4 lag), and never from the sound path
    if (InterlockedIncrement(&g_logLines) > 400) return;
    static const char hex[] = "0123456789abcdef";
    char line[400]; int n = 0;
    auto putS = [&](const char* t) { while (*t && n < 360) line[n++] = *t++; };
    auto putH = [&](DWORD v) { line[n++] = '0'; line[n++] = 'x'; for (int i = 28; i >= 0; i -= 4) line[n++] = hex[(v >> i) & 15]; };
    wchar_t exe[260]; DWORD len = GetModuleFileNameW(0, exe, 260); const wchar_t* base = exe;
    for (DWORD i = 0; i < len; i++) if (exe[i] == L'\\') base = exe + i + 1;
    putS("tick="); putH(GetTickCount()); putS(" pid="); putH(GetCurrentProcessId()); putS(" tid="); putH(GetCurrentThreadId());
    putS(" proc="); for (; *base && n < 200; base++) line[n++] = (*base < 128) ? (char)*base : '?';
    putS(" | "); putS(what);
    if (g) { // the interface or class id Windows asked for, as text
        putS(" guid={"); auto h8 = [&](DWORD v, int digits) { for (int i = (digits - 1) * 4; i >= 0; i -= 4) line[n++] = hex[(v >> i) & 15]; };
        h8(g->Data1, 8); line[n++] = '-'; h8(g->Data2, 4); line[n++] = '-'; h8(g->Data3, 4); line[n++] = '-'; h8(g->Data4[0], 2); h8(g->Data4[1], 2); line[n++] = '-';
        for (int i = 2; i < 8; i++) h8(g->Data4[i], 2); line[n++] = '}'; }
    if (showValues) { putS(" a="); putH(a); putS(" b="); putH(b); putS(" c="); putH(c); putS(" d="); putH(d); }
    line[n++] = '\r'; line[n++] = '\n';
    HANDLE h = CreateFileW(L"C:\\ProgramData\\MicTune\\apo-load.log", FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
    if (h == INVALID_HANDLE_VALUE) return;
    if (GetFileSize(h, 0) < 200000) { DWORD w; WriteFile(h, line, (DWORD)n, &w, 0); }
    CloseHandle(h);
}
static void ApoLogG(const char* what, DWORD a, DWORD b, DWORD c, DWORD d, const GUID* g) { ApoLogG2(what, a, b, c, d, g, 1); }
static void ApoLog(const char* what, DWORD a = 0, DWORD b = 0, DWORD c = 0, DWORD d = 0) { ApoLogG(what, a, b, c, d, 0); }
/* 1.7.3.55: a line with decimal numbers and words around them, for the one thing he has to read himself through a screen
   reader. ApoLogG writes every value as 0x%08x, which is right for a developer and unreadable for him. Same header, same
   file, same 400-line cap (it shares g_logLines through ApoLogG's counter by calling it with no values). */
static void ApoLogText(const char* text) { ApoLogG2(text, 0, 0, 0, 0, 0, 0); }
static void ApoLogIid(const char* what, REFIID g, HRESULT hr) { ApoLogG(what, (DWORD)hr, 0, 0, 0, &g); }  // a = HRESULT returned

static double ReadTenthsFrom(const wchar_t* sub, const wchar_t* name, double fallback, double lo, double hi) {
    DWORD raw = ReadDwordFrom(sub, name, 0xFFFFFFFFu);
    if (raw == 0xFFFFFFFFu) return fallback;
    double v = ((double)(int)raw - APO_VALUE_OFFSET) / 10.0;
    return v < lo ? lo : v > hi ? hi : v;
}
static double ReadTenths(const wchar_t* name, double fallback, double lo, double hi) { return ReadTenthsFrom(OWNAPO_KEY, name, fallback, lo, hi); }

// A small IAudioMediaType, used only to SUGGEST a 32-bit float format when Windows offers one we cannot take (the SDK's own helper is not linkable here).
// Crash recorder (EXPERIMENTAL diagnostics): if Windows' audio process hits a crash-type exception, log where (offset in the exe or in this DLL)
// so the next diagnose shows it. It only logs and lets the exception go on. Not on the sound path.
static HMODULE g_self = 0;
static LONG CALLBACK MtCrashLogger(PEXCEPTION_POINTERS ep) {
    DWORD code = ep->ExceptionRecord->ExceptionCode;
    if (code != 0xC0000005 && code != 0xC0000409 && code != 0xC0000374 && code != 0xC00000FD) return EXCEPTION_CONTINUE_SEARCH;
    static volatile LONG n = 0; if (InterlockedIncrement(&n) > 3) return EXCEPTION_CONTINUE_SEARCH;
    HMODULE exe = GetModuleHandleW(0); HMODULE mod = 0;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)ep->ExceptionRecord->ExceptionAddress, &mod);
    DWORD where = mod == g_self ? 2 : (mod == exe ? 1 : 0);  // 2 = inside MicTuneAPO.dll, 1 = inside the process exe (audiodg.exe), 0 = another module
    ApoLog("CRASH-EXCEPTION; code / offset in module / module (2=MicTune 1=exe 0=other) / fault address low", code, (DWORD)((UINT_PTR)ep->ExceptionRecord->ExceptionAddress - (UINT_PTR)mod), where,
           ep->ExceptionRecord->NumberParameters > 1 ? (DWORD)ep->ExceptionRecord->ExceptionInformation[1] : 0);
    CONTEXT* c = ep->ContextRecord;
    ApoLog("CRASH registers (low 32 bits); rax / rcx / rdx / r8", (DWORD)c->Rax, (DWORD)c->Rcx, (DWORD)c->Rdx, (DWORD)c->R8);
    return EXCEPTION_CONTINUE_SEARCH;
}

class MtMediaType : public IAudioMediaType {
public:
    MtMediaType(float rate, DWORD channels, DWORD mask) : m_ref(1) {
        memset(&m_wfx, 0, sizeof m_wfx);
        m_wfx.Format.wFormatTag = WAVE_FORMAT_EXTENSIBLE;
        m_wfx.Format.nChannels = (WORD)channels; m_wfx.Format.nSamplesPerSec = (DWORD)(rate + 0.5f);
        m_wfx.Format.wBitsPerSample = 32; m_wfx.Format.nBlockAlign = (WORD)(channels * 4);
        m_wfx.Format.nAvgBytesPerSec = m_wfx.Format.nSamplesPerSec * m_wfx.Format.nBlockAlign;
        m_wfx.Format.cbSize = sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX);
        m_wfx.Samples.wValidBitsPerSample = 32; m_wfx.dwChannelMask = mask; m_wfx.SubFormat = IeeeFloatSubtype;
        m_u.guidFormatType = IeeeFloatSubtype; m_u.dwSamplesPerFrame = channels; m_u.dwBytesPerSampleContainer = 4;
        m_u.dwValidBitsPerSample = 32; m_u.fFramesPerSecond = rate; m_u.dwChannelMask = mask;
    }
    STDMETHOD(QueryInterface)(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == __uuidof(IUnknown) || riid == IID_IAudioMediaType_local) { *ppv = static_cast<IAudioMediaType*>(this); AddRef(); return S_OK; }
        *ppv = 0; return E_NOINTERFACE;
    }
    STDMETHOD_(ULONG, AddRef)() override { return InterlockedIncrement(&m_ref); }
    STDMETHOD_(ULONG, Release)() override { long r = InterlockedDecrement(&m_ref); if (!r) delete this; return r; }
    STDMETHOD(IsCompressedFormat)(BOOL* pf) override { if (!pf) return E_POINTER; *pf = FALSE; return S_OK; }
    STDMETHOD(IsEqual)(IAudioMediaType* other, DWORD* flags) override {
        if (!other || !flags) return E_POINTER; *flags = 0;
        UNCOMPRESSEDAUDIOFORMAT o; if (FAILED(other->GetUncompressedAudioFormat(&o))) return S_OK;
        if (o.guidFormatType == m_u.guidFormatType) {
            *flags |= AUDIOMEDIATYPE_EQUAL_FORMAT_TYPES;
            if (o.dwSamplesPerFrame == m_u.dwSamplesPerFrame && o.dwBytesPerSampleContainer == m_u.dwBytesPerSampleContainer && o.dwValidBitsPerSample == m_u.dwValidBitsPerSample &&
                o.fFramesPerSecond == m_u.fFramesPerSecond && o.dwChannelMask == m_u.dwChannelMask) *flags |= AUDIOMEDIATYPE_EQUAL_FORMAT_DATA;
        }
        return S_OK;
    }
    const WAVEFORMATEX* STDMETHODCALLTYPE GetAudioFormat() override { return &m_wfx.Format; }
    STDMETHOD(GetUncompressedAudioFormat)(UNCOMPRESSEDAUDIOFORMAT* p) override { if (!p) return E_POINTER; *p = m_u; return S_OK; }
private:
    long m_ref; WAVEFORMATEXTENSIBLE m_wfx; UNCOMPRESSEDAUDIOFORMAT m_u;
};

static bool IsFloat32(const UNCOMPRESSEDAUDIOFORMAT& f) {
    return f.guidFormatType == IeeeFloatSubtype && f.dwBytesPerSampleContainer == 4 && f.dwValidBitsPerSample == 32 &&
           f.dwSamplesPerFrame >= 1 && f.dwSamplesPerFrame <= 8 && f.fFramesPerSecond > 0;
}

// Format negotiation, as the APO contract describes it: the call itself never fails. The filter answers S_OK and hands
// back the format it will take, or S_FALSE and hands back the format it would take instead, and Windows inserts the
// conversion. MicTune works in place on 32-bit float, so it takes exactly that, at the rate and the channel count of the
// other side of the connection (nothing here resamples or remixes, so the two sides must match). Anything else gets a
// 32-bit float offer: shaped like the opposite side when that side is usable, otherwise like the request.
static UINT32 ClampChannels(DWORD n) { return n < 1 ? 2u : n > 8 ? 8u : (UINT32)n; }

static HRESULT NegotiateFormat(const char* tag, IAudioMediaType* opposite, IAudioMediaType* requested,
                               IAudioMediaType** accepted, UINT32* channelsOut) {
    if (!accepted || !requested) return E_POINTER;
    *accepted = 0;
    UNCOMPRESSEDAUDIOFORMAT want;
    HRESULT hr = requested->GetUncompressedAudioFormat(&want);
    if (FAILED(hr)) { ApoLog("format check: cannot read the requested format", (DWORD)hr); return hr; }
    ApoLog(tag, want.guidFormatType.Data1, (want.dwSamplesPerFrame << 16) | want.dwBytesPerSampleContainer, (want.dwValidBitsPerSample << 16) | (DWORD)(want.fFramesPerSecond + 0.5f), want.dwChannelMask);
    UNCOMPRESSEDAUDIOFORMAT other;
    const bool haveOther = opposite && SUCCEEDED(opposite->GetUncompressedAudioFormat(&other));
    if (haveOther)
        ApoLog("   opposite format", other.guidFormatType.Data1, (other.dwSamplesPerFrame << 16) | other.dwBytesPerSampleContainer, (other.dwValidBitsPerSample << 16) | (DWORD)(other.fFramesPerSecond + 0.5f), other.dwChannelMask);
    const bool sameStream = !haveOther ||
        (IsFloat32(other) && other.fFramesPerSecond == want.fFramesPerSecond && other.dwSamplesPerFrame == want.dwSamplesPerFrame);
    if (IsFloat32(want) && sameStream) {
        *accepted = requested; requested->AddRef();
        if (channelsOut) *channelsOut = want.dwSamplesPerFrame;
        ApoLog("   accepted (S_OK)");
        return S_OK;
    }
    const UNCOMPRESSEDAUDIOFORMAT& model = (haveOther && IsFloat32(other)) ? other : want;
    const UINT32 channels = ClampChannels(model.dwSamplesPerFrame);
    const float rate = model.fFramesPerSecond > 0 ? model.fFramesPerSecond : 48000.0f;
    MtMediaType* offer = new (std::nothrow) MtMediaType(rate, channels, model.dwChannelMask);
    if (!offer) return E_OUTOFMEMORY;
    *accepted = offer;
    ApoLog("   not accepted, suggested 32-bit float (S_FALSE); channels / rate", channels, (DWORD)(rate + 0.5f));
    return S_FALSE;
}

// All settings the filter reads from the registry, in one value. LoadSnap runs in Initialize and in the worker thread (never on the sound path).
struct Snap {
    MMVoiceParams params; MMSettings set; int mono; float wl, wr; DWORD stages; DWORD safe; DWORD demo; int chainOn;
    DWORD endpointOff;   // 1 = this microphone is not the active one: pass sound through untouched (1.5.8)
    DWORD profileUsed;   // 1 = settings came from this microphone's own profile key (1.5.8)
    DWORD vstOn;         // 1.6.0: send the sound through MicTuneVstHost.exe (off by default)
    DWORD waitMs;        // 1.7.3.48: the wait budget he set, already clamped by mmchain_wait_ms (0 = automatic)
    DWORD neural;        // 1.7.3.49: 1 = the built-in neural suppressor instead of the spectral noise reducer
    DWORD neuralSplit;   // 1.7.3.51: 1 = the model below MMNR_SPLIT_HZ and the original signal above it (the s survives)
    DWORD neuralMix;     // 1.7.3.51: 0..100, how much of the original signal is mixed back under the model's output
};
static void LoadSnapFrom(const wchar_t* key, Snap* s) {
    memset(s, 0, sizeof *s);
    s->safe = ReadDwordFrom(key, L"SafeMode", 0);
    MMVoiceParams p; memset(&p, 0, sizeof p);
    p.on = (int)ReadDwordFrom(key, L"On", 0);
    p.highpass_hz = (int)ReadDwordFrom(key, L"HighpassHz", 0);
    p.noise_db = (int)ReadDwordFrom(key, L"NoiseDbX10", 0) / 10.0;
    p.gate_on = (int)ReadDwordFrom(key, L"GateOn", 0);
    p.gate_db = (int)ReadDwordFrom(key, L"GateDbX10", 0) / 10.0;
    p.gate_range_db = (int)ReadDwordFrom(key, L"GateRangeDbX10", 0) / 10.0;
    p.declick = (int)ReadDwordFrom(key, L"Declick", 0);
    // 1.7.3.31: the voice clean-up's limiter switch, as a value that is present or not. A snapshot written before this
    // build has no LimitOn, and then the old rule (limiter on whenever the equalizer or the compressor is on) applies.
    { DWORD lim = ReadDwordFrom(key, L"LimitOn", 0xFFFFFFFFu);
      if (lim != 0xFFFFFFFFu) { s->set.limit_set = 1; s->set.limit_on = lim ? 1 : 0; } }
    // 1.7.3.49: the built-in neural suppressor, the voice clean-up's other noise mode. Off by default, so a fresh
    // install and an upgrade sound exactly as they did. It follows the clean-up: with the clean-up off there is none.
    // 1.7.3.50: one suppressor at a time, and the decision sits next to the copy it changes. 1.7.3.49 zeroed the amount
    // AFTER `s->params = p`, so the copy the filter ran kept the app's value (the presets carry 4, 6 and 12 dB) and the
    // spectral reducer ran underneath the neural stage on every preset: two suppressors in series, which is what he
    // heard as "it only works when the preset is Custom". There is now nothing between the decision and the copy.
    /* 1.7.3.51, his rule: the neural stage runs only while the voice clean-up is Off. A clean-up that is on means no
       neural stage, whatever the preset's dB says, so two suppressors can never run on one signal; and the stage never
       touches a preset. The amount is forced to 0 as well (mm_stages_noise_db), as the second guard. */
    s->neural = (ReadDwordFrom(key, L"NeuralNoise", 0) != 0 && !p.on) ? 1 : 0;
    p.noise_db = mm_stages_noise_db((int)s->neural, p.noise_db);
    /* 1.7.3.51: the high-band split (on unless the key says otherwise) and the mix (0 = the model alone). */
    s->neuralSplit = ReadDwordFrom(key, L"NeuralSplit", 1) != 0 ? 1 : 0;
    { DWORD mx = ReadDwordFrom(key, L"NeuralMix", 0); s->neuralMix = mx > 100 ? 100 : (DWORD)mx; }
    s->params = p;
    MMSettings& m = s->set;
    m.eq.on = ReadDwordFrom(key, L"EqOn", 0) == 1;
    { DWORD lc = ReadDwordFrom(key, L"EqLowCut", 0); m.eq.low_cut_hz = (int)(lc > 300 ? 300 : lc); }
    m.eq.bass_db = ReadTenthsFrom(key, L"EqBass", 0, -12, 12);
    m.eq.low_mid_db = ReadTenthsFrom(key, L"EqLowMid", 0, -12, 12);
    m.eq.presence_db = ReadTenthsFrom(key, L"EqPresence", 0, -12, 12);
    m.eq.treble_db = ReadTenthsFrom(key, L"EqTreble", 0, -12, 12);
    m.eq.preamp_db = ReadTenthsFrom(key, L"EqPreamp", 0, -12, 12);
    m.dyn.comp_on = ReadDwordFrom(key, L"CompOn", 0) == 1;
    m.dyn.threshold_db = (float)ReadTenthsFrom(key, L"CompThreshold", -24, -60, 0);
    m.dyn.ratio = (float)ReadTenthsFrom(key, L"CompRatio", 2, 1, 20);
    m.dyn.attack_ms = (float)ReadTenthsFrom(key, L"CompAttack", 10, 0.1, 200);
    m.dyn.release_ms = (float)ReadTenthsFrom(key, L"CompRelease", 200, 10, 2000);
    m.dyn.makeup_db = (float)ReadTenthsFrom(key, L"CompMakeup", 0, 0, 24);
    m.dyn.output_db = 0;
    // 1.7.3.22: mains hum notch, before the equalizer. Base 50 or 60 Hz; anything else is treated as 60.
    m.hum.on = ReadDwordFrom(key, L"HumOn", 0) == 1;
    { DWORD b = ReadDwordFrom(key, L"HumBase", 60); m.hum.base_hz = b == 50 ? 50 : 60; }
    m.sib.on = ReadDwordFrom(key, L"SBoostOn", 0) == 1;
    m.sib.boost_db = ReadTenthsFrom(key, L"SBoost", 6, 0, 12);
    { DWORD f = ReadDwordFrom(key, L"SBoostFreq", 6000); m.sib.freq_hz = (int)(f < 3000 ? 3000 : f > 10000 ? 10000 : f); }
    m.sib.sens_db = ReadTenthsFrom(key, L"SBoostSens", -18, -22, -2);
    { DWORD r = ReadDwordFrom(key, L"SBoostRelease", 35); m.sib.release_ms = (int)(r < 5 ? 5 : r > 100 ? 100 : r); }
    s->mono = ReadDwordFrom(key, L"MonoOn", 0) != 0;
    // Stages: bit 1 mono, bit 2 voice clean-up, bit 4 equalizer / S-boost / compressor / hum canceler. Default all.
    // 0 = the filter only passes the sound through (the app's own volume still applies, as it has since 1.7.3.31).
    // 1.7.3.41: the rule lives in apo/mm_stages.h so the tests apply the same one. Bit 4 used to clear s->chainOn, which
    // the sample loop stopped reading in 1.7.3.32, so the bit gated nothing; it now clears the stage switches instead.
    s->stages = ReadDwordFrom(key, L"Stages", 7);
    { int neural = (int)s->neural; mm_stages_apply(s->stages, &s->mono, &s->params, &m, &neural); s->neural = (DWORD)neural; }
    s->chainOn = m.eq.on || m.dyn.comp_on || m.sib.on || m.hum.on;
    // 1.7.3.31: the app's volume, which the own mic filter never applied before (it only reached the cable path).
    { DWORD gp = ReadDwordFrom(key, L"GainPercent", 100);
      if (gp < 1 || gp > 400) gp = 100;
      s->set.gain = (float)gp / 100.0f; }
    s->wl = (int)ReadDwordFrom(key, L"MonoWeightLeftX1000", 500) / 1000.0f;
    s->wr = (int)ReadDwordFrom(key, L"MonoWeightRightX1000", 500) / 1000.0f;
    // Demo (for finding out whether the app hears the filter at all): 1 = 20 dB quieter, 2 = silence. 0 = off.
    s->demo = ReadDwordFrom(key, L"Demo", 0);
}

class MicTuneAPO : public IAudioProcessingObject, public IAudioProcessingObjectRT,
                   public IAudioProcessingObjectConfiguration, public IAudioSystemEffects2 {
public:
    // Windows creates this filter AGGREGATED: the class factory is handed an outer IUnknown, and the object has to serve
    // IUnknown through an inner unknown of its own while every other interface is served by the outer one (COM aggregation).
    // The 1.5.0-1.5.3 builds refused aggregation, so Windows dropped the filter before Initialize (log: "CreateInstance
    // refused: aggregation"); the 1.5.4 build counted every interface on the inner unknown, so Windows' later Release calls
    // went unbalanced and audiodg.exe crashed.
    struct InnerUnknown final : IUnknown {
        MicTuneAPO* owner;
        STDMETHOD(QueryInterface)(REFIID riid, void** ppv) override { return owner->QueryInner(riid, ppv); }
        STDMETHOD_(ULONG, AddRef)() override { return owner->AddRefInner(); }
        STDMETHOD_(ULONG, Release)() override { return owner->ReleaseInner(); }
    };
    // One entry per interface this object answers, with the pointer adjustment already done, so QueryInterface is a
    // lookup and not a chain of comparisons. Built in the constructor because the pointers are per object.
    struct Face { IID iid; void* ptr; };
    static const UINT32 kMaxFaces = 6;
    explicit MicTuneAPO(IUnknown* outer) : m_ref(1), m_channels(2), m_locked(false), m_safeMode(false), m_passthrough(true) {
        InterlockedIncrement(&g_locks);
        m_inner.owner = this;
        m_outer = outer ? outer : static_cast<IUnknown*>(&m_inner);
        m_scratch = 0; m_scratchFloats = 0; m_scratchChannels = m_channels; m_lockSeq = 0; m_dspPending = 0; m_dspRate = 48000; m_dspChannels = 2; m_blocks = 0; m_myGuid[0] = 0; m_reconfiguring = 0; m_scratchSeq = 0; m_retiredN = 0;
        for (int k = 0; k < RetiredMax; k++) m_retired[k] = 0;
        for (int k = 0; k < 4; k++) { m_vstPlugin[k][0] = 0; m_vstPluginSeen[k][0] = 0; }
        memset(&m_params, 0, sizeof m_params);
        /* 1.7.3.43: the DSP is rebuilt at the top of the first block, so between LockForProcess and that block the chain
           and the voice stage are still zero memory. GetLatency reads them (m_chain.dyn.la at :994, m_voice[0] at
           :1001) and the engine asks for the latency right after the lock: uninitialised, 1.7.3.43 reported -350885 ms
           on 0x7f-poisoned memory and +701803 ms on 0x01. Zeroed, the chain takes the documented 1.5 ms default and
           the voice stage the unconfigured fallback, which is exactly the 17.146 ms 1.7.3.42 reports. */
        memset(&m_chain, 0, sizeof m_chain);
        /* 1.7.3.49: the neural stage. Zeroed here like the chain: it holds no state that a block builds, and GetLatency
           may read its delay before the first block. Its model states are created in LockForProcess, on a control
           thread, because creating them allocates. */
        memset(&m_nr, 0, sizeof m_nr);
        /* 1.7.3.43: the voice stage is NOT zeroed here. Zeroing it in the constructor changes what the first blocks
           sound like (measured: the shell null test against 1.7.3.42 goes from max |old - new| = 0.0 to 0.13 with
           the mono mix no longer applied in 12 scenarios), because the stage is built on the sound thread at the top
           of the first block. Instead GetLatency knows whether it has been built: until then it reports the
           documented default, which is the same 17.146 ms 1.7.3.42 reports, instead of reading uninitialised memory. */
        m_voiceReady = false;
        m_selfLoaded = false;
        m_faceCount = 0;
        AddFace(__uuidof(IUnknown), static_cast<IUnknown*>(&m_inner));
        AddFace(IID_IAudioProcessingObject, static_cast<IAudioProcessingObject*>(this));
        AddFace(IID_IAudioProcessingObjectRT, static_cast<IAudioProcessingObjectRT*>(this));
        AddFace(IID_IAudioProcessingObjectConfiguration, static_cast<IAudioProcessingObjectConfiguration*>(this));
        AddFace(IID_IAudioSystemEffects, static_cast<IAudioSystemEffects2*>(this));
        AddFace(IID_IAudioSystemEffects2, static_cast<IAudioSystemEffects2*>(this));
    }
    void AddFace(REFIID iid, void* ptr) {
        if (m_faceCount < kMaxFaces) { m_face[m_faceCount].iid = iid; m_face[m_faceCount].ptr = ptr; m_faceCount++; }
    }
    ~MicTuneAPO() {
        /* 1.7.3.41: when the worker would not stop, its buffers are kept rather than freed under it. */
        bool stopped = StopWorker();
        ApoLog("APO object destroyed; address low", (DWORD)(UINT_PTR)this);
        if (stopped) { delete[] m_scratch; for (int k = 0; k < m_retiredN; k++) delete[] m_retired[k]; }
        /* 1.7.3.49: the neural model's states. Freed only when the worker is not inside the object, like the buffers. */
        if (stopped) mmnr_release(&m_nr);
        InterlockedDecrement(&g_locks);
    }

    // Once per stream, when it stops (never on the sound path): what the filter saw.
    void ReportStats() {
        ApoLog("UnlockForProcess; blocks / fallbacks / peak in x1000 / peak out x1000", m_blocks, m_fallbacks, (DWORD)(m_peakIn * 1000), (DWORD)(m_peakOut * 1000));
        if (m_loggedBlock) ApoLog("first block seen; flags / frames / same buffer in,out / safe mode", m_firstFlags, m_firstFrames, m_firstSame, m_safeMode);
        /* 1.7.3.54: one line, plain numbers, for the log he already knows how to produce. It is what tells a filter problem
           from a machine stall: if the worst block is far under the period, the filter was never late and the stream was
           starved by something else. */
        if (m_blocks)
        {
            { char t[200]; int n = 0;
              auto put = [&](const char* s) { while (*s && n < 180) t[n++] = *s++; };
              auto putd = [&](unsigned long long v) { char d[24]; int k = 0; if (!v) d[k++] = '0'; while (v) { d[k++] = (char)('0' + (v % 10)); v /= 10; } while (k) t[n++] = d[--k]; };
              put("block time: period "); putd((unsigned long long)(m_periodUs + 0.5));
              put(" us, "); putd(m_blocks); put(" blocks, worst ");
              putd((unsigned long long)(m_worstBlockUs + 0.5)); put(" us of filter time plus ");
              putd((unsigned long long)(m_worstChainUs + 0.5)); put(" us waiting on a plugin, ");
              putd(m_slowBlocks); put(" over half a period, last window worst ");
              putd((unsigned long long)(m_recentWorstBlockUs + 0.5)); put(" us plus ");
              putd((unsigned long long)(m_recentWorstChainUs + 0.5)); put(" us");
              t[n] = 0;
              ApoLogText(t); }
        }
        if (m_blocks && !m_endpointOff) { LiveSet(L"LiveBlocks", m_blocks); LiveSet(L"LivePeakInX1000", (DWORD)(m_peakIn * 1000)); LiveSet(L"LivePeakOutX1000", (DWORD)(m_peakOut * 1000)); LiveSet(L"LiveFallbacks", m_fallbacks); }
        /* 1.7.3.49: what the neural stage did on this stream, for diagnose: whether it ran, and the delay it added. */
        if (!m_endpointOff) {
            LiveSet(L"LiveNeural", m_neural ? 1 : 0);
            LiveSet(L"LiveNeuralDelay", m_neural ? m_neuralDelay : 0);
            LiveSet(L"LiveNeuralResampled", m_neural ? m_neuralResampled : 0);
            /* 1.7.3.50: the amount the filter REALLY ran, in tenths of a dB, so diagnose can say what happened rather
               than what the app meant: 0 while the neural stage is on, the app's value otherwise. */
            LiveSet(L"LiveNeuralNoiseDbX10", (DWORD)(m_params.noise_db * 10.0 + 0.5));
            LiveSet(L"LiveNeuralSplit", m_neuralSplit);
            /* 1.7.3.52: the block time, and how many blocks took longer than half a 10 ms period. */
            LiveSet(L"LiveWorstBlockUs", (DWORD)(m_worstBlockUs + 0.5));
            LiveSet(L"LiveSlowBlocks", m_slowBlocks);
            /* 1.7.3.53: the late-block fallback, counted: blocks passed through, frames dropped at the cap, and the
               most model output ever queued. His machine, his numbers. */
            LiveSet(L"LivePeriodUs", (DWORD)(m_periodUs + 0.5));
            LiveSet(L"LiveBlockCount", m_blocks);
            LiveSet(L"LiveNeuralMix", m_neuralMix);
        }
        if (m_neural && !m_loggedNeural) {
            m_loggedNeural = true;
            ApoLog("neural noise suppression on; delay in samples / block frames / rate / resampled", m_neuralDelay, m_maxFrames, (DWORD)m_dspRate, m_neuralResampled);
        } else if (!m_neural && m_loggedNeural) {
            m_loggedNeural = false;
            ApoLog("neural noise suppression off", 0, 0, 0, 0);
        }
    }
    // Which settings this filter instance uses (1.5.8):
    //  - ActiveEndpoint (written by the app, no admin needed) names the microphone the user picked.
    //    Another microphone's filter passes its sound through untouched. Missing value = every microphone is active (1.5.7 behavior).
    //  - If this microphone has its own profile key (Devices\\<guid>), settings come from there; else from the global key (migration from 1.5.7).
    //  - If Windows never told this filter its endpoint id, it acts as ACTIVE with the global settings: a read failure can never silence a mic.
    void LoadSnap(Snap* s) {
        memset(s, 0, sizeof *s);
        wchar_t act[300];
        bool haveAct = ReadStrFrom(OWNAPO_KEY, L"ActiveEndpoint", act, 300) && act[0];
        bool active = !haveAct || !m_myGuid[0] || ContainsGuidText(act, m_myGuid);
        s->endpointOff = active ? 0 : 1;
        if (!active) { s->safe = 1; return; }  // not ours: nothing else matters, APOProcess passes the sound through
        wchar_t prof[340];
        const wchar_t* key = OWNAPO_KEY;
        if (m_myGuid[0]) {
            int n = 0;
            for (const wchar_t* t = OWNAPO_KEY; *t && n < 300; t++) prof[n++] = *t;
            const wchar_t* dev = L"\\Devices\\"; for (int i = 0; dev[i] && n < 300; i++) prof[n++] = dev[i];
            for (int i = 0; m_myGuid[i] && n < 330; i++) prof[n++] = m_myGuid[i];
            prof[n] = 0;
            HKEY h;
            if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, prof, 0, KEY_READ, &h) == ERROR_SUCCESS) { RegCloseKey(h); key = prof; s->profileUsed = 1; }
        }
        /* 1.7.3.56: which key this instance read, in full, in the log. Diagnose prints the same path, so the two can be
           compared without guessing which profile a running filter is using. */
        if (!m_loggedKey) {
            m_loggedKey = true;
            char line[420]; int n = 0;
            const char* a = "settings key read: "; for (int i = 0; a[i] && n < 40; i++) line[n++] = a[i];
            for (int i = 0; key[i] && n < 400; i++) line[n++] = (char)(key[i] < 128 ? key[i] : '?');
            const char* b = s->profileUsed ? " (per-microphone)" : " (global: this microphone has no profile key)";
            for (int i = 0; b[i] && n < 415; i++) line[n++] = b[i];
            line[n] = 0;
            ApoLogText(line);
        }
        LoadSnapFrom(key, s);
        s->vstOn = ReadApoDword(L"VstHostOn", 0) == 1;
        /* 1.7.3.48: the wait budget he can set. Read as a signed int so an absent value (-1) and a zero both come out as
           automatic, and clamped here rather than in the app: the registry is writable by anything. */
        s->waitMs = (DWORD)mmchain_wait_ms(ReadApoDword(L"VstWaitMs", 0xFFFFFFFFu));
        s->endpointOff = 0; s->profileUsed = key == OWNAPO_KEY ? 0 : 1;
    }
    void ApplyFields(const Snap& sn) {
        m_safeMode = sn.safe != 0; m_params = sn.params; m_set = sn.set; m_chainOn = sn.chainOn != 0; m_mono = sn.mono != 0;
        m_wl = sn.wl; m_wr = sn.wr; m_demo = sn.demo; m_endpointOff = sn.endpointOff != 0; m_profileUsed = sn.profileUsed != 0;
        m_waitMs = sn.waitMs;
        m_neural = sn.neural != 0;
        m_neuralSplit = sn.neuralSplit != 0 ? 1 : 0;
        m_neuralMix = sn.neuralMix;
    }
    // Live reload: a worker thread (never the sound thread) re-reads the registry twice a second; when something changed it publishes the new
    // settings, and the sound thread picks them up at the start of its next block (seqlock: an odd number means "being written").
    static DWORD WINAPI WorkerMain(LPVOID p) { static_cast<MicTuneAPO*>(p)->Worker(); return 0; }
    void Worker() {
        /* 1.7.3.43: the heartbeat starts at 1 and only the active microphone writes it. Every instance used to write it,
           including one for a microphone that is not the active one and with VST switched off, so two installed filters
           overwrote each other's number and it proved only that some worker was alive; and its first value was 0, which
           reads exactly like a worker that never started. */
        DWORD ticks = 1;
        bool first = true;
        /* 1.7.3.40: the first step runs at once. It used to wait 500 ms, which meant no host had loaded a plugin yet when
           the engine asked for the stream's latency, so the chain's delay could be reported as zero for that stream. */
        while (first || WaitForSingleObject(m_stopEv, 500) == WAIT_TIMEOUT) {
            /* 1.7.3.46: a stream ended and none came back inside the warm window: close the hosts and exit, so a warm
               host can never stay alive for ever. */
            if (m_warmState == 1 && mmvl_warm_expired(GetTickCount(), m_noStreamAt)) {
                /* the compare-exchange is what makes this safe: if a stream started in the same instant, the lock has
                   already put the state back to 0 and this worker carries on instead of closing under it. */
                if (InterlockedCompareExchange(&m_warmState, 2, 1) == 1) {
                    ApoLog("no stream came back inside the warm window, so the VST worker closes its hosts and exits (ms with no stream)", (DWORD)(GetTickCount() - m_noStreamAt));
#ifdef MM_PROBE_SLOW_CLOSE_MS
                    /* test only (like MM_PROBE_TORN): a close that takes longer than a short wait, so a stream that
                       starts while this worker is on its way out can be driven. Never defined for a release build. */
                    Sleep(MM_PROBE_SLOW_CLOSE_MS);
#endif
                    break;
                }
            }
            Snap t; LoadSnap(&t);
            /* 1.7.3.44: the first step of EVERY worker publishes, whether or not the snapshot differs from the last one.
               StartWorker resets m_stageSeq and m_seenSeq, but m_last still holds the previous worker's snapshot, so
               after a re-lock the new worker saw "no change", published nothing, and TakeNewSettings then returned for
               ever on q == m_seenSeq: the filter kept whatever settings it had, or none at all if the re-lock came
               before the first publication, and every stage stayed neutral. */
            if (first || memcmp(&t, &m_last, sizeof t) != 0) {
                first = false;
                m_last = t;
                InterlockedIncrement(&m_stageSeq);  // odd: writing
                m_stage = t;
                InterlockedIncrement(&m_stageSeq);  // even: published
                ApoLog("settings changed, live reload; safe / stages / endpoint off / profile used", t.safe, t.stages, t.endpointOff, t.profileUsed);
            }
            VstWorkerStep(t);
            /* 1.7.3.43: a heartbeat. LiveVstState 0 with VST switched on used to be ambiguous: it could mean the chain was
               off or that the worker had never run at all. This number only moves while the worker is alive. */
            /* 1.7.3.43: only while the chain is on, and only from the filter for the active microphone. It used to be
               written twice a second for the life of the filter, with VST off too, which is an HKLM write every 500 ms
               for nothing. Initialize zeroes it, so 0 with VST on still means "never started". */
            /* 1.7.3.46: 1 = the hosts are being kept warm with no stream (the next stream reuses them), 0 = a stream is
               live, so diagnose can say whether a host was reused or reloaded. Gated exactly like the heartbeat above:
               with two installed filters the inactive microphone's worker would otherwise write 1 over the active one's
               0, and it is an HKLM write every 500 ms for nothing. */
            if (m_vstOn && !m_endpointOff) {
                LiveSet(L"LiveVstWorkerTicks", (DWORD)ticks);
                LiveSet(L"LiveVstWarm", m_warmState ? 1 : 0);
            }
            /* 1.7.3.47: the answer times, per slot, published and cleared every ten seconds (the worker loops about
               twice a second). Approximate by construction: 32 buckets, and a percentile is reported as that bucket's
               upper bound, so diagnose and the window must say "about". */
            if ((ticks % 20) == 0 && m_vstOn && !m_endpointOff) {
                for (int i = 0; i < 4; i++) {
                    wchar_t nm[40];
                    MMVStats snap; mmvs_take(&m_vst[i].ans, &snap);   /* one pass: what was counted, and empty again */
                    _snwprintf(nm, 40, L"LiveVstP50Slot%d", i + 1); LiveSet(nm, mmvs_percentile(&snap, 50));
                    _snwprintf(nm, 40, L"LiveVstP99Slot%d", i + 1); LiveSet(nm, mmvs_percentile(&snap, 99));
                    /* 1.7.3.47: the misses in THIS ten seconds, not the life of the slot, and split the way the chain
                       already tells them apart: a block the plugin answered too late for, and a block that could not be
                       handed over at all because the host was still on the one before (vc.inFlight counts exactly that).
                       No new timing and no new counter on the sound thread: these are the client's own counts. */
                    VstSlotState& w = m_vst[i];
                    DWORD tot = w.vc.totalMisses, busy = w.vc.inFlight;
                    DWORD lateNow = tot >= busy ? tot - busy : 0;
                    DWORD dMiss = mmchain_delta(tot, w.lastMissPub);
                    DWORD dLate = mmchain_delta(lateNow, w.lastLatePub);
                    DWORD dBusy = mmchain_delta(busy, w.lastBusyPub);
                    w.lastMissPub = tot; w.lastLatePub = lateNow; w.lastBusyPub = busy;
                    _snwprintf(nm, 40, L"LiveVstMissSlot%d", i + 1); LiveSet(nm, dMiss);
                    _snwprintf(nm, 40, L"LiveVstLateSlot%d", i + 1); LiveSet(nm, dLate);
                    _snwprintf(nm, 40, L"LiveVstBusySlot%d", i + 1); LiveSet(nm, dBusy);
                }
                /* 1.7.3.48: the budget really in use, and how many slots it was shared between, so the window can name the
                   split for the setting he has instead of a sentence that would go stale. */

            }
            /* 1.7.3.48: the budget in force, published every two seconds rather than with the ten-second figures. The window
               polls once a second and the filter applies a change in about half a second, so a ten-second figure told him a
               change had not been picked up long after it had. */
            if ((ticks % 4) == 0 && m_vstOn && !m_endpointOff) {
                LiveSet(L"LiveVstWaitMsEff", m_waitEff);
                LiveSet(L"LiveVstWaitMsSet", m_waitMs);
                LiveSet(L"LiveVstRunning", m_running);
            }
            if ((++ticks % 4) == 0 && m_blocks && !m_endpointOff) {  // only the active microphone reports, so two installed filters never fight over the Live values  // every ~2 s, off the sound thread
                LiveSet(L"LiveBlocks", m_blocks); LiveSet(L"LivePeakInX1000", (DWORD)(m_peakIn * 1000)); LiveSet(L"LivePeakOutX1000", (DWORD)(m_peakOut * 1000)); LiveSet(L"LiveFallbacks", m_fallbacks);
                /* 1.7.3.56: the stage figures and the block-time figures are published HERE, every two seconds, not only at
                   UnlockForProcess. 1.7.3.55 wrote them once, when the stream stopped, so a log taken while he was hearing
                   the filter described the last stream that had ENDED. That is what made LiveNeural read 0 in his log while
                   he was hearing suppression: the field was stale, not the stage. */
                LiveSet(L"LiveNeural", m_neural ? 1 : 0);
                /* 1.7.3.56: three separate facts, because every confusion on 23 Dec was between them.
                   LiveNeural        what the filter was last TOLD (the loaded setting)
                   LiveNeuralRunning what the neural stage is doing on the sound thread right now
                   LiveLoadedOn/Neural the values this instance actually loaded, which can differ from the registry now */
                LiveSet(L"LiveNeuralRunning", mmnr_active(&m_nr) ? 1 : 0);
                LiveSet(L"LiveLoadedNeural", m_neural ? 1 : 0);
                LiveSet(L"LiveLoadedOn", m_params.on ? 1 : 0);
                LiveSet(L"LiveProfileUsed", m_profileUsed ? 1 : 0);
                LiveSet(L"LiveNeuralDelay", m_neural ? m_neuralDelay : 0);
                LiveSet(L"LiveNeuralNoiseDbX10", (DWORD)(m_params.noise_db * 10.0 + 0.5));
                LiveSet(L"LiveNeuralSplit", m_neuralSplit);
                LiveSet(L"LiveNeuralMix", m_neuralMix);
                LiveSet(L"LivePeriodUs", (DWORD)(m_periodUs + 0.5));
                LiveSet(L"LiveBlockCount", m_blocks);
                LiveSet(L"LiveWorstBlockUs", (DWORD)(m_worstBlockUs + 0.5));
                LiveSet(L"LiveWorstChainUs", (DWORD)(m_worstChainUs + 0.5));
                LiveSet(L"LiveSlowBlocks", m_slowBlocks);
                LiveSet(L"LiveBlocksRecent", m_recentBlocks);
                LiveSet(L"LiveWorstBlockRecentUs", (DWORD)(m_recentWorstBlockUs + 0.5));
                LiveSet(L"LiveWorstChainRecentUs", (DWORD)(m_recentWorstChainUs + 0.5));
                LiveSet(L"LiveSlowBlocksRecent", m_recentSlowBlocks);
                m_recentWorstBlockUs = 0.0; m_recentWorstChainUs = 0.0; m_recentSlowBlocks = 0; m_recentBlocks = 0;
                { DWORD blocks = 0, misses = 0; for (int i = 0; i < 4; i++) { blocks += m_vst[i].blockSum + m_vst[i].vc.blocks; misses += m_vst[i].missSum + m_vst[i].vc.totalMisses; }
                  LiveSet(L"LiveVstBlocks", blocks); LiveSet(L"LiveVstMisses", misses); }
#if MM_CHAIN_HUM_MODE != 1
                // 1.7.3.25: what the hum canceler is doing. Read off the sound thread's own state (plain reads of
                // numbers it writes; nothing here touches the sound), so diagnose can say whether it is on, whether
                // it has locked, how much it is taking out and where it has the mains frequency.
                if (!m_passthrough) {
                    DWORD st = m_chain.hum.n <= 0 ? 0 : (m_chain.hum.converged ? 2 : 1);
                    double att = m_chain.hum.atten_db; if (att < 0) att = 0; if (att > 120) att = 120;
                    double f = m_chain.hum.f0; if (f < 0) f = 0; if (f > 200) f = 200;
                    LiveSet(L"LiveHumCancelState", st);
                    LiveSet(L"LiveHumCancelAttenDbX10", (DWORD)(att * 10.0 + 0.5));
                    LiveSet(L"LiveHumCancelF0X100", (DWORD)(f * 100.0 + 0.5));
                    LiveSet(L"LiveHumCancelHarmonics", (DWORD)m_chain.hum.n);
                }
#endif
            }
        }
        /* 1.7.3.43: when this worker really does end, the window must not go on showing a chain that is no longer there. */
        for (int i = 0; i < 4; i++) if (m_vst[i].lastLive != 0) {
            m_vst[i].lastLive = 0; wchar_t nm[32]; _snwprintf(nm, 32, L"LiveVstSlot%d", i + 1); LiveSet(nm, 0);
        }
        VstState(0);
        if (m_vstOn && !m_endpointOff) LiveSet(L"LiveVstWarm", 0);   /* 1.7.3.46: the hosts are closed now, so the warm state must not be left showing */
        LiveSet(L"LiveVstWaitMsEff", 0); LiveSet(L"LiveVstWaitMsSet", 0); LiveSet(L"LiveVstRunning", 0);   /* 1.7.3.48: no chain, no figures */
        VstCloseAll();
        if (m_workerDone) SetEvent(m_workerDone);   // 1.7.3.40: the last thing the worker does
    }
    // ----- 1.7.3.35: the VST chain. Up to four plugins, each one in its own process, run in the order the app writes. -----
    // Live state for the app and diagnose: LiveVstState 0 = off, 1 = a slot in the chain is running, 3 = a slot is
    // between tries (its host exited or it missed too many blocks, a new try follows), 4 = a slot could not start,
    // 5 = a slot stopped for good after three crashes (1.7.3.43), 6 = a slot's host could not run at all, usually
    // because it is from another build (1.7.3.43). LiveVstSlots = slots in the chain.
    struct VstSlotState {
        MMVLShared* sh; MMVLClient vc; HANDLE map, req, done, proc;
        /* 1.7.3.40: ready is the slot guard's open flag and busy is its count, used by mm_slot_guard.h. The sound thread
           counts itself in before it reads ready, and the worker clears ready before it reads busy, so the shared memory
           can never be unmapped under the sound thread. */
        volatile LONG ready, busy;
        /* 1.7.3.43: the crash count and the late count are kept apart (apo/mm_vst_slot.h). tries was one number for
           both, which is what let three late-block episodes, or three host watchdog exits, stop a plugin that had never
           faulted. openFails is the third, separate count: a host that could not be started at all. All three live in
           MMSlotCounts, so the same clear and the same healthy run reset them together. */
        MMSlotCounts counts;
        DWORD state, retryAt, okTicks, missSum, blockSum; int delay;
        DWORD lastMissPub, lastLatePub, lastBusyPub;   /* 1.7.3.47: the counts as they were at the last publish, so the
                                                          window shows this window and not the life of the slot */
        DWORD lastReopen = 0, reopenSkipped = 0;   // 1.7.3.41: the clean reopen is rate limited
        DWORD waitFrom = 0;                        // 1.7.3.41: when this slot started waiting for the host to report ready
        DWORD lastLive = 0xFFFFFFFF;               // 1.7.3.41: the state last published as LiveVstSlot<n>
        volatile LONG resync;   // 1.7.3.40: set by the sound thread when a slot missed and then answered: reopen it clean
        MMVStats ans;           // 1.7.3.47: how long this slot's answers really take, counted by the sound thread
        VstSlotState() : sh(0), map(0), req(0), done(0), proc(0), ready(0), busy(0), state(0), retryAt(0), okTicks(0),
                         missSum(0), blockSum(0), delay(0), resync(0),
                         lastMissPub(0), lastLatePub(0), lastBusyPub(0) { mmvl_client_reset(&vc); mmslot_clear(&counts); mmvs_reset(&ans); }
    };
    VstSlotState m_vst[4];
    volatile LONG m_vstBusy = 0;
    bool m_vstOn = false;
    /* 1.7.3.48: the wait budget in force. m_waitMs is what he set (0 = automatic), written by the worker; m_waitEff and
       m_running are written by the sound thread once a block and published by the worker, the same way as the peak
       levels, so the window and diagnose can say what is really in use and how it is shared out. */
    DWORD m_waitMs = MMCHAIN_WAIT_AUTO;
    volatile DWORD m_waitEff = 0;
    volatile DWORD m_running = 0;
    /* 1.7.3.40: the chain's order is published as ONE 32-bit word, one byte per place (slot 1..4, zero ends it), so the
       sound thread reads a whole order with a single atomic load. Before this the worker rewrote an int array every step
       while the sound thread walked it, and a block could be run in a half-updated order or through a slot twice: that is
       a click every time the worker stepped. */
    volatile LONG m_vstChainWord = 0;
    bool m_vstSlotOn[4];
    wchar_t m_vstPlugin[4][MAX_PATH];
    int m_vstCountSeen = -1;
    bool m_vstChainOk = false;   // 1.7.3.43: did the last VstChain read work? A failed one keeps the order already in use
    DWORD m_vstReloadSeen[4] = { 0xFFFFFFFFu, 0xFFFFFFFFu, 0xFFFFFFFFu, 0xFFFFFFFFu };   // 1.7.3.43: the reload sequence last seen
    wchar_t m_vstPluginSeen[4][MAX_PATH];                                               // 1.7.3.43: the plugin name last seen
    static int ChainDecode(LONG w, int* order) { int n = 0; for (int k = 0; k < 4; k++) { int b = (w >> (8 * k)) & 0xFF; if (!b || b > 4) break; order[n++] = b - 1; } return n; }
    int ChainNow(int* order) { return ChainDecode(InterlockedCompareExchange(&m_vstChainWord, 0, 0), order); }
    /* 1.7.3.41: "is this slot running?", asked under the slot guard. It reads the shared block, so it must be the
       counted-in kind of read (mmguard_with), not a bare mmguard_load followed by a dereference: the worker could close
       and unmap the block in between. */
    static int SlotRunning(void* p) { VstSlotState* v = (VstSlotState*)p; return v->sh && !v->vc.failed && v->sh->hostReady ? 1 : 0; }
    // 1.7.3.40: the sound thread never blocks on a kernel timer. WaitForSingleObject with a 1 ms timeout waits for the
    // next timer tick when it expires, which is up to 15.6 ms at the default resolution: one late answer stalled the
    // audio thread past its own block and the stream underran (heard as crackle, and with a chain there are four chances
    // per block instead of one). The answer is now polled with a zero timeout inside a budget measured by the performance
    // counter, so the audio thread can never be held longer than that budget.
    static LONGLONG QpcFreq() { static LONGLONG f = 0; if (!f) { LARGE_INTEGER q; QueryPerformanceFrequency(&q); f = q.QuadPart ? q.QuadPart : 10000000; } return f; }
    static LONGLONG QpcNow() { LARGE_INTEGER q; QueryPerformanceCounter(&q); return q.QuadPart; }
    static void VstPollDone(HANDLE done, LONGLONG until) {
        int spin = 0;
        for (;;) {
            if (WaitForSingleObject(done, 0) == WAIT_OBJECT_0) return;
            if (QpcNow() >= until) return;
            if ((++spin & 63) == 0) Sleep(0);   // let the host process have the core; no timer involved
            else YieldProcessor();
        }
    }
    void VstState(DWORD st) { static DWORD last = 0xFFFFFFFF; if (st != last) { last = st; LiveSet(L"LiveVstState", st); ApoLog("VST chain state (0 off, 1 running, 3 a slot is between tries, 4 a slot could not start, 5 a slot stopped for good, 6 a slot's host could not run)", st); } }

    // 1.7.3.35: which host can load this plugin. The file's own PE header says it: 0x14c is 32-bit, 0x8664 is 64-bit.
    // A 32-bit plugin in a 64-bit host simply fails to load, so the bitness has to be read before the host is started.
    static bool PluginIs32(const wchar_t* name) {
        /* 1.7.3.40: the app stores only the file name, so it has to be looked up where the host looks for it. Opened as a
           bare name it was resolved against the audio service's own directory, failed, and a 32-bit plugin was handed to
           the 64-bit host, which cannot load it. */
        wchar_t file[MAX_PATH];
        _snwprintf(file, MAX_PATH, L"C:\\ProgramData\\MicTune\\plugins\\%ls", name);
        HANDLE f = CreateFileW(file, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
        /* 1.7.3.40: a file that cannot be opened says so in the log. It used to answer "64-bit" in silence, which is the one
           answer that cannot work for a 32-bit plugin. */
        if (f == INVALID_HANDLE_VALUE) { ApoLog("VST chain: could not open the plugin file to read its header; assuming 64-bit", GetLastError()); return false; }
        unsigned char h[0x40]; DWORD got = 0;
        bool ok = ReadFile(f, h, sizeof h, &got, 0) && got >= 0x40;
        DWORD lfanew = ok ? ((DWORD)h[0x3C] | ((DWORD)h[0x3D] << 8) | ((DWORD)h[0x3E] << 16) | ((DWORD)h[0x3F] << 24)) : 0;
        unsigned short machine = 0;
        if (ok && lfanew > 0 && lfanew < 0x1000) {
            LARGE_INTEGER pos; pos.QuadPart = (LONGLONG)lfanew + 4; SetFilePointerEx(f, pos, 0, FILE_BEGIN);
            unsigned char m[2];
            if (ReadFile(f, m, 2, &got, 0) && got == 2) machine = (unsigned short)(m[0] | (m[1] << 8));
        }
        CloseHandle(f);
        /* 1.7.3.43: the answer itself comes from apo/mm_host_pick.h, which tests-linux/host_pick_test.c checks, and it is
           logged so a 32-bit plugin can be told apart from a 64-bit one in the filter log without guessing. */
        ApoLog(mmhost_is32(machine) ? "VST chain: the plugin is 32-bit, so MicTuneVstHost32.exe is needed"
                                    : "VST chain: the plugin reads as 64-bit, so MicTuneVstHost.exe is needed", machine);
        return mmhost_is32(machine) != 0;
    }

    // worker thread: the chain's order, which slots are on, and each slot's plugin file
    void VstReadChain() {
        wchar_t buf[128]; int order[4]; int n = 0;
        bool chainRead = ReadApoStr(L"VstChain", buf, 128) != 0;
        if (chainRead && buf[0]) {
            const wchar_t* p = buf;
            while (*p && n < 4) {
                while (*p == L' ' || *p == L',') p++;
                if (*p < L'1' || *p > L'4') break;
                int v = *p - L'1'; bool dup = false;
                for (int k = 0; k < n; k++) if (order[k] == v) dup = true;
                if (!dup) order[n++] = v;
                while (*p && *p != L',') p++;
            }
        } else if (chainRead || !m_vstChainOk) {
            order[0] = 0; n = 1;   // an older app writes only VstPlugin: that is slot 1
        } else {
            /* 1.7.3.43: the read failed, but it has worked before, so this is a registry hiccup and not an empty chain.
               Collapsing to slot 1 here made slots 2 to 4 unwanted for a step, which closed them and cleared their
               counts, a give-up included. The order the chain already has is kept instead. */
            n = -1;
        }
        m_vstChainOk = chainRead;
        if (n >= 0) {
            LONG word = 0;
            for (int k = 0; k < n; k++) word |= (LONG)(order[k] + 1) << (8 * k);
            InterlockedExchange(&m_vstChainWord, word);
        }
        for (int k = 0; k < 4; k++) {
            wchar_t nm[32];
            _snwprintf(nm, 32, L"VstSlotOn%d", k + 1);
            m_vstSlotOn[k] = ReadApoDword(nm, 1) != 0;      // a slot in the chain is on unless it says otherwise
            _snwprintf(nm, 32, L"VstPlugin%d", k + 1);
            /* 1.7.3.43: read into a scratch name and copy it in only when the read worked. ReadApoStr empties the buffer
               before it tries, so a registry hiccup used to leave the name empty for one step: the slot looked unwanted,
               was closed, and its crash count was cleared, which could wipe a give-up. The name is kept on a failed read. */
            { wchar_t got[MAX_PATH];
              bool have = ReadApoStr(nm, got, MAX_PATH) != 0;
              if (!have && k == 0) have = ReadApoStr(L"VstPlugin", got, MAX_PATH) != 0;   // the old single-plugin value
              if (have) wcscpy(m_vstPlugin[k], got);
            }
            /* 1.7.3.43: the app's Try again writes VstReloadSeq<n> and choosing a plugin writes VstPlugin<n>, and before
               this neither reached a slot that had given up: the host reads the sequence itself, but the count that keeps
               a slot closed lives here, so the slot stayed closed for the rest of the session and the window's promise to
               try it once more was not kept. Both are watched for every slot; a change closes the slot and clears its
               count, so the next step opens it again with whatever the app has now. */
            { wchar_t rn[32]; _snwprintf(rn, 32, L"VstReloadSeq%d", k + 1);
              /* 0xFFFFFFFF as the fallback: a read that failed is skipped entirely. A plain 0 would look like a change
                 from any other value and would clear the slot's count on a registry hiccup. */
              DWORD seq = ReadApoDword(rn, 0xFFFFFFFFu);
              bool seen = m_vstReloadSeen[k] != 0xFFFFFFFFu;
              bool changed = seq != 0xFFFFFFFFu && (seq != m_vstReloadSeen[k] || wcscmp(m_vstPlugin[k], m_vstPluginSeen[k]) != 0);
              if (seq != 0xFFFFFFFFu) m_vstReloadSeen[k] = seq;
              wcscpy(m_vstPluginSeen[k], m_vstPlugin[k]);
              if (changed && seen) {
                  VstSlotState& v = m_vst[k];
                  if (v.ready || v.sh) VstClose(k);
                  mmslot_clear(&v.counts); v.okTicks = 0; v.retryAt = 0; v.state = 0; v.waitFrom = 0;
                  ApoLog("VST chain: the app asked for a slot to be tried again (Try again, or a new plugin), so its count is cleared and the slot is opened again", k + 1);
              }
            }
        }
    }
    bool VstSlotWanted(int slot) {
        if (!m_vstSlotOn[slot] || !m_vstPlugin[slot][0]) return false;
        int order[4]; int n = ChainNow(order);
        for (int k = 0; k < n; k++) if (order[k] == slot) return true;
        return false;
    }
    void VstCloseHandles(int i) {
        VstSlotState& v = m_vst[i];
        mmvs_reset(&v.ans);   /* 1.7.3.47: a new host is a new set of answer times */
        if (v.sh) { UnmapViewOfFile(v.sh); v.sh = 0; }
        if (v.proc) { CloseHandle(v.proc); v.proc = 0; }
        if (v.map) { CloseHandle(v.map); v.map = 0; }
        if (v.req) { CloseHandle(v.req); v.req = 0; }
        if (v.done) { CloseHandle(v.done); v.done = 0; }
        v.delay = 0;
    }
    bool VstOpen(int i) {
        VstSlotState& v = m_vst[i];
        wchar_t path[MAX_PATH + 40]; DWORD n = GetModuleFileNameW(g_self, path, MAX_PATH);
        if (!n || n >= MAX_PATH) return false;
        while (n && path[n - 1] != L'\\') n--;
        path[n] = 0;
        bool is32 = PluginIs32(m_vstPlugin[i]);
        wcscat(path, mmhost_exe(is32 ? 1 : 0));
        if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES) { ApoLog(is32 ? "VST chain: MicTuneVstHost32.exe not found beside the filter" : "VST chain: MicTuneVstHost.exe not found beside the filter"); return false; }
        SECURITY_ATTRIBUTES sa; sa.nLength = sizeof sa; sa.lpSecurityDescriptor = 0; sa.bInheritHandle = TRUE;
        v.map = CreateFileMappingW(INVALID_HANDLE_VALUE, &sa, PAGE_READWRITE, 0, (DWORD)sizeof(MMVLShared), 0);
        v.req = CreateEventW(&sa, FALSE, FALSE, 0); v.done = CreateEventW(&sa, FALSE, FALSE, 0);
        if (!v.map || !v.req || !v.done) { VstCloseHandles(i); return false; }
        v.sh = (MMVLShared*)MapViewOfFile(v.map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(MMVLShared));
        if (!v.sh) { VstCloseHandles(i); return false; }
        mmvl_init(v.sh);
        /* 1.7.3.43: -1 means "no host has touched this". A host from this build writes 0 as soon as it has checked the
           block, and 1 as its very last act; a host from an older build never writes it at all, so it stays -1 and a
           clean exit code of 0 still means "idle end", the 1.7.3.42 rule. That way a plugin calling exit(0) is only
           counted as a crash where the host could say so. */
        v.sh->cleanExit = -1;
        mmvl_client_reset(&v.vc); v.sh->sampleRate = (float)m_rate;
        // 1.7.3.33: the stream's real block size, before the host loads anything. A look-ahead limiter sizes its buffer
        // from it, and telling it 4096 when the stream runs 480 was 85 ms of delay instead of 10.
        v.sh->blockFrames = m_maxFrames;
        wchar_t cmd[MAX_PATH + 200];
        _snwprintf(cmd, sizeof cmd / sizeof cmd[0], L"\"%ls\" --link %llu %llu %llu %d", path,
                   (unsigned long long)(UINT_PTR)v.map, (unsigned long long)(UINT_PTR)v.req,
                   (unsigned long long)(UINT_PTR)v.done, i + 1);
        HANDLE list[3] = { v.map, v.req, v.done };
        SIZE_T sz = 0; InitializeProcThreadAttributeList(0, 1, 0, &sz);
        LPPROC_THREAD_ATTRIBUTE_LIST al = (LPPROC_THREAD_ATTRIBUTE_LIST)HeapAlloc(GetProcessHeap(), 0, sz);
        STARTUPINFOEXW si; memset(&si, 0, sizeof si); si.StartupInfo.cb = sizeof si;
        PROCESS_INFORMATION pi; memset(&pi, 0, sizeof pi);
        bool ok = al && InitializeProcThreadAttributeList(al, 1, 0, &sz) && UpdateProcThreadAttribute(al, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST, list, sizeof list, 0, 0);
        si.lpAttributeList = al;
        // only these three handles are inherited. Each slot is a plain process of its own, so a plugin that crashes
        // takes nothing else down and cannot touch another slot's block.
        ok = ok && CreateProcessW(path, cmd, 0, 0, TRUE, EXTENDED_STARTUPINFO_PRESENT | CREATE_NO_WINDOW, 0, 0, &si.StartupInfo, &pi);
        if (al) { DeleteProcThreadAttributeList(al); HeapFree(GetProcessHeap(), 0, al); }
        if (!ok) { ApoLog("VST chain: could not start the host for a slot; error", GetLastError()); VstCloseHandles(i); return false; }
        CloseHandle(pi.hThread); v.proc = pi.hProcess;
        InterlockedExchange(&v.ready, 1);
        ApoLog(is32 ? "VST chain: started MicTuneVstHost32.exe" : "VST chain: started MicTuneVstHost.exe", i + 1);
        return true;
    }
    static void VstSleeper(int ms) { Sleep(ms); }
    // worker thread only. 1.7.3.40: the guard decides when the shared memory may go, never a guessed delay.
    void VstClose(int i) {
        VstSlotState& v = m_vst[i];
        if (!mmguard_close(&v.ready, &v.busy, 100, VstSleeper)) {
            /* The sound thread is still inside. Leave everything in place: the next step tries again, and the slot simply
               answers nothing until it does. Unmapping now is what could take audiodg down. */
            ApoLog("VST chain: a slot was still in use, so it is left alone until the next step");
            return;
        }
        if (v.sh) { v.sh->shutdown = 1; if (v.req) SetEvent(v.req); }
        if (v.proc) { if (WaitForSingleObject(v.proc, 1500) != WAIT_OBJECT_0) TerminateProcess(v.proc, 1); }
        VstCloseHandles(i);
        v.state = 0;
    }
    /* 1.7.3.40: closing every slot used to take up to 100 ms + 1500 ms per slot, 6.4 s for four, while StopWorker only
       waited 3 s: the object could be destroyed under the worker. Now all four are asked to stop first, the guard is
       checked for all of them at once, and the processes get one shared deadline. */
    void VstCloseAll() {
        for (int i = 0; i < 4; i++) {
            VstSlotState& v = m_vst[i];
            mmguard_store(&v.ready, 0);
            if (v.sh) { v.sh->shutdown = 1; if (v.req) SetEvent(v.req); }
        }
        for (int k = 0; k < 100; k++) {
            bool any = false;
            for (int i = 0; i < 4; i++) if (mmguard_load(&m_vst[i].busy) != 0) any = true;
            if (!any) break;
            Sleep(1);
        }
        DWORD end = GetTickCount() + 1500;
        for (int i = 0; i < 4; i++) {
            VstSlotState& v = m_vst[i];
            if (!v.proc) { if (mmguard_load(&v.busy) == 0) VstCloseHandles(i); continue; }
            LONG left = (LONG)(end - GetTickCount());
            if (WaitForSingleObject(v.proc, left > 0 ? (DWORD)left : 0) != WAIT_OBJECT_0) TerminateProcess(v.proc, 1);
            if (mmguard_load(&v.busy) == 0) VstCloseHandles(i);
        }
    }
    void VstWorkerStep(const Snap& t) {
        bool want = t.vstOn && !t.endpointOff && !t.safe && !m_passthrough;
        m_vstOn = want;
        if (!want) {
            if (m_vstCountSeen >= 0 || m_vst[0].sh || m_vst[0].ready) VstCloseAll();
            m_vstCountSeen = -1; for (int i = 0; i < 4; i++) { mmslot_clear(&m_vst[i].counts); m_vst[i].okTicks = 0; m_vst[i].retryAt = 0; }
            /* 1.7.3.41: with the chain off, no slot has a state to report. Leaving the last one published made the window
               show a failure that is not happening. */
            for (int i = 0; i < 4; i++) if (m_vst[i].lastLive != 0) {
                m_vst[i].lastLive = 0;
                wchar_t nm[32]; _snwprintf(nm, 32, L"LiveVstSlot%d", i + 1); LiveSet(nm, 0);
            }
            VstState(0); return;
        }
        VstReadChain();
        int chainOrder[4]; int chainN = ChainNow(chainOrder);
        LiveSet(L"LiveVstSlots", (DWORD)chainN);
        int running = 0, gaveUp = 0, couldNot = 0, stopped = 0;   // 1.7.3.43: stopped = gave up for good (state 5)
        for (int i = 0; i < 4; i++) {
            VstSlotState& v = m_vst[i];
            if (!VstSlotWanted(i)) {
                if (v.ready || v.sh) VstClose(i);
                mmslot_clear(&v.counts); v.okTicks = 0; v.retryAt = 0; v.state = 0; v.waitFrom = 0;
                /* 1.7.3.41: a slot that is not wanted must not keep its last failure published, or the window promises
                   a retry that will never come. */
                if (v.lastLive != 0) { v.lastLive = 0; wchar_t nm[32]; _snwprintf(nm, 32, L"LiveVstSlot%d", i + 1); LiveSet(nm, 0); }
                continue;
            }
            if (v.ready && InterlockedExchange(&v.resync, 0)) {
                /* 1.7.3.40: this slot missed at least one block and then answered, so its own delay line is a block behind
                   what the chain is feeding it. Reopening it reloads the plugin clean instead of letting stale audio reach
                   the output for the rest of the stream.
                   1.7.3.41: at most one reopen per ReopenMinMs. One missed block is enough to ask for this, and the host
                   clears its ready flag for a whole parameter-apply block, so arrowing through the parameter list could
                   unload and reload the plugin about one time in ten. A slot that keeps missing is already handled by the
                   failed/miss rule just below, which keeps it dry and retries on its own schedule. */
                DWORD nowT = GetTickCount();
                v.missSum += v.vc.totalMisses; v.blockSum += v.vc.blocks;
                if (v.lastReopen && nowT - v.lastReopen < ReopenMinMs) {
                    if (!v.reopenSkipped) { v.reopenSkipped = 1; ApoLog("VST chain: a slot missed a block again, so the clean reopen is held back to one per 30 s", v.vc.totalMisses); }
                    continue;
                }
                ApoLog("VST chain: a slot missed a block and then answered, so it is reopened clean", v.vc.totalMisses);
                v.lastReopen = nowT ? nowT : 1; v.reopenSkipped = 0;
                VstClose(i); mmslot_clear(&v.counts); v.okTicks = 0; v.retryAt = 0; v.state = 0;
                continue;
            }
            if (v.ready) {
                bool dead = v.proc && WaitForSingleObject(v.proc, 0) == WAIT_OBJECT_0;
                if (dead || v.vc.failed) {
                    /* 1.7.3.43: the sound is contained (the host is its own process, and this slot keeps the dry sound), but
                       the restarts used to go on for ever. The count and the give-up now live in apo/mm_vst_slot.h, which
                       tests-linux/vst_slot_test.c drives over a simulated minute.
                       The review of the first cut found two things wrong here, both now fixed by that header:
                        - the give-up wrote 0xFFFFFFFF into retryAt as a "never", and the retry test treats that as a time
                          that has already passed, so the slot reopened on the very next step (55 host starts in 60 s).
                        - late blocks and a host process exiting went through one counter, so three late episodes inside a
                          minute of clean running stopped a plugin that had never faulted. Only a real process exit counts
                          toward MMCHAIN_CRASH_LIMIT now; late blocks keep their own count and their own ladder. */
                    DWORD nowT = GetTickCount();
                    /* 1.7.3.43: a host that ended itself is not a crash. The host has a designed self-exit: it returns 0
                       when the filter has sent it no block for 4 s (apo/MicTuneVstHost.c, the heartbeat watchdog, then
                       MarkCleanEnd). Silence on the microphone, a paused stream or push-to-talk between transmissions is
                       enough, and counting those as crashes stopped a healthy plugin for good. A crash leaves through the
                       host's unhandled-exception filter, so its exit code is not zero. */
                    int kind = MMSTOP_LATE;
                    DWORD code = 1;
                    if (dead) {
                        if (!GetExitCodeProcess(v.proc, &code)) code = 1;   // unknown: treat it as a crash, the cautious way
                        /* 1.7.3.43: exit code 0 alone is not proof of a clean end: a plugin that calls exit(0) from its own
                           code leaves with 0 as well, and counting that as an idle end would restart it every 3 s for the
                           whole session with nothing able to stop it. The host sets cleanExit as its last act, so a 0
                           without that flag is a plugin's own exit and is counted as a crash. */
                        /* 1 = the host ended itself, 0 = a plugin called exit(0), -1 = an older host that never wrote
                           the field, which keeps the 1.7.3.42 rule of "exit code 0 means it ended itself". */
                        int ce = v.sh ? v.sh->cleanExit : -1;
                        bool hostEndedItself = ce == 1 || ce == -1;
                        /* 1.7.3.43: exit code 3 or 4 is the host refusing the block it was given (no section, or a
                           version it does not speak), not a plugin crash. That is a SoundSetup that needs Setup run
                           again, and the plugin must not be blamed for it. */
                        kind = (code == 3 || code == 4) ? MMSTOP_REFUSED : ((code == 0 && hostEndedItself) ? MMSTOP_IDLE : MMSTOP_EXIT);
                    }
                    v.missSum += v.vc.totalMisses; v.blockSum += v.vc.blocks;
                    VstClose(i);
                    v.okTicks = 0;
                    /* the header is plain C and DWORD is not unsigned on every build, so the retry time goes through an
                       unsigned and is written back */
                    unsigned retry = v.retryAt;
                    int stop = mmslot_on_stop(&v.counts, kind, (unsigned)nowT, &retry);
                    v.retryAt = retry;
                    v.state = stop == 1 ? 5 : (stop == 2 ? 6 : 3);
                    if (stop == 2) {
                        ApoLog("VST chain: the VST host for a slot could not run, usually because it is from another build of SoundSetup than the filter; that slot is not tried again, and running Setup again puts a matching host in place (host exit code)", (DWORD)code);
                    } else if (stop == 1) {
                        ApoLog("VST chain: a slot's host has crashed three times without a minute of clean running between them, so that slot is stopped for good; untick and retick the slot, or choose the plugin again, to try it once more (crashes since the last clean minute)", v.counts.crashes);
                    } else {
                        ApoLog(kind == MMSTOP_IDLE ? "VST chain: a slot's host ended by itself, as it is built to, because no block reached it for 4 s (a stream that stopped running: paused, or nothing capturing); that is not counted as a crash, and a new try follows (ms from now)"
                                  : kind == MMSTOP_EXIT ? "VST chain: a slot's host crashed, that slot stays dry, a new try follows (ms from now)"
                                  : "VST chain: a slot had too many late blocks, that slot stays dry, a new try follows (ms from now)",
                               (LONG)(v.retryAt - nowT));
                    }
                } else if (!v.sh->hostReady) {
                    /* 1.7.3.41: the host process is alive but has not reported the plugin ready. A plugin that hangs
                       inside its own load left it that way for ever, and this counted as a running slot while the sound
                       went nowhere (LOW 14). After eight seconds the slot says it could not start instead of being
                       silently dry. */
                    DWORD nowT = GetTickCount() ? GetTickCount() : 1;
                    if (!v.waitFrom) v.waitFrom = nowT;
                    if (nowT - v.waitFrom > 8000 && v.state != 4) {
                        ApoLog("VST chain: the host for a slot has not reported the plugin ready, so that slot stays dry (ms waited)", nowT - v.waitFrom);
                        v.state = 4;
                    }
                } else {
                    v.waitFrom = 0;
                    v.sh->apoBeat++; v.state = 1; v.delay = v.sh->pluginDelay > 0 ? v.sh->pluginDelay : 0;
                    if (++v.okTicks >= MMSLOT_OK_TICKS) { v.okTicks = MMSLOT_OK_TICKS; mmslot_healthy(&v.counts, v.okTicks); }
                }
            } else if (v.sh || v.map || v.proc) {
                /* 1.7.3.41: the last close did not get the slot guard back, so this slot still owns its mapping and its
                   handles. Opening on top of them would overwrite the pointers and lose the old ones for good, which is
                   the leak the review found. The close is retried first and the open waits for it. */
                if (v.state != 4) ApoLog("VST chain: a slot is still closing, so the next try waits for it", 0);
                VstClose(i);
                v.retryAt = GetTickCount() + 1000;
                /* 1.7.3.43: a slot that has given up stays at 5 here. Writing 0 for this one step showed the window a
                   slot that is merely off, and the next step put 5 back. */
                if (!v.counts.gaveUp) v.state = 0;
            } else if (mmslot_may_open(&v.counts, (unsigned)GetTickCount(), (unsigned)v.retryAt)) {
                /* 1.7.3.43: a slot that gave up never reaches here (mmslot_may_open says no), so the retry time is only
                   ever a real time and there is no "never" marker to be read as one. */
                if (VstOpen(i)) { v.sh->apoBeat++; v.state = 1; v.waitFrom = 0; v.counts.openFails = 0; }   // 1.7.3.43: the host started, so the "could not start" count is over
                else {
                    /* a host that could not be started at all is not a crash: it never ran. Its own count, its own
                       "could not start" state after three tries, and a minute of clean running clears it like the others
                       (mmslot_healthy), so a slot that failed to open once does not carry that count for ever. */
                    unsigned retry = v.retryAt;
                    v.state = mmslot_on_open_fail(&v.counts, (unsigned)GetTickCount(), &retry);
                    v.retryAt = retry;
                }
            } else if (v.counts.gaveUp && v.state != 5) v.state = 5;
            /* 1.7.3.41: the app's only picture of a slot is the report file, and the host writes that when it loads the
               plugin, so a slot that failed while it was running still read as loaded. Each slot's live state goes into
               the registry here, on change only, and the app prefers it (Vst.SlotLiveState). */
            if (v.state != v.lastLive) {
                wchar_t nm[32];
                _snwprintf(nm, 32, L"LiveVstSlot%d", i + 1);
                v.lastLive = v.state;
                LiveSet(nm, v.state);
            }
            if (v.state == 1) running++; else if (v.state == 5) stopped++; else if (v.state == 3) gaveUp++; else if (v.state == 4 || v.state == 6) couldNot++;
        }
        m_vstCountSeen = chainN;
        VstState(running > 0 ? 1 : (couldNot > 0 ? 4 : (stopped > 0 ? 5 : (gaveUp > 0 ? 3 : 0))));
    }
    /* 1.7.3.46: how long a lock waits for a worker that has already taken the close. The exit path is about 1.6 s by
       construction (one shared VstCloseAll wait), so 5 s covers a close that is merely slow on a machine that has just
       started another stream, and refuses quickly when the host is genuinely wedged. It is NOT StopWaitMs: that 20 s is
       for the destructor, where nothing is waiting on the answer and a wedged host must not be given up on. */
    static const DWORD ReapWaitMs = 5000;
    /* 1.7.3.46: the one place a finished worker's handles are released, so no path can clear m_thread and leave the flags
       behind. Only call this when the worker really has finished (its done event is signalled). */
    void ReapWorker() {
        if (m_thread) CloseHandle(m_thread);
        m_thread = 0;
        if (m_stopEv) { CloseHandle(m_stopEv); m_stopEv = 0; }
        if (m_workerDone) { CloseHandle(m_workerDone); m_workerDone = 0; }
        m_workerClosing = false;
        m_reapPending = false;
    }
    /* 1.7.3.46: returns false only when a worker that had taken the close could not be replaced, so LockForProcess can
       refuse the stream instead of reporting one with nothing behind it. Every other path returns true, including the
       stuck case, which is 1.7.3.41's deliberate "stay dry and stay alive". */
    bool StartWorker() {
        /* 1.7.3.46: a worker that took the close and was not reaped yet. This is checked before anything else and it is
           independent of the warm state, so a retry after a refused lock either gets a fresh worker once the old one has
           finished, or is refused again. Without this the retry reads the warm state as 0 (the first attempt took it),
           falls through to "worker reused", and answers S_OK with a worker that is inside its exit path. */
        if (m_reapPending) {
            DWORD w = (m_thread && m_workerDone) ? WaitForSingleObject(m_workerDone, ReapWaitMs) : WAIT_OBJECT_0;
            ApoLog("a worker that took the close was still pending a reap, so this lock waited for it again (wait result)", w);
            if (w != WAIT_OBJECT_0) return false;
            ReapWorker();
        }
        /* 1.7.3.43: the stuck flag is checked before the thread handle. A worker that did not stop leaves m_thread set
           as well, and the old order returned on that first, so the "no second worker" note was never written and the
           object looked as if it had a worker. */
        if (m_workerStuck) {
            /* 1.7.3.41: never a second worker after one would not stop, and say so once instead of leaving a chain that
               is silently dead. The slots are published as "could not start" so the window shows it too. */
            if (!m_stuckNoted) {
                m_stuckNoted = true;
                ApoLog("VST chain: not started again, because the previous worker never stopped; the chain stays dry until the audio service restarts", 0);
            }
            for (int i = 0; i < 4; i++) if (m_vstPlugin[i][0]) {
                wchar_t nm[32]; _snwprintf(nm, 32, L"LiveVstSlot%d", i + 1); LiveSet(nm, 4);
            }
            VstState(4);
            return true;
        }
        /* 1.7.3.46: a worker that closed itself after the warm window has set its done event and left m_thread set, so it
           is reaped here rather than reused, and a fresh worker starts. m_workerClosing is the common case (this stream
           started while the window was running out, so the worker has already taken the close); the done-event check is
           the net for a worker that ended for any other reason.
           The worker has already committed to the close, so it will set its done event. The wait is ReapWaitMs, five
           seconds: enough for a close that is merely slow (the exit path is about 1.6 s by construction), short enough
           that a lock is not holding the audio engine while a wedged host is given up on. It is deliberately not the
           destructor's StopWaitMs. If even that is not enough, m_reapPending is set, this returns false and the caller
           refuses the lock; the next lock waits again and never reuses a worker that is on its way out. Returning true
           there is what would hand the engine a live stream with nothing behind it: the 1.7.3.43 shape on one stream. */
        if (m_thread && (m_workerClosing || (m_workerDone && WaitForSingleObject(m_workerDone, 0) == WAIT_OBJECT_0))) {
            DWORD w = WaitForSingleObject(m_workerDone, ReapWaitMs);
            ApoLog("the warm worker had closed itself, so it was waited for and a new one is started (wait result)", w);
            if (w != WAIT_OBJECT_0) {
                /* the state stays pending, so the next lock waits for it again instead of reusing a worker that is on its
                   way out. Two workers can never run at once: the slots are one array on the object (m_vst[4]), and the
                   old worker's VstCloseAll would shut down and terminate the hosts a new worker had just opened. */
                m_reapPending = true;
                ApoLog("the warm worker took the close and is still inside its exit path, so this lock is refused rather than reporting a stream that has no worker (wait result)", w);
                return false;
            }
            ReapWorker();
        }
        if (m_thread) {
            ApoLog("VST worker reused; the host was kept warm from the previous stream (ms left in the warm window)", 0);
            return true;
        }
        m_stageSeq = 0; m_seenSeq = 0;
        m_stopEv = CreateEventW(0, TRUE, FALSE, 0);
        m_workerDone = CreateEventW(0, TRUE, FALSE, 0);   // 1.7.3.40: set by the worker as its last act
        if (m_stopEv) {
            m_thread = CreateThread(0, 0, WorkerMain, this, 0, 0);
            if (m_thread) {
                SetThreadPriority(m_thread, THREAD_PRIORITY_BELOW_NORMAL);
                ApoLog("VST worker started; it stays warm for ms after a stream ends, then closes its hosts and exits", MMVL_WARM_MS);
            }
        }
        if (!m_thread && m_stopEv) { CloseHandle(m_stopEv); m_stopEv = 0; }
        return true;
    }
    /* 1.7.3.41: the bound has to be above the worker's worst case, and the result has to be looked at. The arithmetic, so
       the number can be checked: one VstWorkerStep can close all four slots (the not-wanted, the resync and the
       dead/failed branches each do), and one close is up to 100 ms of guard wait plus 1500 ms of process wait, so
       4 x 1.6 s = 6.4 s. VstCloseAll then asks all four to stop and gives the processes one shared 1.6 s. That is 8.0 s
       before any registry read, VstOpen or logging, so 20 s is comfortably above it.
       If it still has not come back, the handles stay open, the object is not freed (ReleaseInner leaks it deliberately),
       and no second worker may start: a leaked object is a smaller fault than freeing memory a running thread is still
       using. The cost of the bound is that the release Windows tears a stream down on can block for up to 20 s before
       giving up, which is the deliberate trade against that crash. */
    static const DWORD StopWaitMs = 20000;
    /* 1.7.3.43: a re-lock happens inside Windows' stream setup, so it may not hold the audio engine for 20 s. It gets
       2 s, and if the worker has not stopped by then the lock is refused and the old worker is left running: the stream
       carries on with it instead of the object being marked stuck for good over a teardown that was merely slow. */
    static const DWORD RelockStopMs = 2000;
    static const DWORD RelockGraceMs = 3000;   // 1.7.3.43: longer than the worker's worst-case exit path, which is one shared 1.6 s VstCloseAll plus the publishing around it
    static const DWORD ReopenMinMs = 30000;   // 1.7.3.41: a clean reopen costs a plugin load, so one per 30 s at most
    bool StopWorker(DWORD waitMs = StopWaitMs, bool markStuck = true) {
        if (!m_thread) return true;
        SetEvent(m_stopEv);
        /* 1.7.3.40: wait for the worker to say it is finished, not for a guessed time. The worker sets this last, after
           VstCloseAll, so nothing below can run while it is still inside the chain. */
        DWORD w = m_workerDone ? WaitForSingleObject(m_workerDone, waitMs) : WaitForSingleObject(m_thread, waitMs);
        if (w != WAIT_OBJECT_0) {
            if (markStuck) {
                m_workerStuck = true;
                ApoLog("the VST worker did not stop within the wait; its handles and buffers are kept and no new worker will start (wait result)", w);
            } else {
                /* 1.7.3.43: the stop request is withdrawn before returning. The event was set before the wait, and the
                   worker only leaves its loop when it sees it, so without this the worker that was still inside a step
                   would finish the step, exit and close the whole chain, and nothing would start another one: a locked
                   stream with no settings thread and no VST, while the window went on showing the chain as running. */
                if (m_stopEv) ResetEvent(m_stopEv);
                /* 1.7.3.43: withdrawing cannot recall a stop the worker has already taken. An idle worker sees the event
                   at once and is already inside its exit path (VstCloseAll alone is about 1.6 s), so it gets a bounded
                   grace to finish. If it does, the object is clean: the handles go, and the caller carries on with the
                   normal setup and a fresh worker. Only a worker still alive after both waits is refused. */
                bool ended = m_workerDone && WaitForSingleObject(m_workerDone, RelockGraceMs) == WAIT_OBJECT_0;
                if (ended) {
                    ReapWorker();
                    ApoLog("the VST worker finished while the short re-lock wait was running out; it had already taken the stop, so the object is clean and the stream is set up again with a new worker (ms of grace)", RelockGraceMs);
                    return true;
                }
                /* one last look: it may have finished between the grace running out and this line */
                if (m_workerDone && WaitForSingleObject(m_workerDone, 0) == WAIT_OBJECT_0) {
                    ReapWorker();
                    ApoLog("the VST worker finished just after the grace ran out; the object is clean and the stream is set up again with a new worker", 0);
                    return true;
                }
                ApoLog("the VST worker is still running after the short re-lock wait and the grace, so the stop request is withdrawn, it carries on, and this lock is refused (ms waited)", waitMs);
            }
            return false;
        }
        ReapWorker();
        return true;
    }
    // sound thread: take over settings the worker published (no I/O: only copies and filter maths)
    void TakeNewSettings() {
        LONG q = m_stageSeq;
        if (q == m_seenSeq || (q & 1)) return;
        Snap t = m_stage;
        if (m_stageSeq != q) return;  // being rewritten: try again next block
        m_seenSeq = q;
        ApplyFields(t);
        if (!m_passthrough) {
            for (UINT32 c = 0; c < m_channels && c < 8; c++) mmv_set(&m_voice[c], &m_params, m_rate);
            mm_chain_set(&m_chain, &m_set, (float)m_rate);
            /* 1.7.3.49: the neural switch, applied the way every other setting is: on the sound thread, at the top of a
               block. mmnr_set does no allocation; the model was created in LockForProcess. */
            { MMNrParams np; np.on = (int)m_neural; np.split = (int)m_neuralSplit; np.mix_pct = (int)m_neuralMix; mmnr_set(&m_nr, &np, m_rate, m_maxFrames); }
        }
    }
    // The object's own reference count. Windows reaches it through the inner unknown when the object is aggregated,
    // and through the object itself when it is not.
    HRESULT QueryInner(REFIID riid, void** ppv) {
        if (!ppv) return E_POINTER;
        for (UINT32 i = 0; i < m_faceCount; i++) {
            if (!(riid == m_face[i].iid)) continue;
            *ppv = m_face[i].ptr;
            // Aggregation rule: the inner unknown counts on this object, and every other interface counts on the outer
            // unknown, because that is where its Release goes. Counting them all here is what unbalances Windows' later
            // Release calls (1.5.4 crashed audiodg.exe that way).
            if (i == 0) AddRefInner(); else m_outer->AddRef();
            ApoLogIid("APO QueryInterface", riid, S_OK);
            return S_OK;
        }
        *ppv = 0;
        ApoLogIid("APO QueryInterface", riid, E_NOINTERFACE);
        return E_NOINTERFACE;
    }
    ULONG AddRefInner() { return (ULONG)InterlockedIncrement(&m_ref); }
    ULONG ReleaseInner() {
        long left = InterlockedDecrement(&m_ref);
        if (!left) {
            /* 1.7.3.41: never free the object while the chain worker is still inside it. Keeping m_scratch in the
               destructor was not enough: the destructor runs from this delete, so the object itself went anyway and the
               worker kept using "this", which is the audiodg crash this batch exists to remove. When the worker does not
               come back the object is leaked on purpose, with its reference count put back so no later Release frees it
               either. A leaked APO object is the smaller fault. */
            if (StopWorker()) delete this;
            else { InterlockedIncrement(&m_ref); ApoLog("APO object kept alive: its VST worker did not stop, so the object is not freed", 0); }
        }
        return (ULONG)(left > 0 ? left : 0);
    }
    // The other interfaces share one IUnknown, and it forwards to the outer unknown (or to the inner one when Windows
    // created the object unaggregated).
    STDMETHOD(QueryInterface)(REFIID riid, void** ppv) override { return m_outer->QueryInterface(riid, ppv); }
    STDMETHOD_(ULONG, AddRef)() override { return m_outer->AddRef(); }
    STDMETHOD_(ULONG, Release)() override { return m_outer->Release(); }

    // IAudioProcessingObject
    STDMETHOD(Reset)() override {
        // 1.7.2.2: Windows asks for a fresh state here. Restart the filters, so a state broken by a garbage
        // sample (or anything else) heals on a stream reset instead of lasting until a restart.
        if (!m_passthrough) {
            for (UINT32 c = 0; c < m_channels && c < 8; c++) { memset(&m_voice[c], 0, sizeof m_voice[c]); mmv_set(&m_voice[c], &m_params, m_rate); }
            m_voiceReady = true;
            // 1.7.3.25: this zeroes the hum canceler too (mm_chain_set rebuilds it from zero state), so a device
            // change or a stream restart starts it over instead of carrying a lock from the previous device.
            memset(&m_chain, 0, sizeof m_chain); mm_chain_set(&m_chain, &m_set, (float)m_rate);
            /* 1.7.3.49: the neural stage starts over too, so a stream that restarts does not carry the noise estimate of
               the room it was in a moment ago. Its buffers and the model's own state are cleared; the model itself is
               kept, because creating it allocates. */
            mmnr_clear(&m_nr);
        }
        return S_OK;
    }
    // 1.7.3.32: the real delay of the path, instead of the 0 this used to report. The chain always runs, so the
    // limiter's 1.5 ms lookahead is always in the path; the voice clean-up adds mmv_latency() while it is on or fading
    // out. Reported in 100 ns units, which is what Windows reads to line the microphone up with the rest of the graph.
    STDMETHOD(GetLatency)(HNSTIME* pTime) override {
        if (!pTime) return E_POINTER;
        *pTime = 0;
        if (m_passthrough || m_endpointOff) return S_OK;
        {
            int rate = m_rate > 0 ? (int)m_rate : 48000;
            int frames = m_chain.dyn.la > 0 ? m_chain.dyn.la : (int)(rate * 1.5 / 1000.0 + 0.5);
            /* 1.7.3.33 / 1.7.3.40: every plugin's own delay is part of the path, and it used to be reported as nothing
               at all. Each slot publishes its own, so the figure Windows is given is the sum of the chain. */
            /* 1.7.3.40: the delay comes from the worker's cached copy, not from the shared memory, so this cannot read a
               pointer the worker is unmapping (and it no longer has to take the slot guard to report a number). */
            { int order[4]; int n = ChainNow(order); for (int k = 0; k < n; k++) { int i = order[k]; int d = m_vst[i].delay; if (d > 0) frames += d; } }
            if (m_params.on || (m_voiceReady && mmv_active(&m_voice[0]))) {
                frames += (m_voiceReady && m_voice[0].configured) ? mmv_latency(&m_voice[0])
                          : (MMV_N - 1) + (m_params.declick ? MMV_CLICK_LOOKAHEAD : 0) + (int)(0.005 * rate);
            }
            /* 1.7.3.49: the neural suppressor's own delay, which is the model's frame (10 ms at 48 kHz) plus the
               resampler when the stream is not 48 kHz. Reported before the stage has been built too, from the same
               rule (mmnr_delay_for), so the engine is never told zero for a stream that will be delayed. */
            if (m_neural || mmnr_active(&m_nr)) {
                frames += m_nr.configured ? mmnr_latency(&m_nr) : mmnr_delay_for(m_rate, m_maxFrames);
            }
            *pTime = (HNSTIME)((long long)frames * 10000000LL / (long long)rate);
        }
        return S_OK;
    }
    // What Windows reads about the filter before it loads it: the class id, that it works in place, that both sides of a
    // connection must use the same rate and sample size, and which interfaces it answers.
    STDMETHOD(GetRegistrationProperties)(APO_REG_PROPERTIES** ppProps) override {
        ApoLog("GetRegistrationProperties called");
        if (!ppProps) return E_POINTER;
        APO_REG_PROPERTIES* props = (APO_REG_PROPERTIES*)CoTaskMemAlloc(sizeof(APO_REG_PROPERTIES));
        if (!props) return E_OUTOFMEMORY;
        memset(props, 0, sizeof *props);
        props->clsid = CLSID_MicTuneAPO;
        props->Flags = (APO_FLAG)(APO_FLAG_INPLACE | APO_FLAG_FRAMESPERSECOND_MUST_MATCH | APO_FLAG_BITSPERSAMPLE_MUST_MATCH);
        wcscpy(props->szFriendlyName, L"MicTune APO");
        wcscpy(props->szCopyrightInfo, L"Copyright (c) 2026 JC Fries Studio. All rights reserved.");
        // The minor version has to equal MinorVersion in the registration key the app writes (4): a mismatch may make
        // Windows drop the filter before Initialize.
        props->u32MajorVersion = 1;
        props->u32MinorVersion = 4;
        props->u32MinInputConnections = 1;  props->u32MaxInputConnections = 1;
        props->u32MinOutputConnections = 1; props->u32MaxOutputConnections = 1;
        // no limit: Windows makes one instance per stream, and a limit of 1 can break the capture graph
        props->u32MaxInstances = 0xFFFFFFFF;
        props->u32NumAPOInterfaces = 1;
        props->iidAPOInterfaceList[0] = IID_IAudioProcessingObject;
        *ppProps = props;
        return S_OK;
    }
    STDMETHOD(Initialize)(UINT32 cbDataSize, BYTE* pbyData) override {
        ApoLog("Initialize called; data size", cbDataSize);
        // 1.5.8: learn which microphone this instance sits on; the property store Windows hands the filter carries the
        // endpoint's own id. Any failure leaves m_myGuid
        // empty, and an empty m_myGuid means "act as active with the global settings": a failed read can never silence a microphone.
        DWORD epOk = 0, epA = 0, epB = 0;
        if (pbyData && cbDataSize >= sizeof(APOInitSystemEffects)) {
            APOInitSystemEffects* init = (APOInitSystemEffects*)pbyData;
            if (init->pAPOEndpointProperties) {
                PROPVARIANT var; PropVariantInit(&var);
                if (SUCCEEDED(init->pAPOEndpointProperties->GetValue(MT_PKEY_AudioEndpointGUID, &var)) && var.vt == VT_LPWSTR && var.pwszVal) {
                    int n = 0;
                    for (const wchar_t* t = var.pwszVal; *t && n < 70; t++) {
                        wchar_t c = *t;
                        if (c == L'{' || c == L'}') continue;
                        if (c >= L'A' && c <= L'Z') c = (wchar_t)(c + 32);
                        m_myGuid[n++] = c;
                    }
                    m_myGuid[n] = 0; epOk = 1;
                    // first 16 hex digits (no dashes) as two numbers, so the log can tell two microphones apart
                    int k = 0; for (int i = 0; m_myGuid[i] && k < 8; i++) if (m_myGuid[i] != L'-') { wchar_t c = m_myGuid[i]; epA = (epA << 4) | (c >= L'a' ? c - L'a' + 10 : c - L'0'); k++; }
                    k = 0; int skip = 0; for (int i = 0; m_myGuid[i] && k < 8; i++) if (m_myGuid[i] != L'-') { if (++skip > 8) { wchar_t c = m_myGuid[i]; epB = (epB << 4) | (c >= L'a' ? c - L'a' + 10 : c - L'0'); k++; } }
                }
                PropVariantClear(&var);
            }
        }
        ApoLog("endpoint id read (1 = this filter knows its microphone, 0 = acts as active); guid hex 1-8 / 9-16", epOk, epA, epB);
        // settings written by the MicTune app: read here, and again by the worker thread (live reload) while the stream runs
        { Snap sn; LoadSnap(&sn); ApplyFields(sn); m_last = sn; }
        DWORD stages = ReadApoDword(L"Stages", 7);
        ApoLog("Initialize ok; stages", stages, cbDataSize);
        LiveSet(L"LiveInitCount", ReadApoDword(L"LiveInitCount", 0) + 1);
        LiveSet(L"LiveStages", stages);
        // 1.7.3.24: the hum settings exactly as this filter read them, so diagnose can tell "the app never wrote
        // them here" from "they arrived and the hum is still there". LiveProfileUsed is 1 when the settings came from
        // this microphone's own profile key and 0 when they came from the global fallback.
        // 1.7.3.25: the canceler's own state follows from the worker thread (LiveHumCancelState, LiveHumCancelAttenDbX10,
        // LiveHumCancelF0X100), because only it knows how well the canceler is doing while the stream runs.
        LiveSet(L"LiveHumOn", (DWORD)m_set.hum.on);
        LiveSet(L"LiveHumBase", (DWORD)m_set.hum.base_hz);
        LiveSet(L"LiveChainOn", (DWORD)(m_chainOn ? 1 : 0));
        LiveSet(L"LiveProfileUsed", m_last.profileUsed);
        ApoLog("hum as read: canceler on / base hz / chain on / stages", (DWORD)m_set.hum.on, (DWORD)m_set.hum.base_hz, (DWORD)(m_chainOn ? 1 : 0), stages);
#if MM_CHAIN_HUM_MODE != 1
        LiveSet(L"LiveHumCancelState", 0);        // nothing has been heard yet; the worker raises it once it has
        LiveSet(L"LiveHumCancelAttenDbX10", 0);
        LiveSet(L"LiveHumCancelF0X100", 0);
        LiveSet(L"LiveHumCancelHarmonics", (DWORD)m_chain.hum.n);
#endif
        /* 1.7.3.43: only the filter for the active microphone writes the heartbeat, so only it may put it back to 0. A
           filter starting for another microphone used to zero the number the active one was publishing. */
        if (!m_endpointOff) LiveSet(L"LiveVstWorkerTicks", 0);
        LiveSetStr(L"FilterVersion", MT_FILTER_VERSION);
        /* 1.7.3.41: a value left in the registry by the previous session would report a failure that has not happened
           yet, so all four slot states start at "off". */
        { int i; for (i = 0; i < 4; i++) { wchar_t nm[32]; _snwprintf(nm, 32, L"LiveVstSlot%d", i + 1); LiveSet(nm, 0); } }
        return S_OK;
    }
    // The two sides of a connection ask what this filter will take. The answer is a format object the caller releases;
    // the channel count of an accepted input format is what the stream will carry.
    STDMETHOD(IsInputFormatSupported)(IAudioMediaType* pOpposite, IAudioMediaType* pRequested, IAudioMediaType** ppSupported) override {
        UINT32 ch = 0; HRESULT hr = NegotiateFormat("IsInputFormatSupported; requested type1 / ch,container / bits,rate / mask", pOpposite, pRequested, ppSupported, &ch);
        if (hr == S_OK && ch) m_channels = ch; return hr;
    }
    STDMETHOD(IsOutputFormatSupported)(IAudioMediaType* pOpposite, IAudioMediaType* pRequested, IAudioMediaType** ppSupported) override {
        return NegotiateFormat("IsOutputFormatSupported; requested type1 / ch,container / bits,rate / mask", pOpposite, pRequested, ppSupported, 0);
    }
    STDMETHOD(GetInputChannelCount)(UINT32* pu32) override { if (!pu32) return E_POINTER; *pu32 = m_channels; ApoLog("GetInputChannelCount", m_channels); return S_OK; }

    // IAudioProcessingObjectConfiguration
    // Called once per stream, before the first block. Everything the sound thread needs is prepared here: the DSP state
    // for this rate and channel count, the scratch copy the safety check compares against, and the settings worker.
    // A format MicTune cannot work on means "pass the sound through", never a failed stream.
    STDMETHOD(LockForProcess)(UINT32 nIn, APO_CONNECTION_DESCRIPTOR** ppIn, UINT32 nOut, APO_CONNECTION_DESCRIPTOR** ppOut) override {
        /* 1.7.3.43: Windows asks for a lock again when a stream restarts (a volume or mute change, a device switch), and
           it does not always unlock first. Answering APOERR_APO_LOCKED there left the object with no worker for the rest
           of its life: no settings thread, no VST host, nothing in the logs, and the window still saying VST is on. A
           second lock is now taken as what it is, a restart: the old worker is stopped and a new one starts. */
        ApoLog("LockForProcess called; already locked (1 = a restart)", m_locked ? 1 : 0, 0, 0, 0);
        /* 1.7.3.56: the instrument window starts at the lock, so every figure the log and diagnose print describes THIS
           stream. Peaks are the running maximum over the stream, not the last block's. */
        m_worstBlockUs = 0.0; m_worstChainUs = 0.0; m_slowBlocks = 0; m_peakIn = 0.0f; m_peakOut = 0.0f;
        m_recentWorstBlockUs = 0.0; m_recentWorstChainUs = 0.0; m_recentSlowBlocks = 0; m_recentBlocks = 0;
        if (m_locked) {
            /* 1.7.3.46: a re-lock on the SAME format keeps the worker and its hosts. Windows re-locks on a volume change,
               a device switch or another app opening a stream, and it does not always unlock first (the 1.7.3.43 note),
               so stopping the worker here reloaded every plugin for a stream that had not changed shape. Nothing has to
               be rebuilt for a format that has not moved: the worker rereads the settings each loop, and the sound
               thread rebuilds its own DSP state from the lock. A format that HAS moved still stops the worker, because
               the hosts are opened at the stream's rate and channel count and have to be reopened.
               The worker being alive is checked as well: with none running there is nothing to keep, and StopWorker
               returns at once. */
            bool sameFmt = false;
            if (nIn >= 1 && ppIn && ppIn[0] && ppIn[0]->pFormat) {
                UNCOMPRESSEDAUDIOFORMAT f2;
                if (SUCCEEDED(ppIn[0]->pFormat->GetUncompressedAudioFormat(&f2)))
                    sameFmt = f2.guidFormatType == IeeeFloatSubtype && f2.dwBytesPerSampleContainer == 4 &&
                              f2.dwSamplesPerFrame == m_dspChannels && (int)f2.fFramesPerSecond == (int)m_dspRate;
            }
            if (sameFmt && m_thread && !m_workerStuck) {
                ApoLog("LockForProcess: a re-lock on the same format, so the worker and its hosts are kept: no stop and no plugin reload (channels / rate)", m_dspChannels, (DWORD)m_dspRate, 0, 0);
            } else {
            /* 1.7.3.43: if the old worker will not stop, this lock fails instead of going on. Claiming a stream that
               has no settings thread is what the batch exists to remove, and the object is still locked from Windows'
               point of view, so the answer says exactly that. */
            if (!StopWorker(RelockStopMs, false)) {
                ApoLog("LockForProcess: a re-lock, and the old worker did not stop within the short wait, so this lock is refused rather than reporting a stream that has no worker", 0, 0, 0, 0);
                return APOERR_APO_LOCKED;
            }
            m_locked = false;
            ApoLog("LockForProcess: a re-lock, so the old worker was stopped and the stream is set up again", 0, 0, 0, 0);
            }
        }
        if (nIn < 1 || nOut < 1 || !ppIn || !ppOut) return E_INVALIDARG;
        APO_CONNECTION_DESCRIPTOR* in0 = ppIn[0];
        IAudioMediaType* t = in0 ? in0->pFormat : 0; UNCOMPRESSEDAUDIOFORMAT fmt;
        bool fmt_ok = false;
        /* 1.7.3.43: everything a block reads is republished inside ONE seqlock window: the channel count, the DSP state
           and the safety buffer pair. The channel count used to be written outside it, so a block could take its float
           count from the old channel count and then call the DSP with the new one. */
        InterlockedIncrement(&m_scratchSeq);            // odd: reconfiguring
        InterlockedExchange(&m_reconfiguring, 1);
        m_passthrough = true; // anything unexpected: leave the sound alone and never fail the stream
        /* 1.7.3.43: the channel count this lock sets up, captured here and published from this local. IsInputFormatSupported
           writes m_channels outside this window, so re-reading it later could publish a number this lock never set up. */
        UINT32 fmtCh = m_channels;
        bool logNoBuffer = false, ringWasFull = false;   /* 1.7.3.43: set inside the window, logged outside it */
        size_t wantPub = 0;
        m_lockSeq++;   /* 1.7.3.43: which reconfiguration this is, so a retired buffer can be aged by locks, not only by blocks */
        if (t && SUCCEEDED(t->GetUncompressedAudioFormat(&fmt)) && fmt.dwBytesPerSampleContainer == 4 &&
            fmt.guidFormatType == IeeeFloatSubtype && fmt.dwSamplesPerFrame >= 1 && fmt.dwSamplesPerFrame <= 8) {
            m_passthrough = false; fmt_ok = true;
            fmtCh = fmt.dwSamplesPerFrame;
            m_channels = fmtCh;
            double rate = (double)fmt.fFramesPerSecond;
            if (rate <= 0) rate = 48000;
            m_rate = rate;
            /* 1.7.3.43: the DSP state is NOT rebuilt here. The window only gates what a block reads through the seqlock,
               so a block already inside mma_process would have seen a zeroed chain and the fallback would have replaced
               its sound: a click on every stream restart. The rate and channel count are published here, and the sound
               thread re-initialises the DSP at the top of its next block, the way TakeNewSettings applies everything
               else. */
            m_dspRate = rate; m_dspChannels = fmtCh;
            /* 1.7.3.49: the neural model's states are created here, on a control thread, before this stream runs. The
               sound thread only ever resets them (mm_rnnoise_reset allocates nothing), so nothing allocates on the
               sound path. If this fails the states stay NULL and the stage passes the sound through rather than
               suppressing it, which the log says. */
            if (!mmnr_prepare(&m_nr, (int)(fmtCh < 8 ? fmtCh : 8)))
                ApoLog("the neural suppressor could not be created for this stream; the stage passes the sound through (channels)", fmtCh, 0, 0, 0);
            InterlockedExchange(&m_dspPending, 1);
        }
        m_maxFrames = ppIn[0] ? ppIn[0]->u32MaxFrameCount : 0;   /* 1.7.3.33: the real block size, for the VST host */
        /* 1.7.3.43: the buffer the safety check compares against is rebuilt only when its size really changed, and the new
           one is allocated first and swapped in inside the seqlock window opened above. It used to be freed and rebuilt
           on every lock; before this batch a second lock returned at once, so that path could only run after an unlock.
           Now that a re-lock is a stream restart it can run while the sound thread is still inside the previous block, so
           every replaced buffer goes into the retired ring and is freed only in the destructor. */
        {
            size_t want = (!m_passthrough && m_maxFrames > 0 && m_maxFrames <= 192000) ? (size_t)m_maxFrames * fmtCh : 0;
            wantPub = want;
            if (want != m_scratchFloats) {
                /* the window is the one opened above: the pair changes inside it, with the channel count */
                /* 1.7.3.43: a full ring is reused, not grown. The oldest retired buffer is eight format changes old, so
                   no block can be inside it, and reusing it keeps the memory bounded however many re-locks a stream
                   makes. Allocating a new one each time leaked a buffer per re-lock once the ring was full. */
                float* fresh = 0;
                if (want) {
                    /* 1.7.3.43: the same age test as the eviction path. A buffer retired less than two blocks ago could
                       still have a block inside it, so it is not reused either. */
                    if (m_retiredN >= RetiredMax && m_retiredCap[0] >= want && (int)(m_lockSeq - m_retiredAt[0]) >= 2) {
                        fresh = m_retired[0];
                        for (int k = 1; k < RetiredMax; k++) { m_retired[k - 1] = m_retired[k]; m_retiredCap[k - 1] = m_retiredCap[k]; m_retiredAt[k - 1] = m_retiredAt[k]; }
                        m_retiredN--;
                    } else fresh = new (std::nothrow) float[want];
                }
                if (want && !fresh) {
                    /* out of memory: the buffer that is there is kept. It still guards every block that fits in it. */
                    logNoBuffer = true;   /* logged after the window closes */
                } else {
                    float* old = m_scratch;
                    size_t capOld = m_scratchFloats;
                    m_scratch = fresh; m_scratchFloats = want;
                    /* the replaced buffer is kept, not freed: a block may still be inside it. The ring is freed in the
                       destructor. On overflow the oldest pointer is dropped WITHOUT freeing it: it is a leak of one
                       buffer, and the alternative is freeing memory a block may still be copying into. */
                    if (old) {
                        if (m_retiredN < RetiredMax) { m_retiredAt[m_retiredN] = m_lockSeq; m_retiredCap[m_retiredN] = capOld; m_retired[m_retiredN++] = old; }
                        else {
                            /* 1.7.3.43: an evicted buffer is freed only once two reconfigurations have passed since it
                               was retired. A block can only be inside a buffer from the current or the previous
                               generation, so two is already more than enough, and it works whether blocks are flowing or
                               not. Before that it is dropped without freeing, because freeing memory a block may be
                               copying into is the worse fault. */
                            if ((int)(m_lockSeq - m_retiredAt[0]) >= 2) {
                                delete[] m_retired[0];
                            } else {
                                ringWasFull = true;   /* logged after the window closes */
                            }
                            for (int k = 1; k < RetiredMax; k++) { m_retired[k - 1] = m_retired[k]; m_retiredAt[k - 1] = m_retiredAt[k]; m_retiredCap[k - 1] = m_retiredCap[k]; }
                            m_retired[RetiredMax - 1] = old;
                            m_retiredAt[RetiredMax - 1] = m_lockSeq;
                            m_retiredCap[RetiredMax - 1] = capOld;
                        }
                    }
                }
            }
            /* published with the pair, inside the same window, so a block never mixes one with the other */
            m_scratchChannels = fmtCh;
            InterlockedExchange(&m_reconfiguring, 0);
            InterlockedIncrement(&m_scratchSeq);            // even: done
        }
        if (logNoBuffer) ApoLog("LockForProcess: could not allocate the safety buffer, so the one already there is kept (floats wanted)", (DWORD)wantPub);
        if (ringWasFull) ApoLog("LockForProcess: a retired buffer is still recent, so the oldest is left allocated rather than reused or freed under a block (buffers kept)", (DWORD)RetiredMax);
        /* 1.7.3.43: the log and registry writes are OUTSIDE the window. They take hundreds of microseconds to
           milliseconds, and every block inside the window is passed through unprocessed, so they have no business there:
           only the channel count, the buffer swap, m_scratchChannels and the two increments are inside. */
        ApoLog("LockForProcess; float format ok / channels / frames / in,out count", fmt_ok, fmtCh, in0 ? in0->u32MaxFrameCount : 0, (nIn << 16) | nOut);
        LiveSet(L"LiveLockChannels", fmt_ok ? fmtCh : 0);
        if (m_mono && !m_passthrough && fmtCh >= 2) ApoLog("mono mix active; weights left x1000 / right x1000", (DWORD)(m_wl * 1000), (DWORD)(m_wr * 1000), fmtCh, 0);
        if (m_mono && !m_passthrough && fmtCh < 2) ApoLog("mono is on, but the stream has 1 channel: nothing to mix, it is mono already", fmtCh, 0, 0, 0);
        if (m_endpointOff) ApoLog("this microphone is not the active one; its sound passes through untouched", 0, 0, 0, 0);
        else if (m_profileUsed) ApoLog("per-microphone settings profile in use (Devices key)", 0, 0, 0, 0);
        if (!m_endpointOff) LiveSet(L"LiveMono", (m_mono && !m_passthrough) ? (fmtCh >= 2 ? 2 : 1) : 0);
        LiveSet(L"LiveLockFloat", m_passthrough ? 0 : 1);
        LiveSet(L"LiveLockCount", ReadApoDword(L"LiveLockCount", 0) + 1);
        /* 1.7.3.46: a stream is live again, so the warm window is off. If the worker had already taken the close, it is
           on its way out and StartWorker waits for it and starts a fresh one rather than reusing it. */
        m_workerClosing = (InterlockedExchange(&m_warmState, 0) == 2);
        m_noStreamAt = 0;
        /* 1.7.3.46: never S_OK with no worker behind the stream. StartWorker only fails when a worker that had taken the
           close could not be replaced, and the answer is the same one the re-lock path gives: a stream that did not
           start, which the engine can retry, instead of a stream that runs with nothing publishing its settings. */
        if (!m_passthrough && !StartWorker()) {
            ApoLog("LockForProcess: no worker could be provided for this stream, so the lock is refused", 0, 0, 0, 0);
            return APOERR_APO_LOCKED;
        }
        m_locked = true; return S_OK;
    }
    /* 1.7.3.46: the worker and its host processes are NOT stopped here any more. The engine's teardown used to wait for
       the whole exit path (VstCloseAll: up to a shared 1.6 s per close, documented as 8 s worst case before any registry
       read), which is the gap heard when another app opens a stream. The stream now just ends: the worker is told the
       stream is gone and keeps the hosts warm for MMVL_WARM_MS. A stream that comes back inside that window reuses them;
       one that does not lets the worker close them itself. The destructor still stops it synchronously, so nothing is
       left behind when the object really goes. */
    STDMETHOD(UnlockForProcess)() override {
        ReportStats();
        if (!m_locked) return APOERR_ALREADY_UNLOCKED;
        m_locked = false;
        m_noStreamAt = GetTickCount() ? GetTickCount() : 1;   /* 0 means "a stream is live", so never store 0 here */
        InterlockedExchange(&m_warmState, 1);
        return S_OK;
    }

    // IAudioProcessingObjectRT
    STDMETHOD_(void, APOProcess)(UINT32 nIn, APO_CONNECTION_PROPERTY** ppIn, UINT32 nOut, APO_CONNECTION_PROPERTY** ppOut) override {
        TakeNewSettings();
        /* 1.7.3.43: a new stream format, re-initialised here on the sound thread so no block can be inside the DSP while
           it is being zeroed. */
        /* 1.7.3.44: if no snapshot has ever been published, the sound thread reads the settings itself, once, and the
           rebuild below builds the chain from them. The worker is then only the way live changes arrive: a worker that
           never starts, or is wedged, can no longer leave the chain silent, which is what 1.7.3.43 did. The cost is one
           settings read on the sound path, only for the first block of a stream that the worker has not reached yet. */
        if (!m_selfLoaded && m_seenSeq == 0) { Snap t0; LoadSnap(&t0); ApplyFields(t0); m_selfLoaded = true; }
        /* 1.7.3.44: the rebuild waits for a published settings snapshot. Building the DSP from whatever m_set held (all
           zeros on a fresh object) gave a chain with no equalizer, no compressor, no gate and no voice stage, and
           nothing rebuilt it afterwards unless the app's settings changed. Until a snapshot is there the flag stays set
           and the block is passed through untouched, which is what a block before the first snapshot should do. */
        if ((m_seenSeq != 0 || m_selfLoaded) && InterlockedExchange(&m_dspPending, 0)) {
            for (UINT32 c = 0; c < m_dspChannels && c < 8; c++) mmv_set(&m_voice[c], &m_params, m_dspRate);
            memset(&m_chain, 0, sizeof m_chain);
            /* 1.7.3.49: the neural stage is configured here, on the sound thread, the way the chain is: a new format
               clears it, and the block size the engine registered decides how much it has to hold back. */
            { MMNrParams np; np.on = (int)m_neural; np.split = (int)m_neuralSplit; np.mix_pct = (int)m_neuralMix; mmnr_set(&m_nr, &np, m_dspRate, m_maxFrames); }
            mm_chain_set(&m_chain, &m_set, (float)m_dspRate);
            m_voiceReady = true;
            /* 1.7.3.49: the neural stage's figures are recorded here and logged and published from UnlockForProcess
               (ReportStats), because nothing on this path may write a file or the registry. */
            m_neuralDelay = (DWORD)mmnr_latency(&m_nr);
            m_neuralResampled = (DWORD)(m_nr.resample ? 1 : 0);
        }
        for (UINT32 i = 0; i < nOut && i < nIn; i++) {
            APO_CONNECTION_PROPERTY* in = ppIn[i];
            UINT32 frames = in->u32ValidFrameCount;
            /* 1.7.3.43: the whole per-block state is taken ONCE, between two reads of the seqlock word: the channel count
               and the safety buffer pair. Every use below is the local, so a block can never compute its float count from
               an old channel count and then call the DSP with a new one. */
            MMStreamView sv = mmstream_take((volatile long*)&m_scratchSeq, &m_scratch, &m_scratchFloats, &m_scratchChannels);
            if (!sv.ok) {
                /* 1.7.3.43: the format was republished while this block was taking its view, so the channel count and the
                   buffers cannot be trusted together. Nothing is processed. If Windows gave two buffers, the input is
                   Nothing is written into a second output buffer and it is published as BUFFER_INVALID, so the engine
                   never reads a buffer nobody wrote. */
                ppOut[i]->u32ValidFrameCount = frames;
                if (ppOut[i]->pBuffer != in->pBuffer) {
                    /* two buffers and nothing written into the output: the engine must not read it as sound. Marking it
                       invalid is the only safe answer, because no channel count here is tied to this buffer: a count from
                       an earlier view can be the wrong size for it, and copying with it is how a mono stream came to be
                       written 480 floats past the end of its output. */
                    ppOut[i]->u32BufferFlags = (APO_BUFFER_FLAGS)(in->u32BufferFlags & ~(UINT32)BUFFER_VALID);
                } else {
                    ppOut[i]->u32BufferFlags = in->u32BufferFlags;
                }
                continue;
            }
            float* buf = sv.buf;
            size_t cap = sv.cap;
            UINT32 ch = sv.channels;
            size_t n = (size_t)frames * ch;
            bool guard = buf && n <= cap;
            if (!m_loggedBlock) { m_loggedBlock = true; m_firstFlags = in->u32BufferFlags; m_firstFrames = frames; m_firstSame = ppOut[i]->pBuffer == in->pBuffer; } // logged later, off the sound path
            // 1.7.3.32: the path always runs while the filter is active, not only when a stage is switched on. The
            // chain always runs inside it (its limiter looks 1.5 ms ahead either way), so the delay is the same
            // whether a stage is on or off and switching one never moves the sound.
            if ((in->u32BufferFlags & BUFFER_VALID) && !m_safeMode && !m_endpointOff && !m_passthrough && !m_reconfiguring && m_voiceReady) {
                // in-place APO: input and output share this buffer, float32 interleaved
                float* b = (float*)(UINT_PTR)in->pBuffer;
                if (guard) memcpy(buf, b, n * sizeof(float));
                /* 1.7.3.52: how long this block took, so a dropout can be told apart from the engine's own scheduling.
                   He reports the microphone cutting in and out while another program loads; the filter's own cost is
                   measured here and published for diagnose, so the next report has a number instead of a guess. Two
                   reads of the performance counter per block, no allocation and no lock. */
                { LARGE_INTEGER t0, t1; double us;
                  /* 1.7.3.54: the period the engine gave us, for the log line and the counters below. */
                  m_periodUs = m_rate > 0.0 ? (double)frames * 1000000.0 / m_rate : 0.0;
                  QueryPerformanceCounter(&t0);
                  mma_process(b, frames, ch, m_mono, m_wl, m_wr, m_set.gain, &m_params, m_voice, &m_chain, &m_nr);
                  QueryPerformanceCounter(&t1);
                  { static LARGE_INTEGER freq; if (!freq.QuadPart) QueryPerformanceFrequency(&freq);
                    us = (double)(t1.QuadPart - t0.QuadPart) * 1000000.0 / (double)(freq.QuadPart ? freq.QuadPart : 1);
                    if (us > m_worstBlockUs) m_worstBlockUs = us;
                    /* 1.7.3.54: a block is "over half its period" when the filter's own work for it took more than half
                       the time the engine gave it. Counted against the period, not a fixed 5 ms, so the figure means the
                       same at every sample rate and block size. */
                    if (m_periodUs > 0.0 && us > 0.5 * m_periodUs) { m_slowBlocks++; m_recentSlowBlocks++; }
                    if (us > m_recentWorstBlockUs) m_recentWorstBlockUs = us; } }
                if (guard) {
                    // safe fallback: if the result is silent or not a number while the input was not, give the input back unchanged
                    float pin = 0, pout = 0; bool bad = false;
                    for (size_t k = 0; k < n; k++) {
                        float x = buf[k] < 0 ? -buf[k] : buf[k]; if (x > pin) pin = x;
                        float y = b[k] < 0 ? -b[k] : b[k]; if (y > pout) pout = y;
                        if (b[k] != b[k] || y > 1000.0f) bad = true;
                    }
                    if (bad || (pin > 0.001f && pout < 0.0000001f)) { memcpy(b, buf, n * sizeof(float)); m_fallbacks++; }
                    /* 1.7.3.56: a running maximum over the stream, not the last block's peak. The last block's value made
                       LivePeakOut read 0 whenever the final block happened to be quiet, which is how a report of "peak out
                       0" got read as a broken filter. */
                    ++m_blocks; m_recentBlocks++;
                    if (pin > m_peakIn) m_peakIn = pin;
                    if (pout > m_peakOut) m_peakOut = pout; // no registry or file writes here: reported in UnlockForProcess
                }
                // 1.6.0: through the VST host and back. A few ms at most; late or bad answers keep the dry sound (see mm_vst_link.h)
                // 1.7.3.40: the block goes through every ready slot, in the chain's order. Each slot has its own process,
                // its own block and its own miss count, so a slot that is late or gone keeps the dry sound for itself
                // and the rest of the chain carries on.
                unsigned blockWaitUs = 0;   /* 1.7.3.56: time this block spent waiting on the plugins */
                int order[4]; int slots = ChainNow(order);
                /* 1.7.3.40: how many slots are really running decides the budget share, not how many places the chain has,
                   so one plugin in a four-place chain gets the whole budget instead of a quarter of it. */
                int live = 0;
                for (int k = 0; k < slots; k++) { int i = order[k]; live += mmguard_with(&m_vst[i].ready, &m_vst[i].busy, SlotRunning, &m_vst[i]); }
                /* 1.7.3.48: with nothing running the figures must go back to zero, or the window goes on saying "so 3.0 ms
                   now" and naming a split for slots that are not running. */
                if (live == 0) { m_waitEff = 0; m_running = 0; }
                if (live > 0) {
                    /* 1.7.3.44: the budget is clamp(period / 3, 1 ms, 3 ms) instead of a fixed 1 ms, so a stereo plugin
                       under load answers inside it. Never more than 3 ms, and never more than max(1 ms, period / 3).
                       Tested as a property over every block size and rate in chain_logic_test.c. */
                    /* 1.7.3.48: the budget in force: his value, never above half the block period, or today's rule when it
                       is automatic. Two plain stores so the worker can publish what was really used and how it is shared. */
                    int waitMs = mmvl_budget_ms_set(frames, (int)(m_rate > 0 ? m_rate : 48000), (int)m_waitMs);
                    m_waitEff = (DWORD)waitMs;
                    m_running = (DWORD)live;
                    LONGLONG t0 = QpcNow(), budget = mmchain_budget(QpcFreq(), waitMs);   // 1.7.3.41: tested in chain_logic_test.c
                    /* 1.7.3.47: ticks -> microseconds as a multiply per slot. The division that builds the reciprocal is
                       paid once per block, on the block that has slots running, not once per slot. */
                    unsigned long long usPerUs = ((unsigned long long)1000000 << 32) / (unsigned long long)(QpcFreq() > 0 ? QpcFreq() : 10000000);
                    int turned = 0;
                    for (int k = 0; k < slots; k++) {
                        int i = order[k];
                        VstSlotState& v = m_vst[i];
                        /* 1.7.3.40: in first, then look. The worker clears ready before it checks busy, so a slot being torn
                           down is either seen as closed here or kept mapped until this block is done. */
                        if (!mmguard_acquire(&v.ready, &v.busy)) continue;
                        if (!v.sh || v.vc.failed || !v.sh->hostReady) { mmguard_release(&v.busy); continue; }
                        unsigned missesBefore = v.vc.misses;
                        ResetEvent(v.done);
                        int q = mmvl_submit(v.sh, &v.vc, b, frames, ch);
                        int got = 0;
                        if (q > 0) {
                            /* 1.7.3.47: how long this slot took to answer this block. The block start t0 is not the
                               right start here: the slots run one after another, so t0 would include the earlier
                               slots' time. This is two counter reads per answered block, one before the host is asked
                               and one after its answer, and the conversion is a multiply by a reciprocal taken once
                               per block. Nothing else is added to the sound path: the count itself is one atomic
                               increment, and the worker does the reading, the percentiles and the registry writes. */
                            LONGLONG ts = QpcNow();
                            SetEvent(v.req);
                            turned++;
                            VstPollDone(v.done, mmchain_deadline(t0, budget, turned, live));
                            got = mmvl_collect(v.sh, &v.vc, q, b, frames, ch);
                            /* 1.7.3.56: the wait is counted whether or not the host answered inside the deadline, so a
                               block that waited the whole budget and missed is in the figure. That is the number the
                               block-time line reports apart from the filter's own time. */
                            { LONGLONG d = QpcNow() - ts;
                              unsigned us = d <= 0 ? 0 : (unsigned)(((unsigned long long)d * usPerUs) >> 32);
                              blockWaitUs += us;
                              if (got > 0) mmvs_add(&v.ans, us); }
                        }
                        switch (mmchain_verdict(q, got, missesBefore)) {
                        case MMCHAIN_RESYNC:
                            /* after a gap the plugin's own delay line is a block behind: reopen the slot clean instead of
                               letting stale audio reach the output for the rest of the stream */
                            InterlockedExchange(&v.resync, 1);
                            break;
                        case MMCHAIN_MISS_INFLIGHT:
                            /* the host is still on the previous block: count the miss, leave the sound as it is */
                            mmvl_miss(&v.vc);
                            break;
                        default:
                            break;
                        }
                        mmguard_release(&v.busy);
                    }
                    /* 1.7.3.56: this block's wait on the plugins, kept apart from the filter's own time. */
                    if ((double)blockWaitUs > m_worstChainUs) m_worstChainUs = (double)blockWaitUs;
                    if ((double)blockWaitUs > m_recentWorstChainUs) m_recentWorstChainUs = (double)blockWaitUs;
                }
            }
            else if (!m_passthrough && !m_endpointOff && (in->u32BufferFlags & BUFFER_VALID)) {
                // nothing to process (safe mode or all stages off): still count blocks and the loudness, with no I/O
                float* b = (float*)(UINT_PTR)in->pBuffer; float pin = 0;
                if (++m_blocks % 50 == 1) { for (size_t k = 0; k < n; k++) { float x = b[k] < 0 ? -b[k] : b[k]; if (x > pin) pin = x; } m_peakIn = m_peakOut = pin; }
            }
            if (m_demo && !m_safeMode && !m_passthrough && !m_endpointOff && (in->u32BufferFlags & BUFFER_VALID)) {
                // Demo switch (registry value Demo): an effect nobody can miss, to learn whether the app hears the filter at all
                float* b = (float*)(UINT_PTR)in->pBuffer; float g = m_demo == 2 ? 0.0f : 0.1f;
                for (size_t k = 0; k < n; k++) b[k] *= g;
            }
            // normally the same buffer (in place); if Windows gave two, copy so a pass-through is never silence.
            // 1.7.3.43: the copy is NOT gated on !m_passthrough. LockForProcess sets m_passthrough at the top of every
            // re-lock and leaves it true until the format check, and the flags and frame count below are published
            // unconditionally, so skipping the copy there told the engine 480 valid frames and handed it a buffer
            // nobody had written (the reviewer measured the 1234.5 filler still in it). In pass-through the input IS
            // the sound to pass through, so copying it is the right thing.
            if (ppOut[i]->pBuffer != in->pBuffer && (in->u32BufferFlags & BUFFER_VALID)) {
                // a copy only makes sense when the sizes match: same channels and frames, float32
                memcpy((void*)(UINT_PTR)ppOut[i]->pBuffer, (void*)(UINT_PTR)in->pBuffer, n * sizeof(float));
            }
            ppOut[i]->u32ValidFrameCount = frames;
            ppOut[i]->u32BufferFlags = in->u32BufferFlags;
        }
    }
    STDMETHOD_(UINT32, CalcInputFrames)(UINT32 outFrames) override { return outFrames; }
    STDMETHOD_(UINT32, CalcOutputFrames)(UINT32 inFrames) override { return inFrames; }

    // IAudioSystemEffects2
    STDMETHOD(GetEffectsList)(LPGUID* ppIds, UINT* pcEffects, HANDLE ev) override {
        (void)ev; if (!ppIds || !pcEffects) return E_POINTER;
        GUID* p = (GUID*)CoTaskMemAlloc(sizeof(GUID)); if (!p) return E_OUTOFMEMORY;
        p[0] = MicTuneEffectGuid; *ppIds = p; *pcEffects = 1; return S_OK;
    }

private:
    Face m_face[kMaxFaces]; UINT32 m_faceCount = 0;
    Snap m_last, m_stage; volatile LONG m_stageSeq = 0; LONG m_seenSeq = 0; HANDLE m_thread = 0, m_stopEv = 0, m_workerDone = 0; bool m_workerStuck = false, m_stuckNoted = false; double m_rate = 48000; DWORD m_demo = 0;
    wchar_t m_myGuid[80]; bool m_endpointOff = false, m_profileUsed = false;
    bool m_loggedKey = false;   // 1.7.3.56: the settings key is logged once per filter instance, not on every poll
    InnerUnknown m_inner; IUnknown* m_outer; long m_ref; UINT32 m_channels; unsigned m_maxFrames = 0; bool m_locked; bool m_safeMode; bool m_passthrough; bool m_mono = false; bool m_chainOn = false; /* 1.7.3.43: the safety buffer, published as one pair through m_scratchSeq (odd while it is being rebuilt). Buffers that
       are replaced are kept here and freed only in the destructor, because a block may still be holding one. */
    static const int RetiredMax = 8;
    unsigned m_lockSeq;       /* 1.7.3.43: how many times the stream has been set up; ages a retired buffer */
    volatile LONG m_dspPending;   /* 1.7.3.43: a new stream format is waiting for the sound thread to rebuild the DSP */
    double m_dspRate; UINT32 m_dspChannels;
    float* m_scratch; float* m_retired[RetiredMax]; size_t m_retiredCap[RetiredMax]; unsigned m_retiredAt[RetiredMax]; int m_retiredN; size_t m_scratchFloats; UINT32 m_scratchChannels; volatile LONG m_reconfiguring; volatile LONG m_scratchSeq; unsigned m_blocks = 0; bool m_loggedBlock = false; UINT32 m_firstFlags = 0, m_firstFrames = 0; bool m_firstSame = false; float m_peakIn = 0, m_peakOut = 0; DWORD m_fallbacks = 0; MMChain m_chain; MMSettings m_set; float m_wl = 0.5f, m_wr = 0.5f;
    MMVoice m_voice[8]; MMVoiceParams m_params; bool m_voiceReady; bool m_selfLoaded;
    MMNr m_nr; DWORD m_neural = 0; bool m_loggedNeural = false; DWORD m_neuralDelay = 0, m_neuralResampled = 0;
    DWORD m_neuralSplit = 1, m_neuralMix = 0;   // 1.7.3.51: the high-band split and the mix, as the filter runs them
    double m_worstBlockUs = 0.0; DWORD m_slowBlocks = 0;   // 1.7.3.52: block time, for diagnose
    double m_periodUs = 0.0;
    /* 1.7.3.56: the instrument window. m_worstBlockUs, m_worstChainUs and m_slowBlocks are since LockForProcess (reset
       there); the m_recent* set is the same measurement over the last publish window, about two seconds. His log had 10989
       blocks and a worst block carried over from an older stream, so "worst" described a stream that had stopped. */
    double m_worstChainUs = 0.0, m_recentWorstBlockUs = 0.0, m_recentWorstChainUs = 0.0;
    DWORD m_recentSlowBlocks = 0, m_recentBlocks = 0;
    /* 1.7.3.46: the deferred close. m_noStreamAt is when the last stream ended (never 0, so it is always a deadline);
       m_warmState is 0 while a stream is live, 1 while the hosts are kept warm, and 2 when the worker has taken the close
       and is on its way out. The worker moves 1 -> 2 with an InterlockedCompareExchange and the lock moves any state -> 0
       with an InterlockedExchange, so exactly one of them owns the transition and a stream that starts in the same
       instant the window runs out is never left with a worker that is closing. */
    volatile DWORD m_noStreamAt = 0; volatile LONG m_warmState = 0; bool m_workerClosing = false;
    /* 1.7.3.46: a worker that took the close and was not reaped in time leaves this set, and only the done event clears
       it. It is deliberately NOT the warm state: the lock has already taken that with InterlockedExchange, so a retry
       would read 0, believe there is nothing to reap, and answer S_OK with a worker inside its exit path. */
    bool m_reapPending = false;
};

// One class factory for the whole process. Windows asks for it by class id and then asks it to make the filter. It is
// never destroyed, so its reference count is a constant (AddRef 2, Release 1: the usual static singleton).
class MicTuneAPOFactory : public IClassFactory {
public:
    STDMETHOD(QueryInterface)(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        const bool wanted = riid == __uuidof(IUnknown) || riid == __uuidof(IClassFactory);
        *ppv = wanted ? static_cast<IClassFactory*>(this) : 0;
        ApoLogIid("Factory QueryInterface", riid, wanted ? S_OK : E_NOINTERFACE);
        return wanted ? S_OK : E_NOINTERFACE;
    }
    STDMETHOD_(ULONG, AddRef)() override { return 2; }
    STDMETHOD_(ULONG, Release)() override { return 1; }
    // pOuter is Windows' own unknown when the filter is created aggregated. COM allows such a caller to ask only for
    // IUnknown, and the object then answers with its inner unknown; any other request is refused.
    STDMETHOD(CreateInstance)(IUnknown* pOuter, REFIID riid, void** ppv) override {
        ApoLogIid(pOuter ? "Factory CreateInstance called (aggregated)" : "Factory CreateInstance called", riid, S_OK);
        if (!ppv) return E_POINTER;
        *ppv = 0;
        if (pOuter && riid != __uuidof(IUnknown)) { ApoLog("CreateInstance refused: aggregation with a non-IUnknown interface"); return E_NOINTERFACE; }
        MicTuneAPO* apo = new (std::nothrow) MicTuneAPO(pOuter); if (!apo) { ApoLog("CreateInstance: out of memory"); return E_OUTOFMEMORY; }
        ApoLog("APO object created; address low / outer low", (DWORD)(UINT_PTR)apo, (DWORD)(UINT_PTR)pOuter);
        HRESULT hr = apo->QueryInner(riid, ppv);  // the new object holds one reference; this call drops it
        apo->ReleaseInner();
        ApoLogIid("Factory CreateInstance result", riid, hr);
        return hr;
    }
    STDMETHOD(LockServer)(BOOL fLock) override { ApoLog("Factory LockServer", (DWORD)fLock); if (fLock) InterlockedIncrement(&g_locks); else InterlockedDecrement(&g_locks); return S_OK; }
};

extern "C" {

// The DLL's entry points. The only thing this DLL hands out is the class factory; the MicTune app does the
// registration itself (step 4), so there is nothing for regsvr32 to do here.
__declspec(dllexport) HRESULT STDMETHODCALLTYPE DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv) {
    if (rclsid != CLSID_MicTuneAPO) { ApoLogIid("DllGetClassObject for another class (refused)", rclsid, CLASS_E_CLASSNOTAVAILABLE); return CLASS_E_CLASSNOTAVAILABLE; }
    ApoLogIid("DllGetClassObject called, interface asked", riid, S_OK);
    { static volatile LONG n = 0; if (InterlockedIncrement(&n) <= 3) LiveSet(L"LiveClassObjectCount", ReadApoDword(L"LiveClassObjectCount", 0) + 1); }
    static MicTuneAPOFactory factory;
    HRESULT hr = factory.QueryInterface(riid, ppv);
    ApoLogIid("DllGetClassObject result", riid, hr);
    return hr;
}
__declspec(dllexport) HRESULT STDMETHODCALLTYPE DllCanUnloadNow() { return g_locks ? S_FALSE : S_OK; }
// Registration is done by the MicTune app (step 4), not by regsvr32.
__declspec(dllexport) HRESULT STDMETHODCALLTYPE DllRegisterServer() { return S_OK; }
__declspec(dllexport) HRESULT STDMETHODCALLTYPE DllUnregisterServer() { return S_OK; }

}

BOOL APIENTRY DllMain(HMODULE h, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) { DisableThreadLibraryCalls(h); g_self = h; AddVectoredExceptionHandler(0, MtCrashLogger); ApoLog("DLL loaded (DllMain attach)"); }
    return TRUE;
}
