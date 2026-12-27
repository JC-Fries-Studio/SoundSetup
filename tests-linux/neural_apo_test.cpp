/* 1.7.3.50: one suppressor at a time, driven end to end through the real apo/MicTuneAPO.cpp and the Win32 shim.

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

static float a[N], b[N], c[N], d[N];

int main(int argc, char** argv)
{
    setvbuf(stdout, 0, _IONBF, 0);
    const char* log = argc > 1 ? argv[1] : "/tmp/mt-neural-apo.log";
    remove(log);
    setenv("MT_APO_LOG", log, 1);
    int fails = 0, checks = 0, blocks = 0;
    #define CHECK(cond, msg) do { checks++; if (cond) printf("  PASS  %s\n", msg); else { printf("  FAIL  %s\n", msg); fails++; } } while (0)

    /* 1. HIS RULE: with the voice clean-up ON, the neural stage cannot run, whatever the preset's dB says. Ticked and
       unticked must give the same samples. This is the check that fails if the guard is taken out of mm_stages.h or
       MicTuneAPO.cpp, and it is the case he hit: a clean-up on with the box ticked. */
    settings(1, 1, 60);
    if (!runStream(a, &blocks)) { printf("FAIL could not drive the filter with the clean-up on and the box ticked\n"); return 1; }
    settings(1, 0, 60);
    if (!runStream(b, &blocks)) { printf("FAIL could not drive the filter with the clean-up on and the box unticked\n"); return 1; }
    { int same = memcmp(a, b, sizeof a) == 0;
      double diff = 0.0;
      for (int i = 0; i < N; i++) { double x = fabs((double)a[i] - (double)b[i]); if (x > diff) diff = x; }
      printf("  clean-up on (6 dB), box ticked against unticked: largest sample difference %.9f\n", diff);
      CHECK(same, "1.7.3.51: with the voice clean-up on, the neural stage does not run at all: the sound is the same whether the box is ticked or not (any preset, not only Off)"); }

    /* 2. with the clean-up ON and the box ticked, the reducer keeps its own amount: the neural stage has not zeroed it */
    settings(1, 1, 60);
    if (!runStream(a, &blocks)) { printf("FAIL run\n"); return 1; }
    settings(1, 1, 0);
    if (!runStream(b, &blocks)) { printf("FAIL run\n"); return 1; }
    { double diff = 0.0;
      for (int i = 0; i < N; i++) { double x = fabs((double)a[i] - (double)b[i]); if (x > diff) diff = x; }
      printf("  clean-up on, box ticked: 6 dB against 0 dB, largest sample difference %.9f\n", diff);
      CHECK(diff > 1e-6, "1.7.3.51: with the clean-up on, its own dB reduction still works: 6 dB and 0 dB differ, so the stage is not quietly zeroing it"); }

    /* 3. with the clean-up OFF the stage runs, and it really suppresses: quieter than the same clean-up without it */
    settings(0, 1, 0);
    if (!runStream(a, &blocks)) { printf("FAIL could not drive the filter with the clean-up off and the box ticked\n"); return 1; }
    settings(0, 0, 0);
    if (!runStream(b, &blocks)) { printf("FAIL could not drive the filter with the clean-up off and the box unticked\n"); return 1; }
    { double ea = rmsf(a, N), eb = rmsf(b, N);
      printf("  clean-up off: box ticked %.1f dBFS, unticked %.1f dBFS\n", dbf(ea), dbf(eb));
      CHECK(!(memcmp(a, b, sizeof a) == 0) && dbf(ea) < dbf(eb) - 3.0,
            "1.7.3.51: with the voice clean-up Off, ticking the box runs the neural stage and it takes noise away"); }

    /* 4. and with the clean-up Off the dB key makes no difference: the reducer is at 0 whatever it says */
    settings(0, 1, 60);
    if (!runStream(c, &blocks)) { printf("FAIL run\n"); return 1; }
    settings(0, 1, 0);
    if (!runStream(d, &blocks)) { printf("FAIL run\n"); return 1; }
    { int same = memcmp(c, d, sizeof c) == 0;
      CHECK(same, "1.7.3.51: with the neural stage running, the dB noise reduction makes no difference: the same samples at 6 dB and at 0 (the reducer cannot be left running underneath)"); }

    /* 5. the high-band split: with it on, the band an s lives in comes through at the level it went in, and with it off
       the model has it. This is the check that fails if the split is removed or wired the wrong way round. */
    { static float hi_a[N], hi_b[N];
      settings(0, 1, 0, 1, 0);
      if (!runStream(a, &blocks)) { printf("FAIL run\n"); return 1; }
      settings(0, 1, 0, 0, 0);
      if (!runStream(b, &blocks)) { printf("FAIL run\n"); return 1; }
      highpass5k(a, hi_a, N); highpass5k(b, hi_b, N);
      double ha = dbf(rmsf(hi_a, N)), hb = dbf(rmsf(hi_b, N));
      printf("  above 5 kHz: split on %.1f dBFS, split off %.1f dBFS (difference %.1f dB)\n", ha, hb, ha - hb);
      CHECK(ha > hb + 6.0, "1.7.3.51: the high-band split keeps the top band (where an s lives) from the original signal instead of the model's output"); }

    /* 6. the mix: 100 percent is the original signal, so the whole-band level comes back to the clean-up's own */
    { static float hp[N];
      settings(0, 0, 0, 1, 0);
      if (!runStream(b, &blocks)) { printf("FAIL run\n"); return 1; }
      double alone = dbf(rmsf(b, N));
      settings(0, 1, 0, 1, 100);
      if (!runStream(a, &blocks)) { printf("FAIL run\n"); return 1; }
      double wet100 = dbf(rmsf(a, N));
      printf("  mix 100 percent %.1f dBFS against the clean-up alone %.1f dBFS\n", wet100, alone);
      CHECK(fabs(wet100 - alone) < 1.0, "1.7.3.51: at 100 percent the stage hands the original signal on, so the level is the clean-up's own (the mix really reaches the sound path)");
      (void)hp; }

    printf("%d checks, %d failed\n", checks, fails);
    printf(fails ? "NEURAL APO TEST FAILED\n" : "NEURAL APO TEST PASSED\n");
    return fails ? 1 : 0;
}
