using System.Globalization;
using System.Text.Json;

namespace NeuVoice.Core;

public sealed class VoiceStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public string StockVoicesDir { get; }
    public string UserDataDir { get; }
    public string CustomVoicesDir => Path.Combine(UserDataDir, "custom_voices");
    public string CustomVoicesJsonPath => Path.Combine(UserDataDir, "custom_voices.json");
    public string ConfigJsonPath => Path.Combine(UserDataDir, "config.json");

    public VoiceStore(string stockVoicesDir, string? userDataDir = null)
    {
        StockVoicesDir = stockVoicesDir;
        UserDataDir = userDataDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NeuVoice");
    }

    public List<VoiceInfo> LoadAllVoices()
    {
        var list = new List<VoiceInfo>();
        list.AddRange(LoadStockVoices());
        list.AddRange(LoadCustomVoices());
        return list;
    }

    public List<VoiceInfo> LoadStockVoices()
    {
        var result = new List<VoiceInfo>();
        var jsonPath = Path.Combine(StockVoicesDir, "voices.json");
        if (!File.Exists(jsonPath)) return result;

        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var id = prop.Name;
            var lang = prop.Value.TryGetProperty("language", out var lp) ? lp.GetString() ?? "en" : "en";
            var transcript = prop.Value.TryGetProperty("transcript", out var tp) ? tp.GetString() ?? "" : "";
            var filePath = Path.Combine(StockVoicesDir, id + ".mtv");
            result.Add(new VoiceInfo
            {
                Id = id,
                DisplayName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace('_', ' ').Replace('-', ' ')),
                Language = lang,
                Transcript = transcript,
                FilePath = filePath,
                IsCustom = false
            });
        }
        return result;
    }

    public List<VoiceInfo> LoadCustomVoices()
    {
        var result = new List<VoiceInfo>();
        if (!File.Exists(CustomVoicesJsonPath)) return result;
        try
        {
            var records = JsonSerializer.Deserialize<List<CustomVoiceRecord>>(File.ReadAllText(CustomVoicesJsonPath));
            if (records == null) return result;
            foreach (var r in records)
            {
                if (string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.FilePath)) continue;
                result.Add(new VoiceInfo
                {
                    Id = r.Id,
                    DisplayName = string.IsNullOrWhiteSpace(r.DisplayName) ? r.Id : r.DisplayName,
                    Language = string.IsNullOrWhiteSpace(r.Language) ? "en" : r.Language,
                    Transcript = r.Transcript ?? "",
                    FilePath = r.FilePath,
                    IsCustom = true
                });
            }
        }
        catch
        {
            // Ignore malformed custom_voices.json
        }
        return result;
    }

    public void AddCustomVoice(VoiceInfo voice)
    {
        Directory.CreateDirectory(UserDataDir);
        Directory.CreateDirectory(CustomVoicesDir);
        var current = LoadCustomVoices();
        current.RemoveAll(v => string.Equals(v.Id, voice.Id, StringComparison.OrdinalIgnoreCase));
        current.Add(voice);
        SaveCustomVoices(current);
    }

    public void DeleteCustomVoice(string voiceId)
    {
        var current = LoadCustomVoices();
        var target = current.FirstOrDefault(v => string.Equals(v.Id, voiceId, StringComparison.OrdinalIgnoreCase));
        if (target != null)
        {
            try
            {
                if (File.Exists(target.FilePath)) File.Delete(target.FilePath);
            }
            catch { }
            current.Remove(target);
            SaveCustomVoices(current);
        }
    }

    private void SaveCustomVoices(List<VoiceInfo> voices)
    {
        Directory.CreateDirectory(UserDataDir);
        var records = voices.Select(v => new CustomVoiceRecord
        {
            Id = v.Id,
            DisplayName = v.DisplayName,
            Language = v.Language,
            Transcript = v.Transcript,
            FilePath = v.FilePath
        }).ToList();
        WriteAtomic(CustomVoicesJsonPath, JsonSerializer.Serialize(records, JsonOpts));
    }

    public AppConfig? LoadActiveConfig()
    {
        if (!File.Exists(ConfigJsonPath)) return null;
        try
        {
            return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigJsonPath));
        }
        catch
        {
            return null;
        }
    }

    public void SaveActiveVoice(VoiceInfo voice)
    {
        Directory.CreateDirectory(UserDataDir);
        var cfg = new AppConfig
        {
            ActiveVoiceId = voice.Id,
            ActiveVoicePath = voice.FilePath,
            ActiveVoiceTranscript = voice.Transcript,
            ActiveVoiceLanguage = voice.Language
        };
        WriteAtomic(ConfigJsonPath, JsonSerializer.Serialize(cfg, JsonOpts));
    }

    public VoiceInfo? ResolveSelectedVoice(List<VoiceInfo> allVoices)
    {
        if (allVoices.Count == 0) return null;
        var cfg = LoadActiveConfig();
        if (cfg != null && !string.IsNullOrWhiteSpace(cfg.ActiveVoiceId))
        {
            var found = allVoices.FirstOrDefault(v =>
                string.Equals(v.Id, cfg.ActiveVoiceId, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;
        }
        return allVoices.FirstOrDefault(v => string.Equals(v.Id, "amelia", StringComparison.OrdinalIgnoreCase))
               ?? allVoices[0];
    }

    /// <summary>
    /// Imports an existing .mtv voice file (same flow as NeuVoice Android's "Import .mtv"):
    /// copies it into the custom voices folder as &lt;id&gt;.mtv and registers it in custom_voices.json.
    /// On any failure the copied file and temp file are removed and nothing is registered.
    /// </summary>
    public VoiceInfo ImportMtvVoice(string sourceMtvPath, string name, string language, string transcript)
    {
        name = (name ?? "").Trim();
        language = (language ?? "").Trim();
        transcript = (transcript ?? "").Trim();

        if (name.Length == 0)
            throw new ArgumentException("Voice name is required.", nameof(name));
        if (transcript.Length == 0)
            throw new ArgumentException("Reference transcript is required.", nameof(transcript));
        if (language.Length == 0)
            language = "en";
        if (string.IsNullOrWhiteSpace(sourceMtvPath) || !File.Exists(sourceMtvPath))
            throw new FileNotFoundException("Cannot open selected file", sourceMtvPath);

        Directory.CreateDirectory(UserDataDir);
        Directory.CreateDirectory(CustomVoicesDir);

        var id = SanitizeVoiceId(name);
        var dest = Path.Combine(CustomVoicesDir, id + ".mtv");
        for (int n = 2; File.Exists(dest); n++)
        {
            id = SanitizeVoiceId(name) + "_" + n;
            dest = Path.Combine(CustomVoicesDir, id + ".mtv");
        }
        var tmp = dest + ".tmp";

        try
        {
            File.Copy(sourceMtvPath, tmp, overwrite: true);
            File.Move(tmp, dest, overwrite: true);

            var voice = new VoiceInfo
            {
                Id = id,
                DisplayName = name,
                Language = language,
                Transcript = transcript,
                FilePath = dest,
                IsCustom = true
            };
            AddCustomVoice(voice);
            return voice;
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            try { if (File.Exists(dest)) File.Delete(dest); } catch { }
            throw;
        }
    }

    public static string SanitizeVoiceId(string displayName)
    {
        var chars = displayName.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '_')
            .ToArray();
        var s = new string(chars).Trim('_');
        if (string.IsNullOrEmpty(s)) s = "voice";
        return $"{s}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
    }

    private static void WriteAtomic(string path, string content)
    {
        var tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }
}
