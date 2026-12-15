/* mmreg.h, as much of it as the shell test needs. */
#ifndef MT_MMREG_SHIM_H
#define MT_MMREG_SHIM_H
#define WAVE_FORMAT_EXTENSIBLE 0xFFFE
typedef struct WAVEFORMATEX {
    WORD wFormatTag; WORD nChannels; DWORD nSamplesPerSec; DWORD nAvgBytesPerSec;
    WORD nBlockAlign; WORD wBitsPerSample; WORD cbSize;
} WAVEFORMATEX;
typedef struct WAVEFORMATEXTENSIBLE {
    WAVEFORMATEX Format;
    union { WORD wValidBitsPerSample; WORD wSamplesPerBlock; WORD wReserved; } Samples;
    DWORD dwChannelMask;
    GUID SubFormat;
} WAVEFORMATEXTENSIBLE;
#endif
