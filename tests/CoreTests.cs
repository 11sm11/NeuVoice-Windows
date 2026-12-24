using NeuVoice.Core;
using Xunit;

namespace NeuVoice.Tests;

public class CoreTests
{
    [Fact]
    public void TextChunker_PreservesDecimalsAndTimes()
    {
        var chunks = TextChunker.Chunk("Pi is 3.14 and the train leaves at 12:30. Ready?", 200);
        Assert.Single(chunks);
        Assert.Equal("Pi is 3.14 and the train leaves at 12:30. Ready?", chunks[0]);
    }

    [Fact]
    public void TextChunker_SplitsLongParagraphs()
    {
        var text = string.Join(" ", Enumerable.Repeat("This is a well-formed test sentence for NeuVoice.", 8));
        var chunks = TextChunker.Chunk(text, 120);
        Assert.True(chunks.Count >= 3);
        Assert.All(chunks, c => Assert.True(c.Length <= 130));
    }

    [Fact]
    public void VoiceStore_LoadsStockAndPersistsCustomAndActiveConfig()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "neuvoice_tests_" + Guid.NewGuid().ToString("N"));
        var stockDir = Path.Combine(tmp, "voices");
        var userDir = Path.Combine(tmp, "user");
        Directory.CreateDirectory(stockDir);
        File.WriteAllText(Path.Combine(stockDir, "voices.json"), """
        {
          "amelia": { "language": "en", "transcript": "Hello world" },
          "oscar":  { "language": "en", "transcript": "Bitcoin mining" }
        }
        """);

        try
        {
            var store = new VoiceStore(stockDir, userDir);
            var stock = store.LoadStockVoices();
            Assert.Equal(2, stock.Count);

            var initial = store.ResolveSelectedVoice(stock);
            Assert.NotNull(initial);
            Assert.Equal("amelia", initial!.Id);

            var custom = new VoiceInfo
            {
                Id = "my_voice_1",
                DisplayName = "My Voice",
                Language = "en",
                Transcript = "Sample transcript",
                FilePath = Path.Combine(store.CustomVoicesDir, "my_voice_1.mtv"),
                IsCustom = true
            };
            store.AddCustomVoice(custom);
            store.SaveActiveVoice(custom);

            var all = store.LoadAllVoices();
            Assert.Equal(3, all.Count);
            var active = store.ResolveSelectedVoice(all);
            Assert.NotNull(active);
            Assert.Equal("my_voice_1", active!.Id);

            store.DeleteCustomVoice("my_voice_1");
            Assert.Equal(2, store.LoadAllVoices().Count);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void WavUtils_RoundTripsPcm16Mono()
    {
        var samples = new float[2400];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = MathF.Sin(2f * MathF.PI * 440f * i / 24000f) * 0.5f;

        using var ms = new MemoryStream();
        WavUtils.WritePcm16Mono(ms, samples, 24000);
        ms.Position = 0;

        var read = WavUtils.ReadMonoFloat(ms);
        Assert.Equal(24000, read.SampleRate);
        Assert.Equal(samples.Length, read.Samples.Length);
        for (int i = 0; i < samples.Length; i++)
        {
            Assert.InRange(MathF.Abs(samples[i] - read.Samples[i]), 0f, 0.001f);
        }
    }

    private static string NewTempDir()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "neuvoice_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        return tmp;
    }

    [Fact]
    public void ImportMtvVoice_CopiesFileAndRegistersCustomVoice()
    {
        var tmp = NewTempDir();
        try
        {
            var stockDir = Path.Combine(tmp, "voices");
            Directory.CreateDirectory(stockDir);
            var source = Path.Combine(tmp, "My Android Voice.mtv");
            var payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            File.WriteAllBytes(source, payload);

            var store = new VoiceStore(stockDir, Path.Combine(tmp, "user"));
            var imported = store.ImportMtvVoice(source, "  My Android Voice  ", "de", "  Guten Tag.  ");

            Assert.True(imported.IsCustom);
            Assert.Equal("My Android Voice", imported.DisplayName);
            Assert.Equal("de", imported.Language);
            Assert.Equal("Guten Tag.", imported.Transcript);
            Assert.StartsWith("my_android_voice_", imported.Id);
            Assert.Equal(Path.Combine(store.CustomVoicesDir, imported.Id + ".mtv"), imported.FilePath);
            Assert.True(File.Exists(imported.FilePath));
            Assert.Equal(payload, File.ReadAllBytes(imported.FilePath));
            Assert.True(File.Exists(source)); // source file is copied, not moved
            Assert.Empty(Directory.GetFiles(store.CustomVoicesDir, "*.tmp"));

            var custom = store.LoadCustomVoices();
            Assert.Single(custom);
            Assert.Equal(imported.Id, custom[0].Id);
            Assert.Equal("My Android Voice", custom[0].DisplayName);
            Assert.Equal("de", custom[0].Language);
            Assert.Equal("Guten Tag.", custom[0].Transcript);
            Assert.Equal(imported.FilePath, custom[0].FilePath);

            // Imported voice is immediately selectable and persisted as the active voice (config.json for SAPI 5).
            Assert.Contains(store.LoadAllVoices(), v => v.Id == imported.Id);
            store.SaveActiveVoice(imported);
            var active = store.ResolveSelectedVoice(store.LoadAllVoices());
            Assert.NotNull(active);
            Assert.Equal(imported.Id, active!.Id);
            Assert.Equal(imported.FilePath, store.LoadActiveConfig()!.ActiveVoicePath);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void ImportMtvVoice_SameNameTwiceKeepsBothVoices()
    {
        var tmp = NewTempDir();
        try
        {
            var source = Path.Combine(tmp, "voice.mtv");
            File.WriteAllBytes(source, new byte[] { 9, 9, 9 });
            var store = new VoiceStore(Path.Combine(tmp, "voices"), Path.Combine(tmp, "user"));

            var a = store.ImportMtvVoice(source, "Twin", "en", "Hello");
            var b = store.ImportMtvVoice(source, "Twin", "", "Hello again");

            Assert.NotEqual(a.Id, b.Id);
            Assert.True(File.Exists(a.FilePath));
            Assert.True(File.Exists(b.FilePath));
            Assert.Equal("en", b.Language); // blank language falls back to "en"
            Assert.Equal(2, store.LoadCustomVoices().Count);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Theory]
    [InlineData("", "Hello")]
    [InlineData("   ", "Hello")]
    [InlineData("Name", "")]
    [InlineData("Name", "   ")]
    public void ImportMtvVoice_RequiresNameAndTranscript(string name, string transcript)
    {
        var tmp = NewTempDir();
        try
        {
            var source = Path.Combine(tmp, "voice.mtv");
            File.WriteAllBytes(source, new byte[] { 1 });
            var store = new VoiceStore(Path.Combine(tmp, "voices"), Path.Combine(tmp, "user"));

            Assert.Throws<ArgumentException>(() => store.ImportMtvVoice(source, name, "en", transcript));
            Assert.Empty(store.LoadCustomVoices());
            if (Directory.Exists(store.CustomVoicesDir))
                Assert.Empty(Directory.GetFiles(store.CustomVoicesDir));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void ImportMtvVoice_MissingSourceThrowsAndRegistersNothing()
    {
        var tmp = NewTempDir();
        try
        {
            var store = new VoiceStore(Path.Combine(tmp, "voices"), Path.Combine(tmp, "user"));
            Assert.Throws<FileNotFoundException>(() =>
                store.ImportMtvVoice(Path.Combine(tmp, "missing.mtv"), "Ghost", "en", "Hello"));
            Assert.Empty(store.LoadCustomVoices());
            if (Directory.Exists(store.CustomVoicesDir))
                Assert.Empty(Directory.GetFiles(store.CustomVoicesDir));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void ImportMtvVoice_CleansUpCopiedFileWhenRegistrationFails()
    {
        var tmp = NewTempDir();
        try
        {
            var source = Path.Combine(tmp, "voice.mtv");
            File.WriteAllBytes(source, new byte[] { 1, 2, 3 });
            var store = new VoiceStore(Path.Combine(tmp, "voices"), Path.Combine(tmp, "user"));
            Directory.CreateDirectory(store.CustomVoicesDir);
            // Make custom_voices.json impossible to write by occupying its path with a directory.
            Directory.CreateDirectory(store.CustomVoicesJsonPath);

            Assert.ThrowsAny<Exception>(() => store.ImportMtvVoice(source, "Doomed", "en", "Hello"));

            Assert.Empty(Directory.GetFiles(store.CustomVoicesDir));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

}
