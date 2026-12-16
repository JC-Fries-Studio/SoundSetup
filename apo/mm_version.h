/* 1.7.3.43: the build string in one place, so the filter and the VST host cannot disagree about which build they are.
   The filter writes it as FilterVersion and the host logs it at start, which is what lets diagnose compare the two: a
   host from another build refuses the block it is given, and that is worth being able to see. Keep the two forms in step;
   tests/Program.cs checks that they match each other and the project version. */
#ifndef MM_VERSION_H
#define MM_VERSION_H

#define MM_BUILD_VERSION   "1.7.3.47"
#define MM_BUILD_VERSION_W L"1.7.3.47"

#endif
