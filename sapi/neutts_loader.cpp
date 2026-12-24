#ifdef _WIN32
#include "neutts_loader.h"
#include "cpu_select.h"

#include <shlobj.h>

#include <cstdlib>
#include <cstring>

namespace neuvoice {
namespace {

namespace fs = std::filesystem;

std::string wide_to_utf8(const std::wstring& w) {
    if (w.empty()) return {};
    int n = WideCharToMultiByte(CP_UTF8, 0, w.data(), static_cast<int>(w.size()), nullptr, 0, nullptr, nullptr);
    if (n <= 0) return {};
    std::string out(static_cast<std::size_t>(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.data(), static_cast<int>(w.size()), out.data(), n, nullptr, nullptr);
    return out;
}

std::wstring get_module_dir(HMODULE mod) {
    wchar_t buf[MAX_PATH * 4]{};
    DWORD n = GetModuleFileNameW(mod, buf, static_cast<DWORD>(std::size(buf)));
    if (n == 0) return L".";
    fs::path p(std::wstring(buf, n));
    return p.parent_path().wstring();
}

std::string get_config_path_utf8() {
    PWSTR appdata = nullptr;
    if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &appdata)) && appdata) {
        fs::path p = fs::path(appdata) / L"NeuVoice" / L"config.json";
        CoTaskMemFree(appdata);
        return wide_to_utf8(p.wstring());
    }
    return {};
}

} // namespace

NeuTtsRuntime& NeuTtsRuntime::instance() {
    static NeuTtsRuntime inst;
    return inst;
}

NeuTtsRuntime::~NeuTtsRuntime() {
    if (cached_voice_ && p_voice_close_) {
        p_voice_close_(cached_voice_);
        cached_voice_ = nullptr;
    }
    if (model_ && p_model_close_) {
        p_model_close_(model_);
        model_ = nullptr;
    }
}

bool NeuTtsRuntime::ensure_loaded(HMODULE sapi_module, std::string& err_out) {
    if (model_) return true;

    std::wstring dll_dir = get_module_dir(sapi_module);
    dll_dir_utf8_ = wide_to_utf8(dll_dir);
    config_path_utf8_ = get_config_path_utf8();

    const char* chosen = kNeuttsDllName;
    if (!dll_) {
        char force_buf[32]{};
        DWORD force_n = GetEnvironmentVariableA("NEUVOICE_FORCE_COMPAT", force_buf, static_cast<DWORD>(sizeof(force_buf)));
        const bool force_compat = force_n > 0 && force_n < sizeof(force_buf) && force_compat_value(force_buf);
        const bool compat = use_compat_engine(cpu_supports_avx2_engine(), force_compat);

        auto load_from_dir = [&](const char* name) -> HMODULE {
            std::wstring wname(name, name + std::strlen(name));
            std::wstring path = (fs::path(dll_dir) / wname).wstring();
            HMODULE h = LoadLibraryExW(path.c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
            if (!h) h = LoadLibraryW(path.c_str());
            return h;
        };

        chosen = compat ? kNeuttsCompatDllName : kNeuttsDllName;
        dll_ = load_from_dir(chosen);
        if (!dll_ && !compat) {
            // The AVX2 build is missing or won't load: fall back to the compatible build.
            chosen = kNeuttsCompatDllName;
            dll_ = load_from_dir(chosen);
        }
        if (!dll_) {
            err_out = std::string("Failed to load ") + chosen + " from " + dll_dir_utf8_;
            return false;
        }
        p_options_default_ = reinterpret_cast<fn_options_default>(GetProcAddress(dll_, "neutts_options_default"));
        p_model_open_ = reinterpret_cast<fn_model_open>(GetProcAddress(dll_, "neutts_model_open"));
        p_model_close_ = reinterpret_cast<fn_model_close>(GetProcAddress(dll_, "neutts_model_close"));
        p_voice_open_ = reinterpret_cast<fn_voice_open>(GetProcAddress(dll_, "neutts_voice_open"));
        p_voice_close_ = reinterpret_cast<fn_voice_close>(GetProcAddress(dll_, "neutts_voice_close"));
        p_synthesize_stream_ = reinterpret_cast<fn_synthesize_stream>(GetProcAddress(dll_, "neutts_synthesize_stream"));
        p_last_error_ = reinterpret_cast<fn_last_error>(GetProcAddress(dll_, "neutts_last_error"));

        if (!p_options_default_ || !p_model_open_ || !p_model_close_ || !p_voice_open_ ||
            !p_voice_close_ || !p_synthesize_stream_) {
            err_out = std::string(chosen) + " is missing required exported symbols";
            return false;
        }
    }

    std::string backbone = wide_to_utf8((fs::path(dll_dir) / L"models" / L"neutts-backbone-q8_0.gguf").wstring());
    std::string decoder = wide_to_utf8((fs::path(dll_dir) / L"models" / L"neutts-decoder-q8_0.gguf").wstring());
    std::string data_dir = wide_to_utf8((fs::path(dll_dir) / L"neutts-data").wstring());

    neutts_options opts = p_options_default_();
    opts.data_dir = data_dir.c_str();
    opts.telemetry = 0;

    neutts_status st = p_model_open_(backbone.c_str(), decoder.c_str(), &opts, &model_);
    if (st != NEUTTS_OK || !model_) {
        err_out = std::string("neutts_model_open failed: ") + last_error();
        return false;
    }
    return true;
}

neutts_voice* NeuTtsRuntime::ensure_active_voice(std::string& out_lang, std::string& err_out) {
    if (!model_) {
        err_out = "Model not loaded";
        return nullptr;
    }

    bool config_changed = false;
    std::error_code ec;
    fs::path cfg_p = fs::u8path(config_path_utf8_);
    if (!config_path_utf8_.empty() && fs::exists(cfg_p, ec)) {
        auto mt = fs::last_write_time(cfg_p, ec);
        if (!ec && (!has_cached_mtime_ || mt != cached_config_mtime_)) {
            cached_config_mtime_ = mt;
            has_cached_mtime_ = true;
            config_changed = true;
        }
    } else if (has_cached_mtime_) {
        has_cached_mtime_ = false;
        config_changed = true;
    }

    if (cached_voice_ && !config_changed) {
        out_lang = cached_sel_.language;
        return cached_voice_;
    }

    std::string voices_dir = (fs::u8path(dll_dir_utf8_) / "voices").u8string();
    auto sel = resolve_active_voice(config_path_utf8_, voices_dir);
    if (!sel) {
        err_out = "No active or stock voice found";
        return nullptr;
    }

    if (cached_voice_ &&
        cached_sel_.path == sel->path &&
        cached_sel_.transcript == sel->transcript &&
        cached_sel_.language == sel->language) {
        out_lang = cached_sel_.language;
        return cached_voice_;
    }

    if (cached_voice_) {
        p_voice_close_(cached_voice_);
        cached_voice_ = nullptr;
    }

    neutts_status st = p_voice_open_(model_, sel->path.c_str(), sel->transcript.c_str(),
                                     sel->language.c_str(), &cached_voice_);
    if (st != NEUTTS_OK || !cached_voice_) {
        err_out = std::string("neutts_voice_open failed: ") + last_error();
        return nullptr;
    }
    cached_sel_ = *sel;
    out_lang = cached_sel_.language;
    return cached_voice_;
}

neutts_status NeuTtsRuntime::synthesize_stream(const neutts_voice* voice,
                                               const char* text,
                                               const char* language,
                                               uint64_t seed,
                                               neutts_audio_callback cb,
                                               void* user) {
    if (!model_ || !p_synthesize_stream_) return NEUTTS_ERR_INTERNAL;
    return p_synthesize_stream_(model_, voice, text, language, seed, cb, user, nullptr);
}

const char* NeuTtsRuntime::last_error() const {
    if (p_last_error_) {
        const char* s = p_last_error_();
        if (s) return s;
    }
    return "unknown error";
}

} // namespace neuvoice
#endif
