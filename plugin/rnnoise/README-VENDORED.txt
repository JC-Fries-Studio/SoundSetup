RNNoise, vendored for MicTune's built-in noise suppressor.

Upstream:  https://github.com/xiph/rnnoise
Version:   tag v0.1.1, commit 6cbfd53eb348a8d394e0757b4025c6ded34eb2b6
License:   BSD-3-Clause (COPYING, in this folder). The notice is also in the tree's NOTICE.txt and LICENSES.txt,
           because the filter is shipped as a binary.
Why this version: it is the one whose model is 425 KB of source (rnn_data.c). The model in today's master is
           78 MB of source and 14.7 MB of compiled tables, for the same speed: the cost of the suppressor is the
           FFT and the pitch analysis, not the network. The small model adds about 110 KB to MicTuneAPO.dll.

What was copied, unchanged, from upstream:
  denoise.c celt_lpc.c kiss_fft.c pitch.c rnn.c rnn_data.c
  arch.h celt_lpc.h common.h kiss_fft.h opus_types.h pitch.h rnn.h rnn_data.h _kiss_fft_guts.h tansig_table.h
  rnnoise.h (upstream's include/rnnoise.h, moved next to the sources so the #include "rnnoise.h" in denoise.c finds it)
  COPYING AUTHORS

What was not copied: rnn_reader.c (loads a model from a file; MicTune uses the built-in one), the autotools files,
the training scripts and the examples. None of them is compiled or needed.

What MicTune added: rnnoise_all.c. It includes the six .c files above as one C translation unit, so the whole library
is one object file in every build here, and it adds mm_rnnoise_reset(), which puts a state back to its just-created
condition without allocating (rnnoise_init() would calloc three more buffers and leak the old ones).

Build: it must be compiled as C, not C++. gcc and zig cc treat a .c file as C; g++ would not, and the upstream
rnnoise_init() assigns void* to float* in four places, which C++ rejects.
  gcc  -O2 -I plugin/rnnoise -c plugin/rnnoise/rnnoise_all.c -o rnnoise_all.o
  python3 -m ziglang cc -target x86_64-windows-gnu -O2 -I plugin/rnnoise -c plugin/rnnoise/rnnoise_all.c -o rnnoise_all.obj

The model is used at its own frame size, 480 samples at 48 kHz (10 ms), and its samples are scaled like 16-bit audio
(+/-32768), which is what plugin/mm_neural.h does at the edges.
