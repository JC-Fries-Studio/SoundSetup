#!/bin/sh
# Build MicTuneAPO.dll for 64-bit Windows with the Zig toolchain (no MSVC needed).
# Needs: python3 -m ziglang, and three Windows SDK headers in a folder (default ~/w/sdk/inc, or set MICTUNE_SDK_INC):
#   audioenginebaseapo.h, AudioAPOTypes.h, audiomediatype.h
# They are in the NuGet package Microsoft.Windows.SDK.CPP, under c/Include/<version>/um/ (a .nupkg is a zip file).
# The headers are Microsoft's and are not included in the MicTune source.
set -e
cd "$(dirname "$0")"
INC="${MICTUNE_SDK_INC:-$HOME/w/sdk/inc}"
# 1.7.3.49: the vendored RNNoise (plugin/rnnoise), the built-in noise suppressor. It has to be compiled as C: zig c++
# would compile a .c file as C++, and rnnoise_init() assigns void* to float* in four places, which C++ rejects.
python3 -m ziglang cc -target x86_64-windows-gnu -O2 -I ../plugin/rnnoise -c -o rnnoise_all.obj ../plugin/rnnoise/rnnoise_all.c
python3 -m ziglang c++ -target x86_64-windows-gnu -shared -O2 -fno-exceptions -fno-rtti \
  -I "$INC" -o MicTuneAPO.dll MicTuneAPO.cpp MicTuneAPO.def rnnoise_all.obj -lole32 -luuid -loleaut32 -ladvapi32
rm -f rnnoise_all.obj
# 1.7.0: the VST host program and MicTune's own tiny test plugin (no SDK headers needed; only the C library of the Zig toolchain)
python3 -m ziglang cc -target x86_64-windows-gnu -O2 -municode -o MicTuneVstHost.exe MicTuneVstHost.c
# 1.7.3.35: a 32-bit plugin cannot be loaded into a 64-bit process, so the same host is built for x86 and the
# filter picks it per slot by reading the plugin's own PE header.
python3 -m ziglang cc -target x86-windows-gnu -O2 -municode -o MicTuneVstHost32.exe MicTuneVstHost.c
python3 -m ziglang cc -target x86_64-windows-gnu -O2 -shared -o MicTuneTestVst.dll MicTuneTestVst.c
