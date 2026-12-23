using System.Text.Json.Serialization;

namespace NeuVoice.Core;

public sealed class VoiceInfo
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Language { get; set; } = "en";
    public string Transcript { get; set; } = "";
    public string FilePath { get; set; } = "";
    public bool IsCustom { get; set; }

    [JsonIgnore]
    public string BadgeText => IsCustom ? "Custom" : "Stock";
}

public sealed class AppConfig
{
    [JsonPropertyName("activeVoiceId")]
    public string ActiveVoiceId { get; set; } = "";

    [JsonPropertyName("activeVoicePath")]
    public string ActiveVoicePath { get; set; } = "";

    [JsonPropertyName("activeVoiceTranscript")]
    public string ActiveVoiceTranscript { get; set; } = "";

    [JsonPropertyName("activeVoiceLanguage")]
    public string ActiveVoiceLanguage { get; set; } = "en";
}

public sealed class CustomVoiceRecord
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "en";

    [JsonPropertyName("transcript")]
    public string Transcript { get; set; } = "";

    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = "";
}
