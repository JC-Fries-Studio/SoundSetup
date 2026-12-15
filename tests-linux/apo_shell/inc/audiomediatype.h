/* audiomediatype.h (shim): IAudioMediaType and the uncompressed format description. */
#ifndef MT_AUDIOMEDIATYPE_SHIM_H
#define MT_AUDIOMEDIATYPE_SHIM_H
#include <windows.h>
#include <mmreg.h>

typedef struct UNCOMPRESSEDAUDIOFORMAT {
    GUID guidFormatType;
    DWORD dwSamplesPerFrame;
    DWORD dwBytesPerSampleContainer;
    DWORD dwValidBitsPerSample;
    float fFramesPerSecond;
    DWORD dwChannelMask;
} UNCOMPRESSEDAUDIOFORMAT;

#define AUDIOMEDIATYPE_EQUAL_FORMAT_TYPES 0x00000001
#define AUDIOMEDIATYPE_EQUAL_FORMAT_DATA 0x00000002
#define AUDIOMEDIATYPE_EQUAL_FORMAT_USER_DATA 0x00000004

struct IAudioMediaType : IUnknown {
    virtual HRESULT IsCompressedFormat(BOOL* pfCompressed) = 0;
    virtual HRESULT IsEqual(IAudioMediaType* pIAudioType, DWORD* pdwFlags) = 0;
    virtual const WAVEFORMATEX* GetAudioFormat() = 0;
    virtual HRESULT GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* pUncompressedAudioFormat) = 0;
};

extern "C" const IID IID_IAudioMediaType;

#endif
