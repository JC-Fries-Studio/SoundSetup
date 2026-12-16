/* MicTune VST answer-time statistics (1.7.3.47). What a slot's answers actually cost, measured on the sound thread
   with the timestamps the chain already takes, so the block budget can be decided from a number instead of a guess.

   This file is pure C with no Windows types, so tests-linux/chain_logic_test.c drives it as a property: the bucket
   arithmetic, the percentile extraction, the empty case and the reset.

   The percentiles are APPROXIMATE by construction: 32 logarithmic buckets, each answer counted in the bucket whose upper
   bound it falls under, and a percentile reported as that bucket's upper bound. Say "about" wherever the figure is
   shown; never present it as an exact time. */
#ifndef MM_VST_STATS_H
#define MM_VST_STATS_H

#define MMVS_BUCKETS 32
/* What a percentile reports when the answer fell in the open top bucket: slower than the highest real bound. The
   callers render this as "20 ms or more"; it is never printed as a number. */
#define MMVS_OVER_TOP 0xFFFFFFFFu

/* Upper bounds in microseconds, geometric from 50 us to 20 ms; the last entry is the open top bucket (anything slower
   than 20 ms). A block that takes longer than that is already a miss and is counted as one, so the top bucket is only a
   guard: it keeps the arithmetic total. */
static const unsigned mmvs_edges[MMVS_BUCKETS] = {
    50, 61, 75, 91, 111, 136, 166, 202,
    247, 302, 368, 450, 549, 671, 819, 1000,
    1221, 1491, 1821, 2223, 2714, 3314, 4047, 4942,
    6034, 7368, 8997, 10986, 13414, 16379, 20000,
    0xFFFFFFFFu
};

typedef struct { unsigned counts[MMVS_BUCKETS]; } MMVStats;

/* Which bucket an answer time belongs to: the first bound it is under, or the top bucket. */
static int mmvs_bucket(unsigned us) {
    int lo = 0, hi = MMVS_BUCKETS - 1;              /* the top bucket always matches, so the search always finds one */
    while (lo < hi) {
        int mid = (lo + hi) / 2;
        if (us < mmvs_edges[mid]) hi = mid; else lo = mid + 1;
    }
    return lo;
}

/* One answer, counted. On the sound thread this is one increment and nothing else: no lock, no allocation, no I/O.
   The counter is incremented atomically on Windows because the worker reads and clears it from another thread. */
static void mmvs_add(MMVStats* h, unsigned us) {
#if defined(_WIN32)
    InterlockedIncrement((volatile LONG*)&h->counts[mmvs_bucket(us)]);
#else
    h->counts[mmvs_bucket(us)]++;
#endif
}

static unsigned mmvs_total(const MMVStats* h) {
    unsigned t = 0; int i;
    for (i = 0; i < MMVS_BUCKETS; i++) t += h->counts[i];
    return t;
}

/* The answer time that pct percent of the blocks came in under, as that bucket's upper bound. 0 when nothing was
   measured. Rounded up so a percentile of a small sample still names a real bucket. The open top bucket reports
   MMVS_OVER_TOP, which every caller renders as "20 ms or more" and never as a number. */
static unsigned mmvs_percentile(const MMVStats* h, int pct) {
    unsigned total = mmvs_total(h), seen = 0; int i;
    unsigned long long target;
    if (total == 0) return 0;
    if (pct < 1) pct = 1;
    if (pct > 100) pct = 100;
    /* 1.7.3.47: in 64 bits. total * pct in 32 bits wrapped once a ten-second window held more than about 43 million
       samples (total * pct > 2^32 at pct = 100), and the percentile then reported a bucket far below the real one. */
    target = ((unsigned long long)total * (unsigned)pct + 99u) / 100u;
    for (i = 0; i < MMVS_BUCKETS; i++) {
        seen += h->counts[i];
        if ((unsigned long long)seen >= target) return i == MMVS_BUCKETS - 1 ? MMVS_OVER_TOP : mmvs_edges[i];
    }
    return MMVS_OVER_TOP;
}

/* Take everything counted so far into out and leave the histogram empty, in one pass over the buckets. The sound thread
   only ever increments, so a swap per bucket cannot lose a sample: a block that lands during the swap is counted in the
   bucket either way, and the total of out plus whatever arrived afterwards is still every sample. Called by the worker,
   never by the sound thread. */
static void mmvs_take(MMVStats* h, MMVStats* out) {
    int i;
    for (i = 0; i < MMVS_BUCKETS; i++) {
#if defined(_WIN32)
        out->counts[i] = (unsigned)InterlockedExchange((volatile LONG*)&h->counts[i], 0);
#else
        out->counts[i] = h->counts[i]; h->counts[i] = 0;
#endif
    }
}

static void mmvs_reset(MMVStats* h) {
    int i;
#if defined(_WIN32)
    for (i = 0; i < MMVS_BUCKETS; i++) InterlockedExchange((volatile LONG*)&h->counts[i], 0);
#else
    for (i = 0; i < MMVS_BUCKETS; i++) h->counts[i] = 0;
#endif
}

#endif
