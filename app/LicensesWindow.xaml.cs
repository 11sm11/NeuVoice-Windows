using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace NeuVoice.App;

public partial class LicensesWindow : Window
{
    public const string AppVersion = "v1.3";
    private const string ReleasesUrl = "https://api.github.com/repos/11sm11/NeuVoice-Windows/releases";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private string? _downloadUrl;

    public LicensesWindow(string appDir)
    {
        InitializeComponent();
        AppVersionBadge.Text = AppVersion;
        LoadLicenses(appDir);
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        DownloadUpdateButton.Visibility = Visibility.Collapsed;
        _downloadUrl = null;
        ShowStatus("Checking GitHub releases...");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, ReleasesUrl);
            req.Headers.UserAgent.ParseAdd("NeuVoice-Windows");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync();

            string? newestTag = null;
            int[]? newestParts = null;
            string? newestUrl = null;
            using var doc = JsonDocument.Parse(json);
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
                if (!rel.TryGetProperty("tag_name", out var tagEl)) continue;
                var tag = tagEl.GetString();
                if (string.IsNullOrWhiteSpace(tag) || !TryParseVersion(tag, out var parts)) continue;
                if (newestParts != null && CompareVersions(parts, newestParts) <= 0) continue;
                newestParts = parts;
                newestTag = tag;
                newestUrl = PickDownloadUrl(rel);
            }

            if (newestTag == null || newestParts == null)
            {
                ShowStatus("Could not check for updates: no releases found.");
                return;
            }

            TryParseVersion(AppVersion, out var current);
            if (CompareVersions(newestParts, current) > 0)
            {
                ShowStatus("Update available: " + newestTag);
                _downloadUrl = newestUrl;
                DownloadUpdateButton.Content = "Download " + newestTag;
                DownloadUpdateButton.Visibility = _downloadUrl == null ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                ShowStatus("Up to date (" + AppVersion + ").");
            }
        }
        catch (Exception ex)
        {
            ShowStatus("Could not check for updates: " + ex.Message);
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void DownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_downloadUrl)) return;
        try
        {
            Process.Start(new ProcessStartInfo(_downloadUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowStatus("Could not open download: " + ex.Message);
        }
    }

    private void ShowStatus(string text)
    {
        UpdateStatusText.Text = text;
        UpdateStatusText.Visibility = Visibility.Visible;
    }

    private static string? PickDownloadUrl(JsonElement rel)
    {
        if (rel.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (a.TryGetProperty("browser_download_url", out var u) && u.GetString() is string url) return url;
            }
        }
        return rel.TryGetProperty("html_url", out var h) ? h.GetString() : null;
    }

    private static bool TryParseVersion(string tag, out int[] parts)
    {
        parts = Array.Empty<int>();
        var s = tag.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        var cut = s.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) s = s[..cut];
        if (s.Length == 0) return false;
        var bits = s.Split('.');
        var list = new int[bits.Length];
        for (int i = 0; i < bits.Length; i++)
        {
            if (!int.TryParse(bits[i], out list[i])) return false;
        }
        parts = list;
        return true;
    }

    private static int CompareVersions(int[] a, int[] b)
    {
        int n = Math.Max(a.Length, b.Length);
        for (int i = 0; i < n; i++)
        {
            int av = i < a.Length ? a[i] : 0;
            int bv = i < b.Length ? b[i] : 0;
            if (av != bv) return av.CompareTo(bv);
        }
        return 0;
    }

    private void LoadLicenses(string appDir)
    {
        var sb = new StringBuilder();
        sb.AppendLine("NeuVoice Windows — Attribution & Licenses");
        sb.AppendLine("=========================================");
        sb.AppendLine();
        sb.AppendLine("• NeuTTS Mini 1 & NeuTTS runtime (neutts.dll, neutts-backbone-q8_0.gguf,");
        sb.AppendLine("  neutts-decoder-q8_0.gguf, stock .mtv voices, neutts-data/)");
        sb.AppendLine("  Copyright Neuphonic Limited — NeuTTS Open License v1.1");
        sb.AppendLine("  https://github.com/neuphonic/neutts");
        sb.AppendLine("  https://huggingface.co/neuphonic/neutts-mini-1");
        sb.AppendLine();
        sb.AppendLine("• NeuTTS Voice Encoder (neutts-voice-encoder-q8_0.gguf)");
        sb.AppendLine("  Derived from Qwen3-TTS by Alibaba Cloud — Apache License 2.0");
        sb.AppendLine();
        sb.AppendLine("• Stock Voices");
        sb.AppendLine("  Made from recordings in Google FLEURS (CC BY 4.0) and Mozilla Common Voice (CC0 1.0).");
        sb.AppendLine();
        sb.AppendLine("• NAudio — MIT License (https://github.com/naudio/NAudio)");
        sb.AppendLine();

        AppendFile(sb, Path.Combine(appDir, "LICENSE_NEUTTS.txt"), "NEUTTS OPEN LICENSE v1.1");
        AppendFile(sb, Path.Combine(appDir, "LICENSE_APACHE_2.0.txt"), "APACHE LICENSE 2.0");

        LicenseTextBox.Text = sb.ToString();
    }

    private static void AppendFile(StringBuilder sb, string path, string title)
    {
        sb.AppendLine("========================================================================");
        sb.AppendLine(title);
        sb.AppendLine("========================================================================");
        sb.AppendLine();
        if (File.Exists(path))
        {
            sb.AppendLine(File.ReadAllText(path));
        }
        else
        {
            sb.AppendLine("(License file not found at " + path + ")");
        }
        sb.AppendLine();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
