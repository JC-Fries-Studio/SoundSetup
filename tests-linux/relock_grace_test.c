/* 1.7.3.43: the re-lock refusal, driven as a branch. StopWorker sets the stop event and waits RelockStopMs; if the worker
   has not stopped it withdraws the request and gives it RelockGraceMs to finish a teardown it had already taken, and only
   a worker still alive after both waits is refused. Two outcomes have to be right:

     taken     - the worker saw the stop at once and is inside its exit path (VstCloseAll, ~1.6 s, longer with four
                 slots). It finishes inside the grace, so the object is clean and LockForProcess carries on with a fresh
                 worker instead of leaving a locked stream with no worker.
     stepping  - the worker is inside a step that outlasts the wait and the grace. It keeps running, the request is
                 withdrawn, and the lock is refused.

   Build: gcc -O2 -Wall -pthread -o relock_grace_test relock_grace_test.c */
#include <stdio.h>
#include <pthread.h>
#include <time.h>

static int fails = 0;
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }

static pthread_mutex_t m = PTHREAD_MUTEX_INITIALIZER;
static pthread_cond_t cv = PTHREAD_COND_INITIALIZER;
static int stopEv, workerDone, threadSet, ticks, alive;

static void msleep(int ms) { struct timespec t = { ms / 1000, (long)(ms % 1000) * 1000000L }; nanosleep(&t, 0); }

static int g_stepMs = 0;      /* how long the worker's step takes, 0 = the worker is idle between steps */
static int g_exitMs = 1500;   /* how long its exit path takes once it has taken the stop */

static void* worker(void* p) {
    (void)p;
    for (;;) {
        pthread_mutex_lock(&m);
        if (!g_stepMs) { while (!stopEv) pthread_cond_wait(&cv, &m); }
        int stopping = stopEv;
        pthread_mutex_unlock(&m);
        if (stopping) break;
        if (g_stepMs) { alive = 1; msleep(g_stepMs); alive = 0; }
        pthread_mutex_lock(&m); ticks++; pthread_mutex_unlock(&m);
    }
    msleep(g_exitMs);                                  /* VstCloseAll and the rest of the exit path */
    pthread_mutex_lock(&m); workerDone = 1; pthread_cond_broadcast(&cv); pthread_mutex_unlock(&m);
    return 0;
}

/* StopWorker(waitMs, markStuck=false) as apo/MicTuneAPO.cpp has it */
static int stop_worker(int waitMs, int graceMs) {
    if (!threadSet) return 1;
    pthread_mutex_lock(&m); stopEv = 1; pthread_cond_broadcast(&cv);
    struct timespec ts; clock_gettime(CLOCK_REALTIME, &ts);
    ts.tv_sec += waitMs / 1000; ts.tv_nsec += (long)(waitMs % 1000) * 1000000L;
    if (ts.tv_nsec >= 1000000000L) { ts.tv_sec++; ts.tv_nsec -= 1000000000L; }
    while (!workerDone) { if (pthread_cond_timedwait(&cv, &m, &ts) != 0) break; }
    int done = workerDone;
    pthread_mutex_unlock(&m);
    if (done) { threadSet = 0; return 1; }
    /* not stopped: withdraw the request and give it a bounded grace */
    pthread_mutex_lock(&m); stopEv = 0; pthread_cond_broadcast(&cv); pthread_mutex_unlock(&m);
    struct timespec g; clock_gettime(CLOCK_REALTIME, &g);
    g.tv_sec += graceMs / 1000; g.tv_nsec += (long)(graceMs % 1000) * 1000000L;
    if (g.tv_nsec >= 1000000000L) { g.tv_sec++; g.tv_nsec -= 1000000000L; }
    pthread_mutex_lock(&m);
    while (!workerDone) { if (pthread_cond_timedwait(&cv, &m, &g) != 0) break; }
    done = workerDone;
    pthread_mutex_unlock(&m);
    if (done) { threadSet = 0; return 1; }             /* clean: the caller carries on with a new worker */
    return 0;                                          /* still alive: the lock is refused */
}

static void reset(void) {
    stopEv = workerDone = threadSet = 0; ticks = 0; alive = 0; threadSet = 1;
}

int main(void) {
    pthread_t th;
    /* the worker took the stop at once and its exit path is longer than the 2 s wait, shorter than wait + grace */
    reset(); g_stepMs = 0; g_exitMs = 1500;
    pthread_create(&th, 0, worker, 0);
    msleep(50);
    int ok = stop_worker(1000, 3000);
    Check(ok == 1 && threadSet == 0, "a worker that had already taken the stop and finishes inside the grace leaves a clean object, so the stream is set up again with a new worker");
    pthread_join(th, 0);

    /* the worker is inside a step that outlasts both waits: it keeps running and the lock is refused */
    reset(); g_stepMs = 1500; g_exitMs = 100;
    pthread_create(&th, 0, worker, 0);
    msleep(100);
    int before = ticks;
    ok = stop_worker(1000, 1000);
    Check(ok == 0 && threadSet == 1, "a worker still inside its step after the wait and the grace is refused, and its thread handle stays set");
    msleep(1600);   /* it finishes the step it was in */
    Check(workerDone == 0 && stopEv == 0, "the refused worker carries on: the stop request was withdrawn and it never reached its exit path");
    Check(ticks > before, "and it is still doing work, which is what the log line claims");
    /* a later lock can still stop it */
    Check(stop_worker(3000, 3000) == 1, "a later re-lock stops it normally");
    pthread_join(th, 0);

    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
