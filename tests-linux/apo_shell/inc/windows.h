/* Minimal Win32 + COM shim, so apo/MicTuneAPO.cpp can be built and driven on Linux by the shell test.
   It declares only what that file uses. The shipping DLL is built against the real Windows SDK headers
   (see apo/build-apo.sh); nothing here goes into a release. Both builds of the shell test (the 1.7.0.5
   reference and the rewritten one) are compiled against this same shim, so a difference in the test
   result is a difference in the shell code and nothing else. */
#ifndef MT_WIN32_SHIM_H
#define MT_WIN32_SHIM_H
#include <stdint.h>
#include <stdarg.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>
#include <math.h>
#include <pthread.h>
#include <unistd.h>
#include <time.h>

typedef uint8_t BYTE; typedef uint16_t WORD; typedef uint32_t DWORD; typedef int32_t LONG;
typedef uint32_t ULONG; typedef int BOOL; typedef int64_t LONGLONG; typedef uint64_t ULONGLONG;
typedef uintptr_t UINT_PTR; typedef uint64_t SIZE_T; typedef uint32_t UINT32;
typedef void* HANDLE; typedef void* HMODULE; typedef void* HKEY; typedef void* LPVOID; typedef void* PVOID;
typedef const wchar_t* LPCWSTR; typedef wchar_t* LPWSTR; typedef char* LPSTR; typedef const char* LPCSTR;
typedef int32_t HRESULT; typedef uint32_t ULONG_PTR; typedef uint64_t DWORD_PTR; typedef unsigned int UINT;

#ifndef __declspec
#define __declspec(x)
#endif
#ifndef APIENTRY
#define APIENTRY
#endif
#ifndef CALLBACK
#define CALLBACK
#endif
#ifndef WINAPI
#define WINAPI
#endif
#define STDMETHODCALLTYPE
#define STDMETHOD(m) virtual HRESULT STDMETHODCALLTYPE m
#define STDMETHOD_(t, m) virtual t STDMETHODCALLTYPE m
#define STDMETHODIMP HRESULT STDMETHODCALLTYPE

#define S_OK ((HRESULT)0)
#define S_FALSE ((HRESULT)1)
#define E_NOTIMPL ((HRESULT)0x80004001)
#define E_NOINTERFACE ((HRESULT)0x80004002)
#define E_POINTER ((HRESULT)0x80004003)
#define E_FAIL ((HRESULT)0x80004005)
#define E_INVALIDARG ((HRESULT)0x80070057)
#define E_OUTOFMEMORY ((HRESULT)0x8007000EL)
#define CLASS_E_CLASSNOTAVAILABLE ((HRESULT)0x80040111)
#define SUCCEEDED(hr) (((HRESULT)(hr)) >= 0)
#define FAILED(hr) (((HRESULT)(hr)) < 0)

typedef struct _GUID { uint32_t Data1; uint16_t Data2; uint16_t Data3; uint8_t Data4[8]; } GUID;
typedef GUID* LPGUID; typedef wchar_t WCHAR;
typedef GUID IID; typedef GUID CLSID;
typedef const IID& REFIID; typedef const CLSID& REFCLSID; typedef const GUID& REFGUID;
inline bool operator==(const GUID& a, const GUID& b) { return memcmp(&a, &b, sizeof a) == 0; }
inline bool operator!=(const GUID& a, const GUID& b) { return !(a == b); }

/* MSVC's __uuidof, for the few places the code uses it. */
#define __uuidof(t) MT_UUID_##t
static const IID MT_UUID_IUnknown = {0x00000000, 0x0000, 0x0000, {0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46}};
static const IID MT_UUID_IClassFactory = {0x00000001, 0x0000, 0x0000, {0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46}};

struct IUnknown {
    virtual HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) = 0;
    virtual ULONG STDMETHODCALLTYPE AddRef() = 0;
    virtual ULONG STDMETHODCALLTYPE Release() = 0;
    virtual ~IUnknown() {}
};
struct IClassFactory : IUnknown {
    virtual HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* pOuter, REFIID riid, void** ppv) = 0;
    virtual HRESULT STDMETHODCALLTYPE LockServer(BOOL fLock) = 0;
};

/* ---- interlocked, with a long overload because long is 64 bits on the host ---- */
inline LONG InterlockedIncrement(volatile LONG* v) { return __sync_add_and_fetch(v, 1); }
inline LONG InterlockedDecrement(volatile LONG* v) { return __sync_sub_and_fetch(v, 1); }
inline LONG InterlockedCompareExchange(volatile LONG* v, LONG ex, LONG comp) { return __sync_val_compare_and_swap(v, comp, ex); }
inline LONG InterlockedExchange(volatile LONG* v, LONG n) { return __sync_lock_test_and_set(v, n); }
inline long InterlockedIncrement(volatile long* v) { return __sync_add_and_fetch(v, 1); }
inline long InterlockedDecrement(volatile long* v) { return __sync_sub_and_fetch(v, 1); }
inline long InterlockedExchange(volatile long* v, long n) { return __sync_lock_test_and_set(v, n); }

/* ---- a tiny in-memory registry ---- */
#define HKEY_LOCAL_MACHINE ((HKEY)0x80000002)
#define ERROR_SUCCESS 0
#define ERROR_FILE_NOT_FOUND 2
#define REG_SZ 1
#define REG_DWORD 4
#define RRF_RT_REG_SZ 0x00000002
#define RRF_RT_REG_DWORD 0x00000010

typedef struct MtRegValue {
    wchar_t path[200]; wchar_t name[80]; DWORD type; DWORD dword; wchar_t str[300];
    struct MtRegValue* next;
} MtRegValue;
extern MtRegValue* g_mt_reg;

inline MtRegValue* mt_reg_find(const wchar_t* path, const wchar_t* name) {
    for (MtRegValue* r = g_mt_reg; r; r = r->next)
        if (wcscmp(r->path, path) == 0 && wcscmp(r->name, name) == 0) return r;
    return 0;
}
inline void mt_reg_put(const wchar_t* path, const wchar_t* name, DWORD type, DWORD dword, const wchar_t* str) {
    MtRegValue* r = mt_reg_find(path, name);
    if (!r) {
        r = (MtRegValue*)calloc(1, sizeof *r);
        wcsncpy(r->path, path, 199); wcsncpy(r->name, name, 79);
        r->next = g_mt_reg; g_mt_reg = r;
    }
    r->type = type; r->dword = dword;
    if (str) { wcsncpy(r->str, str, 299); r->str[299] = 0; } else r->str[0] = 0;
}
inline LONG RegGetValueW(HKEY root, LPCWSTR sub, LPCWSTR name, DWORD flags, DWORD* type, void* data, DWORD* cb) {
    (void)root;
    MtRegValue* r = mt_reg_find(sub, name);
    if (!r) return ERROR_FILE_NOT_FOUND;
    if ((flags & RRF_RT_REG_DWORD) && r->type != REG_DWORD) return ERROR_FILE_NOT_FOUND;
    if ((flags & RRF_RT_REG_SZ) && r->type != REG_SZ) return ERROR_FILE_NOT_FOUND;
    if (r->type == REG_DWORD) {
        if (!data || !cb || *cb < sizeof(DWORD)) return ERROR_FILE_NOT_FOUND;
        memcpy(data, &r->dword, sizeof(DWORD)); *cb = sizeof(DWORD);
    } else {
        size_t need = (wcslen(r->str) + 1) * sizeof(wchar_t);
        if (!data || !cb || *cb < need) return ERROR_FILE_NOT_FOUND;
        memcpy(data, r->str, need); *cb = (DWORD)need;
    }
    if (type) *type = r->type;
    return ERROR_SUCCESS;
}
inline LONG RegSetKeyValueW(HKEY root, LPCWSTR sub, LPCWSTR name, DWORD type, const void* data, DWORD cb) {
    (void)root;
    if (type == REG_DWORD) { DWORD v = 0; if (data && cb >= 4) memcpy(&v, data, 4); mt_reg_put(sub, name, type, v, 0); }
    else mt_reg_put(sub, name, type, 0, (const wchar_t*)data);
    return ERROR_SUCCESS;
}
inline LONG RegOpenKeyExW(HKEY root, LPCWSTR path, DWORD opts, DWORD access, HKEY* out) {
    (void)root; (void)opts; (void)access;
    static int dummy;
    for (MtRegValue* r = g_mt_reg; r; r = r->next)
        if (wcscmp(r->path, path) == 0) { *out = (HKEY)&dummy; return ERROR_SUCCESS; }
    *out = 0; return ERROR_FILE_NOT_FOUND;
}
inline LONG RegCloseKey(HKEY k) { (void)k; return ERROR_SUCCESS; }

/* ---- handles: files, events, threads, processes, mappings ---- */
enum { MT_H_FILE = 1, MT_H_EVENT, MT_H_THREAD, MT_H_PROC, MT_H_MAP };
typedef struct MtHandle {
    int kind;
    FILE* f;
    int set;                 /* event state */
    pthread_t th;
    pthread_mutex_t mu;
    pthread_cond_t cv;
    int joined;
} MtHandle;

#define INVALID_HANDLE_VALUE ((HANDLE)(intptr_t)-1)
#define FILE_APPEND_DATA 4
#define FILE_SHARE_READ 1
#define FILE_SHARE_WRITE 2
#define OPEN_ALWAYS 4
#define FILE_ATTRIBUTE_NORMAL 0x80
#define INVALID_FILE_ATTRIBUTES ((DWORD)0xFFFFFFFF)
#define MAX_PATH 260
#define PAGE_READWRITE 4
#define FILE_MAP_ALL_ACCESS 0xF001F
#define WAIT_OBJECT_0 0
#define WAIT_TIMEOUT 258
#define THREAD_PRIORITY_BELOW_NORMAL (-2)
#define EXTENDED_STARTUPINFO_PRESENT 0x00080000
#define CREATE_NO_WINDOW 0x08000000
#define PROC_THREAD_ATTRIBUTE_HANDLE_LIST 0x00020002
#define GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS 0x00000004
#define GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT 0x00000002
#define TRUE 1
#define FALSE 0
#define DLL_PROCESS_ATTACH 1

typedef struct SECURITY_ATTRIBUTES { DWORD nLength; void* lpSecurityDescriptor; BOOL bInheritHandle; } SECURITY_ATTRIBUTES;
typedef struct STARTUPINFOW { DWORD cb; } STARTUPINFOW;
typedef struct STARTUPINFOEXW { STARTUPINFOW StartupInfo; void* lpAttributeList; } STARTUPINFOEXW;
typedef struct PROCESS_INFORMATION { HANDLE hProcess, hThread; DWORD dwProcessId, dwThreadId; } PROCESS_INFORMATION;
typedef void* LPPROC_THREAD_ATTRIBUTE_LIST;

/* the diagnostic log: any path the DLL asks for lands in one file on the host */
inline const char* mt_log_path(void) {
    const char* p = getenv("MT_APO_LOG");
    return (p && *p) ? p : "/tmp/apo-load.log";
}
inline HANDLE CreateFileW(LPCWSTR path, DWORD access, DWORD share, void* sa, DWORD disposition, DWORD attrs, HANDLE tmpl) {
    (void)path; (void)access; (void)share; (void)sa; (void)disposition; (void)attrs; (void)tmpl;
    MtHandle* h = (MtHandle*)calloc(1, sizeof *h);
    h->kind = MT_H_FILE;
    h->f = fopen(mt_log_path(), "ab");
    if (!h->f) { free(h); return INVALID_HANDLE_VALUE; }
    return (HANDLE)h;
}
inline BOOL WriteFile(HANDLE h, const void* buf, DWORD n, DWORD* written, void* ov) {
    (void)ov;
    MtHandle* mh = (MtHandle*)h;
    if (!mh || mh->kind != MT_H_FILE) return FALSE;
    size_t w = fwrite(buf, 1, n, mh->f);
    if (written) *written = (DWORD)w;
    return TRUE;
}
inline DWORD GetFileSize(HANDLE h, DWORD* high) {
    MtHandle* mh = (MtHandle*)h;
    if (high) *high = 0;
    if (!mh || mh->kind != MT_H_FILE) return 0;
    long pos = ftell(mh->f);
    fseek(mh->f, 0, SEEK_END);
    long end = ftell(mh->f);
    fseek(mh->f, pos, SEEK_SET);
    return (DWORD)(end < 0 ? 0 : end);
}
inline HANDLE CreateEventW(void* sa, BOOL manual, BOOL initial, LPCWSTR name) {
    (void)sa; (void)manual; (void)name;
    MtHandle* h = (MtHandle*)calloc(1, sizeof *h);
    h->kind = MT_H_EVENT; h->set = initial ? 1 : 0;
    pthread_mutex_init(&h->mu, 0); pthread_cond_init(&h->cv, 0);
    return (HANDLE)h;
}
inline BOOL SetEvent(HANDLE h) {
    MtHandle* mh = (MtHandle*)h;
    if (!mh || mh->kind != MT_H_EVENT) return FALSE;
    pthread_mutex_lock(&mh->mu); mh->set = 1; pthread_cond_broadcast(&mh->cv); pthread_mutex_unlock(&mh->mu);
    return TRUE;
}
inline BOOL ResetEvent(HANDLE h) {
    MtHandle* mh = (MtHandle*)h;
    if (!mh || mh->kind != MT_H_EVENT) return FALSE;
    pthread_mutex_lock(&mh->mu); mh->set = 0; pthread_mutex_unlock(&mh->mu);
    return TRUE;
}
inline DWORD WaitForSingleObject(HANDLE h, DWORD ms) {
    MtHandle* mh = (MtHandle*)h;
    if (!mh) return WAIT_OBJECT_0;
    if (mh->kind == MT_H_EVENT) {
        struct timespec ts;
        clock_gettime(CLOCK_REALTIME, &ts);
        ts.tv_sec += ms / 1000; ts.tv_nsec += (long)(ms % 1000) * 1000000L;
        if (ts.tv_nsec >= 1000000000L) { ts.tv_sec++; ts.tv_nsec -= 1000000000L; }
        pthread_mutex_lock(&mh->mu);
        while (!mh->set && ms > 0) if (pthread_cond_timedwait(&mh->cv, &mh->mu, &ts) != 0) break;
        int was = mh->set;
        pthread_mutex_unlock(&mh->mu);
        return was ? WAIT_OBJECT_0 : WAIT_TIMEOUT;
    }
    if (mh->kind == MT_H_THREAD) {
        if (!mh->joined) { pthread_join(mh->th, 0); mh->joined = 1; }
        return WAIT_OBJECT_0;
    }
    return WAIT_TIMEOUT;   /* a process that never exits in this test */
}
inline BOOL CloseHandle(HANDLE h) {
    MtHandle* mh = (MtHandle*)h;
    if (!mh) return TRUE;
    if (mh->kind == MT_H_FILE && mh->f) fclose(mh->f);
    if (mh->kind == MT_H_THREAD && !mh->joined) pthread_join(mh->th, 0);
    free(mh);
    return TRUE;
}
typedef DWORD(WINAPI* LPTHREAD_START_ROUTINE)(LPVOID);
typedef struct MtThreadStart { LPTHREAD_START_ROUTINE fn; LPVOID arg; } MtThreadStart;
inline void* mt_thread_tramp(void* p) { MtThreadStart* s = (MtThreadStart*)p; s->fn(s->arg); free(s); return 0; }
inline HANDLE CreateThread(void* sa, SIZE_T stack, LPTHREAD_START_ROUTINE fn, LPVOID arg, DWORD flags, DWORD* id) {
    (void)sa; (void)stack; (void)flags;
    MtHandle* h = (MtHandle*)calloc(1, sizeof *h);
    h->kind = MT_H_THREAD;
    MtThreadStart* s = (MtThreadStart*)calloc(1, sizeof *s);
    s->fn = fn; s->arg = arg;
    pthread_create(&h->th, 0, mt_thread_tramp, s);
    if (id) *id = 1;
    return (HANDLE)h;
}
inline BOOL SetThreadPriority(HANDLE h, int p) { (void)h; (void)p; return TRUE; }
inline void Sleep(DWORD ms) { usleep(ms * 1000); }
inline BOOL TerminateProcess(HANDLE h, DWORD code) { (void)h; (void)code; return TRUE; }
inline DWORD GetTickCount(void) {
    static struct timespec t0; static int init = 0;
    struct timespec now; clock_gettime(CLOCK_MONOTONIC, &now);
    if (!init) { t0 = now; init = 1; }
    return (DWORD)((now.tv_sec - t0.tv_sec) * 1000 + (now.tv_nsec - t0.tv_nsec) / 1000000);
}
inline DWORD GetCurrentProcessId(void) { return 1; }
inline DWORD GetCurrentThreadId(void) { return 2; }
inline DWORD GetModuleFileNameW(HMODULE m, LPWSTR buf, DWORD chars) {
    (void)m;
    const char* p = "/tmp/mictune/MicTuneAPO.dll";
    size_t n = strlen(p);
    if (chars <= n) return 0;
    for (size_t i = 0; i <= n; i++) buf[i] = (wchar_t)(unsigned char)p[i];
    return (DWORD)n;
}
inline HMODULE GetModuleHandleW(LPCWSTR name) { (void)name; return 0; }
inline BOOL GetModuleHandleExW(DWORD flags, LPCWSTR addr, HMODULE* out) { (void)flags; (void)addr; *out = 0; return TRUE; }
inline DWORD GetFileAttributesW(LPCWSTR path) { (void)path; return INVALID_FILE_ATTRIBUTES; }
inline BOOL DisableThreadLibraryCalls(HMODULE m) { (void)m; return TRUE; }
inline DWORD GetLastError(void) { return 0; }
inline HANDLE GetProcessHeap(void) { return (HANDLE)1; }
inline void* HeapAlloc(HANDLE h, DWORD flags, SIZE_T n) { (void)h; (void)flags; return malloc(n); }
inline BOOL HeapFree(HANDLE h, DWORD flags, void* p) { (void)h; (void)flags; free(p); return TRUE; }
inline BOOL InitializeProcThreadAttributeList(LPPROC_THREAD_ATTRIBUTE_LIST l, DWORD n, DWORD f, SIZE_T* size) { (void)l; (void)n; (void)f; if (size) *size = 64; return FALSE; }
inline BOOL UpdateProcThreadAttribute(LPPROC_THREAD_ATTRIBUTE_LIST l, DWORD f, DWORD_PTR a, void* v, SIZE_T s, void* prev, SIZE_T* ret) { (void)l; (void)f; (void)a; (void)v; (void)s; (void)prev; (void)ret; return FALSE; }
inline void DeleteProcThreadAttributeList(LPPROC_THREAD_ATTRIBUTE_LIST l) { (void)l; }
inline HANDLE CreateFileMappingW(HANDLE f, void* sa, DWORD prot, DWORD hi, DWORD lo, LPCWSTR name) { (void)f; (void)sa; (void)prot; (void)hi; (void)lo; (void)name; return 0; }
inline void* MapViewOfFile(HANDLE m, DWORD access, DWORD hi, DWORD lo, SIZE_T n) { (void)m; (void)access; (void)hi; (void)lo; (void)n; return 0; }
inline BOOL UnmapViewOfFile(const void* p) { (void)p; return TRUE; }
inline BOOL CreateProcessW(LPCWSTR app, LPWSTR cmd, void* pa, void* ta, BOOL inherit, DWORD flags, void* env, LPCWSTR dir, STARTUPINFOW* si, PROCESS_INFORMATION* pi) {
    (void)app; (void)cmd; (void)pa; (void)ta; (void)inherit; (void)flags; (void)env; (void)dir; (void)si;
    if (pi) memset(pi, 0, sizeof *pi);
    return FALSE;
}
inline int _snwprintf(wchar_t* buf, size_t n, const wchar_t* fmt, ...) {
    va_list ap; va_start(ap, fmt);
    int r = vswprintf(buf, n, fmt, ap);
    va_end(ap);
    return r;
}
inline void* CoTaskMemAlloc(SIZE_T n) { return malloc(n); }
inline void CoTaskMemFree(void* p) { free(p); }

/* the crash logger's types: it never fires here, but the code has to compile */
#define EXCEPTION_CONTINUE_SEARCH 0
typedef struct EXCEPTION_RECORD {
    DWORD ExceptionCode; DWORD ExceptionFlags; struct EXCEPTION_RECORD* ExceptionRecord;
    void* ExceptionAddress; DWORD NumberParameters; ULONG_PTR ExceptionInformation[15];
} EXCEPTION_RECORD, *PEXCEPTION_RECORD;
typedef struct CONTEXT { uint64_t Rax, Rcx, Rdx, R8; } CONTEXT, *PCONTEXT;
typedef struct EXCEPTION_POINTERS { PEXCEPTION_RECORD ExceptionRecord; PCONTEXT ContextRecord; } EXCEPTION_POINTERS, *PEXCEPTION_POINTERS;
inline void* AddVectoredExceptionHandler(ULONG first, LONG(CALLBACK* fn)(PEXCEPTION_POINTERS)) { (void)first; (void)fn; return 0; }


/* 1.7.3.43: what apo/MicTuneAPO.cpp needs to compile on the host, so tests-linux/apo_shell builds the real filter again:
   the performance counter, the block reader for the plugin file's PE header, and a host process's exit code. */
typedef union { struct { DWORD LowPart; LONG HighPart; }; LONGLONG QuadPart; } LARGE_INTEGER;
inline BOOL QueryPerformanceFrequency(LARGE_INTEGER* f) { f->QuadPart = 1000000000LL; return TRUE; }
inline BOOL QueryPerformanceCounter(LARGE_INTEGER* c) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); c->QuadPart = (LONGLONG)t.tv_sec*1000000000LL + t.tv_nsec; return TRUE; }
inline void YieldProcessor(void) { }
#ifndef KEY_READ
#define KEY_READ 0x20019
#endif
#define GENERIC_READ 0x80000000u
#define OPEN_EXISTING 3
#define FILE_BEGIN 0
inline BOOL ReadFile(HANDLE h, void* buf, DWORD n, DWORD* got, void* ov) { (void)ov; MtHandle* mh=(MtHandle*)h; if(!mh||mh->kind!=MT_H_FILE||!mh->f){ if(got)*got=0; return FALSE;} size_t r=fread(buf,1,n,mh->f); if(got)*got=(DWORD)r; return r>0; }
inline BOOL SetFilePointerEx(HANDLE h, LARGE_INTEGER pos, LARGE_INTEGER* out, DWORD method) { MtHandle* mh=(MtHandle*)h; if(!mh||!mh->f) return FALSE; fseek(mh->f,(long)pos.QuadPart, method==0?SEEK_SET:SEEK_CUR); if(out) out->QuadPart=ftell(mh->f); return TRUE; }
inline BOOL GetExitCodeProcess(HANDLE h, DWORD* code) { (void)h; if(code)*code=1; return TRUE; }
#endif
