# SoundSetup 1.7.3.56

The instrument tells the truth. No change to the sound path: the filter processes the same samples as 1.7.3.55, and the
shell null test confirms it.

## Why

His 1.7.3.55 log read `LiveNeural 0` while he was hearing the noise removal work. The field was not wrong about the
filter; it was published at the wrong moment. `LiveNeural`, `LiveNeuralDelay`, `LiveNeuralNoiseDbX10`, `LiveNeuralSplit`,
`LiveNeuralMix`, `LivePeriodUs`, `LiveWorstBlockUs`, `LiveSlowBlocks` and `LiveBlockCount` were all written in
`ReportStats` (`apo/MicTuneAPO.cpp`), which has one caller, inside `UnlockForProcess`. They described the last stream that
had ENDED. His log proves it without needing the source: `LiveBlockCount` 100 and `LiveBlocks` 10,989 cannot be the same
stream.

## What changed in the filter

- Those fields are now published in the worker's two-second block beside `LiveBlocks`, so they describe the stream that
  is open while he is listening.
- Two new fields, because one field was doing two jobs: `LiveNeural` is what the filter was TOLD, `LiveNeuralRunning` is
  what the neural stage is doing on the sound thread now (`mmnr_active`). They can disagree, and when they do the
  difference is the answer.
- `LiveLoadedOn` and `LiveLoadedNeural` are the values this instance actually loaded, which can differ from the registry
  now. `LiveProfileUsed` is refreshed with the rest.
- `LivePeakInX1000` and `LivePeakOutX1000` are a running maximum over the stream instead of the last block's peak. The
  old behaviour made `LivePeakOut` read 0 whenever the stream ended on a quiet block, which is how "peak out 0" was read
  as a filter that outputs silence.
- The block-time counters (`m_worstBlockUs`, `m_slowBlocks`) and the new plugin-wait counter (`m_worstChainUs`) are reset
  in `LockForProcess`, so "worst" means this stream, not every stream since the filter loaded. A rolling pair over the
  last two seconds is published beside them.
- The plugin wait is counted where the sound thread actually waits (`SetEvent`/`VstPollDone`/`mmvl_collect`), whether or
  not the host answered in time, so a block that waited its whole budget and missed is in the figure.
- The log names the settings key this instance read, in full, once per instance: `settings key read: ...\OwnApo` or
  `...\OwnApo\Devices\<guid> (per-microphone)`.

The block-time line now reads, for example:

    block time: period 10000 us, 10989 blocks, worst 853 us of filter time plus 2140 us waiting on a plugin, 0 over half a period, last window worst 120 us plus 900 us

## What changed in diagnose

- The per-microphone settings profile is printed in full, every value, and marked when it is the one the active
  microphone's filter reads.
- The mono line says what his weights do, worked out from the weights: the filter makes each sample
  `wl*left + wr*right`, so 1000/0 copies the LEFT channel and 0/1000 copies the RIGHT.
- The neural section prints told / running / loaded separately.

## Tests

`tests-linux/instrument_live_test.cpp` drives the real `apo/MicTuneAPO.cpp` with a stream left open and the settings
worker running, and checks every field above while the stream is open. Against the 1.7.3.55 source the same test fails 12
of 13 checks; against this tree it passes 13 of 13.
