#pragma once
// Picks which NeuTTS engine library to load: neutts.dll (AVX2/FMA/F16C build, full speed) or
// neutts-compat.dll (baseline x86_64 build for CPUs without AVX2/FMA/F16C).
// NEUVOICE_FORCE_COMPAT=1 forces neutts-compat.dll (for testing).

#include <cstdint>
#include <string>

#if defined(_MSC_VER)
#include <intrin.h>
#elif defined(__i386__) || defined(__x86_64__)
#include <cpuid.h>
#endif

namespace neuvoice {

inline constexpr const char* kNeuttsDllName = "neutts.dll";
inline constexpr const char* kNeuttsCompatDllName = "neutts-compat.dll";

// Pure selection rule, shared by the runtime check and the unit tests.
inline bool use_compat_engine(bool avx2_fma_f16c, bool force_compat) {
    return force_compat || !avx2_fma_f16c;
}

inline const char* select_neutts_dll_name(bool avx2_fma_f16c, bool force_compat) {
    return use_compat_engine(avx2_fma_f16c, force_compat) ? kNeuttsCompatDllName : kNeuttsDllName;
}

inline bool force_compat_value(const char* value) {
    if (!value) return false;
    std::string v(value);
    const auto first = v.find_first_not_of(" \t\r\n");
    if (first == std::string::npos) return false;
    const auto last = v.find_last_not_of(" \t\r\n");
    v = v.substr(first, last - first + 1);
    for (auto& c : v) {
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
    }
    return v == "1" || v == "true" || v == "yes" || v == "on";
}

namespace detail {

inline void cpuid_count(std::uint32_t leaf, std::uint32_t sub, std::uint32_t out[4]) {
    out[0] = out[1] = out[2] = out[3] = 0;
#if defined(_MSC_VER) && (defined(_M_X64) || defined(_M_IX86))
    int regs[4]{};
    __cpuidex(regs, static_cast<int>(leaf), static_cast<int>(sub));
    for (int i = 0; i < 4; ++i) out[i] = static_cast<std::uint32_t>(regs[i]);
#elif defined(__i386__) || defined(__x86_64__)
    __get_cpuid_count(leaf, sub, &out[0], &out[1], &out[2], &out[3]);
#else
    (void)leaf;
    (void)sub;
#endif
}

inline std::uint64_t xgetbv0() {
#if defined(_MSC_VER) && (defined(_M_X64) || defined(_M_IX86))
    return _xgetbv(0);
#elif defined(__GNUC__) && (defined(__i386__) || defined(__x86_64__))
    std::uint32_t eax = 0, edx = 0;
    __asm__ volatile(".byte 0x0f, 0x01, 0xd0" : "=a"(eax), "=d"(edx) : "c"(0));
    return (static_cast<std::uint64_t>(edx) << 32) | eax;
#else
    return 0;
#endif
}

} // namespace detail

// True when the CPU has AVX2, FMA and F16C (plus AVX and OSXSAVE) AND the OS saves XMM and YMM state
// (XCR0 bits 1 and 2), so AVX2 code can run without an illegal-instruction fault.
inline bool cpu_supports_avx2_engine() {
    std::uint32_t r[4]{};
    detail::cpuid_count(0, 0, r);
    if (r[0] < 7) return false;

    detail::cpuid_count(1, 0, r);
    const std::uint32_t ecx1 = r[2];
    const bool fma = (ecx1 & (1u << 12)) != 0;
    const bool osxsave = (ecx1 & (1u << 27)) != 0;
    const bool avx = (ecx1 & (1u << 28)) != 0;
    const bool f16c = (ecx1 & (1u << 29)) != 0;
    if (!fma || !osxsave || !avx || !f16c) return false;

    // Only safe to read XCR0 once OSXSAVE is set.
    if ((detail::xgetbv0() & 0x6) != 0x6) return false;

    detail::cpuid_count(7, 0, r);
    const bool avx2 = (r[1] & (1u << 5)) != 0;
    return avx2;
}

} // namespace neuvoice
