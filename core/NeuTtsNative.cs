using System.Runtime.InteropServices;

namespace NeuVoice.Core;

public enum NeuttsStatus
{
    Ok = 0,
    ErrInvalidArg = 1,
    ErrNotFound = 2,
    ErrInvalidModel = 3,
    ErrInvalidVoice = 4,
    ErrUnsupportedLanguage = 5,
    ErrOutOfMemory = 6,
    ErrInternal = 7
}

[Flags]
public enum NeuttsVoiceWarnings : uint
{
    None = 0,
    Short = 1u << 0,
    Long = 1u << 1,
    EdgeNoise = 1u << 2,
    Timing = 1u << 3
}

[StructLayout(LayoutKind.Sequential)]
public struct NeuttsOptions
{
    public int NThreads;
    public IntPtr DataDir;
    public int NeuralEngine;
    public int Telemetry;
    public int Reserved0;
    public int Reserved1;
    public int Reserved2;
    public int Reserved3;
}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
public unsafe delegate int NeuttsAudioCallback(float* samples, nuint nSamples, IntPtr user);

public static class NeuTtsNative
{
    static NeuTtsNative()
    {
        // Runs before the first P/Invoke below, so the resolver picks neutts.dll or neutts-compat.dll.
        NeuTtsNativeResolver.Register();
    }

    public const int SampleRate = 24000;
    private const string DllName = "neutts";

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr neutts_version();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr neutts_last_error();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern NeuttsOptions neutts_options_default();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern NeuttsStatus neutts_model_open(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string backbonePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string decoderPath,
        ref NeuttsOptions options,
        out IntPtr outModel);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void neutts_model_close(IntPtr model);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern NeuttsStatus neutts_voice_open(
        IntPtr model,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string voicePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string transcript,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string language,
        out IntPtr outVoice);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void neutts_voice_close(IntPtr voice);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern unsafe NeuttsStatus neutts_voice_create_ex(
        IntPtr model,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string encoderPath,
        float* samples,
        nuint nSamples,
        int sampleRate,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string transcript,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string language,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outPath,
        out uint outWarnings);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern NeuttsStatus neutts_synthesize_stream(
        IntPtr model,
        IntPtr voice,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string text,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string language,
        ulong seed,
        NeuttsAudioCallback onAudio,
        IntPtr user,
        IntPtr outAudio);

    public static string GetLastErrorString()
    {
        var ptr = neutts_last_error();
        return ptr == IntPtr.Zero ? "unknown error" : (Marshal.PtrToStringUTF8(ptr) ?? "unknown error");
    }

    public static string GetVersionString()
    {
        var ptr = neutts_version();
        return ptr == IntPtr.Zero ? "" : (Marshal.PtrToStringUTF8(ptr) ?? "");
    }
}
