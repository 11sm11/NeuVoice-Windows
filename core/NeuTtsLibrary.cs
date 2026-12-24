using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace NeuVoice.Core;

/// <summary>
/// Picks which NeuTTS engine library to load: neutts.dll (AVX2/FMA/F16C build, full speed) or
/// neutts-compat.dll (baseline x86_64 build for CPUs without AVX2/FMA/F16C).
/// NEUVOICE_FORCE_COMPAT=1 forces neutts-compat.dll (for testing).
/// </summary>
public static class NeuTtsLibrary
{
    public const string StandardDllName = "neutts.dll";
    public const string CompatDllName = "neutts-compat.dll";
    public const string ForceCompatVariable = "NEUVOICE_FORCE_COMPAT";

    /// <summary>Pure selection rule, shared by the runtime check and the unit tests.</summary>
    public static string SelectDllName(bool avx2FmaF16c, bool forceCompat) =>
        forceCompat || !avx2FmaF16c ? CompatDllName : StandardDllName;

    public static bool IsForceCompatValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = value.Trim();
        return v == "1"
            || v.Equals("true", StringComparison.OrdinalIgnoreCase)
            || v.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || v.Equals("on", StringComparison.OrdinalIgnoreCase);
    }

    public static bool ForceCompatRequested() =>
        IsForceCompatValue(Environment.GetEnvironmentVariable(ForceCompatVariable));

    /// <summary>
    /// True when the CPU has AVX2, FMA and F16C (plus AVX and OSXSAVE) and the OS saves XMM and YMM
    /// state (XCR0 bits 1 and 2), so AVX2 code can run without an illegal-instruction fault.
    /// </summary>
    public static bool CpuSupportsAvx2Engine()
    {
        try
        {
            if (!X86Base.IsSupported) return false;
            int maxLeaf = X86Base.CpuId(0, 0).Eax;
            if (maxLeaf < 7) return false;

            int ecx1 = X86Base.CpuId(1, 0).Ecx;
            bool fma = (ecx1 & (1 << 12)) != 0;
            bool osxsave = (ecx1 & (1 << 27)) != 0;
            bool avx = (ecx1 & (1 << 28)) != 0;
            bool f16c = (ecx1 & (1 << 29)) != 0;
            if (!fma || !osxsave || !avx || !f16c) return false;

            // The OS must save XMM and YMM state (XCR0 bits 1 and 2). Avx.IsSupported checks exactly
            // that (OSXSAVE + XGETBV), and it is only called once OSXSAVE is known to be set.
            if (!Avx.IsSupported) return false;

            bool avx2 = (X86Base.CpuId(7, 0).Ebx & (1 << 5)) != 0;
            return avx2;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string ChooseDllName() => SelectDllName(CpuSupportsAvx2Engine(), ForceCompatRequested());
}

internal static class NeuTtsNativeResolver
{
    private static readonly object Sync = new();
    private static bool _registered;

    internal static void Register()
    {
        lock (Sync)
        {
            if (_registered) return;
            NativeLibrary.SetDllImportResolver(typeof(NeuTtsNative).Assembly, Resolve);
            _registered = true;
        }
    }

    private static IntPtr Resolve(string libraryName, System.Reflection.Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != "neutts") return IntPtr.Zero;

        string dir = AppContext.BaseDirectory;
        string chosen = NeuTtsLibrary.ChooseDllName();
        if (TryLoad(Path.Combine(dir, chosen), out var handle)) return handle;
        if (NativeLibrary.TryLoad(chosen, assembly, searchPath, out handle)) return handle;

        if (chosen != NeuTtsLibrary.CompatDllName)
        {
            // The AVX2 build is missing or won't load: fall back to the compatible build.
            if (TryLoad(Path.Combine(dir, NeuTtsLibrary.CompatDllName), out handle)) return handle;
            if (NativeLibrary.TryLoad(NeuTtsLibrary.CompatDllName, assembly, searchPath, out handle)) return handle;
        }
        return IntPtr.Zero;
    }

    private static bool TryLoad(string path, out IntPtr handle)
    {
        handle = IntPtr.Zero;
        return File.Exists(path) && NativeLibrary.TryLoad(path, out handle);
    }
}
