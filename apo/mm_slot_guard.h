/* MicTune slot guard (1.7.3.39). One shared-memory slot is used by the sound thread and torn down by the worker thread.
   This header is the whole protocol, so both sides use the same code and the same rules, and so a test can run it with
   real threads on any platform.

   The rule that makes it safe: the sound thread counts itself IN before it looks at the open flag, and the worker clears
   the flag BEFORE it looks at the count. Both sides use an interlocked operation, which is a full barrier on x86.

     sound:  busy++   then   open?          worker: open = 0   then   busy == 0?
     - if the sound thread's busy++ lands first, the worker sees a count and waits for it.
     - if the worker's open = 0 lands first, the sound thread's later read sees 0 and never touches the memory.
     There is no interleaving in which both sides pass.

   1.7.3.38 and earlier read the open flag first and set the count afterwards, which left a window of a few instructions
   in which the worker could unmap the shared memory under the sound thread. That fault takes the whole audio service
   down, and the window opened on every chain change, toggle and slot failure. */
#ifndef MM_SLOT_GUARD_H
#define MM_SLOT_GUARD_H

#ifdef _WIN32
#include <windows.h>
typedef volatile LONG MMGuardWord;
static int mmguard_load(MMGuardWord* w) { return (int)InterlockedCompareExchange(w, 0, 0); }
static void mmguard_store(MMGuardWord* w, int v) { InterlockedExchange(w, v); }
static void mmguard_add(MMGuardWord* w, int v) { InterlockedExchangeAdd(w, v); }
#else
typedef volatile int MMGuardWord;
static int mmguard_load(MMGuardWord* w) { return __atomic_load_n(w, __ATOMIC_SEQ_CST); }
static void mmguard_store(MMGuardWord* w, int v) { __atomic_store_n(w, v, __ATOMIC_SEQ_CST); }
static void mmguard_add(MMGuardWord* w, int v) { __atomic_fetch_add(w, v, __ATOMIC_SEQ_CST); }
#endif

/* sound thread: may this slot be used for this block? True means the caller must call mmguard_release when done, and the
   shared memory stays mapped until it does. */
static int mmguard_acquire(MMGuardWord* open, MMGuardWord* busy) {
    mmguard_add(busy, 1);                       /* in first: a barrier, and the worker can see it */
    if (mmguard_load(open) == 0) { mmguard_add(busy, -1); return 0; }
    return 1;
}

static void mmguard_release(MMGuardWord* busy) { mmguard_add(busy, -1); }

/* 1.7.3.41: one look at a slot's shared state, with the caller counted in for the whole look. Anything that reads the
   shared block outside the process loop goes through this, so a question about the slot ("is it ready?") can never be
   asked between the check and the read: the worker cannot unmap the block while fn is running, and a close attempted
   from inside fn fails, which is what slot_guard_test checks. Returns fn's answer, or 0 when the slot was not open. */
static int mmguard_with(MMGuardWord* open, MMGuardWord* busy, int (*fn)(void*), void* ctx) {
    if (!mmguard_acquire(open, busy)) return 0;
    int r = fn ? fn(ctx) : 0;
    mmguard_release(busy);
    return r;
}

/* worker thread: stop new users, then wait until the current one is out. Returns 1 when the slot is provably unused and
   the caller may unmap; 0 when the sound thread did not leave in time (then the caller must not unmap, and must try
   again later). */
static int mmguard_close(MMGuardWord* open, MMGuardWord* busy, int waitMs, void (*sleeper)(int)) {
    mmguard_store(open, 0);
    for (int k = 0; k <= waitMs; k++) {
        if (mmguard_load(busy) == 0) return 1;
        if (sleeper) sleeper(1);
    }
    return mmguard_load(busy) == 0;
}

#endif
