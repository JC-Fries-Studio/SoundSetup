/* Minimal Win32 shim to compile and drive MicTuneDynamics.c on Linux for testing. */
#ifndef WIN32SHIM_H
#define WIN32SHIM_H
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>
#include <math.h>
#include <pthread.h>
#include <unistd.h>
#include <time.h>

typedef uint32_t DWORD;
typedef uint64_t ULONGLONG;
typedef int32_t LONG;
typedef void* HANDLE;
typedef void* HKEY;
typedef void* LPVOID;
typedef unsigned char BYTE;
typedef unsigned short WORD;
typedef int BOOL;
typedef const wchar_t* LPCWSTR;
typedef struct { DWORD dwLowDateTime, dwHighDateTime; } FILETIME;
#ifndef WINAPI
#define WINAPI
#endif
typedef DWORD (WINAPI *LPTHREAD_START_ROUTINE)(LPVOID);
#ifndef WINAPI
#define WINAPI
#endif
#define ERROR_SUCCESS 0
#define REG_DWORD 4
#define REG_QWORD 11
#define KEY_QUERY_VALUE 1
#define KEY_SET_VALUE 2
#define KEY_NOTIFY 16
#define KEY_WOW64_64KEY 0x100
#define REG_NOTIFY_CHANGE_LAST_SET 4
#define WAIT_OBJECT_0 0
#define WAIT_TIMEOUT 258
#define TRUE 1
#define FALSE 0

/* tiny in-memory registry: list of (key path, value name) -> DWORD/QWORD */
struct regval { wchar_t path[128]; wchar_t name[64]; DWORD type; uint64_t data; struct regval* next; };
extern struct regval* g_reg;
static struct regval* reg_find(const wchar_t* path, const wchar_t* name) {
    for (struct regval* r = g_reg; r; r = r->next)
        if (wcscmp(r->path, path) == 0 && wcscmp(r->name, name) == 0) return r;
    return NULL;
}
static void reg_put(const wchar_t* path, const wchar_t* name, DWORD type, uint64_t data) {
    struct regval* r = reg_find(path, name);
    if (!r) { r = calloc(1, sizeof *r); wcscpy(r->path, path); wcscpy(r->name, name); r->next = g_reg; g_reg = r; }
    r->type = type; r->data = data;
}
static int RegOpenKeyExW(HKEY root, const wchar_t* path, DWORD a, DWORD b, HKEY* out) {
    (void)root;(void)a;(void)b;
    /* key exists if any value under it */
    for (struct regval* r = g_reg; r; r = r->next) if (wcscmp(r->path, path) == 0) { *out = (HKEY)wcsdup(path); return ERROR_SUCCESS; }
    *out = NULL; return 2;
}
static int RegQueryValueExW(HKEY k, const wchar_t* name, void* a, DWORD* type, BYTE* data, DWORD* size) {
    (void)a;
    struct regval* r = reg_find((const wchar_t*)k, name);
    if (!r) return 2;
    if (type) *type = r->type;
    if (r->type == REG_DWORD) { memcpy(data, &r->data, 4); *size = 4; }
    else { memcpy(data, &r->data, 8); *size = 8; }
    return ERROR_SUCCESS;
}
static int RegSetValueExW(HKEY k, const wchar_t* name, DWORD a, DWORD type, const BYTE* data, DWORD size) {
    (void)a;
    uint64_t v = 0; memcpy(&v, data, size < 8 ? size : 8);
    reg_put((const wchar_t*)k, name, type, v);
    return ERROR_SUCCESS;
}
static int RegCloseKey(HKEY k) { free(k); return 0; }
static int RegNotifyChangeKeyValue(HKEY k, BOOL a, DWORD b, HANDLE ev, BOOL c) { (void)k;(void)a;(void)b;(void)ev;(void)c; return ERROR_SUCCESS; }
#define HKEY_LOCAL_MACHINE ((HKEY)0x80000002)

static LONG InterlockedIncrement(volatile LONG* v) { return __sync_add_and_fetch(v, 1); }
static LONG InterlockedExchange(volatile LONG* v, LONG n) { return __sync_lock_test_and_set(v, n); }
static LONG InterlockedCompareExchange(volatile LONG* v, LONG n, LONG c) { return __sync_val_compare_and_swap(v, c, n); }
#define MemoryBarrier() __sync_synchronize()

static HANDLE CreateEventW(void* a, BOOL b, BOOL c, void* d) { (void)a;(void)b;(void)c;(void)d; return (HANDLE)0x1; }
static int SetEvent(HANDLE h) { (void)h; return 1; }
static void CloseHandle(HANDLE h) { (void)h; }
static DWORD WaitForMultipleObjects(DWORD n, const HANDLE* hs, BOOL all, DWORD ms) { (void)n;(void)hs;(void)all; usleep(ms * 1000); return WAIT_TIMEOUT; }
static DWORD WaitForSingleObject(HANDLE h, DWORD ms) { (void)h;(void)ms; return WAIT_OBJECT_0; }
static void Sleep(DWORD ms) { usleep(ms * 1000); }
struct threadrec { LPTHREAD_START_ROUTINE fn; LPVOID arg; pthread_t t; };
static void* thread_tramp(void* p) { struct threadrec* r = p; r->fn(r->arg); return NULL; }
static HANDLE CreateThread(void* a, size_t b, LPTHREAD_START_ROUTINE fn, LPVOID arg, DWORD c, void* d) {
    (void)a;(void)b;(void)c;(void)d;
    struct threadrec* r = calloc(1, sizeof *r); r->fn = fn; r->arg = arg;
    pthread_create(&r->t, NULL, thread_tramp, r);
    return r;
}
static void GetSystemTimeAsFileTime(FILETIME* ft) {
    struct timespec ts; clock_gettime(CLOCK_REALTIME, &ts);
    uint64_t t = (uint64_t)ts.tv_sec * 10000000ull + ts.tv_nsec / 100 + 116444736000000000ull;
    ft->dwLowDateTime = (DWORD)t; ft->dwHighDateTime = (DWORD)(t >> 32);
}
#endif
