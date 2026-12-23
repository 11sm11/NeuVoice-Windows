#pragma once
#ifdef _WIN32

#include "config.h"
#include "../include/neutts.h"

#include <windows.h>
#include <filesystem>
#include <mutex>
#include <string>

namespace neuvoice {

class NeuTtsRuntime {
public:
    static NeuTtsRuntime& instance();

    bool ensure_loaded(HMODULE sapi_module, std::string& err_out);
    std::mutex& synth_mutex() { return synth_mutex_; }

    neutts_model* model() const { return model_; }
    neutts_voice* ensure_active_voice(std::string& out_lang, std::string& err_out);

    neutts_status synthesize_stream(const neutts_voice* voice,
                                    const char* text,
                                    const char* language,
                                    uint64_t seed,
                                    neutts_audio_callback cb,
                                    void* user);

    const char* last_error() const;

private:
    NeuTtsRuntime() = default;
    ~NeuTtsRuntime();

    using fn_options_default = neutts_options (*)(void);
    using fn_model_open = neutts_status (*)(const char*, const char*, const neutts_options*, neutts_model**);
    using fn_model_close = void (*)(neutts_model*);
    using fn_voice_open = neutts_status (*)(neutts_model*, const char*, const char*, const char*, neutts_voice**);
    using fn_voice_close = void (*)(neutts_voice*);
    using fn_synthesize_stream = neutts_status (*)(neutts_model*, const neutts_voice*, const char*, const char*,
                                                   uint64_t, neutts_audio_callback, void*, neutts_audio**);
    using fn_last_error = const char* (*)(void);

    std::mutex synth_mutex_;
    HMODULE dll_ = nullptr;
    neutts_model* model_ = nullptr;
    neutts_voice* cached_voice_ = nullptr;
    VoiceSelection cached_sel_;
    std::filesystem::file_time_type cached_config_mtime_{};
    bool has_cached_mtime_ = false;

    std::string dll_dir_utf8_;
    std::string config_path_utf8_;

    fn_options_default p_options_default_ = nullptr;
    fn_model_open p_model_open_ = nullptr;
    fn_model_close p_model_close_ = nullptr;
    fn_voice_open p_voice_open_ = nullptr;
    fn_voice_close p_voice_close_ = nullptr;
    fn_synthesize_stream p_synthesize_stream_ = nullptr;
    fn_last_error p_last_error_ = nullptr;
};

} // namespace neuvoice
#endif
