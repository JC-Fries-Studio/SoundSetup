/* propsys.h (shim): the property store Windows hands an APO in Initialize. */
#ifndef MT_PROPSYS_SHIM_H
#define MT_PROPSYS_SHIM_H
#include <windows.h>

#define VT_EMPTY 0
#define VT_LPWSTR 31

typedef struct PROPVARIANT {
    uint16_t vt;
    uint16_t wReserved1, wReserved2, wReserved3;
    union { wchar_t* pwszVal; DWORD ulVal; LONG lVal; void* p; };
} PROPVARIANT;

typedef struct PROPERTYKEY {
    GUID fmtid;
    DWORD pid;
} PROPERTYKEY;
typedef const PROPERTYKEY& REFPROPERTYKEY;

struct IPropertyStore : IUnknown {
    virtual HRESULT GetCount(DWORD* cProps) = 0;
    virtual HRESULT GetAt(DWORD iProp, PROPERTYKEY* pkey) = 0;
    virtual HRESULT GetValue(REFPROPERTYKEY key, PROPVARIANT* pv) = 0;
    virtual HRESULT SetValue(REFPROPERTYKEY key, const PROPVARIANT* pv) = 0;
    virtual HRESULT Commit() = 0;
};

inline void PropVariantInit(PROPVARIANT* p) { memset(p, 0, sizeof *p); p->vt = VT_EMPTY; }
inline HRESULT PropVariantClear(PROPVARIANT* p) { if (p) { if (p->vt == VT_LPWSTR && p->pwszVal) free(p->pwszVal); memset(p, 0, sizeof *p); } return S_OK; }

#endif
