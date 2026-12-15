/* 1.7.3.43: the block's view of the published stream state, in one place so apo/MicTuneAPO.cpp and
   tests-linux/scratch_triple_test.c run the same code rather than two models of it.

   The writer (LockForProcess) changes the stream's channel count, the safety buffer and its size inside one seqlock
   window: the word is odd while it does, and even when it is done. A block takes all three between two reads of the word
   and uses only what it took. If the word is odd, or moved, the three do not belong together and the block must not use
   them at all. */
#ifndef MM_SCRATCH_PUB_H
#define MM_SCRATCH_PUB_H

#include <stddef.h>

#ifdef _WIN32
#define MMSEQ_READ(p) InterlockedCompareExchange((volatile LONG*)(p), 0, 0)
#else
#define MMSEQ_READ(p) __sync_val_compare_and_swap((volatile long*)(p), 0, 0)
#endif

typedef struct {
    float* buf;        /* the safety buffer, or 0 */
    size_t cap;        /* how many floats it holds */
    unsigned channels; /* the stream's channel count for this generation, never 0 */
    int ok;            /* 1 = the three belong together; 0 = the format was being republished, do not use them */
} MMStreamView;

/* A probe hook, compiled in only with -DMM_PROBE_TORN: it lets a test land the writer between the two reads of the word,
   which is the interleaving this whole file exists to survive (tests-linux/apo_shell and the reviewer's probe use it). */
#ifdef MM_PROBE_TORN
#ifdef __cplusplus
extern "C" {
#endif
void mt_probe_hook(void);
#ifdef __cplusplus
}
#endif
#endif

static MMStreamView mmstream_take(volatile long* seq, float* const* pbuf, const size_t* pcap, const unsigned* pch) {
    MMStreamView v;
    long q1 = MMSEQ_READ(seq);
#ifdef MM_PROBE_TORN
    mt_probe_hook();
#endif
    v.buf = *pbuf;
    v.cap = *pcap;
    v.channels = *pch ? *pch : 1u;
    long q2 = MMSEQ_READ(seq);
    v.ok = (q1 == q2) && ((q1 & 1) == 0);
    return v;
}

#endif
