# SoundSetup 1.7.3.53

One change: the neural stage no longer lets a busy machine cut the microphone out.

## The late-block fallback

He reports the microphone cutting in and out under system load, only while Neural noise removal is ticked. The model
costs 190.6 microseconds of a 10 ms block (1.9 percent of one core, measured), so when the machine is loaded the audio
engine's callback misses its period and the stream underruns. A delay line inside the filter would not help: the work runs
inside the callback, so more buffer only moves the sound later.

- `apo/MicTuneAPO.cpp`: if the last block's own processing time was more than half this block's period, this block is
  passed through (`mmnr_pass_next`) instead of waiting for the model. Only the neural stage is skipped: the mono mix, the
  voice clean-up, the equalizer, the compressor, the S-boost and the limiter all still run, so the sound keeps its
  character.
- `plugin/mm_neural.h`, a pass block: the dry sample comes out, the split's dry ring and the model's frame buffer are kept
  in step, and the model's output for what it does run is queued as debt and discarded on the next blocks.
- The debt is capped at four frames, 40 ms (`MMNR_DEBT_MAX`): the largest amount still well inside the 0.4 s the model
  needs to re-converge, and about twice the jitter a busy machine shows. Past the cap the oldest frame is dropped outright,
  which is a real skip. The model's state is never reset, so a spike never costs a reconverge.
- diagnose can read it: `LiveNeuralPassBlocks`, `LiveNeuralDroppedFrames`, `LiveNeuralMaxDebt`, beside the block time
  (`LiveWorstBlockUs`, `LiveSlowBlocks`) added in 1.7.3.52.

## Tests (tests-linux/neural_test.c, 17 checks, all passing)

- A pass block emits sound, not silence: 0.0 dB against its input.
- From the second block after a pass the output is bit-identical to a stream that never passed: the ring and the model's
  state are clean. The first difference is at the pass block itself (sample 4800).
- A spike of 40 pass blocks holds the debt at the cap (1920 samples), drops 36 frames instead of queueing them, and every
  block still emits sound (quietest -31.2 dBFS).
- The three mismatched block sizes from 1.7.3.52 still pass, and the model's own numbers are unchanged.

## What does not change

With the box unticked the stage is not in the path at all, so nothing changes: the shell null test against the 1.7.3.48
tree is 42 scenarios, 67,680 samples, max |old - new| = 0.0, and the reported latency is exactly what 1.7.3.52 reports.
No latency is added anywhere.
