/* audioenginebaseapo.h (shim): the APO interfaces and the IIDs the shell declares itself. */
#ifndef MT_AUDIOENGINEBASEAPO_SHIM_H
#define MT_AUDIOENGINEBASEAPO_SHIM_H
#include <windows.h>
#include <mmreg.h>
#include <audiomediatype.h>
#include <AudioAPOTypes.h>

#define APOERR_ALREADY_UNLOCKED ((HRESULT)0x88890001)
#define APOERR_APO_LOCKED ((HRESULT)0x88890002)

struct IAudioProcessingObject : IUnknown {
    virtual HRESULT Initialize(UINT32 cbDataSize, BYTE* pbyData) = 0;
    virtual HRESULT GetLatency(HNSTIME* pTime) = 0;
    virtual HRESULT GetRegistrationProperties(APO_REG_PROPERTIES** ppRegProps) = 0;
    virtual HRESULT IsInputFormatSupported(IAudioMediaType* pOppositeFormat, IAudioMediaType* pRequestedInputFormat,
                                          IAudioMediaType** ppSupportedInputFormat) = 0;
    virtual HRESULT IsOutputFormatSupported(IAudioMediaType* pOppositeFormat, IAudioMediaType* pRequestedOutputFormat,
                                           IAudioMediaType** ppSupportedOutputFormat) = 0;
    virtual HRESULT GetInputChannelCount(UINT32* pu32ChannelCount) = 0;
    virtual HRESULT Reset() = 0;
};

struct IAudioProcessingObjectRT : IUnknown {
    virtual void APOProcess(UINT32 u32NumInputConnections, APO_CONNECTION_PROPERTY** ppInputConnections,
                            UINT32 u32NumOutputConnections, APO_CONNECTION_PROPERTY** ppOutputConnections) = 0;
    virtual UINT32 CalcInputFrames(UINT32 u32OutputFrameCount) = 0;
    virtual UINT32 CalcOutputFrames(UINT32 u32InputFrameCount) = 0;
};

struct IAudioProcessingObjectConfiguration : IUnknown {
    virtual HRESULT LockForProcess(UINT32 u32NumInputConnections, APO_CONNECTION_DESCRIPTOR** ppInputConnections,
                                  UINT32 u32NumOutputConnections, APO_CONNECTION_DESCRIPTOR** ppOutputConnections) = 0;
    virtual HRESULT UnlockForProcess() = 0;
};

struct IAudioSystemEffects : IUnknown {};

struct IAudioSystemEffects2 : IAudioSystemEffects {
    virtual HRESULT GetEffectsList(LPGUID* ppEffectsIds, UINT* pcEffects, HANDLE Event) = 0;
};


/* 1.7.3.43: the SDK declares these EXTERN_C without defining them, and MicTuneAPO.cpp defines them itself, so this is a
   DECLARATION (extern) and not a definition: without the extern it was a second definition and the filter would not
   compile. apo_shell_test.cpp needs the declarations to name the interfaces. */
extern "C" {
extern const IID IID_IAudioProcessingObject;
extern const IID IID_IAudioProcessingObjectRT;
extern const IID IID_IAudioProcessingObjectConfiguration;
extern const IID IID_IAudioSystemEffects;
extern const IID IID_IAudioSystemEffects2;
}

#endif
