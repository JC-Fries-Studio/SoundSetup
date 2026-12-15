# VST chain design (1.7.3.35 and after)

What he asked for: up to four VST plugins in a chain, each one in its own process ("clean lang yung VST niya", one
process each), each switchable on and off and movable in the order, 32-bit plugins as well as 64-bit, a latency
readout, and his existing single plugin kept as slot 1 with its saved state. LoudMax first; the chain is the build
after 1.7.3.34.

## Where the code is today

- `apo/mm_vst_link.h`: one shared-memory block (`MMVLShared`) and the submit/collect rules. Version 3 since 1.7.3.33
  carries `blockFrames` (the stream's real block size) and `pluginDelay` (what the plugin reports).
- `apo/MicTuneVstHost.c`: one host process per block, one plugin, `--link <map> <reqEv> <doneEv>`. Reads its settings
  from `HKLM\SOFTWARE\JCFriesStudio\MicTune\OwnApo` (`VstPlugin`, `VstParams`, `VstChunk`, `VstReloadSeq`,
  `VstParamSeq`, `VstChunkSeq`, `VstRefreshSeq`) and writes `C:\ProgramData\MicTune\vst-info.txt`.
- `apo/mm_vst2.h`: the VST2 ABI and the block wrapper (`mmv2_open_ex` takes the block size, `mmv2_setblock` re-tells it).
- `apo/MicTuneAPO.cpp`: `VstStart` creates one mapping + two events, starts the host with those three handles inherited,
  and `APOProcess` submits the block and collects the answer (`m_sh`, `m_vc`, `m_vstReady`).
- `src/Vst.cs`: the app side (parse `vst-info.txt`, registry writes, the latency line), `src/VstForm.cs`: the window.

## Target

Four slots, each one host process and one shared block. The sound goes through the enabled slots in order.

### Registry (all under OwnApo, so the app and the hosts agree)

- `VstChain` (REG_SZ): the order, comma separated, e.g. `2,1,4`. Slots not listed are not in the chain.
- Per slot `i` (1..4): `VstPlugin<i>`, `VstSlotOn<i>` (DWORD), `VstParams<i>`, `VstParamSeq<i>`, `VstChunk<i>`,
  `VstChunkSeq<i>`, `VstReloadSeq<i>`, `VstRefreshSeq<i>`.
- Migration, done once by the app: if `VstChain` is missing and `VstPlugin` exists, write `VstChain=1` and copy
  `VstPlugin`, `VstParams`, `VstChunk` to the `1` names, keeping the old values untouched. Nothing he set up is lost.
- The host reads its own suffix: `--slot 2` reads `VstPlugin2` and so on. With `--slot 1` and no `VstPlugin1` it falls
  back to the unsuffixed names, so an old build's settings still work.

### Processes

- The APO keeps an array of four `{MMVLShared* sh; MMVLClient vc; HANDLE map, req, done, proc; bool on;}`.
- `VstStart(i)` starts slot i's host when that slot is enabled and has a plugin; each host gets its own mapping and
  events, exactly as the single one does today, so a plugin that crashes only costs its own slot (the block keeps the
  dry sound for that slot and the chain carries on).
- Order and on/off are read from the registry with the settings snapshot the APO already takes (`TakeNewSettings`),
  so moving a plugin or switching one off needs no stream restart: a slot that is switched off is simply skipped, and
  its host is told to exit.

### 32-bit plugins

- Build `MicTuneVstHost32.exe` from the same `MicTuneVstHost.c` with `zig cc -target x86-windows-gnu` (already checked:
  it builds). The APO reads the plugin's PE header (`e_lfanew` at 0x3C, `Machine` at +4: 0x8664 is 64-bit, 0x14c is
  32-bit) and starts the matching host. The shared memory and the events cross bitness unchanged.
- The 32-bit host must not be started for a 64-bit plugin and the other way round; a wrong pick is caught by the host
  failing to load and reporting `failed:` in `vst-info-<slot>.txt`, which the window shows.

### Latency

- Each host publishes its plugin's `initialDelay` in its block (`pluginDelay`), as it does now.
- The APO adds every enabled slot's `pluginDelay` to the one figure it reports to Windows in `GetLatency`, and the
  window shows the total and the per-slot numbers, e.g. "Latency: 2 plugins, 12.5 ms (LoudMax 10.0, de-esser 2.5)".
- The per-hop cost is zero (measured: an impulse comes out at sample 0 of the same block), so the total is the sum of
  the plugins' own delays.

### Window

- Four rows, each: On/Off, plugin name (or "empty"), the slot's own latency, Up, Down, Choose, Remove.
- One "Add plugin" button per empty row, one latency line for the whole chain, and the existing parameter list for the
  selected row.
- All keyboard reachable, every control named for a screen reader (the window is used with NVDA).

## Work order

1. Host: `--slot N` and the suffixed registry names, with the slot-1 fallback. Test: `vst_link_test` and a new
   two-slot test that runs two hosts against two blocks with the test plugin and checks each block's own answer.
2. APO: the four-slot array, start/stop per slot, chain order from the settings snapshot, and `GetLatency` summing the
   delays. Keep the single-slot path working until the last step so a half-finished build cannot ship.
3. App: the registry model (`VstChain`, per-slot values), the migration, and the parse of `vst-info-<slot>.txt`.
   Tests: order parsing, migration from the old single plugin, and the latency total.
4. Window: the four rows.
5. Build as 1.7.3.35, package, publish as Latest, report with the numbers.

## Failure modes to keep

- A slot whose host is late, wrong or gone keeps the dry sound for that slot only (`mmvl_collect` already does this per
  block); the chain does not stall on it, and the window says which slot is not answering.
- Two hosts must never share a mapping: each slot gets its own, and the APO's `VstClose` must close exactly the one it
  started.
- The block size is published to every slot before its host starts (1.7.3.33), so a look-ahead plugin in any slot gets
  the real block size and not 4096.
