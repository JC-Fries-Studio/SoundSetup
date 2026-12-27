/* 1.7.3.56: the instrument, driven end to end through the real apo/MicTuneAPO.cpp and the Win32 shim, with a stream
   LEFT OPEN while the settings worker runs.

   What it proves, and why each check fails if the change is taken out:
   1. LiveNeural, LiveNeuralRunning, LiveLoadedOn, LiveLoadedNeural, LiveBlockCount, LiveWorstBlockUs, LiveWorstChainUs
      and LivePeriodUs are in the registry WHILE THE STREAM IS OPEN. 1.7.3.55 wrote them only in ReportStats, which runs
      from UnlockForProcess, so with the stream open they were absent and every one of them described the last stream
      that had ENDED. That is the defect of 23 Dec: his log said LiveNeural 0 while he was hearing the stage.
   2. LiveNeuralRunning says 1 when the stage is really running (clean-up off, box ticked), and 0 when the clean-up is
      on, so the field is not a copy of the setting.
   3. LiveLoadedOn / LiveLoadedNeural are the values the filter loaded.
   4. LivePeakInX1000 holds the loudest block of the stream after quiet blocks have followed it. 1.7.3.55 stored the LAST
      block's peak, so it read 0 whenever the stream happened to end on a quiet block.
   5. The log says which settings key this instance read, in full, and the block-time line reports the filter's own time
      and the plugin wait apart from each other.
   Usage: instrument_live_test [log path]

   What it proves, and why each check would fail if the rule were taken out:
   1. With the neural stage on, the sound does not depend on the dB noise reduction at all: 60 tenths (6 dB) and 0
      give the SAME samples. 1.7.3.49 zeroed the amount after copying it into the snapshot, so the copy the filter ran
      kept the preset's value and the spectral reducer worked underneath the neural stage; this comparison is what
      catches that coming back.
   2. The reducer does still act when the neural stage is off, so check 1 is not two runs of nothing: 6 dB and 0 dB
      differ then.
   3. With the voice clean-up switched off (the Off preset writes On 0), the neural stage does not run either: the
      sound comes through untouched, sample for sample.
   Usage: neural_apo_test [log path] */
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
static const IID kIID_APO   = {0xFD7F2B29,0x24D0,0x4B5C,{0xB1,0x77,0x59,0x2C,0x39,0xF9,0xCA,0x10}};
static const IID kIID_RT    = {0x9E1D6A6D,0xDDBC,0x4E95,{0xA4,0xC7,0xAD,0x64,0xBA,0x37,0x84,0x6C}};
static const IID kIID_CONF  = {0x0E5ED805,0xABA6,0x49C3,{0x8F,0x9A,0x2B,0x8C,0x88,0x9C,0x4F,0xA8}};
static const GUID CLSID_MicTuneAPO = {0xA3F1C2E4, 0x7B5D, 0x4A96, {0x8E,0x2C,0x1D,0x0F,0x9B,0x8A,0x7C,0x65}};
static const GUID IeeeFloatSubtype = {0x00000003, 0x0000, 0x0010, {0x80,0x00,0x00,0xaa,0x00,0x38,0x9b,0x71}};
static const GUID IID_IAudioMediaType_local = {0x4E997F73, 0xB71F, 0x4798, {0x87,0x3B,0xED,0x7D,0xFC,0xF1,0x5B,0x4D}};
static const PROPERTYKEY PKEY_AudioEndpoint_GUID = {{0x1da5d803,0xd492,0x4edd,{0x8c,0x23,0xe0,0xc0,0xff,0xee,0x7f,0x0e}},4};
#define OWNAPO_KEY L"SOFTWARE\\JCFriesStudio\\MicTune\\OwnApo"
static const wchar_t* kMine = L"{a3f1c2e4-7b5d-4a96-8e2c-1d0f9b8a7c65}";

struct Fmt : IAudioMediaType {
    UNCOMPRESSEDAUDIOFORMAT u; WAVEFORMATEXTENSIBLE wfx; long ref = 1;
    Fmt(const GUID& t, DWORD ch, float rate) {
        memset(&u,0,sizeof u); u.guidFormatType=t; u.dwSamplesPerFrame=ch; u.dwBytesPerSampleContainer=4;
        u.dwValidBitsPerSample=32; u.fFramesPerSecond=rate; u.dwChannelMask=0x3;
        memset(&wfx,0,sizeof wfx); wfx.Format.wFormatTag=WAVE_FORMAT_EXTENSIBLE; wfx.Format.nChannels=(WORD)ch;
        wfx.Format.nSamplesPerSec=(DWORD)rate; wfx.Format.wBitsPerSample=32; wfx.Format.nBlockAlign=(WORD)(ch*4);
        wfx.Format.nAvgBytesPerSec=(DWORD)(rate*ch*4); wfx.Format.cbSize=sizeof(WAVEFORMATEXTENSIBLE)-sizeof(WAVEFORMATEX);
        wfx.Samples.wValidBitsPerSample=32; wfx.dwChannelMask=0x3; wfx.SubFormat=t;
    }
    HRESULT QueryInterface(REFIID riid, void** ppv) override { if(!ppv) return E_POINTER;
        if (riid==__uuidof(IUnknown)||riid==IID_IAudioMediaType_local){*ppv=(IAudioMediaType*)this;AddRef();return S_OK;} *ppv=0; return E_NOINTERFACE; }
    ULONG AddRef() override { return (ULONG)InterlockedIncrement(&ref); }
    ULONG Release() override { long r=InterlockedDecrement(&ref); if(!r) delete this; return (ULONG)r; }
    HRESULT IsCompressedFormat(BOOL* pf) override { if(!pf) return E_POINTER; *pf=FALSE; return S_OK; }
    HRESULT IsEqual(IAudioMediaType* o, DWORD* f) override { (void)o; if(!f) return E_POINTER; *f=0; return S_OK; }
    const WAVEFORMATEX* GetAudioFormat() override { return &wfx.Format; }
    HRESULT GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* p) override { if(!p) return E_POINTER; *p=u; return S_OK; }
};
struct Store : IPropertyStore {
    wchar_t guid[80]; long ref = 1;
    explicit Store(const wchar_t* g){ wcsncpy(guid,g,79); guid[79]=0; }
    HRESULT QueryInterface(REFIID riid, void** ppv) override { if(!ppv) return E_POINTER;
        if (riid==__uuidof(IUnknown)){*ppv=(IPropertyStore*)this;AddRef();return S_OK;} *ppv=0; return E_NOINTERFACE; }
    ULONG AddRef() override { return (ULONG)InterlockedIncrement(&ref); }
    ULONG Release() override { long r=InterlockedDecrement(&ref); if(!r) delete this; return (ULONG)r; }
    HRESULT GetCount(DWORD* c) override { if(c)*c=1; return S_OK; }
    HRESULT GetAt(DWORD i, PROPERTYKEY* k) override { (void)i; if(k)*k=PKEY_AudioEndpoint_GUID; return S_OK; }
    HRESULT GetValue(REFPROPERTYKEY k, PROPVARIANT* v) override { (void)k; if(!v) return E_POINTER;
        memset(v,0,sizeof *v); v->vt=VT_LPWSTR; size_t n=wcslen(guid)+1; v->pwszVal=(wchar_t*)CoTaskMemAlloc(n*sizeof(wchar_t));
        wcscpy(v->pwszVal,guid); return S_OK; }
    HRESULT SetValue(REFPROPERTYKEY k, const PROPVARIANT* v) override { (void)k;(void)v; return E_NOTIMPL; }
    HRESULT Commit() override { return S_OK; }
};
struct Obj { IUnknown* obj; IAudioProcessingObject* apo; IAudioProcessingObjectRT* rt; IAudioProcessingObjectConfiguration* conf; };

static int Make(Obj& o, Fmt* f) {
    IClassFactory* fac = 0;
    if (FAILED(DllGetClassObject(CLSID_MicTuneAPO, __uuidof(IClassFactory), (void**)&fac))) return 0;
    if (FAILED(fac->CreateInstance(0, __uuidof(IUnknown), (void**)&o.obj))) return 0;
    if (FAILED(o.obj->QueryInterface(kIID_APO, (void**)&o.apo))) return 0;
    o.obj->QueryInterface(kIID_RT, (void**)&o.rt);
    o.obj->QueryInterface(kIID_CONF, (void**)&o.conf);
    Store store(kMine); APOInitSystemEffects init; memset(&init,0,sizeof init);
    init.APOInit.cbSize = sizeof init; init.pAPOEndpointProperties = &store; init.bIsInput = 1;
    if (FAILED(o.apo->Initialize(sizeof init,(BYTE*)&init))) return 0;
    (void)f; return 1;
}

enum { FRAMES = 480, N = FRAMES, BLOCKS = 200 };
static float inbuf[N], outbuf[N];

static unsigned g_rng = 0x12345678u;
static double g_pa, g_pb, g_pc;
static float noise(void) { g_rng ^= g_rng << 13; g_rng ^= g_rng >> 17; g_rng ^= g_rng << 5; return (float)((double)(g_rng & 0xFFFFFF) / 8388608.0 - 1.0); }
/* steady room noise, the shape of a fan or a room: what the neural stage is for */
static float room(void)
{
    double w = noise();
    g_pa = 0.995 * g_pa + 0.05 * w; g_pb = 0.98 * g_pb + 0.12 * w; g_pc = 0.9 * g_pc + 0.4 * w;
    return (float)(0.02 * (g_pa * 3.0 + g_pb * 1.2 + g_pc * 0.4));
}

/* The generator runs on across the blocks: resetting it per block would feed the model the same 10 ms over and over,
   a perfectly periodic sound, which the pitch analysis treats as a voice and leaves alone. Seeded once per run, so two
   runs see exactly the same sound. */
static void seedInput(void) { g_rng = 0x12345678u; g_pa = g_pb = g_pc = 0.0; }
static void fillInput(void) { for (int i = 0; i < N; i++) inbuf[i] = room(); }

/* Run one stream: the settings are already in the registry, the filter is created fresh, and the last block's output is
   copied to out. Returns 0 when the stream could not be driven. */
static int runStream(float* out, int* blocks) {
    Fmt* f = new Fmt(IeeeFloatSubtype, 1, 48000.0f);
    APO_CONNECTION_DESCRIPTOR d; memset(&d, 0, sizeof d); d.u32MaxFrameCount = FRAMES; d.pFormat = f;
    APO_CONNECTION_DESCRIPTOR* din[1] = {&d}; APO_CONNECTION_DESCRIPTOR* dout[1] = {&d};
    Obj o; memset(&o, 0, sizeof o);
    if (!Make(o, f)) return 0;
    if (FAILED(o.conf->LockForProcess(1, din, 1, dout))) return 0;
    seedInput();
    for (int b = 0; b < BLOCKS; b++) {
        fillInput();
        memcpy(outbuf, inbuf, sizeof outbuf);
        APO_CONNECTION_PROPERTY pin, pout; APO_CONNECTION_PROPERTY* pinp[1] = {&pin}; APO_CONNECTION_PROPERTY* poutp[1] = {&pout};
        pin.pBuffer = (UINT_PTR)outbuf; pin.u32ValidFrameCount = FRAMES; pin.u32BufferFlags = BUFFER_VALID; pin.u32Signature = 0;
        pout.pBuffer = (UINT_PTR)outbuf; pout.u32ValidFrameCount = 0; pout.u32BufferFlags = BUFFER_INVALID; pout.u32Signature = 0;
        o.rt->APOProcess(1, pinp, 1, poutp);
        if (b == BLOCKS - 1) memcpy(out, outbuf, sizeof outbuf);
    }
    *blocks = BLOCKS;
    o.conf->UnlockForProcess();
    o.obj->Release();
    return 1;
}

static void settings(DWORD on, DWORD neural, DWORD noise_db_x10, DWORD split = 1, DWORD mix = 0) {
    while (g_mt_reg) { MtRegValue* n = g_mt_reg->next; free(g_mt_reg); g_mt_reg = n; }
    mt_reg_put(OWNAPO_KEY, L"SafeMode", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"Stages", REG_DWORD, 7, 0);
    mt_reg_put(OWNAPO_KEY, L"On", REG_DWORD, on, 0);
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"NoiseDbX10", REG_DWORD, noise_db_x10, 0);
    mt_reg_put(OWNAPO_KEY, L"GateOn", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"Declick", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"NeuralNoise", REG_DWORD, neural, 0);
    mt_reg_put(OWNAPO_KEY, L"NeuralSplit", REG_DWORD, split, 0);
    mt_reg_put(OWNAPO_KEY, L"NeuralMix", REG_DWORD, mix, 0);
    mt_reg_put(OWNAPO_KEY, L"EqOn", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"CompOn", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"SBoostOn", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"HumOn", REG_DWORD, 0, 0);
    mt_reg_put(OWNAPO_KEY, L"GainPercent", REG_DWORD, 100, 0);
    mt_reg_put(OWNAPO_KEY, L"MonoOn", REG_DWORD, 0, 0);
}

/* A second-order high-pass at 5 kHz, so the test can look at what happens to the band an s lives in. */
static void highpass5k(const float* x, float* y, int n)
{
    double w = 2.0 * 3.14159265358979323846 * 5000.0 / 48000.0, c = cos(w), s = sin(w), q = 0.70710678118654752440, al = s / (2.0 * q);
    double a0 = 1.0 + al, b0 = (1.0 + c) * 0.5 / a0, b1 = -(1.0 + c) / a0, b2 = b0, a1 = -2.0 * c / a0, a2 = (1.0 - al) / a0;
    double z1 = 0.0, z2 = 0.0;
    for (int i = 0; i < n; i++) { double xx = x[i], yy = b0 * xx + z1; z1 = b1 * xx - a1 * yy + z2; z2 = b2 * xx - a2 * yy; y[i] = (float)yy; }
}
static double rmsf(const float* x, int n) { double e = 0.0; for (int i = 0; i < n; i++) e += (double)x[i] * x[i]; return sqrt(e / (n > 0 ? n : 1)); }
static double dbf(double v) { return 20.0 * log10(v > 1e-12 ? v : 1e-12); }


static float a[N];

/* the same settings again under this endpoint's own profile key, which is the key the filter prefers when it exists */
static void copy_to_device(void) {
    wchar_t dev[200]; int n = 0;
    for (int i = 0; OWNAPO_KEY[i] && n < 150; i++) dev[n++] = OWNAPO_KEY[i];
    { const wchar_t* dd = L"\\Devices\\"; for (int i = 0; dd[i] && n < 170; i++) dev[n++] = dd[i]; }
    /* the filter and the app both use the bare, lowercase guid (apo/MicTuneAPO.cpp Initialize strips the braces and
       lowercases; src/OwnApo.cs ProfilePath does the same), so the test writes that form */
    const wchar_t* bare = L"a3f1c2e4-7b5d-4a96-8e2c-1d0f9b8a7c65";
    for (int i = 0; bare[i] && n < 198; i++) dev[n++] = bare[i];
    dev[n] = 0;
    for (MtRegValue* r = g_mt_reg; r; r = r->next)
        if (wcscmp(r->path, OWNAPO_KEY) == 0) mt_reg_put(dev, r->name, r->type, r->dword, r->str);
}

static DWORD reg_dword(const wchar_t* name, DWORD missing) {
    MtRegValue* r = mt_reg_find(OWNAPO_KEY, name);
    return r && r->type == REG_DWORD ? r->dword : missing;
}

int main(int argc, char** argv)
{
    setvbuf(stdout, 0, _IONBF, 0);
    const char* log = argc > 1 ? argv[1] : "/tmp/mt-instrument.log";
    remove(log);
    setenv("MT_APO_LOG", log, 1);
    int fails = 0, checks = 0;
    #define CHECK(cond, msg) do { checks++; if (cond) printf("  PASS  %s\n", msg); else { printf("  FAIL  %s\n", msg); fails++; } } while (0)

    /* the clean-up OFF and the box ticked: the one state where the stage runs (1.7.3.51 rule) */
    settings(0, 1, 0);
    copy_to_device();   /* the filter must then read the per-microphone key, and say so in the log */

    Fmt* f = new Fmt(IeeeFloatSubtype, 1, 48000.0f);
    APO_CONNECTION_DESCRIPTOR d; memset(&d, 0, sizeof d); d.u32MaxFrameCount = FRAMES; d.pFormat = f;
    APO_CONNECTION_DESCRIPTOR* din[1] = {&d}; APO_CONNECTION_DESCRIPTOR* dout[1] = {&d};
    Obj o; memset(&o, 0, sizeof o);
    if (!Make(o, f)) { printf("FAIL could not create the filter\n"); return 1; }
    if (FAILED(o.conf->LockForProcess(1, din, 1, dout))) { printf("FAIL could not lock\n"); return 1; }

    seedInput();
    /* one loud block first, then quiet blocks: the running maximum has to keep the loud one */
    for (int b = 0; b < 40; b++) {
        fillInput();
        if (b == 0) for (int i = 0; i < N; i++) inbuf[i] = (float)((i & 1) ? 0.5 : -0.5);
        else for (int i = 0; i < N; i++) inbuf[i] *= 0.02f;
        memcpy(outbuf, inbuf, sizeof outbuf);
        APO_CONNECTION_PROPERTY pin, pout; APO_CONNECTION_PROPERTY* pinp[1] = {&pin}; APO_CONNECTION_PROPERTY* poutp[1] = {&pout};
        pin.pBuffer = (UINT_PTR)outbuf; pin.u32ValidFrameCount = FRAMES; pin.u32BufferFlags = BUFFER_VALID; pin.u32Signature = 0;
        pout.pBuffer = (UINT_PTR)outbuf; pout.u32ValidFrameCount = 0; pout.u32BufferFlags = BUFFER_INVALID; pout.u32Signature = 0;
        o.rt->APOProcess(1, pinp, 1, poutp);
    }

    /* THE STREAM STAYS OPEN. The settings worker publishes about every two seconds; wait for it. */
    DWORD seen = 0xFFFFFFFFu;
    for (int i = 0; i < 120 && seen == 0xFFFFFFFFu; i++) { Sleep(100); seen = reg_dword(L"LiveBlockCount", 0xFFFFFFFFu); }
    printf("  LiveBlockCount read with the stream still open: %lu (missing = 0xFFFFFFFF)\n", (unsigned long)seen);

    CHECK(seen != 0xFFFFFFFFu, "1.7.3.56: LiveBlockCount is published WHILE the stream is open, not only when it ends (1.7.3.55 wrote it from UnlockForProcess)");
    CHECK(reg_dword(L"LiveNeural", 0xFFFFFFFFu) == 1, "1.7.3.56: LiveNeural (what the filter was TOLD) is published live and reads 1");
    CHECK(reg_dword(L"LiveNeuralRunning", 0xFFFFFFFFu) == 1, "1.7.3.56: LiveNeuralRunning says the stage is really running on the sound now");
    CHECK(reg_dword(L"LiveLoadedOn", 0xFFFFFFFFu) == 0 && reg_dword(L"LiveLoadedNeural", 0xFFFFFFFFu) == 1,
          "1.7.3.56: LiveLoadedOn 0 and LiveLoadedNeural 1 are the values this instance loaded");
    CHECK(reg_dword(L"LiveProfileUsed", 0xFFFFFFFFu) == 1, "1.7.3.56: LiveProfileUsed is refreshed live and says the per-microphone key was read");
    CHECK(reg_dword(L"LivePeriodUs", 0xFFFFFFFFu) == 10000, "1.7.3.56: LivePeriodUs is published live (10000 us for 480 frames at 48 kHz)");
    CHECK(reg_dword(L"LiveWorstBlockUs", 0xFFFFFFFFu) != 0xFFFFFFFFu, "1.7.3.56: LiveWorstBlockUs is published live");
    CHECK(reg_dword(L"LiveWorstChainUs", 0xFFFFFFFFu) != 0xFFFFFFFFu, "1.7.3.56: LiveWorstChainUs (the plugin wait) is published live");
    { DWORD pin = reg_dword(L"LivePeakInX1000", 0);
      printf("  LivePeakInX1000 with the stream open: %lu (the loud block was 500; the last block is about 10)\n", (unsigned long)pin);
      CHECK(pin >= 400, "1.7.3.56: LivePeakInX1000 is a running maximum over the stream, so a quiet last block cannot zero it"); }

    /* the same state with the clean-up ON: told on, but not running, and the two fields must disagree */
    o.conf->UnlockForProcess();
    o.obj->Release();
    settings(1, 1, 60);
    {
        Obj o2; memset(&o2, 0, sizeof o2);
        if (!Make(o2, f)) { printf("FAIL could not create the second filter\n"); return 1; }
        if (FAILED(o2.conf->LockForProcess(1, din, 1, dout))) { printf("FAIL could not lock the second stream\n"); return 1; }
        seedInput();
        for (int b = 0; b < 40; b++) {
            fillInput();
            memcpy(outbuf, inbuf, sizeof outbuf);
            APO_CONNECTION_PROPERTY pin, pout; APO_CONNECTION_PROPERTY* pinp[1] = {&pin}; APO_CONNECTION_PROPERTY* poutp[1] = {&pout};
            pin.pBuffer = (UINT_PTR)outbuf; pin.u32ValidFrameCount = FRAMES; pin.u32BufferFlags = BUFFER_VALID; pin.u32Signature = 0;
            pout.pBuffer = (UINT_PTR)outbuf; pout.u32ValidFrameCount = 0; pout.u32BufferFlags = BUFFER_INVALID; pout.u32Signature = 0;
            o2.rt->APOProcess(1, pinp, 1, poutp);
        }
        for (int i = 0; i < 120 && reg_dword(L"LiveNeuralRunning", 0xFFFFFFFFu) != 0; i++) Sleep(100);
        DWORD told = reg_dword(L"LiveNeural", 0xFFFFFFFFu), run = reg_dword(L"LiveNeuralRunning", 0xFFFFFFFFu), lon = reg_dword(L"LiveLoadedOn", 0xFFFFFFFFu);
        printf("  clean-up on, box ticked: told %lu, running %lu, loaded On %lu\n", (unsigned long)told, (unsigned long)run, (unsigned long)lon);
        CHECK(run == 0, "1.7.3.56: LiveNeuralRunning is 0 while the clean-up is on, so it is not a copy of the setting");
        CHECK(lon == 1, "1.7.3.56: LiveLoadedOn is 1 in that state, so the field pair can disagree where it must");
        o2.conf->UnlockForProcess();
        o2.obj->Release();
    }

    /* the log: which key this instance read, and the block-time line with the two times apart */
    { FILE* fp = fopen(log, "rb"); char buf[200000]; size_t n = fp ? fread(buf, 1, sizeof buf - 1, fp) : 0; if (fp) fclose(fp); buf[n] = 0;
      int keyline = strstr(buf, "settings key read:") != 0;
      int devices = strstr(buf, "Devices\\") != 0;
      int line = strstr(buf, "us of filter time plus") != 0 && strstr(buf, "us waiting on a plugin") != 0;
      printf("  log: key line %d, names a Devices key %d, block-time line has both times %d\n", keyline, devices, line);
      CHECK(keyline && devices, "1.7.3.56: the log names the settings key this instance read, in full");
      CHECK(line, "1.7.3.56: the block-time line reports the filter's own time and the plugin wait apart"); }

    printf("%d checks, %d failed\n", checks, fails);
    return fails ? 1 : 0;
}
