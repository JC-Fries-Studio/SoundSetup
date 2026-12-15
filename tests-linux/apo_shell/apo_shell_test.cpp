/* Shell test for MicTuneAPO.dll: drives the COM/APO shell (factory, aggregation, format negotiation,
   LockForProcess, APOProcess, UnlockForProcess, exports) with the Win32 shim in inc/, and writes every
   output buffer to a file. Run it against two builds of apo/MicTuneAPO.cpp and compare: the text report
   and the buffers must be identical, and the sample difference exactly zero.
   This is the same object Windows loads; only the Win32 underneath is shimmed. */
#include <windows.h>
#include <mmreg.h>
#include <audioenginebaseapo.h>
#include <propsys.h>
#include <AudioAPOTypes.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>

MtRegValue* g_mt_reg = 0;

extern "C" HRESULT DllGetClassObject(REFCLSID rclsid, REFIID riid, void** ppv);
extern "C" HRESULT DllCanUnloadNow(void);
extern "C" HRESULT DllRegisterServer(void);
extern "C" HRESULT DllUnregisterServer(void);

static const GUID CLSID_MicTuneAPO = {0xA3F1C2E4, 0x7B5D, 0x4A96, {0x8E, 0x2C, 0x1D, 0x0F, 0x9B, 0x8A, 0x7C, 0x65}};
static const GUID IeeeFloatSubtype = {0x00000003, 0x0000, 0x0010, {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71}};
static const GUID SubtypePcm = {0x00000001, 0x0000, 0x0010, {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71}};
static const GUID IID_IAudioMediaType_local = {0x4E997F73, 0xB71F, 0x4798, {0x87, 0x3B, 0xED, 0x7D, 0xFC, 0xF1, 0x5B, 0x4D}};
static const PROPERTYKEY PKEY_AudioEndpoint_GUID = {{0x1da5d803, 0xd492, 0x4edd, {0x8c, 0x23, 0xe0, 0xc0, 0xff, 0xee, 0x7f, 0x0e}}, 4};

#define OWNAPO_KEY L"SOFTWARE\\JCFriesStudio\\MicTune\\OwnApo"
static const wchar_t* kMine = L"{a3f1c2e4-7b5d-4a96-8e2c-1d0f9b8a7c65}";
static const wchar_t* kOther = L"{11111111-2222-3333-4444-555555555555}";

/* ---------- a format object the APO can be offered, like the one Windows builds ---------- */
struct Fmt : IAudioMediaType {
    UNCOMPRESSEDAUDIOFORMAT u;
    WAVEFORMATEXTENSIBLE wfx;
    long ref = 1;
    Fmt(const GUID& type, DWORD ch, DWORD container, DWORD valid, float rate, DWORD mask) {
        memset(&u, 0, sizeof u);
        u.guidFormatType = type; u.dwSamplesPerFrame = ch; u.dwBytesPerSampleContainer = container;
        u.dwValidBitsPerSample = valid; u.fFramesPerSecond = rate; u.dwChannelMask = mask;
        memset(&wfx, 0, sizeof wfx);
        wfx.Format.wFormatTag = WAVE_FORMAT_EXTENSIBLE;
        wfx.Format.nChannels = (WORD)ch; wfx.Format.nSamplesPerSec = (DWORD)rate;
        wfx.Format.wBitsPerSample = (WORD)(container * 8);
        wfx.Format.nBlockAlign = (WORD)(ch * container);
        wfx.Format.nAvgBytesPerSec = wfx.Format.nSamplesPerSec * wfx.Format.nBlockAlign;
        wfx.Format.cbSize = sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX);
        wfx.Samples.wValidBitsPerSample = (WORD)valid; wfx.dwChannelMask = mask; wfx.SubFormat = type;
    }
    HRESULT QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == __uuidof(IUnknown) || riid == IID_IAudioMediaType_local) { *ppv = (IAudioMediaType*)this; AddRef(); return S_OK; }
        *ppv = 0; return E_NOINTERFACE;
    }
    ULONG AddRef() override { return (ULONG)InterlockedIncrement(&ref); }
    ULONG Release() override { long r = InterlockedDecrement(&ref); if (!r) delete this; return (ULONG)r; }
    HRESULT IsCompressedFormat(BOOL* pf) override { if (!pf) return E_POINTER; *pf = FALSE; return S_OK; }
    HRESULT IsEqual(IAudioMediaType* o, DWORD* flags) override {
        if (!o || !flags) return E_POINTER;
        *flags = 0;
        UNCOMPRESSEDAUDIOFORMAT of;
        if (FAILED(o->GetUncompressedAudioFormat(&of))) return S_OK;
        if (of.guidFormatType == u.guidFormatType) {
            *flags |= AUDIOMEDIATYPE_EQUAL_FORMAT_TYPES;
            if (of.dwSamplesPerFrame == u.dwSamplesPerFrame && of.dwBytesPerSampleContainer == u.dwBytesPerSampleContainer &&
                of.dwValidBitsPerSample == u.dwValidBitsPerSample && of.fFramesPerSecond == u.fFramesPerSecond &&
                of.dwChannelMask == u.dwChannelMask) *flags |= AUDIOMEDIATYPE_EQUAL_FORMAT_DATA;
        }
        return S_OK;
    }
    const WAVEFORMATEX* GetAudioFormat() override { return &wfx.Format; }
    HRESULT GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* p) override { if (!p) return E_POINTER; *p = u; return S_OK; }
};

/* ---------- the endpoint property store Windows passes in Initialize ---------- */
struct Store : IPropertyStore {
    wchar_t guid[80];
    long ref = 1;
    explicit Store(const wchar_t* g) { wcsncpy(guid, g, 79); guid[79] = 0; }
    HRESULT QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == __uuidof(IUnknown)) { *ppv = (IPropertyStore*)this; AddRef(); return S_OK; }
        *ppv = 0; return E_NOINTERFACE;
    }
    ULONG AddRef() override { return (ULONG)InterlockedIncrement(&ref); }
    ULONG Release() override { return (ULONG)InterlockedDecrement(&ref); }
    HRESULT GetCount(DWORD* c) override { if (c) *c = 1; return S_OK; }
    HRESULT GetAt(DWORD i, PROPERTYKEY* k) override { (void)i; if (k) *k = PKEY_AudioEndpoint_GUID; return S_OK; }
    HRESULT GetValue(REFPROPERTYKEY key, PROPVARIANT* pv) override {
        if (!pv) return E_POINTER;
        PropVariantInit(pv);
        if (key.pid == 4 && key.fmtid == PKEY_AudioEndpoint_GUID.fmtid) {
            size_t n = wcslen(guid) + 1;
            pv->vt = VT_LPWSTR; pv->pwszVal = (wchar_t*)malloc(n * sizeof(wchar_t));
            memcpy(pv->pwszVal, guid, n * sizeof(wchar_t));
            return S_OK;
        }
        return E_FAIL;
    }
    HRESULT SetValue(REFPROPERTYKEY, const PROPVARIANT*) override { return E_NOTIMPL; }
    HRESULT Commit() override { return S_OK; }
};

/* ---------- a standard aggregating outer unknown, as the audio engine's is ---------- */
struct Outer : IUnknown {
    IUnknown* inner = 0;
    long ref = 1;
    HRESULT QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == __uuidof(IUnknown)) { *ppv = this; AddRef(); return S_OK; }
        if (inner) return inner->QueryInterface(riid, ppv);
        *ppv = 0; return E_NOINTERFACE;
    }
    ULONG AddRef() override { return (ULONG)InterlockedIncrement(&ref); }
    ULONG Release() override { return (ULONG)InterlockedDecrement(&ref); }
};

/* ---------- settings, written the way the MicTune app writes them ---------- */
struct Cfg {
    int safe = 0, stages = 7, mono = 0, wl = 500, wr = 500, demo = 0;
    int on = 1, highpass = 0, noise = 0, gate = 0, gatedb = -60, gaterange = 20, declick = 0;
    int eqOn = 1, lowcut = 0, bass = 60, lowmid = -30, presence = 60, treble = -60, preamp = 0;
    int compOn = 1, thr = -240, ratio = 40, atk = 100, rel = 2000, makeup = 20;
    int sibOn = 1, boost = 60, freq = 6000, sens = -180, srel = 35;
    int vst = 0;
    const wchar_t* activeEndpoint = 0;   /* 0 = the value the app writes is absent */
    int profileKey = 0;                  /* 1 = this microphone has its own Devices key */
};

static void mt_reg_clear(void) {
    while (g_mt_reg) { MtRegValue* n = g_mt_reg->next; free(g_mt_reg); g_mt_reg = n; }
}
static void putdw(const wchar_t* key, const wchar_t* name, DWORD v) { mt_reg_put(key, name, REG_DWORD, v, 0); }
static DWORD getdw(const wchar_t* key, const wchar_t* name) {
    MtRegValue* r = mt_reg_find(key, name);
    return r ? r->dword : 0xDEADBEEF;
}
static DWORD tenths(int x10) { return (DWORD)(x10 + 100000); }

static void apply_cfg(const Cfg& c) {
    mt_reg_clear();
    putdw(OWNAPO_KEY, L"SafeMode", (DWORD)c.safe);
    putdw(OWNAPO_KEY, L"Stages", (DWORD)c.stages);
    putdw(OWNAPO_KEY, L"MonoOn", (DWORD)c.mono);
    putdw(OWNAPO_KEY, L"MonoWeightLeftX1000", (DWORD)c.wl);
    putdw(OWNAPO_KEY, L"MonoWeightRightX1000", (DWORD)c.wr);
    putdw(OWNAPO_KEY, L"Demo", (DWORD)c.demo);
    putdw(OWNAPO_KEY, L"On", (DWORD)c.on);
    putdw(OWNAPO_KEY, L"HighpassHz", (DWORD)c.highpass);
    putdw(OWNAPO_KEY, L"NoiseDbX10", tenths(c.noise));
    putdw(OWNAPO_KEY, L"GateOn", (DWORD)c.gate);
    putdw(OWNAPO_KEY, L"GateDbX10", tenths(c.gatedb));
    putdw(OWNAPO_KEY, L"GateRangeDbX10", tenths(c.gaterange));
    putdw(OWNAPO_KEY, L"Declick", (DWORD)c.declick);
    putdw(OWNAPO_KEY, L"EqOn", (DWORD)c.eqOn);
    putdw(OWNAPO_KEY, L"EqLowCut", (DWORD)c.lowcut);
    putdw(OWNAPO_KEY, L"EqBass", tenths(c.bass));
    putdw(OWNAPO_KEY, L"EqLowMid", tenths(c.lowmid));
    putdw(OWNAPO_KEY, L"EqPresence", tenths(c.presence));
    putdw(OWNAPO_KEY, L"EqTreble", tenths(c.treble));
    putdw(OWNAPO_KEY, L"EqPreamp", tenths(c.preamp));
    putdw(OWNAPO_KEY, L"CompOn", (DWORD)c.compOn);
    putdw(OWNAPO_KEY, L"CompThreshold", tenths(c.thr));
    putdw(OWNAPO_KEY, L"CompRatio", tenths(c.ratio));
    putdw(OWNAPO_KEY, L"CompAttack", tenths(c.atk));
    putdw(OWNAPO_KEY, L"CompRelease", tenths(c.rel));
    putdw(OWNAPO_KEY, L"CompMakeup", tenths(c.makeup));
    putdw(OWNAPO_KEY, L"SBoostOn", (DWORD)c.sibOn);
    putdw(OWNAPO_KEY, L"SBoost", tenths(c.boost));
    putdw(OWNAPO_KEY, L"SBoostFreq", (DWORD)c.freq);
    putdw(OWNAPO_KEY, L"SBoostSens", tenths(c.sens));
    putdw(OWNAPO_KEY, L"SBoostRelease", (DWORD)c.srel);
    putdw(OWNAPO_KEY, L"VstHostOn", (DWORD)c.vst);
    if (c.activeEndpoint) mt_reg_put(OWNAPO_KEY, L"ActiveEndpoint", REG_SZ, 0, c.activeEndpoint);
    if (c.profileKey) {
        wchar_t prof[200];
        wcscpy(prof, OWNAPO_KEY);
        wcscat(prof, L"\\Devices\\");
        wchar_t bare[80]; int n = 0;
        for (const wchar_t* t = kMine; *t && n < 79; t++) if (*t != L'{' && *t != L'}') bare[n++] = *t;
        bare[n] = 0;
        wcscat(prof, bare);
        putdw(prof, L"EqBass", tenths(-90));
        putdw(prof, L"EqOn", 1);
        putdw(prof, L"Stages", 7);
        putdw(prof, L"MonoOn", 1);
        putdw(prof, L"MonoWeightLeftX1000", 250);
        putdw(prof, L"MonoWeightRightX1000", 750);
    }
}

/* ---------- deterministic test signal ---------- */
static uint32_t g_rng = 0x12345678u;
static float rnd(void) {
    g_rng ^= g_rng << 13; g_rng ^= g_rng >> 17; g_rng ^= g_rng << 5;
    return (float)((double)(g_rng & 0xFFFFFF) / 8388608.0 - 1.0);
}
static void fill_input(float* b, unsigned frames, unsigned ch, double rate, int kind) {
    for (unsigned f = 0; f < frames; f++) {
        double t = (double)f / rate;
        double v = 0.09 * sin(2 * M_PI * 180 * t) + 0.05 * sin(2 * M_PI * 360 * t) + 0.02 * sin(2 * M_PI * 6500 * t);
        for (unsigned c = 0; c < ch; c++) {
            float x;
            if (kind == 1) x = 0.0f;
            else if (kind == 2) x = (float)(v * 0.5) + (c == 0 ? rnd() * 0.01f : 0.0f);
            else x = (float)(v * (c == 0 ? 1.0 : 0.7)) + rnd() * 0.01f;
            if (kind == 2 && ((f / 37) % 11) == 0 && c == 0) x = NAN;
            b[(size_t)f * ch + c] = x;
        }
    }
}

/* ---------- output ---------- */
static const char* g_outdir = "/tmp/apo-shell";
static void print_fmt(const char* tag, IAudioMediaType* t) {
    if (!t) { printf("    %s: (none)\n", tag); return; }
    UNCOMPRESSEDAUDIOFORMAT u;
    if (FAILED(t->GetUncompressedAudioFormat(&u))) { printf("    %s: unreadable\n", tag); return; }
    printf("    %s: subtype=0x%08x ch=%u container=%u valid=%u rate=%.0f mask=0x%08x\n", tag,
           (unsigned)u.guidFormatType.Data1, (unsigned)u.dwSamplesPerFrame, (unsigned)u.dwBytesPerSampleContainer,
           (unsigned)u.dwValidBitsPerSample, (double)u.fFramesPerSecond, (unsigned)u.dwChannelMask);
}
static void dump(const char* name, const float* b, size_t n) {
    char path[512];
    snprintf(path, sizeof path, "%s/%s.f32", g_outdir, name);
    FILE* f = fopen(path, "wb");
    if (!f) { printf("    dump failed %s\n", path); return; }
    fwrite(b, sizeof(float), n, f);
    fclose(f);
}
static void print_live(void) {
    printf("    live: blocks=%u fallbacks=%u peakin=%u peakout=%u lockch=%u mono=%u lockfloat=%u stages=%u initcount=%u lockcount=%u\n",
           getdw(OWNAPO_KEY, L"LiveBlocks"), getdw(OWNAPO_KEY, L"LiveFallbacks"),
           getdw(OWNAPO_KEY, L"LivePeakInX1000"), getdw(OWNAPO_KEY, L"LivePeakOutX1000"),
           getdw(OWNAPO_KEY, L"LiveLockChannels"), getdw(OWNAPO_KEY, L"LiveMono"),
           getdw(OWNAPO_KEY, L"LiveLockFloat"), getdw(OWNAPO_KEY, L"LiveStages"),
           getdw(OWNAPO_KEY, L"LiveInitCount"), getdw(OWNAPO_KEY, L"LiveLockCount"));
}

/* ---------- one full stream through the shell ---------- */
struct Run {
    const char* name;
    Cfg cfg;
    int ch;
    double rate;
    int separate;      /* 1 = Windows handed two different buffers */
    int inputKind;     /* 0 signal, 1 silence, 2 signal with NaN samples */
    int aggregated;
    int noFormat;
    int doubleLock;
};

static void run_case(const Run& r) {
    const unsigned frames = 480, blocks = 24;
    const size_t n = (size_t)frames * r.ch;
    apply_cfg(r.cfg);
    g_rng = 0x12345678u;
    printf("== %s (ch=%d rate=%.0f separate=%d input=%d aggregated=%d noformat=%d doublelock=%d)\n",
           r.name, r.ch, r.rate, r.separate, r.inputKind, r.aggregated, r.noFormat, r.doubleLock);

    HRESULT hr = DllRegisterServer(); printf("  register: 0x%08x\n", (unsigned)hr);
    hr = DllUnregisterServer(); printf("  unregister: 0x%08x\n", (unsigned)hr);
    hr = DllCanUnloadNow(); printf("  canunload(before): 0x%08x\n", (unsigned)hr);

    IClassFactory* fac = 0;
    hr = DllGetClassObject(CLSID_MicTuneAPO, __uuidof(IClassFactory), (void**)&fac);
    printf("  getclassobject: 0x%08x\n", (unsigned)hr);
    if (FAILED(hr) || !fac) return;
    hr = DllGetClassObject(IID_IAudioProcessingObject, __uuidof(IClassFactory), (void**)&fac);
    printf("  getclassobject(other class): 0x%08x\n", (unsigned)hr);
    fac->Release();

    Outer outer;
    IUnknown* obj = 0;
    hr = fac->CreateInstance(r.aggregated ? &outer : 0, __uuidof(IUnknown), (void**)&obj);
    printf("  createinstance: 0x%08x\n", (unsigned)hr);
    if (FAILED(hr) || !obj) return;
    if (r.aggregated) outer.inner = obj;

    IUnknown* root = r.aggregated ? (IUnknown*)&outer : obj;
    IAudioProcessingObject* apo = 0;
    IAudioProcessingObjectRT* rt = 0;
    IAudioProcessingObjectConfiguration* conf = 0;
    IAudioSystemEffects2* fx = 0;
    printf("  qi apo: 0x%08x\n", (unsigned)root->QueryInterface(IID_IAudioProcessingObject, (void**)&apo));
    printf("  qi rt: 0x%08x\n", (unsigned)root->QueryInterface(IID_IAudioProcessingObjectRT, (void**)&rt));
    printf("  qi conf: 0x%08x\n", (unsigned)root->QueryInterface(IID_IAudioProcessingObjectConfiguration, (void**)&conf));
    printf("  qi effects2: 0x%08x\n", (unsigned)root->QueryInterface(IID_IAudioSystemEffects2, (void**)&fx));
    { void* bad = (void*)1; printf("  qi nonsense: 0x%08x null=%d\n",
        (unsigned)root->QueryInterface(IID_IAudioMediaType_local, &bad), bad == 0); }

    APO_REG_PROPERTIES* rp = 0;
    hr = apo->GetRegistrationProperties(&rp);
    printf("  regprops: 0x%08x\n", (unsigned)hr);
    if (rp) {
        printf("    clsid=%08x-%04x-%04x flags=0x%x name=\"%ls\" copy=\"%ls\" v=%u.%u in=%u/%u out=%u/%u max=%u nif=%u iid=%08x\n",
               (unsigned)rp->clsid.Data1, (unsigned)rp->clsid.Data2, (unsigned)rp->clsid.Data3, (unsigned)rp->Flags,
               rp->szFriendlyName, rp->szCopyrightInfo, (unsigned)rp->u32MajorVersion, (unsigned)rp->u32MinorVersion,
               (unsigned)rp->u32MinInputConnections, (unsigned)rp->u32MaxInputConnections,
               (unsigned)rp->u32MinOutputConnections, (unsigned)rp->u32MaxOutputConnections,
               (unsigned)rp->u32MaxInstances, (unsigned)rp->u32NumAPOInterfaces,
               (unsigned)rp->iidAPOInterfaceList[0].Data1);
        CoTaskMemFree(rp);
    }
    HNSTIME lat = -1; printf("  latency: 0x%08x value=%lld\n", (unsigned)apo->GetLatency(&lat), (long long)lat);
    printf("  reset: 0x%08x\n", (unsigned)apo->Reset());
    printf("  calc: in(%u)=%u out(%u)=%u\n", 480u, (unsigned)rt->CalcInputFrames(480), 480u, (unsigned)rt->CalcOutputFrames(480));
    { GUID* ids = 0; UINT cnt = 0; hr = fx->GetEffectsList(&ids, &cnt, 0);
      printf("  effects: 0x%08x count=%u id=%08x\n", (unsigned)hr, (unsigned)cnt, ids ? (unsigned)ids[0].Data1 : 0u);
      if (ids) CoTaskMemFree(ids); }

    Store store(kMine);
    APOInitSystemEffects init;
    memset(&init, 0, sizeof init);
    init.APOInit.cbSize = sizeof init;
    init.pAPOEndpointProperties = &store;
    init.bIsInput = 1;
    printf("  initialize: 0x%08x\n", (unsigned)apo->Initialize(sizeof init, (BYTE*)&init));

    Fmt* req = new Fmt(IeeeFloatSubtype, (DWORD)r.ch, 4, 32, (float)r.rate, 0x3);
    IAudioMediaType* sup = 0;
    hr = apo->IsInputFormatSupported(0, req, &sup);
    printf("  isinputsupported: 0x%08x\n", (unsigned)hr);
    print_fmt("accepted", sup);
    if (sup) { sup->Release(); sup = 0; }
    hr = apo->IsOutputFormatSupported(0, req, &sup);
    printf("  isoutputsupported: 0x%08x\n", (unsigned)hr);
    print_fmt("accepted", sup);
    if (sup) { sup->Release(); sup = 0; }
    UINT32 gotCh = 0; hr = apo->GetInputChannelCount(&gotCh);
    printf("  inputchannels: 0x%08x ch=%u\n", (unsigned)hr, (unsigned)gotCh);
    printf("  isinputsupported(null): 0x%08x\n", (unsigned)apo->IsInputFormatSupported(0, 0, &sup));

    APO_CONNECTION_DESCRIPTOR desc;
    memset(&desc, 0, sizeof desc);
    desc.u32MaxFrameCount = frames;
    desc.pFormat = r.noFormat ? 0 : req;
    APO_CONNECTION_DESCRIPTOR* din[1] = {&desc};
    APO_CONNECTION_DESCRIPTOR* dout[1] = {&desc};
    hr = conf->LockForProcess(1, din, 1, dout);
    printf("  lock: 0x%08x\n", (unsigned)hr);
    if (r.doubleLock) printf("  lock again: 0x%08x\n", (unsigned)conf->LockForProcess(1, din, 1, dout));

    float* inbuf = (float*)calloc(n, sizeof(float));
    float* outbuf = (float*)malloc(n * sizeof(float));
    for (size_t i = 0; i < n; i++) outbuf[i] = 1234.5f;   /* filler: a passthrough must not leave it here */
    APO_CONNECTION_PROPERTY pin, pout;
    APO_CONNECTION_PROPERTY* pinp[1] = {&pin};
    APO_CONNECTION_PROPERTY* poutp[1] = {&pout};
    for (unsigned b = 0; b < blocks; b++) {
        fill_input(inbuf, frames, (unsigned)r.ch, r.rate, r.inputKind);
        pin.pBuffer = (UINT_PTR)inbuf; pin.u32ValidFrameCount = frames; pin.u32BufferFlags = BUFFER_VALID; pin.u32Signature = 0;
        if (r.separate) {
            pout.pBuffer = (UINT_PTR)outbuf;
        } else {
            pout.pBuffer = (UINT_PTR)inbuf;
        }
        pout.u32ValidFrameCount = 0; pout.u32BufferFlags = BUFFER_INVALID; pout.u32Signature = 0;
        rt->APOProcess(1, pinp, 1, poutp);
        if (pout.u32ValidFrameCount != frames || pout.u32BufferFlags != BUFFER_VALID) {
            printf("    block %u: valid=%u flags=%u\n", b, (unsigned)pout.u32ValidFrameCount, (unsigned)pout.u32BufferFlags);
        }
    }
    const float* result = r.separate ? outbuf : inbuf;
    dump(r.name, result, n);
    { double sum = 0, peak = 0; unsigned nan = 0;
      for (size_t i = 0; i < n; i++) { float v = result[i];
          if (v != v) nan++; else { sum += v; if (fabs((double)v) > peak) peak = fabs((double)v); } }
      printf("    out: n=%zu sum=%.9g peak=%.9g nan=%u\n", n, sum, peak, nan); }
    printf("  unlock: 0x%08x\n", (unsigned)conf->UnlockForProcess());
    if (r.doubleLock) printf("  unlock again: 0x%08x\n", (unsigned)conf->UnlockForProcess());
    print_live();

    if (conf) conf->Release();
    if (rt) rt->Release();
    if (fx) fx->Release();
    if (apo) apo->Release();
    req->Release();
    free(inbuf); free(outbuf);
    if (r.aggregated) { obj->Release(); }
    else { obj->Release(); }
    printf("  canunload(after): 0x%08x\n", (unsigned)DllCanUnloadNow());
}

/* ---------- the format edges: what is accepted, what is suggested instead ---------- */
static void fmt_case(const char* name, Fmt* opposite, Fmt* requested) {
    apply_cfg(Cfg());
    printf("== %s\n", name);
    IClassFactory* fac = 0;
    if (FAILED(DllGetClassObject(CLSID_MicTuneAPO, __uuidof(IClassFactory), (void**)&fac))) { printf("  factory failed\n"); return; }
    IUnknown* obj = 0;
    if (FAILED(fac->CreateInstance(0, __uuidof(IUnknown), (void**)&obj))) { printf("  create failed\n"); return; }
    IAudioProcessingObject* apo = 0;
    obj->QueryInterface(IID_IAudioProcessingObject, (void**)&apo);
    Store store(kMine);
    APOInitSystemEffects init;
    memset(&init, 0, sizeof init);
    init.APOInit.cbSize = sizeof init;
    init.pAPOEndpointProperties = &store;
    apo->Initialize(sizeof init, (BYTE*)&init);
    IAudioMediaType* sup = 0;
    HRESULT hr = apo->IsInputFormatSupported(opposite, requested, &sup);
    printf("  in: 0x%08x\n", (unsigned)hr);
    print_fmt("suggested", sup);
    if (sup) { sup->Release(); sup = 0; }
    hr = apo->IsOutputFormatSupported(opposite, requested, &sup);
    printf("  out: 0x%08x\n", (unsigned)hr);
    print_fmt("suggested", sup);
    if (sup) { sup->Release(); sup = 0; }
    /* and the lock that follows a suggested format: the suggestion must be usable */
    UINT32 ch = 0; apo->GetInputChannelCount(&ch);
    printf("  channels now: %u\n", (unsigned)ch);
    apo->Release();
    obj->Release();
}

int main(int argc, char** argv) {
    if (argc > 1) g_outdir = argv[1];
    Run base;
    base.cfg = Cfg();
    base.ch = 2; base.rate = 48000; base.separate = 0; base.inputKind = 0;
    base.aggregated = 0; base.noFormat = 0; base.doubleLock = 0;

    /* every channel count and rate the audit names, in place and with two buffers */
    struct Shape { int ch; double rate; };
    const Shape shapes[] = {{1, 44100}, {2, 44100}, {2, 48000}, {2, 96000}, {4, 44100}, {4, 96000},
                            {6, 48000}, {6, 96000}, {8, 44100}, {8, 48000}, {8, 96000}};
    char names[64];
    for (const Shape& s : shapes) {
        for (int sep = 0; sep < 2; sep++) {
            Run r = base;
            snprintf(names, sizeof names, "shape_%dch_%.0f%s", s.ch, s.rate, sep ? "_separate" : "_inplace");
            r.name = names; r.ch = s.ch; r.rate = s.rate; r.separate = sep;
            run_case(r);
        }
    }

    /* mono weights per mode */
    {
        struct MonoCase { const char* name; int wl, wr; } m[] = {
            {"mono_mix", 500, 500}, {"mono_left", 1000, 0}, {"mono_right", 0, 1000},
            {"mono_zero_weights", 0, 0}, {"mono_uneven", 250, 750}};
        for (const MonoCase& mc : m) {
            Run r = base;
            r.name = mc.name; r.cfg.mono = 1; r.cfg.wl = mc.wl; r.cfg.wr = mc.wr;
            run_case(r);
        }
        Run r = base; r.name = "mono_one_channel"; r.ch = 1; r.cfg.mono = 1; run_case(r);
    }

    /* safe mode, passthrough for a microphone that is not the active one, stages off */
    { Run r = base; r.name = "safe_mode"; r.cfg.safe = 1; run_case(r); }
    { Run r = base; r.name = "not_active_endpoint"; r.cfg.activeEndpoint = kOther; run_case(r); }
    { Run r = base; r.name = "active_endpoint_is_me"; r.cfg.activeEndpoint = kMine; run_case(r); }
    { Run r = base; r.name = "stages_zero"; r.cfg.stages = 0; run_case(r); }
    { Run r = base; r.name = "profile_key"; r.cfg.profileKey = 1; run_case(r); }

    /* input edges: silence, NaN */
    { Run r = base; r.name = "silent_input"; r.cfg.stages = 0; r.cfg.safe = 0; r.inputKind = 1; run_case(r); }
    { Run r = base; r.name = "nan_input"; r.inputKind = 2; run_case(r); }
    { Run r = base; r.name = "silent_input_dsp_on"; r.inputKind = 1; run_case(r); }

    /* demo switch, and a format Windows never hands an APO */
    { Run r = base; r.name = "demo_silence"; r.cfg.demo = 2; run_case(r); }
    { Run r = base; r.name = "demo_quiet"; r.cfg.demo = 1; run_case(r); }
    { Run r = base; r.name = "no_format"; r.noFormat = 1; run_case(r); }

    /* the shell itself */
    { Run r = base; r.name = "aggregated"; r.aggregated = 1; run_case(r); }
    { Run r = base; r.name = "aggregated_separate"; r.aggregated = 1; r.separate = 1; run_case(r); }
    { Run r = base; r.name = "double_lock"; r.doubleLock = 1; run_case(r); }

    /* the S_FALSE suggestion path */
    {
        Fmt int16(SubtypePcm, 2, 2, 16, 48000, 0x3);
        Fmt f48(SubtypePcm, 2, 4, 32, 48000, 0x3);
        Fmt ok48(IeeeFloatSubtype, 2, 4, 32, 48000, 0x3);
        Fmt ok441(IeeeFloatSubtype, 2, 4, 32, 44100, 0x3);
        Fmt ch12(IeeeFloatSubtype, 12, 4, 32, 48000, 0x3);
        Fmt ch0(IeeeFloatSubtype, 0, 4, 32, 48000, 0x3);
        Fmt v24(IeeeFloatSubtype, 2, 4, 24, 48000, 0x3);
        Fmt rate0(IeeeFloatSubtype, 2, 4, 32, 0, 0x3);
        fmt_case("fmt_pcm16_requested", 0, &int16);
        fmt_case("fmt_float32_ok", 0, &ok48);
        fmt_case("fmt_12_channels", 0, &ch12);
        fmt_case("fmt_zero_channels", 0, &ch0);
        fmt_case("fmt_valid24", 0, &v24);
        fmt_case("fmt_rate0", 0, &rate0);
        fmt_case("fmt_opposite_44100_request_48000", &ok441, &ok48);
        fmt_case("fmt_opposite_pcm_request_float", &f48, &ok48);
        fmt_case("fmt_opposite_float_same", &ok48, &ok48);
    }

    printf("done\n");
    return 0;
}
