using System.IO;
using System.Text;
using System.Windows;

namespace NeuVoice.App;

public partial class LicensesWindow : Window
{
    public LicensesWindow(string appDir)
    {
        InitializeComponent();
        LoadLicenses(appDir);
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
