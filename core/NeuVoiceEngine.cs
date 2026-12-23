using System.Runtime.InteropServices;

namespace NeuVoice.Core;

public sealed class NeuVoiceEngine : IDisposable
{
    private readonly string _modelsDir;
    private readonly string _dataDir;
    private readonly object _sync = new();

    private IntPtr _model = IntPtr.Zero;
    private IntPtr _cachedVoice = IntPtr.Zero;
    private string? _cachedVoiceKey;
    private bool _disposed;

    public NeuVoiceEngine(string modelsDir, string dataDir)
    {
        _modelsDir = modelsDir;
        _dataDir = dataDir;
    }

    public void EnsureModelLoaded()
    {
        lock (_sync)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(NeuVoiceEngine));
            if (_model != IntPtr.Zero) return;

            var backbone = Path.Combine(_modelsDir, "neutts-backbone-q8_0.gguf");
            var decoder = Path.Combine(_modelsDir, "neutts-decoder-q8_0.gguf");
            if (!File.Exists(backbone)) throw new FileNotFoundException("Backbone model not found.", backbone);
            if (!File.Exists(decoder)) throw new FileNotFoundException("Decoder model not found.", decoder);

            var opts = NeuTtsNative.neutts_options_default();
            opts.Telemetry = 0;

            IntPtr dataDirPtr = Marshal.StringToCoTaskMemUTF8(_dataDir);
            try
            {
                opts.DataDir = dataDirPtr;
                var st = NeuTtsNative.neutts_model_open(backbone, decoder, ref opts, out _model);
                if (st != NeuttsStatus.Ok || _model == IntPtr.Zero)
                    throw new InvalidOperationException($"neutts_model_open failed ({st}): {NeuTtsNative.GetLastErrorString()}");
            }
            finally
            {
                Marshal.FreeCoTaskMem(dataDirPtr);
            }
        }
    }

    public void SynthesizeStreaming(VoiceInfo voice, string text, Action<float[]> onSamples, CancellationToken ct)
    {
        var chunks = TextChunker.Chunk(text, 200);
        if (chunks.Count == 0) return;

        EnsureModelLoaded();

        lock (_sync)
        {
            var voiceHandle = EnsureVoiceLoadedLocked(voice);

            foreach (var chunk in chunks)
            {
                if (ct.IsCancellationRequested) break;

                unsafe
                {
                    NeuttsAudioCallback cb = (float* samples, nuint nSamples, IntPtr _) =>
                    {
                        if (ct.IsCancellationRequested) return 0;
                        int count = checked((int)nSamples);
                        if (count > 0)
                        {
                            var buf = new float[count];
                            new ReadOnlySpan<float>(samples, count).CopyTo(buf);
                            onSamples(buf);
                        }
                        return 1;
                    };

                    var st = NeuTtsNative.neutts_synthesize_stream(
                        _model,
                        voiceHandle,
                        chunk,
                        voice.Language,
                        0,
                        cb,
                        IntPtr.Zero,
                        IntPtr.Zero);

                    GC.KeepAlive(cb);

                    if (st != NeuttsStatus.Ok && !ct.IsCancellationRequested)
                    {
                        throw new InvalidOperationException($"Synthesis failed ({st}): {NeuTtsNative.GetLastErrorString()}");
                    }
                }
            }
        }
    }

    public NeuttsVoiceWarnings CloneVoice(float[] monoSamples, int sampleRate, string transcript, string language, string outMtvPath)
    {
        EnsureModelLoaded();
        var encoder = Path.Combine(_modelsDir, "neutts-voice-encoder-q8_0.gguf");
        if (!File.Exists(encoder)) throw new FileNotFoundException("Voice encoder model not found.", encoder);

        Directory.CreateDirectory(Path.GetDirectoryName(outMtvPath)!);

        lock (_sync)
        {
            unsafe
            {
                fixed (float* ptr = monoSamples)
                {
                    var st = NeuTtsNative.neutts_voice_create_ex(
                        _model,
                        encoder,
                        ptr,
                        (nuint)monoSamples.Length,
                        sampleRate,
                        transcript,
                        language,
                        outMtvPath,
                        out uint warnings);

                    if (st != NeuttsStatus.Ok)
                    {
                        throw new InvalidOperationException($"Voice cloning failed ({st}): {NeuTtsNative.GetLastErrorString()}");
                    }

                    return (NeuttsVoiceWarnings)warnings;
                }
            }
        }
    }

    private IntPtr EnsureVoiceLoadedLocked(VoiceInfo voice)
    {
        var key = $"{voice.FilePath}|{voice.Transcript}|{voice.Language}";
        if (_cachedVoice != IntPtr.Zero && _cachedVoiceKey == key)
            return _cachedVoice;

        if (_cachedVoice != IntPtr.Zero)
        {
            NeuTtsNative.neutts_voice_close(_cachedVoice);
            _cachedVoice = IntPtr.Zero;
            _cachedVoiceKey = null;
        }

        var st = NeuTtsNative.neutts_voice_open(_model, voice.FilePath, voice.Transcript, voice.Language, out _cachedVoice);
        if (st != NeuttsStatus.Ok || _cachedVoice == IntPtr.Zero)
            throw new InvalidOperationException($"Failed to open voice '{voice.DisplayName}' ({st}): {NeuTtsNative.GetLastErrorString()}");

        _cachedVoiceKey = key;
        return _cachedVoice;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            if (_cachedVoice != IntPtr.Zero)
            {
                NeuTtsNative.neutts_voice_close(_cachedVoice);
                _cachedVoice = IntPtr.Zero;
            }
            if (_model != IntPtr.Zero)
            {
                NeuTtsNative.neutts_model_close(_model);
                _model = IntPtr.Zero;
            }
        }
    }
}
