#include "pcm_utils.h"

#include <algorithm>
#include <cmath>

namespace neuvoice {

void float_to_pcm16(const float* in, std::size_t count, int volume_0_to_100, std::vector<int16_t>& out) {
    out.resize(count);
    const float gain = static_cast<float>(std::clamp(volume_0_to_100, 0, 100)) / 100.0f;
    for (std::size_t i = 0; i < count; ++i) {
        float s = std::clamp(in[i], -1.0f, 1.0f) * gain;
        int v = static_cast<int>(std::lround(s * 32767.0f));
        out[i] = static_cast<int16_t>(std::clamp(v, -32768, 32767));
    }
}

double sapi_rate_to_speed(long sapi_rate) {
    long clamped = std::clamp(sapi_rate, -10L, 10L);
    if (clamped == 0) return 1.0;
    return std::clamp(std::pow(1.08, static_cast<double>(clamped)), 0.5, 2.0);
}

std::vector<float> time_scale_ola(const std::vector<float>& input, double speed, int sample_rate) {
    if (input.empty() || std::abs(speed - 1.0) < 1e-3) return input;
    speed = std::clamp(speed, 0.5, 2.0);

    const std::size_t win = static_cast<std::size_t>(sample_rate / 40);
    if (input.size() <= win * 2) return input;

    const std::size_t syn_hop = win / 2;
    const double ana_hop = static_cast<double>(syn_hop) * speed;

    std::vector<float> hann(win);
    for (std::size_t i = 0; i < win; ++i) {
        hann[i] = 0.5f * (1.0f - std::cos(2.0f * 3.14159265358979323846f * static_cast<float>(i) / static_cast<float>(win)));
    }

    const std::size_t est_out = static_cast<std::size_t>(static_cast<double>(input.size()) / speed) + win;
    std::vector<float> out(est_out, 0.0f);
    std::vector<float> norm(est_out, 0.0f);

    double in_pos = 0.0;
    std::size_t out_pos = 0;
    while (static_cast<std::size_t>(in_pos) + win <= input.size() && out_pos + win <= out.size()) {
        std::size_t idx = static_cast<std::size_t>(in_pos);
        for (std::size_t i = 0; i < win; ++i) {
            float w = hann[i];
            out[out_pos + i] += input[idx + i] * w;
            norm[out_pos + i] += w;
        }
        in_pos += ana_hop;
        out_pos += syn_hop;
    }

    const std::size_t final_len = std::min(out_pos + syn_hop, out.size());
    out.resize(final_len);
    for (std::size_t i = 0; i < final_len; ++i) {
        if (norm[i] > 1e-5f) out[i] /= norm[i];
    }
    return out;
}

} // namespace neuvoice
