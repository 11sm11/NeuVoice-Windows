#include "config.h"
#include "pcm_utils.h"
#include "text_chunker.h"
#include "cpu_select.h"

#include <cmath>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <vector>

namespace {

int g_failed = 0;

void check(bool cond, const char* msg) {
    if (!cond) {
        std::cerr << "FAIL: " << msg << "\n";
        ++g_failed;
    } else {
        std::cout << "PASS: " << msg << "\n";
    }
}

void test_text_chunker() {
    using neuvoice::chunk_text;

    check(chunk_text("").empty(), "chunk_text empty");
    check(chunk_text("   \n\t  ").empty(), "chunk_text whitespace");

    auto simple = chunk_text("Hello world. It costs 3.14 at 12:30!", 200);
    check(simple.size() == 1 && simple[0] == "Hello world. It costs 3.14 at 12:30!", "chunk_text keeps decimals/times together");

    std::string long_text =
        "Sentence one is quite clear and well formed. "
        "Sentence two adds more context about pi being 3.14159 and the meeting at 12:30. "
        "Sentence three continues so that we exceed the 200 character boundary cleanly. "
        "Sentence four wraps up the paragraph nicely.";
    auto chunks = chunk_text(long_text, 120);
    check(chunks.size() >= 3, "chunk_text splits long text into multiple chunks");
    bool all_within = true;
    for (const auto& c : chunks) {
        if (c.size() > 140) all_within = false;
    }
    check(all_within, "chunk_text respects chunk size bounds");

    std::string words;
    for (int i = 0; i < 60; ++i) words += "word ";
    auto hard = chunk_text(words, 80);
    check(hard.size() >= 4, "chunk_text splits long unpunctuated text on spaces");
}

void test_config_and_voices() {
    using neuvoice::parse_config_json;
    using neuvoice::parse_voices_json;
    using neuvoice::resolve_active_voice;

    std::string cfg = R"({
        "activeVoiceId": "custom1",
        "activeVoicePath": "C:\\Users\\Test\\custom1.mtv",
        "activeVoiceTranscript": "Hello \"world\"!",
        "activeVoiceLanguage": "en"
    })";
    auto parsed = parse_config_json(cfg);
    check(parsed.has_value(), "parse_config_json valid");
    if (parsed) {
        check(parsed->id == "custom1", "parse_config_json id");
        check(parsed->path == "C:\\Users\\Test\\custom1.mtv", "parse_config_json unescapes backslashes");
        check(parsed->transcript == "Hello \"world\"!", "parse_config_json unescapes quotes");
        check(parsed->language == "en", "parse_config_json language");
    }

    std::string vj = R"({
        "oscar": {"language": "en", "transcript": "Bitcoin mining"},
        "amelia": {"language": "en", "transcript": "National Underground Railroad"}
    })";
    auto voices = parse_voices_json(vj);
    check(voices.size() == 2, "parse_voices_json count");
    check(voices[1].id == "amelia" && voices[1].language == "en", "parse_voices_json fields");

    namespace fs = std::filesystem;
    fs::path tmp = fs::temp_directory_path() / "neuvoice_sapi_test_voices";
    fs::create_directories(tmp);
    {
        std::ofstream f(tmp / "voices.json");
        f << vj;
    }
    auto fb = resolve_active_voice((tmp / "missing_config.json").u8string(), tmp.u8string());
    check(fb.has_value() && fb->id == "amelia", "resolve_active_voice falls back to amelia");
    fs::remove_all(tmp);
}

void test_pcm_utils() {
    using neuvoice::float_to_pcm16;
    using neuvoice::sapi_rate_to_speed;
    using neuvoice::time_scale_ola;

    float in[5] = {-1.5f, -1.0f, 0.0f, 0.5f, 1.5f};
    std::vector<int16_t> out;
    float_to_pcm16(in, 5, 100, out);
    check(out.size() == 5, "float_to_pcm16 size");
    check(out[0] == -32767 && out[2] == 0 && out[4] == 32767, "float_to_pcm16 clamping");

    float_to_pcm16(in, 5, 50, out);
    check(std::abs(out[4] - 16384) <= 2, "float_to_pcm16 50% volume scaling");

    check(std::abs(sapi_rate_to_speed(0) - 1.0) < 1e-6, "sapi_rate_to_speed 0 -> 1.0");
    check(sapi_rate_to_speed(5) > 1.2 && sapi_rate_to_speed(-5) < 0.8, "sapi_rate_to_speed monotonic");

    std::vector<float> sine(24000);
    for (std::size_t i = 0; i < sine.size(); ++i) {
        sine[i] = std::sin(2.0f * 3.14159265f * 440.0f * static_cast<float>(i) / 24000.0f);
    }
    auto faster = time_scale_ola(sine, 1.5, 24000);
    check(faster.size() < sine.size() && faster.size() > sine.size() / 2, "time_scale_ola shortens at 1.5x");
}


void test_cpu_select() {
    using namespace neuvoice;
    check(std::string(select_neutts_dll_name(true, false)) == "neutts.dll",
          "avx2+fma+f16c selects neutts.dll");
    check(std::string(select_neutts_dll_name(false, false)) == "neutts-compat.dll",
          "missing avx2/fma/f16c selects neutts-compat.dll");
    check(std::string(select_neutts_dll_name(true, true)) == "neutts-compat.dll",
          "NEUVOICE_FORCE_COMPAT selects neutts-compat.dll");
    check(std::string(select_neutts_dll_name(false, true)) == "neutts-compat.dll",
          "force compat without avx2 selects neutts-compat.dll");

    check(force_compat_value("1") && force_compat_value("true") && force_compat_value("YES") &&
              force_compat_value(" on "),
          "force compat env values 1/true/yes/on");
    check(!force_compat_value(nullptr) && !force_compat_value("") && !force_compat_value("0") &&
              !force_compat_value("false"),
          "force compat env unset/0/false");

    const bool hw = cpu_supports_avx2_engine();
    std::cout << "cpu_supports_avx2_engine() = " << (hw ? "true" : "false") << "\n";
}

} // namespace

int main() {
    test_text_chunker();
    test_config_and_voices();
    test_pcm_utils();
    test_cpu_select();
    if (g_failed == 0) {
        std::cout << "ALL SAPI CORE TESTS PASSED!\n";
        return 0;
    }
    std::cerr << g_failed << " TEST(S) FAILED\n";
    return 1;
}
