/* 1.7.3.43: the rule that decides which host can load a plugin, tested on the host.
   A 32-bit plugin cannot be loaded into a 64-bit process, so the filter has to read the plugin's own PE header before it
   starts a host. This checks the rule itself and the file names; the filter's use of it needs Windows and a real plugin.
   Build: gcc -O2 -o host_pick_test host_pick_test.c */
#include <stdio.h>
#include <wchar.h>
#include "../apo/mm_host_pick.h"

static int fails = 0;
static void Check(int ok, const char* name) { printf("%s %s\n", ok ? "PASS" : "FAIL", name); if (!ok) fails++; }

int main(void)
{
    Check(mmhost_is32(0x014c) == 1, "a PE machine of 0x014c is 32-bit, so the plugin needs the 32-bit host");
    Check(mmhost_is32(0x8664) == 0, "a PE machine of 0x8664 is 64-bit, so the plugin needs the 64-bit host");
    Check(mmhost_is32(0) == 0 && mmhost_is32(0xaa64) == 0,
          "a header that could not be read, or a machine type that is neither, is treated as 64-bit, which is the host every install has");
    Check(wcscmp(mmhost_exe(1), L"MicTuneVstHost32.exe") == 0 && wcscmp(mmhost_exe(0), L"MicTuneVstHost.exe") == 0,
          "the host file names are the ones the installer puts beside the filter");
    printf(fails ? "%d failed\n" : "0 failed\n", fails);
    return fails ? 1 : 0;
}
