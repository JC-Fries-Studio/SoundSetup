/* 1.7.3.46: the deferred close, driven on the real apo/MicTuneAPO.cpp through the Win32 shim, and judged from the
   filter's own log.

   What it proves, in order:
   1. A stream that ends does not stop the worker: a stream that comes back 1.2 s later reuses the same worker, so no
      second worker (and therefore no second host start, no plugin reload) happens. Counted from the log lines
      "VST worker started" (must stay 1) and "VST worker reused" (must become 1).
   2. The worker does not stay alive for ever with no stream: after the warm window it logs that it is closing its hosts
      and exits, and the measured ms from the unlock to that line is inside the window plus the poll slack. The log is
      also checked at 1.2 s, inside the window, to show the exit had NOT happened then.
   3. A stream that comes back after the worker closed itself starts a fresh worker cleanly (the reap line, and the
      started count becomes 2), and audio still flows.
   Usage: warm_worker_test [log path] */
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
    Fmt* f2 = new Fmt(IeeeFloatSubtype, 2, 48000.0f);
    APO_CONNECTION_DESCRIPTOR d; memset(&d, 0, sizeof d); d.u32MaxFrameCount = 480; d.pFormat = f2;
    APO_CONNECTION_DESCRIPTOR* din[1] = {&d}; APO_CONNECTION_DESCRIPTOR* dout[1] = {&d};
    Obj o; memset(&o, 0, sizeof o);
    if (!Make(o, f2)) { printf("could not create the filter\n"); return 1; }

    /* --- stream 1: one second of audio, then the stream ends --- */
    HRESULT lr = o.conf->LockForProcess(1, din, 1, dout);
    printf("stream 1: lock=0x%08x\n", (unsigned)lr);
    Sleep(300);
    int flags = 0, nan = 0;
    runBlocks(o, 5, &flags, &nan);
    o.conf->UnlockForProcess();
    DWORD t0 = GetTickCount();
    printf("  stream 1 ended at tick %u; warm window is %u ms\n", (unsigned)t0, (unsigned)MMVL_WARM_MS);

    /* --- 1.2 s later, inside the window: the stream comes back and must reuse the running worker --- */
    Sleep(1200);
    int startedBefore = countOf("VST worker started");
    int exitedBefore = countOf("no stream came back inside the warm window");
    CHECK(exitedBefore == 0, "inside the warm window (1.2 s with no stream) the worker had NOT closed: exit lines %d (want 0)", exitedBefore);
    DWORD warmShown = livewarm();
    CHECK(warmShown == 1, "diagnose sees the warm state with no stream: LiveVstWarm %u (want 1, warm with no stream)", (unsigned)warmShown);
    lr = o.conf->LockForProcess(1, din, 1, dout);
    Sleep(700);   /* the worker publishes the live values once per loop, so give it one pass */
    DWORD liveShown = livewarm();
    CHECK(liveShown == 0, "diagnose sees a live stream, not a warm host: LiveVstWarm %u (want 0, loaded for a new stream)", (unsigned)liveShown);
    double sum = runBlocks(o, 5, &flags, &nan);
    o.conf->UnlockForProcess();
    DWORD t1 = GetTickCount();
    int startedAfter = countOf("VST worker started");
    int reused = countOf("VST worker reused");
    printf("stream 2: lock=0x%08x  out sum %.4f  out flags %d  nan %d\n", (unsigned)lr, sum, flags, nan);
    CHECK(startedBefore == 1, "one worker was started for stream 1: started lines %d (want 1)", startedBefore);
    CHECK(startedAfter == 1, "the stream that came back inside the window started NO second worker: started lines %d (want 1, so the same host was reused)", startedAfter);
    CHECK(reused == 1, "the filter logged that it reused the warm worker: reuse lines %d (want 1)", reused);
    CHECK(nan == 0 && flags != BUFFER_INVALID, "audio still flows through the reused worker: out flags %d, nan %d", flags, nan);

    /* --- the stream ends again and none comes back: the worker must close its hosts and exit --- */
    DWORD exitMs = 0; bool exited = false;
    for (int i = 0; i < 100; i++) {
        if (countOf("no stream came back inside the warm window") > 0) { exitMs = GetTickCount() - t1; exited = true; break; }
        Sleep(100);
    }
    CHECK(exited, "with no stream the worker closed its hosts and exited: exit line %s", exited ? "present" : "MISSING (the host stayed alive)");
    printf("  measured: %u ms from the end of the stream to the worker's exit line (window %u ms, log polled every 100 ms)\n", (unsigned)exitMs, (unsigned)MMVL_WARM_MS);
    CHECK(exited && exitMs >= 4000 && exitMs <= 7000, "the exit happened inside the warm window and not before it: %u ms (want 4000..7000)", (unsigned)exitMs);

    DWORD afterClose = livewarm();
    CHECK(afterClose == 0, "diagnose no longer says warm once the hosts are closed: LiveVstWarm %u (want 0)", (unsigned)afterClose);

    /* --- a third stream after the worker closed itself: a fresh worker, cleanly --- */
    lr = o.conf->LockForProcess(1, din, 1, dout);
    Sleep(300);
    sum = runBlocks(o, 5, &flags, &nan);
    int reaped = countOf("the warm worker had closed itself");
    int started3 = countOf("VST worker started");
    printf("stream 3: lock=0x%08x  out sum %.4f  out flags %d  nan %d\n", (unsigned)lr, sum, flags, nan);
    CHECK(reaped == 1, "the worker that had closed itself was waited for and reaped: reap lines %d (want 1)", reaped);
    CHECK(started3 == 2, "a fresh worker was started for stream 3: started lines %d (want 2)", started3);
    CHECK(nan == 0 && flags != BUFFER_INVALID, "audio flows again after the fresh start: out flags %d, nan %d", flags, nan);
    o.conf->UnlockForProcess();

    /* --- a re-lock without an unlock, same format. Windows does this on a volume change, a device switch or another app
       opening a stream, and the 1.7.3.43 notes say it does not always unlock first. The worker and its hosts must be
       kept: stopping them reloads every plugin for a stream that has not changed shape. --- */
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 200, 0);
    lr = o.conf->LockForProcess(1, din, 1, dout);
    Sleep(900);
    double rmsBeforeRelock = runTone(o);
    int startedBeforeRelock = countOf("VST worker started");
    lr = o.conf->LockForProcess(1, din, 1, dout);          /* a re-lock, with no unlock in between */
    int keptOnRelock = countOf("a re-lock on the same format");
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 0, 0);
    Sleep(900);
    double rmsAfterRelock = runTone(o);
    int startedAfterRelock = countOf("VST worker started");
    printf("re-lock without an unlock, same format: lock=0x%08x  workers started %d -> %d  RMS %.4f -> %.4f after HighpassHz 0\n",
           (unsigned)lr, startedBeforeRelock, startedAfterRelock, rmsBeforeRelock, rmsAfterRelock);
    CHECK(lr == S_OK, "the re-lock is accepted: 0x%08x", (unsigned)lr);
    CHECK(startedAfterRelock == startedBeforeRelock, "a re-lock on the same format does not reload the hosts: workers started %d -> %d (want the same number)", startedBeforeRelock, startedAfterRelock);
    CHECK(keptOnRelock == 1, "and the filter logged that it kept them: %d line(s) (want 1)", keptOnRelock);
    CHECK(rmsBeforeRelock > 0.0 && rmsAfterRelock > rmsBeforeRelock * 3.0, "a setting changed after the re-lock still reaches the sound thread: %.4f against %.4f", rmsAfterRelock, rmsBeforeRelock);
    o.conf->UnlockForProcess();

    /* --- the 1.7.3.43 shape, end to end. A 60 Hz tone through the voice stage's high pass: at 200 Hz it is cut hard,
       at 0 Hz it passes. The setting is changed AFTER the new lock, inside the warm window, so if the restart left the
       sound thread on stale or empty settings this shows it in the samples rather than in the log. --- */
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 200, 0);
    lr = o.conf->LockForProcess(1, din, 1, dout);
    Sleep(900);
    double rmsCut = runTone(o);
    o.conf->UnlockForProcess();
    Sleep(700);                                   /* the stream comes back inside the warm window */
    lr = o.conf->LockForProcess(1, din, 1, dout);
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 0, 0);   /* changed after the new lock */
    Sleep(900);
    double rmsOpen = runTone(o);
    o.conf->UnlockForProcess();
    Sleep(700);                                   /* and once more, back to the cut */
    lr = o.conf->LockForProcess(1, din, 1, dout);
    mt_reg_put(OWNAPO_KEY, L"HighpassHz", REG_DWORD, 200, 0);
    Sleep(900);
    double rmsCutAgain = runTone(o);
    o.conf->UnlockForProcess();
    printf("setting follow across the warm boundary: 60 Hz tone, RMS  high pass 200 Hz %.4f | 0 Hz set after a restart inside the window %.4f | 200 Hz set after another restart %.4f\n", rmsCut, rmsOpen, rmsCutAgain);
    CHECK(rmsCut > 0.0 && rmsOpen > rmsCut * 3.0, "the setting changed after the restart inside the warm window is the one the sound thread uses: 0 Hz passes %.4f against %.4f with the cut in, ratio %.1f", rmsOpen, rmsCut, rmsCut > 0 ? rmsOpen / rmsCut : 0.0);
    CHECK(rmsOpen > 0.0 && rmsCutAgain < rmsOpen / 3.0, "and setting the cut back after another restart is followed too: %.4f against %.4f", rmsCutAgain, rmsOpen);

    o.conf->Release(); o.rt->Release(); o.apo->Release(); o.obj->Release(); f2->Release();
    mt_reg_put(OWNAPO_KEY, L"On", REG_DWORD, 0, 0);
    if (fails) printf("WARM WORKER TEST: %d of %d checks FAILED\n", fails, checks);
    else printf("WARM WORKER TEST: all %d checks passed\n", checks);
    return fails ? 1 : 0;
}
