#ifdef _WIN32
#include "sapi_engine.h"

#include "clsid.h"
#include "neutts_loader.h"
#include "pcm_utils.h"
#include "text_chunker.h"

#include <cmath>
#include <string>
#include <vector>

namespace neuvoice {
namespace {

std::string utf16_to_utf8(const wchar_t* src, ULONG len) {
    if (!src || len == 0) return {};
    int needed = WideCharToMultiByte(CP_UTF8, 0, src, static_cast<int>(len), nullptr, 0, nullptr, nullptr);
    if (needed <= 0) return {};
    std::string out(static_cast<std::size_t>(needed), '\0');
    WideCharToMultiByte(CP_UTF8, 0, src, static_cast<int>(len), out.data(), needed, nullptr, nullptr);
    return out;
}

struct StreamContext {
    ISpTTSEngineSite* site = nullptr;
    int volume = 100;
    bool buffer_for_rate = false;
    std::vector<float> buffered_floats;
    std::vector<int16_t> pcm_scratch;
    bool aborted = false;
};

int on_neutts_audio(const float* samples, std::size_t n_samples, void* user) {
    auto* ctx = static_cast<StreamContext*>(user);
    if (!ctx || !ctx->site) return 0;

    if (ctx->site->GetActions() & SPVES_ABORT) {
        ctx->aborted = true;
        return 0;
    }

    if (n_samples == 0) return 1;

    if (ctx->buffer_for_rate) {
        ctx->buffered_floats.insert(ctx->buffered_floats.end(), samples, samples + n_samples);
        return 1;
    }

    float_to_pcm16(samples, n_samples, ctx->volume, ctx->pcm_scratch);
    ULONG bytes = static_cast<ULONG>(ctx->pcm_scratch.size() * sizeof(int16_t));
    ULONG written = 0;
    HRESULT hr = ctx->site->Write(ctx->pcm_scratch.data(), bytes, &written);
    if (FAILED(hr)) {
        ctx->aborted = true;
        return 0;
    }
    return 1;
}

} // namespace

NeuVoiceSapiEngine::NeuVoiceSapiEngine() {
    ++g_dll_ref_count;
}

NeuVoiceSapiEngine::~NeuVoiceSapiEngine() {
    if (token_) {
        token_->Release();
        token_ = nullptr;
    }
    --g_dll_ref_count;
}

STDMETHODIMP NeuVoiceSapiEngine::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, __uuidof(ISpTTSEngine))) {
        *ppv = static_cast<ISpTTSEngine*>(this);
        AddRef();
        return S_OK;
    }
    if (IsEqualIID(riid, __uuidof(ISpObjectWithToken))) {
        *ppv = static_cast<ISpObjectWithToken*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) NeuVoiceSapiEngine::AddRef() {
    return ++ref_count_;
}

STDMETHODIMP_(ULONG) NeuVoiceSapiEngine::Release() {
    ULONG c = --ref_count_;
    if (c == 0) delete this;
    return c;
}

STDMETHODIMP NeuVoiceSapiEngine::SetObjectToken(ISpObjectToken* pToken) {
    if (token_) {
        token_->Release();
        token_ = nullptr;
    }
    token_ = pToken;
    if (token_) token_->AddRef();
    return S_OK;
}

STDMETHODIMP NeuVoiceSapiEngine::GetObjectToken(ISpObjectToken** ppToken) {
    if (!ppToken) return E_POINTER;
    *ppToken = token_;
    if (token_) token_->AddRef();
    return token_ ? S_OK : S_FALSE;
}

STDMETHODIMP NeuVoiceSapiEngine::GetOutputFormat(const GUID* /*pTargetFmtId*/,
                                                 const WAVEFORMATEX* /*pTargetWaveFormatEx*/,
                                                 GUID* pOutputFormatId,
                                                 WAVEFORMATEX** ppCoMemOutputWaveFormatEx) {
    if (!pOutputFormatId || !ppCoMemOutputWaveFormatEx) return E_POINTER;

    auto* wfx = static_cast<WAVEFORMATEX*>(CoTaskMemAlloc(sizeof(WAVEFORMATEX)));
    if (!wfx) return E_OUTOFMEMORY;

    wfx->wFormatTag = WAVE_FORMAT_PCM;
    wfx->nChannels = 1;
    wfx->nSamplesPerSec = NEUTTS_SAMPLE_RATE;
    wfx->wBitsPerSample = 16;
    wfx->nBlockAlign = static_cast<WORD>((wfx->nChannels * wfx->wBitsPerSample) / 8);
    wfx->nAvgBytesPerSec = wfx->nSamplesPerSec * wfx->nBlockAlign;
    wfx->cbSize = 0;

    *pOutputFormatId = GUID_SPDFID_WaveFormatEx;
    *ppCoMemOutputWaveFormatEx = wfx;
    return S_OK;
}

STDMETHODIMP NeuVoiceSapiEngine::Speak(DWORD /*dwSpeakFlags*/,
                                       REFGUID /*rguidFormatId*/,
                                       const WAVEFORMATEX* /*pWaveFormatEx*/,
                                       const SPVTEXTFRAG* pTextFragList,
                                       ISpTTSEngineSite* pOutputSite) {
    if (!pOutputSite) return E_INVALIDARG;
    if (!pTextFragList) return S_OK;

    std::string full_text;
    for (const SPVTEXTFRAG* frag = pTextFragList; frag != nullptr; frag = frag->pNext) {
        if (pOutputSite->GetActions() & SPVES_ABORT) return S_OK;
        auto action = frag->State.eAction;
        if ((action == SPVA_Speak || action == SPVA_SpellOut) && frag->pTextStart && frag->ulTextLen > 0) {
            std::string part = utf16_to_utf8(frag->pTextStart, frag->ulTextLen);
            if (!part.empty()) {
                if (!full_text.empty() && full_text.back() != ' ' && part.front() != ' ') {
                    full_text.push_back(' ');
                }
                full_text += part;
            }
        }
    }

    auto chunks = chunk_text(full_text, 200);
    if (chunks.empty()) return S_OK;

    auto& rt = NeuTtsRuntime::instance();
    std::lock_guard<std::mutex> lock(rt.synth_mutex());

    std::string err;
    if (!rt.ensure_loaded(g_hmodule, err)) {
        return E_FAIL;
    }

    std::string lang;
    neutts_voice* voice = rt.ensure_active_voice(lang, err);
    if (!voice) {
        return E_FAIL;
    }

    long sapi_rate = 0;
    pOutputSite->GetRate(&sapi_rate);
    double speed = sapi_rate_to_speed(sapi_rate);
    bool use_time_scale = std::abs(speed - 1.0) >= 1e-3;

    USHORT sapi_vol = 100;
    pOutputSite->GetVolume(&sapi_vol);

    for (const auto& chunk : chunks) {
        if (pOutputSite->GetActions() & SPVES_ABORT) break;

        if (pOutputSite->GetActions() & SPVES_VOLUME) {
            pOutputSite->GetVolume(&sapi_vol);
        }
        if (pOutputSite->GetActions() & SPVES_RATE) {
            pOutputSite->GetRate(&sapi_rate);
            speed = sapi_rate_to_speed(sapi_rate);
            use_time_scale = std::abs(speed - 1.0) >= 1e-3;
        }

        StreamContext ctx;
        ctx.site = pOutputSite;
        ctx.volume = static_cast<int>(sapi_vol);
        ctx.buffer_for_rate = use_time_scale;

        rt.synthesize_stream(voice, chunk.c_str(), lang.c_str(), 0, &on_neutts_audio, &ctx);

        if (ctx.aborted || (pOutputSite->GetActions() & SPVES_ABORT)) {
            break;
        }

        if (use_time_scale && !ctx.buffered_floats.empty()) {
            auto scaled = time_scale_ola(ctx.buffered_floats, speed, NEUTTS_SAMPLE_RATE);
            std::vector<int16_t> pcm;
            float_to_pcm16(scaled.data(), scaled.size(), ctx.volume, pcm);
            ULONG bytes = static_cast<ULONG>(pcm.size() * sizeof(int16_t));
            ULONG written = 0;
            if (FAILED(pOutputSite->Write(pcm.data(), bytes, &written))) {
                break;
            }
        }
    }

    return S_OK;
}

NeuVoiceClassFactory::NeuVoiceClassFactory() {
    ++g_dll_ref_count;
}

NeuVoiceClassFactory::~NeuVoiceClassFactory() {
    --g_dll_ref_count;
}

STDMETHODIMP NeuVoiceClassFactory::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IClassFactory)) {
        *ppv = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) NeuVoiceClassFactory::AddRef() {
    return ++ref_count_;
}

STDMETHODIMP_(ULONG) NeuVoiceClassFactory::Release() {
    ULONG c = --ref_count_;
    if (c == 0) delete this;
    return c;
}

STDMETHODIMP NeuVoiceClassFactory::CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppvObject) {
    if (!ppvObject) return E_POINTER;
    *ppvObject = nullptr;
    if (pUnkOuter != nullptr) return CLASS_E_NOAGGREGATION;

    auto* engine = new (std::nothrow) NeuVoiceSapiEngine();
    if (!engine) return E_OUTOFMEMORY;

    HRESULT hr = engine->QueryInterface(riid, ppvObject);
    engine->Release();
    return hr;
}

STDMETHODIMP NeuVoiceClassFactory::LockServer(BOOL fLock) {
    if (fLock) ++g_dll_ref_count;
    else --g_dll_ref_count;
    return S_OK;
}

} // namespace neuvoice
#endif
