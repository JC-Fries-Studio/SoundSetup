#!/bin/sh
# Builds MicTuneDynamics.dll (64-bit, no extra DLLs needed) with mingw-w64.
set -e
cd "$(dirname "$0")"
x86_64-w64-mingw32-windres MicTuneDynamics.rc -O coff -o MicTuneDynamics.res
x86_64-w64-mingw32-gcc -O2 -Wall -Wextra -shared -static -static-libgcc -fno-fast-math \
  -o MicTuneDynamics.dll MicTuneDynamics.c MicTuneDynamics.def MicTuneDynamics.res -ladvapi32 -Wl,--kill-at
x86_64-w64-mingw32-strip MicTuneDynamics.dll
