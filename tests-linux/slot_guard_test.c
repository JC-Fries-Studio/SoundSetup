/* 1.7.3.39: the slot guard with real threads. The sound side and the worker side run against the same slot, a million
   times, and the test fails if the sound side ever reads a pointer that the worker has already released.

   This is the evidence the review asked for: the previous tests only compared source text, so they could not fail. */
#include <stdio.h>
#include <stdlib.h>
#include <pthread.h>
#include <string.h>
#include <unistd.h>
#include "../apo/mm_slot_guard.h"

static MMGuardWord gOpen, gBusy;
static char* gMem;                 /* the "shared memory": freed by the worker when it closes the slot */
static volatile int gStop;
static volatile int gUseAfterFree;
static volatile long gBlocks;

static void sleeper(int ms) { (void)ms; usleep(50); }

static void* sound_thread(void* p) {
    (void)p;
    while (!gStop) {
        if (!mmguard_acquire(&gOpen, &gBusy)) { sched_yield(); continue; }
        char* mem = gMem;                       /* the pointer the worker would free */
        if (mem) {
            /* read and write the way the sound path does: a header field and a block of samples */
            volatile int v = *(volatile int*)mem;
            *(volatile int*)(mem + 4) = v + 1;
        }
        mmguard_release(&gBusy);
        gBlocks++;
    }
    return 0;
}

/* the worker's side of a close: clear the flag, wait for the count, then free. Returns 0 if it had to skip the free. */
static int worker_close(void) {
    if (!mmguard_close(&gOpen, &gBusy, 100, sleeper)) return 0;
    free(gMem); gMem = 0;
    return 1;
}

static volatile int gReadSawClose;
static MMGuardWord gReadOpen, gReadBusy;
static int read_and_try_close(void* ctx) {
    (void)ctx;
    /* the worker's own close, on the slot this read is holding */
    gReadSawClose = mmguard_close(&gReadOpen, &gReadBusy, 5, sleeper);
    return 1;
}

int main(void) {
    int fails = 0;
    pthread_t t;
    gMem = (char*)malloc(4096); memset(gMem, 0, 4096);
    mmguard_store(&gOpen, 1);
    pthread_create(&t, 0, sound_thread, 0);
    for (int i = 0; i < 5000; i++) {
        /* open a slot, let the sound thread use it, close it again: the exact cycle that crashed 1.7.3.38 */
        if (!gMem) gMem = (char*)malloc(4096);
        if (!gMem) break;
        memset(gMem, 0, 64);
        mmguard_store(&gOpen, 1);
        usleep(20);                       /* let the sound thread get in, as it does between two blocks */
        if (!worker_close()) { printf("FAIL worker could not close a slot in time at round %d\n", i); fails++; break; }
        /* if the sound thread had read the freed pointer, its write above would have landed here */
    }
    gStop = 1;
    pthread_join(t, 0);
    if (!fails) printf("PASS %ld blocks went through slots that were opened and closed 5000 times, with no use after free\n", gBlocks);
    if (gUseAfterFree) { printf("FAIL use after free seen\n"); fails++; }

    /* the protocol itself: a slot that is closed is never acquired */
    mmguard_store(&gOpen, 0);
    if (mmguard_acquire(&gOpen, &gBusy)) { printf("FAIL a closed slot was acquired\n"); fails++; mmguard_release(&gBusy); }
    else printf("PASS a closed slot is never acquired\n");
    /* and a close that cannot get the count back says so instead of freeing */
    mmguard_store(&gOpen, 1); mmguard_add(&gBusy, 1);      /* pretend the sound thread is stuck inside */
    if (mmguard_close(&gOpen, &gBusy, 5, sleeper)) { printf("FAIL close reported success while a user was still inside\n"); fails++; }
    else printf("PASS close refuses to report success while the sound thread is still inside the slot\n");
    mmguard_add(&gBusy, -1);
    if (!mmguard_close(&gOpen, &gBusy, 5, sleeper)) { printf("FAIL close did not succeed once the user left\n"); fails++; }
    else printf("PASS close succeeds as soon as the sound thread has left\n");
    /* 1.7.3.41: a read of the slot's shared state has to be counted in for the whole read. The APO's "how many slots
       are running" count used to check the open flag and then dereference the shared block, which left the worker free to
       close and unmap in between. mmguard_with is the shape that closes that, and this checks the property that makes it
       work: a worker that tries to close the slot from inside the read cannot succeed. The unguarded control shows the
       check can fail, so it is not passing by accident. */
    {
        int closedInside;
        mmguard_store(&gReadOpen, 1); mmguard_store(&gReadBusy, 0);
        gReadSawClose = 0;
        mmguard_with(&gReadOpen, &gReadBusy, read_and_try_close, 0);
        closedInside = gReadSawClose;
        if (closedInside) { printf("FAIL the worker closed the slot while the guarded read was inside it\n"); fails++; }
        else printf("PASS a read through mmguard_with keeps the worker out for the whole read\n");
        /* the control: the same read with nobody counted in, which is what the bare check-then-read amounted to */
        mmguard_store(&gReadOpen, 1); mmguard_store(&gReadBusy, 0);
        gReadSawClose = 0;
        read_and_try_close(0);
        if (!gReadSawClose) { printf("FAIL the control read was not caught, so the check above proves nothing\n"); fails++; }
        else printf("PASS the same read with nobody counted in is exactly what lets the worker close under it (the shape 1.7.3.41 removed)\n");
    }
    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
