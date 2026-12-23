#pragma once

#ifdef _WIN32
#include <guiddef.h>

// {8E3F6B41-9A2C-4D58-B7E1-3C4A5F6D7E89}
static const GUID CLSID_NeuVoiceSapiEngine =
    { 0x8e3f6b41, 0x9a2c, 0x4d58, { 0xb7, 0xe1, 0x3c, 0x4a, 0x5f, 0x6d, 0x7e, 0x89 } };

// SPDFID_WaveFormatEx = {C31ADBAE-527F-4ff5-A230-F62BB61FF70C}
static const GUID GUID_SPDFID_WaveFormatEx =
    { 0xc31adbae, 0x527f, 0x4ff5, { 0xa2, 0x30, 0xf6, 0x2b, 0xb6, 0x1f, 0xf7, 0x0c } };

static constexpr wchar_t kClsidString[] = L"{8E3F6B41-9A2C-4D58-B7E1-3C4A5F6D7E89}";
static constexpr wchar_t kVoiceTokenName[] = L"NeuVoice";
#endif
