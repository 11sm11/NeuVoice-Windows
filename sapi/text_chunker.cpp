#include "text_chunker.h"

#include <algorithm>
#include <cctype>
#include <cstdint>

namespace neuvoice {
namespace {

struct CodePoint {
    uint32_t cp;
    std::size_t byte_pos;
    std::size_t byte_len;
};

std::vector<CodePoint> decode_utf8(const std::string& s) {
    std::vector<CodePoint> out;
    std::size_t i = 0;
    while (i < s.size()) {
        unsigned char c = static_cast<unsigned char>(s[i]);
        uint32_t cp = 0;
        std::size_t len = 1;
        if ((c & 0x80) == 0) {
            cp = c;
            len = 1;
        } else if ((c & 0xE0) == 0xC0 && i + 1 < s.size()) {
            cp = ((c & 0x1F) << 6) | (static_cast<unsigned char>(s[i + 1]) & 0x3F);
            len = 2;
        } else if ((c & 0xF0) == 0xE0 && i + 2 < s.size()) {
            cp = ((c & 0x0F) << 12) |
                 ((static_cast<unsigned char>(s[i + 1]) & 0x3F) << 6) |
                 (static_cast<unsigned char>(s[i + 2]) & 0x3F);
            len = 3;
        } else if ((c & 0xF8) == 0xF0 && i + 3 < s.size()) {
            cp = ((c & 0x07) << 18) |
                 ((static_cast<unsigned char>(s[i + 1]) & 0x3F) << 12) |
                 ((static_cast<unsigned char>(s[i + 2]) & 0x3F) << 6) |
                 (static_cast<unsigned char>(s[i + 3]) & 0x3F);
            len = 4;
        } else {
            cp = c;
            len = 1;
        }
        out.push_back({cp, i, len});
        i += len;
    }
    return out;
}

bool is_space_cp(uint32_t cp) {
    return cp == ' ' || cp == '\t' || cp == '\r' || cp == '\n' || cp == 0x3000 || cp == 0x00A0;
}

bool is_digit_cp(uint32_t cp) {
    return cp >= '0' && cp <= '9';
}

bool is_cjk_cp(uint32_t cp) {
    return (cp >= 0x3040 && cp <= 0x30FF) ||
           (cp >= 0x3400 && cp <= 0x4DBF) ||
           (cp >= 0x4E00 && cp <= 0x9FFF) ||
           (cp >= 0xAC00 && cp <= 0xD7AF);
}

bool is_sentence_delim(uint32_t cp) {
    return cp == '.' || cp == '!' || cp == '?' || cp == 0x3002 || cp == 0xFF01 || cp == 0xFF1F || cp == 0x2026;
}

bool is_clause_delim(uint32_t cp) {
    return cp == ',' || cp == ';' || cp == ':' || cp == 0xFF0C || cp == 0xFF1B || cp == 0xFF1A || cp == 0x3001;
}

bool is_closing_punct(uint32_t cp) {
    return cp == '"' || cp == '\'' || cp == ')' || cp == ']' || cp == '}' ||
           cp == 0x201D || cp == 0x2019 || cp == 0x300D || cp == 0x300F || cp == 0xFF09;
}

std::string trim_utf8(const std::string& s) {
    std::size_t start = 0;
    while (start < s.size() && std::isspace(static_cast<unsigned char>(s[start]))) ++start;
    std::size_t end = s.size();
    while (end > start && std::isspace(static_cast<unsigned char>(s[end - 1]))) --end;
    return s.substr(start, end - start);
}

std::size_t utf8_cp_count(const std::string& s) {
    return decode_utf8(s).size();
}

std::vector<std::string> split_by_pred(const std::string& text, bool (*pred)(uint32_t)) {
    std::vector<std::string> out;
    auto cps = decode_utf8(text);
    std::size_t piece_start = 0;
    std::size_t i = 0;
    while (i < cps.size()) {
        uint32_t cp = cps[i].cp;
        if (pred(cp)) {
            std::size_t j = i + 1;
            while (j < cps.size() && (pred(cps[j].cp) || is_closing_punct(cps[j].cp))) {
                ++j;
            }
            bool inline_num = (cp == '.' || cp == ':' || cp == ',') &&
                              i > 0 && is_digit_cp(cps[i - 1].cp) &&
                              j < cps.size() && is_digit_cp(cps[j].cp);
            if (!inline_num) {
                std::size_t end_byte = (j < cps.size()) ? cps[j].byte_pos : text.size();
                std::string piece = trim_utf8(text.substr(piece_start, end_byte - piece_start));
                if (!piece.empty()) out.push_back(std::move(piece));
                piece_start = end_byte;
            }
            i = j;
        } else {
            ++i;
        }
    }
    if (piece_start < text.size()) {
        std::string tail = trim_utf8(text.substr(piece_start));
        if (!tail.empty()) out.push_back(std::move(tail));
    }
    return out;
}

std::vector<std::string> split_hard_or_words(const std::string& text, std::size_t max_chars) {
    std::vector<std::string> out;
    auto cps = decode_utf8(text);
    std::size_t i = 0;
    while (i < cps.size()) {
        while (i < cps.size() && is_space_cp(cps[i].cp)) ++i;
        if (i >= cps.size()) break;
        if (cps.size() - i <= max_chars) {
            std::string tail = trim_utf8(text.substr(cps[i].byte_pos));
            if (!tail.empty()) out.push_back(std::move(tail));
            break;
        }
        std::size_t limit = i + max_chars;
        std::size_t split_idx = limit;
        for (std::size_t k = limit; k > i + max_chars / 2; --k) {
            if (is_space_cp(cps[k - 1].cp)) {
                split_idx = k;
                break;
            }
        }
        std::size_t start_byte = cps[i].byte_pos;
        std::size_t end_byte = (split_idx < cps.size()) ? cps[split_idx].byte_pos : text.size();
        std::string piece = trim_utf8(text.substr(start_byte, end_byte - start_byte));
        if (!piece.empty()) out.push_back(std::move(piece));
        i = split_idx;
    }
    return out;
}

std::string join_pieces(const std::string& a, const std::string& b) {
    if (a.empty()) return b;
    if (b.empty()) return a;
    auto acps = decode_utf8(a);
    auto bcps = decode_utf8(b);
    if (!acps.empty() && !bcps.empty() && (is_cjk_cp(acps.back().cp) || is_cjk_cp(bcps.front().cp))) {
        return a + b;
    }
    return a + " " + b;
}

void pack_units(const std::vector<std::string>& units, std::size_t max_chars, std::vector<std::string>& out) {
    std::string cur;
    std::size_t cur_len = 0;
    for (const auto& u : units) {
        std::size_t u_len = utf8_cp_count(u);
        if (u_len == 0) continue;
        if (u_len > max_chars) {
            if (!cur.empty()) {
                out.push_back(std::move(cur));
                cur.clear();
                cur_len = 0;
            }
            auto clauses = split_by_pred(u, is_clause_delim);
            if (clauses.size() > 1) {
                for (const auto& c : clauses) {
                    if (utf8_cp_count(c) <= max_chars) {
                        if (cur.empty()) {
                            cur = c;
                            cur_len = utf8_cp_count(c);
                        } else if (cur_len + 1 + utf8_cp_count(c) <= max_chars) {
                            cur = join_pieces(cur, c);
                            cur_len = utf8_cp_count(cur);
                        } else {
                            out.push_back(std::move(cur));
                            cur = c;
                            cur_len = utf8_cp_count(c);
                        }
                    } else {
                        if (!cur.empty()) {
                            out.push_back(std::move(cur));
                            cur.clear();
                            cur_len = 0;
                        }
                        auto hard = split_hard_or_words(c, max_chars);
                        for (auto& h : hard) out.push_back(std::move(h));
                    }
                }
            } else {
                auto hard = split_hard_or_words(u, max_chars);
                for (auto& h : hard) out.push_back(std::move(h));
            }
            continue;
        }
        if (cur.empty()) {
            cur = u;
            cur_len = u_len;
        } else if (cur_len + 1 + u_len <= max_chars) {
            cur = join_pieces(cur, u);
            cur_len = utf8_cp_count(cur);
        } else {
            out.push_back(std::move(cur));
            cur = u;
            cur_len = u_len;
        }
    }
    if (!cur.empty()) out.push_back(std::move(cur));
}

} // namespace

std::vector<std::string> chunk_text(const std::string& input, std::size_t max_chars) {
    if (max_chars < 20) max_chars = 20;
    std::vector<std::string> result;
    std::size_t start = 0;
    while (start < input.size()) {
        std::size_t nl = input.find('\n', start);
        std::string para = trim_utf8(nl == std::string::npos ? input.substr(start) : input.substr(start, nl - start));
        if (!para.empty()) {
            auto sentences = split_by_pred(para, is_sentence_delim);
            pack_units(sentences, max_chars, result);
        }
        if (nl == std::string::npos) break;
        start = nl + 1;
    }
    return result;
}

} // namespace neuvoice
