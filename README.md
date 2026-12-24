# NeuVoice Windows

Offline Windows 64-bit text-to-speech desktop app and **Windows SAPI 5 system TTS voice** powered by [NeuTTS Mini 1](https://huggingface.co/neuphonic/neutts-mini-1) ([neuphonic/neutts](https://github.com/neuphonic/neutts) v2.0.0).

## Features

- **100% Offline & Private:** Bundled Q8_0 GGUF models, 22 stock voices, and on-device voice cloning with telemetry disabled at compile time and runtime.
- **Windows SAPI 5 System Voice (`NeuVoice`):** Registers a 64-bit SAPI 5 COM engine (`NeuVoiceSapi.dll`) so any Windows application using SAPI 5 or WebView2 Speech API (including Windows Speech settings, Edge/Chrome, and Vocal MOE Windows) can speak with NeuVoice automatically.
- **Live Streaming Synthesis:** Streams 24 kHz 16-bit mono PCM directly to SAPI 5 and the desktop app as audio is generated, with instant cancellation/abort support.
- **On-Device Voice Cloning:** Record from your microphone or import a `.wav` file, enter the reference transcript, and clone custom voices directly on your PC. Switching or cloning a voice in the desktop app updates SAPI 5 immediately on the next utterance.
- **Import `.mtv` Voices:** Import an existing `.mtv` voice file (for example, one shared from NeuVoice Android) by entering its voice name, language, and reference transcript. Imported voices appear in the Voices list and can be selected like any other voice.

## Installing

Run `NeuVoice-Windows-v1.1-setup.exe` (64-bit Windows 10/11). The installer bundles the desktop app, `neutts.dll`, `NeuVoiceSapi.dll`, the 22 stock voices, `neutts-data/`, and the Q8_0 models, and automatically registers `NeuVoice` as a Windows SAPI 5 voice.

## Building from Source

The GitHub Actions workflow (`.github/workflows/build.yml`) builds the entire stack on `windows-latest`:

1. Builds `neutts.dll` and `neutts-data/` from `neuphonic/neutts` (commit `4041ce5`) using CMake + Visual Studio `ClangCL` with telemetry disabled.
2. Builds `sapi/NeuVoiceSapi.dll` and runs `NeuVoiceSapiTests.exe`.
3. Runs .NET 8 unit tests (`tests/NeuVoice.Tests.csproj`) and publishes the self-contained WPF app (`app/NeuVoice.csproj`).
4. Runs a live Windows SAPI 5 end-to-end smoke test (registers `NeuVoiceSapi.dll`, enumerates `SAPI.SpVoice`, synthesizes speech to a 24 kHz WAV file, verifies header & audio payload, and unregisters cleanly).
5. Packages `NeuVoice-Windows-v1.1-setup.exe` with Inno Setup.

## Licenses & Attribution

NeuVoice bundles components from [NeuTTS](https://github.com/neuphonic/neutts) by Neuphonic Limited:

- **NeuTTS Mini 1 & NeuTTS runtime** (`neutts.dll`, `neutts-backbone-q8_0.gguf`, `neutts-decoder-q8_0.gguf`, stock `.mtv` voices, and `neutts-data/`) — Copyright Neuphonic Limited, licensed under the **NeuTTS Open License v1.1** ([`LICENSE_NEUTTS.txt`](LICENSE_NEUTTS.txt)). It allows free non-commercial and research use, and commercial use by entities under US$1M annual revenue; larger commercial deployments require a paid license from Neuphonic.
- **NeuTTS Voice Encoder** (`neutts-voice-encoder-q8_0.gguf`, derived from Qwen3-TTS by Alibaba Cloud) — Copyright Neuphonic Limited, licensed under the **Apache License 2.0** ([`LICENSE_APACHE_2.0.txt`](LICENSE_APACHE_2.0.txt)).
- **Stock voices** are made from recordings in Google FLEURS (CC BY 4.0) and Mozilla Common Voice (CC0 1.0).

All attributions and full license texts are also viewable inside the app via the **Licenses** button in the top bar.
