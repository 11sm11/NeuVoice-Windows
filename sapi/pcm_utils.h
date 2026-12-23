#pragma once
#include <cstddef>
#include <cstdint>
#include <vector>

namespace neuvoice {

// Converts float32 [-1, 1] samples to 16-bit signed PCM with volume (0..100).
void float_to_pcm16(const float* in, std::size_t count, int volume_0_to_100, std::vector<int16_t>& out);

// Converts SAPI rate (-10..+10) to playback speed factor (1.0 at rate == 0).
double sapi_rate_to_speed(long sapi_rate);

// Simple overlap-add (WSOLA-lite) pitch-preserving time scaling for speed != 1.0.
// Used only when SAPI rate != 0; rate == 0 streams directly with zero buffering.
std::vector<float> time_scale_ola(const std::vector<float>& input, double speed, int sample_rate = 24000);

} // namespace neuvoice
