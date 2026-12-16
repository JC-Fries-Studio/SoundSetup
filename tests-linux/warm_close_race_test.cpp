/* 1.7.3.46: the branch where a stream starts while the warm worker is on its way out. The worker has already claimed the
   close, so LockForProcess must not return S_OK with a worker that is exiting: it waits for it and starts a fresh one, or
   refuses the lock. Built with -DMM_PROBE_SLOW_CLOSE_MS=2300 so the close outlasts the short re-lock wait, which is the
   margin the reviewer measured at about 400 ms.

   The test drives the real apo/MicTuneAPO.cpp through the Win32 shim: a 60 Hz tone through the voice high pass, stream
   ends, and the moment the worker logs that it is closing, a new stream is locked. Then HighpassHz is changed after that
   lock, and the samples say whether the new stream really has a worker publishing its settings.
   Usage: warm_close_race_test [log path] */
#include <windows.h>
#include <mmreg.h>
#include <audioenginebaseapo.h>
#include <propsys.h>
#include <AudioAPOTypes.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include "mm_vst_link.h"   /* MMVL_WARM_MS: the window this test measures */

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
    Fmt(const GUID& t, DWORD ch, float rate, DWORD container = 4) {
        memset(&u,0,sizeof u); u.guidFormatType=t; u.dwSamplesPerFrame=ch; u.dwBytesPerSampleContainer=container;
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

/* ---- the log is the evidence ---- */
static const char* g_log = "/tmp/mt-warm-test.log";
static char g_buf[1 << 20];
static size_t readLog() {
    FILE* f = fopen(g_log, "rb"); if (!f) { g_buf[0] = 0; return 0; }
    size_t n = fread(g_buf, 1, sizeof g_buf - 1, f); fclose(f); g_buf[n] = 0; return n;
}
static int countOf(const char* needle) {
    readLog(); int n = 0; const char* p = g_buf; size_t k = strlen(needle);
    while ((p = strstr(p, needle)) != 0) { n++; p += k; }
    return n;
}

/* what diagnose reads: 1 = the hosts are kept warm with no stream, 0 = a stream is live */
static DWORD livewarm() { MtRegValue* r = mt_reg_find(OWNAPO_KEY, L"LiveVstWarm"); return r ? r->dword : 0xDEADBEEF; }

enum { FRAMES = 480, N = FRAMES * 2 };
static float inbuf[N], outbuf[N];
static double runBlocks(Obj& o, int blocks, int* outFlags, int* nan) {
    double sum = 0; *outFlags = -1; *nan = 0;
    for (int b = 0; b < blocks; b++) {
        for (int i = 0; i < N; i++) inbuf[i] = (float)(0.5 * sin(2.0 * 3.14159265358979 * 440.0 * i / 48000.0));
        for (int i = 0; i < N; i++) outbuf[i] = 0.0f;
        APO_CONNECTION_PROPERTY pin, pout; APO_CONNECTION_PROPERTY* pinp[1] = {&pin}; APO_CONNECTION_PROPERTY* poutp[1] = {&pout};
        pin.pBuffer = (UINT_PTR)inbuf; pin.u32ValidFrameCount = FRAMES; pin.u32BufferFlags = BUFFER_VALID; pin.u32Signature = 0;
        pout.pBuffer = (UINT_PTR)outbuf; pout.u32ValidFrameCount = 0; pout.u32BufferFlags = BUFFER_INVALID; pout.u32Signature = 0;
        o.rt->APOProcess(1, pinp, 1, poutp);
        *outFlags = (int)pout.u32BufferFlags;
        sum = 0; *nan = 0;
        for (int i = 0; i < N; i++) { if (outbuf[i] != outbuf[i]) (*nan)++; sum += outbuf[i]; }
    }
    return sum;
}

/* a 60 Hz tone, 40 blocks, RMS of the last block: the voice stage's high pass at 200 Hz cuts this hard, at 0 Hz it
   passes. Used to prove that a setting changed after a restart inside the warm window is the one the sound thread uses. */
static double runTone(Obj& o) {
    double rms = 0;
    for (int b = 0; b < 40; b++) {
        for (int i = 0; i < N; i++) inbuf[i] = (float)(0.5 * sin(2.0 * 3.14159265358979 * 60.0 * i / 48000.0));
        for (int i = 0; i < N; i++) outbuf[i] = 0.0f;
        APO_CONNECTION_PROPERTY pin, pout; APO_CONNECTION_PROPERTY* pinp[1] = {&pin}; APO_CONNECTION_PROPERTY* poutp[1] = {&pout};
        pin.pBuffer = (UINT_PTR)inbuf; pin.u32ValidFrameCount = FRAMES; pin.u32BufferFlags = BUFFER_VALID; pin.u32Signature = 0;
        pout.pBuffer = (UINT_PTR)outbuf; pout.u32ValidFrameCount = 0; pout.u32BufferFlags = BUFFER_INVALID; pout.u32Signature = 0;
        o.rt->APOProcess(1, pinp, 1, poutp);
        rms = 0; for (int i = 0; i < N; i++) rms += (double)outbuf[i] * outbuf[i];
        rms = sqrt(rms / N);
    }
    return rms;
}

int main(int argc, char** argv) {
    setvbuf(stdout, 0, _IONBF, 0);
    if (argc > 1) g_log = argv[1];
    remove(g_log);
    setenv("MT_APO_LOG", g_log, 1);
    int fails = 0, checks = 0;
    #define CHECK(cond, fmt, ...) do { checks++; if (cond) printf("  PASS  " fmt "\n", ##__VA_ARGS__); else { printf("  FAIL  " fmt "\n", ##__VA_ARGS__); fails++; } } while (0)

    mt_reg_put(OWNAPO_KEY, L"On", REG_DWORD, 1, 0);
    mt_reg_put(OWNAPO_KEY, L"VstHostOn", REG_DWORD, 1, 0);   /* the worker only publishes LiveVstWarm for an active filter with VST on */
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 200, 0);
    Fmt* f2 = new Fmt(IeeeFloatSubtype, 2, 48000.0f);
    APO_CONNECTION_DESCRIPTOR d; memset(&d, 0, sizeof d); d.u32MaxFrameCount = 480; d.pFormat = f2;
    APO_CONNECTION_DESCRIPTOR* din[1] = {&d}; APO_CONNECTION_DESCRIPTOR* dout[1] = {&d};
    Obj o; memset(&o, 0, sizeof o);
    if (!Make(o, f2)) { printf("could not create the filter\n"); return 1; }

    /* stream 1: the cut is measured through the same path, so the two figures are comparable */
    HRESULT lr = o.conf->LockForProcess(1, din, 1, dout);
    Sleep(900);
    double rmsCut = runTone(o);
    o.conf->UnlockForProcess();
    int startedBefore = countOf("VST worker started");
    printf("stream 1: lock=0x%08x  RMS with HighpassHz 200: %.4f  workers started: %d\n", (unsigned)lr, rmsCut, startedBefore);

    /* wait for the worker to take the close, then lock at once: the probe makes that close take 2300 ms */
    bool sawClose = false; DWORD waited = 0;
    for (int i = 0; i < 2000; i++) {
        if (countOf("no stream came back inside the warm window") > 0) { sawClose = true; break; }
        Sleep(5); waited += 5;
    }
    CHECK(sawClose, "the worker reached its close and said so: %s after %u ms", sawClose ? "yes" : "NO", (unsigned)waited);

    /* this lock lands inside the close, and with the probe that close is still running */
    DWORD t0 = GetTickCount();
    lr = o.conf->LockForProcess(1, din, 1, dout);
    DWORD lockMs = GetTickCount() - t0;
    HRESULT lr2 = lr;
    if (lr2 != S_OK) { Sleep(200); lr2 = o.conf->LockForProcess(1, din, 1, dout); }
    printf("the lock that lands inside the close: 0x%08x after %u ms%s\n", (unsigned)lr, (unsigned)lockMs, lr != S_OK ? " (refused, so it was asked for again)" : "");
    CHECK(lr2 == S_OK, "the stream is either given a worker or the lock is refused, never S_OK with none: first answer 0x%08x, final 0x%08x", (unsigned)lr, (unsigned)lr2);

    /* and the stream really has a worker: the settings changed after this lock must reach the samples */
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 0, 0);
    Sleep(900);
    double rmsOpen = runTone(o);
    int startedAfter = countOf("VST worker started");
    printf("after that lock: RMS with HighpassHz 0: %.4f  workers started: %d\n", rmsOpen, startedAfter);
    CHECK(startedAfter > startedBefore, "a worker is running for this stream: workers started %d -> %d (a stream with no worker would leave it at %d)", startedBefore, startedAfter, startedBefore);
    CHECK(rmsCut > 0.0 && rmsOpen > rmsCut * 3.0, "and its settings are the ones the sound thread uses: HighpassHz 0 after the lock gives %.4f against %.4f with the cut in", rmsOpen, rmsCut);
    o.conf->UnlockForProcess();

    o.conf->Release(); o.rt->Release(); o.apo->Release(); o.obj->Release(); f2->Release();
    mt_reg_put(OWNAPO_KEY, L"On", REG_DWORD, 0, 0);
    if (fails) printf("WARM CLOSE RACE TEST: %d of %d checks FAILED\n", fails, checks);
    else printf("WARM CLOSE RACE TEST: all %d checks passed\n", checks);
    return fails ? 1 : 0;
}
