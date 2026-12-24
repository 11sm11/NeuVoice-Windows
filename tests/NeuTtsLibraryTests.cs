using NeuVoice.Core;
using Xunit;

namespace NeuVoice.Tests;

public class NeuTtsLibraryTests
{
    [Theory]
    [InlineData(true, true, true, false, "neutts.dll")]            // avx2 + fma + f16c
    [InlineData(false, true, true, false, "neutts-compat.dll")]    // no avx2
    [InlineData(true, false, true, false, "neutts-compat.dll")]    // no fma
    [InlineData(true, true, false, false, "neutts-compat.dll")]    // no f16c
    [InlineData(false, false, false, false, "neutts-compat.dll")]  // none
    [InlineData(true, true, true, true, "neutts-compat.dll")]      // NEUVOICE_FORCE_COMPAT=1
    [InlineData(false, true, true, true, "neutts-compat.dll")]
    public void SelectDllName_FollowsCpuFeaturesAndForceFlag(bool avx2, bool fma, bool f16c, bool forceCompat, string expected)
    {
        Assert.Equal(expected, NeuTtsLibrary.SelectDllName(avx2 && fma && f16c, forceCompat));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("yes", true)]
    [InlineData(" on ", true)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsForceCompatValue_ParsesEnvironmentValue(string? value, bool expected)
    {
        Assert.Equal(expected, NeuTtsLibrary.IsForceCompatValue(value));
    }

    [Fact]
    public void ChooseDllName_HonorsForceCompatEnvironmentVariable()
    {
        var before = Environment.GetEnvironmentVariable(NeuTtsLibrary.ForceCompatVariable);
        try
        {
            Environment.SetEnvironmentVariable(NeuTtsLibrary.ForceCompatVariable, "1");
            Assert.Equal(NeuTtsLibrary.CompatDllName, NeuTtsLibrary.ChooseDllName());

            Environment.SetEnvironmentVariable(NeuTtsLibrary.ForceCompatVariable, null);
            var expected = NeuTtsLibrary.CpuSupportsAvx2Engine() ? NeuTtsLibrary.StandardDllName : NeuTtsLibrary.CompatDllName;
            Assert.Equal(expected, NeuTtsLibrary.ChooseDllName());
        }
        finally
        {
            Environment.SetEnvironmentVariable(NeuTtsLibrary.ForceCompatVariable, before);
        }
    }
}
