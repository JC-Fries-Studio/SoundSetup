/* 1.7.3.43: which host program can load a plugin, in one place so the filter and the tests agree on it.
   The bitness comes from the plugin file's own PE header: 0x014c is i386, 0x8664 is x86-64. A file that could not be
   read, or a machine type that is neither, is treated as 64-bit, because MicTuneVstHost.exe is the one every install has
   and a wrong guess there ends in a clear message from Windows instead of a host that is not there at all.
   The filter cannot test this on Windows from here; tests-linux/host_pick_test.c checks the rule itself, and the app's
   diagnose now prints the same verdict for the selected plugin so the next report says which host was needed. */
#ifndef MM_HOST_PICK_H
#define MM_HOST_PICK_H

#ifndef MM_HOST_32BIT_MACHINE
#define MM_HOST_32BIT_MACHINE 0x014c   /* IMAGE_FILE_MACHINE_I386 */
#endif

static int mmhost_is32(unsigned short machine) { return machine == MM_HOST_32BIT_MACHINE; }

static const wchar_t* mmhost_exe(int is32) { return is32 ? L"MicTuneVstHost32.exe" : L"MicTuneVstHost.exe"; }

#endif
