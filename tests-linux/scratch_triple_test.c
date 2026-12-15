/* 1.7.3.43: the per-block state is taken ONCE. The filter publishes the safety buffer's pointer, its size and the stream's
   channel count inside one seqlock window, and APOProcess reads all three between two reads of the word and uses only
   those locals. The fifth review measured what happens without it: a block computed its float count from the old channel
   count and then called the DSP with the new one, so a 480-frame stereo block was processed as 8 channels and wrote 3840
   floats into a 960-float buffer.

   This is the rule, driven as a branch: the writer is the reconfiguration (a seqlock window around the pointer, the size
   and the channels), the reader is the block. Build: gcc -O2 -Wall -o scratch_triple_test scratch_triple_test.c */
#include <stdio.h>
#include <string.h>
#include "../apo/mm_scratch_pub.h"

typedef struct {
    float* m_scratch;
    size_t m_scratchFloats;
    unsigned m_channels;
    long m_scratchSeq;
} Apo;

static int fails = 0;
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }

#define CANARY 0x5A5A5A5Au
static float g_pool[4][20000];
static int g_next;

/* LockForProcess: one window over the channel count and the buffer pair */
static void reconfigure(Apo* a, unsigned ch, size_t want) {
    a->m_scratchSeq++;                                  /* odd */
    a->m_channels = ch;
    if (want != a->m_scratchFloats) {
        float* fresh = g_pool[g_next++ % 4];
        memset(fresh, 0, 20000 * sizeof(float));
        { unsigned* c = (unsigned*)(fresh + want); for (int i = 0; i < 8; i++) c[i] = CANARY; }
        a->m_scratch = fresh; a->m_scratchFloats = want;
    }
    a->m_scratchSeq++;                                  /* even */
}

static int canary_intact(float* base, size_t want) {
    unsigned* c = (unsigned*)(base + want);
    for (int i = 0; i < 8; i++) if (c[i] != CANARY) return 0;
    return 1;
}

/* the block as it is now: the real reader from apo/mm_scratch_pub.h, the same code APOProcess runs. The re-lock is
   landed BETWEEN the reader's two reads of the word by mt_probe_hook, which the header calls when it is compiled with
   -DMM_PROBE_TORN. That is the real code path, not a model of it. */
static Apo* g_armedApo;
static unsigned g_armedCh; static size_t g_armedWant;
void mt_probe_hook(void) {
    if (!g_armedApo) return;
    Apo* a = g_armedApo; g_armedApo = 0;
    reconfigure(a, g_armedCh, g_armedWant);
}

static int block_once(Apo* a, unsigned frames, float* b) {
    MMStreamView v = mmstream_take((volatile long*)&a->m_scratchSeq, &a->m_scratch, &a->m_scratchFloats, &a->m_channels);
    if (!v.ok) return 0;                       /* the format was being republished: the block passes through untouched */
    size_t n = (size_t)frames * v.channels;
    int guard = v.buf && n <= v.cap;
    if (guard) memcpy(v.buf, b, n * sizeof(float));
    for (size_t k = 0; k < n; k++) b[k] *= 0.5f;
    return guard;
}

/* the block as the review found it: the float count from one read, then the channel count read AGAIN for the DSP, so the
   DSP writes frames * new_channels floats into a stream buffer sized for the old ones */
static int block_two_reads(Apo* a, unsigned frames, float* b, void (*hook)(Apo*)) {
    size_t n = (size_t)frames * (a->m_channels ? a->m_channels : 1);
    int guard = (a->m_scratch && n <= a->m_scratchFloats);
    if (hook) hook(a);
    if (guard) memcpy(a->m_scratch, b, n * sizeof(float));
    { size_t nDsp = (size_t)frames * (a->m_channels ? a->m_channels : 1);
      for (size_t k = 0; k < nDsp; k++) b[k] *= 0.5f; }
    return guard;
}

static unsigned g_ch;
static size_t g_want;
static void hook(Apo* a) { reconfigure(a, g_ch, g_want); }

int main(void) {
    /* a 480-frame stereo block, and a re-lock to 8 channels in the middle of it. The stream buffer holds 480 x 2 floats,
       which is what Windows allocated for a stereo stream; 8 channels of the same block would be four times that. */
    enum { FRAMES = 480 };
    static float in[FRAMES * 8 + 64];
    float* b;

    Apo a; memset(&a, 0, sizeof a);
    reconfigure(&a, 2, (size_t)FRAMES * 2);
    memset(in, 0, sizeof in); { unsigned* cc = (unsigned*)(in + FRAMES * 2); for (int i = 0; i < 8; i++) cc[i] = CANARY; }
    b = in;
    g_ch = 8; g_want = (size_t)FRAMES * 8;
    int g = block_two_reads(&a, FRAMES, b, hook);
    Check(g == 1 && !canary_intact(b, FRAMES * 2),
          "the reviewed order (float count from the old channels, DSP with the new ones) writes past the end of the stream buffer, which is the fault this test exists for");

    Apo c; memset(&c, 0, sizeof c);
    reconfigure(&c, 2, (size_t)FRAMES * 2);
    memset(in, 0, sizeof in); { unsigned* cc = (unsigned*)(in + FRAMES * 2); for (int i = 0; i < 8; i++) cc[i] = CANARY; }
    g_armedApo = &c; g_armedCh = 8; g_armedWant = (size_t)FRAMES * 8;
    g = block_once(&c, FRAMES, b);
    Check(canary_intact(b, FRAMES * 2) && g == 0, "with the real reader (apo/mm_scratch_pub.h) the same re-lock writes nothing past the end of the stream buffer, and that block is passed through");

    /* and a block with no reconfiguration during it still gets its guard, and one bigger than the buffer gets none */
    Apo d; memset(&d, 0, sizeof d);
    reconfigure(&d, 2, (size_t)FRAMES * 2);
    memset(in, 0, sizeof in);
    Check(block_once(&d, FRAMES, b) == 1, "a block with no re-lock during it keeps its safety check");
    { Apo e; memset(&e, 0, sizeof e);
      reconfigure(&e, 2, 100);   /* a safety buffer smaller than one block */
      Check(block_once(&e, FRAMES, b) == 0, "a block bigger than the safety buffer takes no guard at all"); }

    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
