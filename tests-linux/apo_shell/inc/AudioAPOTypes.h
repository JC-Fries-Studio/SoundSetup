/* AudioAPOTypes.h (shim): the APO types Windows and the audio engine pass around. */
#ifndef MT_AUDIOAPOTYPES_SHIM_H
#define MT_AUDIOAPOTYPES_SHIM_H
#include <windows.h>
#include <audiomediatype.h>
#include <propsys.h>

typedef LONGLONG HNSTIME;

typedef enum APO_BUFFER_FLAGS {
    BUFFER_INVALID = 0,
    BUFFER_VALID = 1,
    BUFFER_SILENT = 2
} APO_BUFFER_FLAGS;

typedef struct APO_CONNECTION_PROPERTY {
    UINT_PTR pBuffer;
    UINT32 u32ValidFrameCount;
    APO_BUFFER_FLAGS u32BufferFlags;
    UINT32 u32Signature;
} APO_CONNECTION_PROPERTY;

typedef enum APO_FLAG {
    APO_FLAG_NONE = 0,
    APO_FLAG_INPLACE = 0x1,
    APO_FLAG_FRAMESPERSECOND_MUST_MATCH = 0x2,
    APO_FLAG_BITSPERSAMPLE_MUST_MATCH = 0x4,
    APO_FLAG_MIXER = 0x8,
    APO_FLAG_SAMPLESPERFRAME_MUST_MATCH = 0x10
} APO_FLAG;

typedef struct APO_REG_PROPERTIES {
    CLSID clsid;
    APO_FLAG Flags;
    WCHAR szFriendlyName[256];
    WCHAR szCopyrightInfo[256];
    UINT32 u32MajorVersion;
    UINT32 u32MinorVersion;
    UINT32 u32MinInputConnections;
    UINT32 u32MaxInputConnections;
    UINT32 u32MinOutputConnections;
    UINT32 u32MaxOutputConnections;
    UINT32 u32MaxInstances;
    UINT32 u32NumAPOInterfaces;
    IID iidAPOInterfaceList[1];
} APO_REG_PROPERTIES;

typedef struct APO_CONNECTION_DESCRIPTOR {
    UINT32 u32MaxFrameCount;
    IAudioMediaType* pFormat;
    UINT32 u32Alignment;
    UINT_PTR u32Tag;
} APO_CONNECTION_DESCRIPTOR;

typedef struct APOInitBaseStruct {
    UINT32 cbSize;
    CLSID clsid;
} APOInitBaseStruct;

typedef struct APOInitSystemEffects {
    APOInitBaseStruct APOInit;
    IPropertyStore* pAPOEndpointProperties;
    IPropertyStore* pAPOSystemEffectsProperties;
    void* pReserved;
    UINT32 bIsInput;
} APOInitSystemEffects;

#endif
