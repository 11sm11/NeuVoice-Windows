#pragma once
#include <cstddef>
#include <string>
#include <vector>

namespace neuvoice {

// Splits UTF-8 text into synthesis-friendly chunks (default target 200 bytes/chars)
// on paragraph, sentence, clause, or word boundaries without splitting decimals/times.
std::vector<std::string> chunk_text(const std::string& input, std::size_t max_chars = 200);

} // namespace neuvoice
