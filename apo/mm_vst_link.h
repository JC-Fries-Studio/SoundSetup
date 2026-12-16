/* MicTune VST host link (1.6.0, stage a). The shared-memory block and the rules both sides follow, in one header so a host-side C test
   runs the very same code as MicTuneAPO.dll (the sound side) and MicTuneVstHost.exe (the plugin side). No Windows calls in here.
   One block of sound goes APO -> host -> APO per request. If the host is late, wrong or gone, the APO keeps the dry sound. */
#ifndef MM_VST_LINK_H
#define MM_VST_LINK_H
#include "mm_vst_chain.h"   /* 1.7.3.48: the wait budget's allowed range lives with the chain's decisions */
#include <string.h>
#include <math.h>

#define MMVL_MAGIC       0x4C564D4Du   /* "MMVL" */
#define MMVL_VERSION     4u   /* 1.7.3.43: 4 is the first block with cleanExit at its end */
#define MMVL_MAX_FRAMES  4096u
#define MMVL_MAX_CH      8u
#define MMVL_MAX_FLOATS  (MMVL_MAX_FRAMES * MMVL_MAX_CH)
#define MMVL_MAX_MISSES  32u           /* 1.7.0.3 (was 8): this many late/bad blocks in a row: the APO stops using this host and, a few seconds later, starts a new one */
/* 1.7.3.44: the wait for the plugin chain is taken from the block period instead of being fixed at 1 ms. A stereo
   RNNoise needs most of a millisecond per block on a loaded laptop, so the fixed 1 ms of 1.7.3.30 sat right on the edge:
   every block the host did not answer in time kept the dry sound, and each of those is a step discontinuity, heard as
   crackle.

   The rule is  budget = clamp(period / 3, 1 ms, 3 ms), and the honest statement of what that guarantees is exactly:
   the wait is up to max(1 ms, a third of a block), at most 3 ms. It is NOT "a third of the period": the
   floor is what makes the difference, and on a short block it dominates. 128 frames at 48 kHz is a 2.67 ms period where
   1 ms is 37.5 percent, 32 frames is 150 percent of the block, and 128 frames at 96 kHz is 75 percent of a 1.33 ms block.
   Those are the cases where the floor wins, and they are the reason the wait is stated as a clamp.

   This is a wait budget, not buffering: it adds no latency, and a plugin that answers in time behaves exactly as before.
   While a plugin is late the wait is a spin, so the cost is up to a third of a block, at most 3 ms, of the sound thread.

   A rate of 0 or less does not assume anything: it returns the floor, because assuming 48 kHz would be the direction that
   lengthens the wait (480 frames at 96 kHz would then get 3 ms on a 5 ms block). */
/* 1.7.3.46: how long the VST worker and its host processes are kept warm after a stream ends. A stream that comes back
   inside this window reuses the running host - no new process, no plugin reload - which is what an app opening does to
   the capture stream. A stream that does not come back lets the worker close the hosts itself and exit, so nothing is
   kept alive for ever. The decision is a pure function so the rule is tested as a branch, including the counter wrap. */
#define MMVL_WARM_MS 5000u
static int mmvl_warm_expired(unsigned nowMs, unsigned noStreamAtMs) {
    if (!noStreamAtMs) return 0;                                  /* a stream is live */
    return (unsigned)(nowMs - noStreamAtMs) >= MMVL_WARM_MS;
}
#define MMVL_WAIT_MIN_MS 1
#define MMVL_WAIT_MAX_MS 3
static int mmvl_budget_ms(unsigned frames, int rate) {
    long long ms;
    if (rate <= 0) return MMVL_WAIT_MIN_MS;   /* no rate: the floor, never an assumed rate that would lengthen the wait */
    if (frames < 1) frames = 1;
    ms = (long long)frames * 1000 / rate / 3;   /* a third of the block period, in whole milliseconds */
    if (ms < MMVL_WAIT_MIN_MS) ms = MMVL_WAIT_MIN_MS;
    if (ms > MMVL_WAIT_MAX_MS) ms = MMVL_WAIT_MAX_MS;
    return (int)ms;
}
/* 1.7.3.48: the wait budget in force, from the value he set. MMCHAIN_WAIT_AUTO keeps today's rule exactly (a third of the
   block, capped at 3 ms). A value he set is used as it is, limited to half the block period and never below 1 ms: on a block
   shorter than 2 ms the floor is the limit, so the wait can be more than half of such a block. With no rate there is no
   period to halve, so the floor is used: never an assumed rate that would lengthen the wait. Tested as a property over
   every period and every value. */
static int mmvl_budget_ms_set(unsigned frames, int rate, int set_ms) {
    long long half;
    if (rate <= 0 || frames < 1) return MMVL_WAIT_MIN_MS;
    if (set_ms == MMCHAIN_WAIT_AUTO) return mmvl_budget_ms(frames, rate);
    half = (long long)frames * 1000 / rate / 2;
    if (half < MMVL_WAIT_MIN_MS) half = MMVL_WAIT_MIN_MS;
    if (set_ms < MMCHAIN_WAIT_MIN_MS) set_ms = MMCHAIN_WAIT_MIN_MS;
    if (set_ms > MMCHAIN_WAIT_MAX_MS) set_ms = MMCHAIN_WAIT_MAX_MS;
    return (int)(set_ms < half ? set_ms : half);
}

#define MMVL_WAIT_MS     1             /* 1.7.3.30 (was 6, 3 before that): a tenth of a 10 ms block. A block the host does not
                                          answer in time keeps the dry sound and counts a miss, so a slow host cannot stall the microphone.
                                          1.7.3.35.1: with a chain this is the WHOLE chain's budget for one block, shared out in equal
                                          parts between the slots, and it is polled with a zero timeout instead of waited on with a
                                          timeout: an expiring timeout waits for the next timer tick (up to 15.6 ms), which stalled the
                                          audio thread past its own block and was heard as crackle. */

typedef struct {
    unsigned magic, version;
    volatile int reqSeq;      /* APO: block number it wants processed (never 0 for a real request) */
    volatile int doneSeq;     /* host: block number it finished */
    volatile int hostBeat;    /* host: counts up while it is alive */
    volatile int apoBeat;     /* APO worker: counts up while it is alive (the host exits when this stops) */
    volatile int shutdown;    /* APO: 1 = host must exit */
    volatile int hostReady;   /* host: 1 = a plugin is loaded and blocks are answered; 0 = loading or none, the APO keeps the dry sound and counts no misses */
    float sampleRate;         /* APO: sample rate of the stream, set before the host starts */
    /* 1.7.3.33: the largest block the APO will send, set before the host starts. The host tells the plugin this as its
       block size. It used to tell every plugin 4096 whatever the stream really was, and a look-ahead limiter sizes its
       buffer from that number: LoudMax came back with a long delay because it was told a block 8 times the real one. */
    volatile unsigned blockFrames;
    /* host: the delay the loaded plugin reports (AEffect.initialDelay), in samples; -1 when no plugin is loaded. The APO
       adds it to the delay it reports to Windows, so the microphone is lined up with the rest of the audio graph. */
    volatile int pluginDelay;
    unsigned channels, frames;
    float gain;               /* linear gain of the built-in test plugin */
    float in[MMVL_MAX_FLOATS];
    float out[MMVL_MAX_FLOATS];
    /* 1.7.3.43: the host sets this to 1 as the very last thing before it returns 0, so the filter can tell a host that
       ended itself on purpose (the 4 s heartbeat watchdog, or being asked to stop) from a plugin that called exit(0) out
       of its own code. Without it, a plugin that exits with code 0 was never counted and restarted every 3 s for ever.
       It sits at the end of the block on purpose: every other field keeps its offset, so a host from the previous build
       still works. The filter writes -1 into it before it starts a host, and a host from this build writes 0 and then 1, so
       -1 after an exit means "that host never wrote it" and the filter keeps the 1.7.3.42 rule of exit code 0 = an idle
       end (apo/MicTuneAPO.cpp, the dead branch). MMVL_VERSION 4 is the first block with this field, which is what a host
       uses to decide whether it may write it at all. */
    volatile int cleanExit;
} MMVLShared;

/* ----- plugin side (host) ----- */
typedef void (*MMVLPluginFn)(const float* in, float* out, unsigned frames, unsigned ch, void* ctx);

/* the built-in gain, used by the host's --selftest and the link tests only. */
static void mmvl_gain_plugin(const float* in, float* out, unsigned frames, unsigned ch, void* ctx) {
    float g = *(const float*)ctx; size_t n = (size_t)frames * ch;
    for (size_t i = 0; i < n; i++) out[i] = in[i] * g;
}

static void mmvl_init(MMVLShared* s) {
    memset(s, 0, sizeof *s); s->magic = MMVL_MAGIC; s->version = MMVL_VERSION; s->gain = 1.0f; s->pluginDelay = -1;
}
static int mmvl_valid(const MMVLShared* s) { return s && s->magic == MMVL_MAGIC && s->version == MMVL_VERSION; }
/* 1.7.3.43: the host also runs against a block from the previous build (version 3), which is the same layout without
   cleanExit, so it can still load a plugin while the filter is being updated. */
static int mmvl_valid_any(const MMVLShared* s) { return s && s->magic == MMVL_MAGIC && (s->version == MMVL_VERSION || s->version == 3u); }
static float mmvl_db_to_gain(float db) { return (float)pow(10.0, db / 20.0); }

/* host: answer the request that is waiting, if any. Returns 1 when a block was answered, 0 when there was none, -1 when the request was bad
   (then doneSeq is still set to the request, with out = in, so the APO never waits for nothing and never gets silence). */
static int mmvl_host_step(MMVLShared* s, MMVLPluginFn fn, void* ctx) {
    int req = s->reqSeq;
    if (req == 0 || req == s->doneSeq) return 0;
    unsigned fr = s->frames, ch = s->channels;
    int ok = fr >= 1 && fr <= MMVL_MAX_FRAMES && ch >= 1 && ch <= MMVL_MAX_CH && (size_t)fr * ch <= MMVL_MAX_FLOATS;
    if (ok) fn(s->in, s->out, fr, ch, ctx);
    else if (fr * ch <= MMVL_MAX_FLOATS) memcpy(s->out, s->in, sizeof(float) * (size_t)fr * ch);
    __sync_synchronize();
    s->doneSeq = req;
    return ok ? 1 : -1;
}

/* ----- sound side (APO) ----- */
typedef struct { unsigned misses; unsigned totalMisses; unsigned blocks; int failed; int seq; unsigned inFlight; unsigned tooBig; } MMVLClient;

static void mmvl_client_reset(MMVLClient* c) { memset(c, 0, sizeof *c); }

/* 1.7.3.39: one miss, counted the same way whether the host was late or the previous block was still in flight. */
static void mmvl_miss(MMVLClient* c) {
    c->blocks++;
    c->misses++;
    c->totalMisses++;
    if (c->misses >= MMVL_MAX_MISSES) c->failed = 1;
}

/* put the block into the shared memory and ask for it.
   Returns the request number, 0 when the block does not fit (stay dry), or -1 when the host is still on the previous
   request (1.7.3.39). Before this, a missed block was memcpy'd straight over the block the plugin was still reading: the
   plugin processed a torn buffer, its answer was thrown away, and the same dry audio went through twice, which skipped
   about 10 ms of audio and advanced a look-ahead limiter's envelope twice in one block. */
static int mmvl_submit(MMVLShared* s, MMVLClient* c, const float* buf, unsigned frames, unsigned ch) {
    if (frames < 1 || ch < 1 || ch > MMVL_MAX_CH || frames > MMVL_MAX_FRAMES || (size_t)frames * ch > MMVL_MAX_FLOATS) { c->tooBig++; return 0; }   /* 1.7.3.39: counted, not dropped in silence */
    if (s->reqSeq != s->doneSeq) { c->inFlight++; return -1; }   /* the host has not finished the last one: do not touch in/out */
    memcpy(s->in, buf, sizeof(float) * (size_t)frames * ch);
    s->frames = frames; s->channels = ch;
    int q = c->seq + 1; if (q == 0 || q < 0) q = 1; c->seq = q;
    __sync_synchronize();
    s->reqSeq = q;
    return q;
}

/* after the host's answer (or after the wait ran out): copy the result back only when it is for THIS request and is clean sound.
   Returns 1 when the buffer now holds the host's result, 0 when it keeps the dry sound. Counts misses and gives up after MMVL_MAX_MISSES in a row. */
static int mmvl_collect(MMVLShared* s, MMVLClient* c, int q, float* buf, unsigned frames, unsigned ch) {
    int ok = 0;
    __sync_synchronize();
    if (q && s->doneSeq == q) {
        size_t n = (size_t)frames * ch; int bad = 0;
        for (size_t i = 0; i < n; i++) { float y = s->out[i]; if (y != y || y > 1000.0f || y < -1000.0f) { bad = 1; break; } }
        if (!bad) { memcpy(buf, s->out, sizeof(float) * n); ok = 1; }
    }
    if (ok) { c->blocks++; c->misses = 0; }
    else mmvl_miss(c);
    return ok;
}
#endif
