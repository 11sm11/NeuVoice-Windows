#pragma once
#include <optional>
#include <string>
#include <vector>

namespace neuvoice {

struct VoiceSelection {
    std::string id;
    std::string path;
    std::string transcript;
    std::string language;
};

struct StockVoiceEntry {
    std::string id;
    std::string language;
    std::string transcript;
};

// Parses %LOCALAPPDATA%\NeuVoice\config.json content.
std::optional<VoiceSelection> parse_config_json(const std::string& json);

// Parses voices/voices.json content into ordered list of stock voices.
std::vector<StockVoiceEntry> parse_voices_json(const std::string& json);

// Resolves active voice: checks config_path (if exists and valid and .mtv exists),
// otherwise falls back to voices_dir/voices.json ("amelia" or first entry).
std::optional<VoiceSelection> resolve_active_voice(const std::string& config_path,
                                                   const std::string& voices_dir);

} // namespace neuvoice
