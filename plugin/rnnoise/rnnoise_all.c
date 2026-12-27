/* RNNoise v0.1.1, compiled as one C translation unit. This file is the only file in this folder that MicTune adds;
   everything else here is the upstream source, unchanged (see README-VENDORED.txt).
   Build it as C: gcc -O2 -c rnnoise_all.c  (a C++ compiler rejects the void* casts in rnnoise_init). */
#include "denoise.c"
#include "celt_lpc.c"
#include "kiss_fft.c"
#include "pitch.c"
#include "rnn.c"
#include "rnn_data.c"

/* MicTune: put a state back to its just-created condition WITHOUT allocating.
   rnnoise_init() starts with memset(st, 0, ...) and then calloc()s the three GRU buffers, so calling it a second time
   on the same state leaks the three buffers it allocated the first time. The filter resets its stages on a stream reset
   and whenever a stage is switched on, and both of those happen on the sound thread, where allocating is not allowed.
   This keeps the three buffers (and the model pointer) and zeroes everything else, which is exactly what a fresh
   rnnoise_create() leaves behind. */
void mm_rnnoise_reset(DenoiseState *st)
{
    float *vad, *noise, *denoise;
    const RNNModel *model;
    int nv = 0, nn = 0, nd = 0;
    if (!st) return;
    model = st->rnn.model;
    vad = st->rnn.vad_gru_state;
    noise = st->rnn.noise_gru_state;
    denoise = st->rnn.denoise_gru_state;
    if (model) { nv = model->vad_gru_size; nn = model->noise_gru_size; nd = model->denoise_gru_size; }
    memset(st, 0, sizeof(*st));
    st->rnn.model = model;
    st->rnn.vad_gru_state = vad;
    st->rnn.noise_gru_state = noise;
    st->rnn.denoise_gru_state = denoise;
    if (vad) memset(vad, 0, (size_t)nv * sizeof(float));
    if (noise) memset(noise, 0, (size_t)nn * sizeof(float));
    if (denoise) memset(denoise, 0, (size_t)nd * sizeof(float));
}
