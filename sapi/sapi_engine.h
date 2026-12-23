#pragma once
#ifdef _WIN32

#include <windows.h>
#include <sapi.h>
#include <sapiddk.h>
#include <atomic>

namespace neuvoice {

extern std::atomic<long> g_dll_ref_count;
extern HMODULE g_hmodule;

class NeuVoiceSapiEngine final : public ISpTTSEngine, public ISpObjectWithToken {
public:
    NeuVoiceSapiEngine();
    ~NeuVoiceSapiEngine();

    // IUnknown
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // ISpObjectWithToken
    STDMETHODIMP SetObjectToken(ISpObjectToken* pToken) override;
    STDMETHODIMP GetObjectToken(ISpObjectToken** ppToken) override;

    // ISpTTSEngine
    STDMETHODIMP Speak(DWORD dwSpeakFlags,
                       REFGUID rguidFormatId,
                       const WAVEFORMATEX* pWaveFormatEx,
                       const SPVTEXTFRAG* pTextFragList,
                       ISpTTSEngineSite* pOutputSite) override;

    STDMETHODIMP GetOutputFormat(const GUID* pTargetFmtId,
                                 const WAVEFORMATEX* pTargetWaveFormatEx,
                                 GUID* pOutputFormatId,
                                 WAVEFORMATEX** ppCoMemOutputWaveFormatEx) override;

private:
    std::atomic<ULONG> ref_count_{1};
    ISpObjectToken* token_ = nullptr;
};

class NeuVoiceClassFactory final : public IClassFactory {
public:
    NeuVoiceClassFactory();
    ~NeuVoiceClassFactory();

    // IUnknown
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // IClassFactory
    STDMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppvObject) override;
    STDMETHODIMP LockServer(BOOL fLock) override;

private:
    std::atomic<ULONG> ref_count_{1};
};

} // namespace neuvoice
#endif
