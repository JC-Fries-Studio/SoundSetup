# How this tree was recovered

This is the MicTune 1.7.3.4 source tree. The tree itself was lost (it only ever
lived in the sandbox of the agent that built 1.7.3.4), so it was rebuilt from
two things:

1. `MicTune-1.7.2.2-source.zip` (555,978 bytes), the exact base the builder
   unzipped at 08:02 on 11 December 2026.
2. The builder's full transcript (1,651 events), replayed in order.

## What was replayed

- Every `write` event: the file content, byte for byte (52 files).
- Every `edit` event: the old/new blocks, applied in order (38 files, 52 edits).
- Every shell command that changed the tree: `cp`, `sed -i`, `mv`, `rm`,
  `python3` edits (`/tmp/lic1733.py`, `/tmp/places1733.py`, `/tmp/fix1734.py`,
  `/tmp/bump1732.sh`) and the two inline python edits.
- Build, test, upload and packaging commands were skipped, then run again by
  hand at the end.

## The two places where a file had to be reconstructed rather than replayed

1. `apo/MicTuneAPO.cpp`. The builder rewrote it on the 1.7.0.5 tree and then
   copied that file over the 1.7.2.2 one. The transcript contains the complete
   1.7.0.5-to-1.7.2.2 diff for this file, so the 1.7.0.5 version was restored
   by reverse-applying that diff to the 1.7.2.2 file, and the builder's own
   edit blocks were then applied on top.
2. `publish/LICENSES.txt`. The builder built it with a python step that read
   `LICENSES.txt` from the 1.7.2.0 portable package (`/tmp/p172`), which is no
   longer downloadable. The MIT paragraph it pulled out of that file is the
   standard NAudio MIT text and is present verbatim in the 1.7.2.2 tree, so the
   same substitution was made from there. The result is byte-identical to the
   `LICENSES.txt` that shipped in the 1.7.3.4 portable zip (29,825 bytes).

## Binaries in the tree

`apo/MicTuneAPO.dll`, `apo/MicTuneTestVst.dll` and `apo/MicTuneVstHost.exe` are
the shipped 1.7.3.4 builds, taken from the published portable zip. They are
what the builder produced with Zig in that run; `apo/MicTuneVstHost.exe` was
already in the 1.7.2.2 tree and is unchanged. `build-release.sh` reuses these
when Zig and the Windows SDK headers are missing, and rebuilds them when they
are present.

## Proof that the tree is the real 1.7.3.4

Built on Linux with .NET 10 SDK 10.0.405 and NSIS 3.06.1:

- `MicTune.exe`: sha256 `6507672be93952d739052d8dc92cd08641ae555676520100bdfafa09051cda39`,
  identical to the published one. This is the whole app.
- All 12 files inside `MicTune-1.7.3.4-portable.zip`: identical to the
  published ones, and the zip has the same size (46,887,386).
- All 18 files inside `MicTune-1.7.3.4-Setup.exe`: identical to the published
  ones.
- `MicTune-1.7.3.4-Setup.exe`: with the payload files' modification times set
  to the build time of the original run (2026-12-11 16:35:38), makensis
  produced sha256 `e0b496b8defe118123fd48f7070b51ad4d2d7f21b529ca7597a21995f06814b0`,
  45,702,879 bytes, byte for byte the published installer. The installer stores
  each file's modification time, so a fresh build with today's timestamps gives
  a different (larger by 2,636 bytes) but otherwise identical installer.
- The two zips match the published ones in size and in every file they contain;
  the only bytes that differ are the stored access times in the zip metadata.
- The test suite passes: 312 PASS, 0 FAIL.

## What is not proven

Files that the build never reads and that no published artifact contains:
`README.md`, `docs/VOICE-CLEANUP-GUIDE.txt`, `docs/RELEASING.md`,
`releases/RELEASE-NOTES-1.7.3.0.md`, `releases/RELEASE-NOTES-1.7.3.1.md`,
`releases/archive/*`, `apo/STEP4-DESIGN.md`, `plugin/STEP*.md`-style notes,
`src/app.manifest`, and the `.gitignore`. They were rebuilt from the transcript
the same way as everything else, but nothing independent can confirm them byte
for byte.
