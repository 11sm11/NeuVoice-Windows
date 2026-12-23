#include "config.h"

#include <cctype>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <sstream>

namespace neuvoice {
namespace {

namespace fs = std::filesystem;

void append_utf8(std::string& out, uint32_t cp) {
    if (cp <= 0x7F) {
        out.push_back(static_cast<char>(cp));
    } else if (cp <= 0x7FF) {
        out.push_back(static_cast<char>(0xC0 | ((cp >> 6) & 0x1F)));
        out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
    } else if (cp <= 0xFFFF) {
        out.push_back(static_cast<char>(0xE0 | ((cp >> 12) & 0x0F)));
        out.push_back(static_cast<char>(0x80 | ((cp >> 6) & 0x3F)));
        out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
    } else {
        out.push_back(static_cast<char>(0xF0 | ((cp >> 18) & 0x07)));
        out.push_back(static_cast<char>(0x80 | ((cp >> 12) & 0x3F)));
        out.push_back(static_cast<char>(0x80 | ((cp >> 6) & 0x3F)));
        out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
    }
}

class JsonReader {
public:
    explicit JsonReader(const std::string& s) : s_(s) {}

    void skip_ws() {
        while (pos_ < s_.size() && std::isspace(static_cast<unsigned char>(s_[pos_]))) ++pos_;
    }

    bool consume(char ch) {
        skip_ws();
        if (pos_ < s_.size() && s_[pos_] == ch) {
            ++pos_;
            return true;
        }
        return false;
    }

    bool peek(char ch) {
        skip_ws();
        return pos_ < s_.size() && s_[pos_] == ch;
    }

    bool read_string(std::string& out) {
        skip_ws();
        if (pos_ >= s_.size() || s_[pos_] != '"') return false;
        ++pos_;
        out.clear();
        while (pos_ < s_.size()) {
            char c = s_[pos_++];
            if (c == '"') return true;
            if (c == '\\' && pos_ < s_.size()) {
                char e = s_[pos_++];
                switch (e) {
                    case '"': out.push_back('"'); break;
                    case '\\': out.push_back('\\'); break;
                    case '/': out.push_back('/'); break;
                    case 'b': out.push_back('\b'); break;
                    case 'f': out.push_back('\f'); break;
                    case 'n': out.push_back('\n'); break;
                    case 'r': out.push_back('\r'); break;
                    case 't': out.push_back('\t'); break;
                    case 'u': {
                        if (pos_ + 4 <= s_.size()) {
                            uint32_t cp = 0;
                            for (int k = 0; k < 4; ++k) {
                                char h = s_[pos_++];
                                cp <<= 4;
                                if (h >= '0' && h <= '9') cp |= (h - '0');
                                else if (h >= 'a' && h <= 'f') cp |= (h - 'a' + 10);
                                else if (h >= 'A' && h <= 'F') cp |= (h - 'A' + 10);
                            }
                            append_utf8(out, cp);
                        }
                        break;
                    }
                    default: out.push_back(e); break;
                }
            } else {
                out.push_back(c);
            }
        }
        return false;
    }

    void skip_value() {
        skip_ws();
        if (pos_ >= s_.size()) return;
        char c = s_[pos_];
        if (c == '"') {
            std::string dummy;
            read_string(dummy);
        } else if (c == '{') {
            ++pos_;
            while (pos_ < s_.size()) {
                if (consume('}')) break;
                std::string k;
                if (!read_string(k)) break;
                consume(':');
                skip_value();
                consume(',');
            }
        } else if (c == '[') {
            ++pos_;
            while (pos_ < s_.size()) {
                if (consume(']')) break;
                skip_value();
                consume(',');
            }
        } else {
            while (pos_ < s_.size() && s_[pos_] != ',' && s_[pos_] != '}' && s_[pos_] != ']' &&
                   !std::isspace(static_cast<unsigned char>(s_[pos_]))) {
                ++pos_;
            }
        }
    }

private:
    const std::string& s_;
    std::size_t pos_ = 0;
};

std::optional<std::string> read_file_utf8(const std::string& path) {
    std::ifstream f(fs::u8path(path), std::ios::binary);
    if (!f) return std::nullopt;
    std::ostringstream ss;
    ss << f.rdbuf();
    return ss.str();
}

} // namespace

std::optional<VoiceSelection> parse_config_json(const std::string& json) {
    JsonReader r(json);
    if (!r.consume('{')) return std::nullopt;
    VoiceSelection sel;
    while (!r.peek('}')) {
        std::string key;
        if (!r.read_string(key)) break;
        if (!r.consume(':')) break;
        if (key == "activeVoiceId" || key == "ActiveVoiceId") {
            r.read_string(sel.id);
        } else if (key == "activeVoicePath" || key == "ActiveVoicePath") {
            r.read_string(sel.path);
        } else if (key == "activeVoiceTranscript" || key == "ActiveVoiceTranscript") {
            r.read_string(sel.transcript);
        } else if (key == "activeVoiceLanguage" || key == "ActiveVoiceLanguage") {
            r.read_string(sel.language);
        } else {
            r.skip_value();
        }
        r.consume(',');
    }
    if (sel.path.empty() || sel.language.empty()) return std::nullopt;
    return sel;
}

std::vector<StockVoiceEntry> parse_voices_json(const std::string& json) {
    std::vector<StockVoiceEntry> out;
    JsonReader r(json);
    if (!r.consume('{')) return out;
    while (!r.peek('}')) {
        std::string id;
        if (!r.read_string(id)) break;
        if (!r.consume(':')) break;
        if (r.consume('{')) {
            StockVoiceEntry e;
            e.id = id;
            while (!r.peek('}')) {
                std::string k;
                if (!r.read_string(k)) break;
                if (!r.consume(':')) break;
                if (k == "language") r.read_string(e.language);
                else if (k == "transcript") r.read_string(e.transcript);
                else r.skip_value();
                r.consume(',');
            }
            r.consume('}');
            if (!e.id.empty() && !e.language.empty()) {
                out.push_back(std::move(e));
            }
        } else {
            r.skip_value();
        }
        r.consume(',');
    }
    return out;
}

std::optional<VoiceSelection> resolve_active_voice(const std::string& config_path,
                                                   const std::string& voices_dir) {
    if (!config_path.empty()) {
        if (auto content = read_file_utf8(config_path)) {
            if (auto sel = parse_config_json(*content)) {
                std::error_code ec;
                if (fs::exists(fs::u8path(sel->path), ec)) {
                    return sel;
                }
            }
        }
    }

    fs::path vj = fs::u8path(voices_dir) / "voices.json";
    auto content = read_file_utf8(vj.u8string());
    if (!content) return std::nullopt;
    auto list = parse_voices_json(*content);
    if (list.empty()) return std::nullopt;

    const StockVoiceEntry* pick = &list.front();
    for (const auto& v : list) {
        if (v.id == "amelia") {
            pick = &v;
            break;
        }
    }
    VoiceSelection sel;
    sel.id = pick->id;
    sel.path = (fs::u8path(voices_dir) / (pick->id + ".mtv")).u8string();
    sel.transcript = pick->transcript;
    sel.language = pick->language;
    return sel;
}

} // namespace neuvoice
