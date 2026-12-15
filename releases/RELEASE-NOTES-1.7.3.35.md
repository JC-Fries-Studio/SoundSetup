# SoundSetup 1.7.3.35

A chain of up to four VST plugins, in the order you choose, with the chain's own latency. Shipped as one build: the
chain, the slot migration and the 32-bit host, so there is nothing to test twice.

## What changed

- The VST window holds four slots. Each slot has its own on/off switch, its own plugin, its own parameters, its own
  preset load/save and its own status line. Move up / Move down set the order the sound passes through them.
- Every plugin still runs in its own host process. A slot that misses a block leaves the sound as the previous slot
  left it instead of cutting out; a slot that crashes twice is blocked on its own and the rest of the chain keeps
  running (3 s retries, then every 30 s, unchanged from 1.7.2.0).
- 32-bit plugins are accepted. The filter reads the plugin's own PE header (0x14c = 32-bit, 0x8664 = 64-bit) and starts
  MicTuneVstHost32.exe or MicTuneVstHost.exe for that slot. Both hosts are installed.
- The chain's latency is the sum of every running slot's reported delay, shown in samples and milliseconds at the
  microphone's real rate, next to the per-slot numbers.
- Storage: `VstChain` ("2,1") plus `VstPlugin<n>`, `VstSlotOn<n>`, `VstParams<n>`, `VstChunk<n>` and the matching
  sequence numbers. Slot 1 is written under the old unsuffixed names as well (`VstPlugin`, `VstParams`, `VstChunk`,
  `VstReloadSeq`, `VstParamSeq`, `VstChunkSeq`), so **1.7.3.34 still reads its own plugin and values if it is put
  back**. The filter itself falls back to `VstPlugin` for slot 1 when `VstChain` is absent, so an upgrade without
  opening the window keeps working.

## Measured, not assumed

- Two plugins in series, each a look-ahead limiter delaying by 480 samples at 48 kHz, driven through two separate
  link mappings the way the filter drives two hosts (`tests-linux/chain_test.c`): the impulse comes out at **sample
  960, 20.0 ms**, the sum of both, peak 1.000 (no gain added, nothing lost).
- A slot that does not answer one block: the output stays at the previous slot's level (0.250 measured, not 0.000),
  so a single slow plugin does not silence the chain.
- Each slot keeps its own request/answer counters, so one slot's answer is never taken for another's.
- The link itself still adds 0 samples (`tests-linux/vst_link_test.c`), and a single look-ahead limiter still measures
  480 samples / 10.0 ms when told 480, 4096 samples / 85.3 ms when told 4096 (`tests-linux/vst2_test.c`).
- App test suite: 656 checks, all pass, including the new chain tests (order, duplicates, damaged values, the old-name
  fallback, the 32-bit host choice) and every 1.7.3.34 volume test.

## Not in this build

- No change to the volume keys, the mute key or any audio processing. This build is the chain and its storage only.

## Rollback

- 1.7.3.34 reads `VstPlugin`/`VstParams`/`VstChunk` and its own sequence numbers, which slot 1 keeps up to date. Its
  single-plugin window ignores the slot names it does not know.
