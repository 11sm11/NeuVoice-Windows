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
}
