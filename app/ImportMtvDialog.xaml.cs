using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace NeuVoice.App;

public partial class ImportMtvDialog : Window
{
    public string VoiceName { get; private set; } = "";
    public string VoiceLanguage { get; private set; } = "en";
    public string Transcript { get; private set; } = "";

    public ImportMtvDialog(string fileName, IEnumerable<string> languages)
    {
        InitializeComponent();

        FileText.Text = "File: " + fileName;
        var defaultName = Path.GetFileNameWithoutExtension(fileName);
        NameBox.Text = string.IsNullOrWhiteSpace(defaultName) ? "Imported Voice" : defaultName;

        LangBox.ItemsSource = languages.ToList();
        LangBox.SelectedIndex = 0;

        UpdateImportEnabled();
    }

    private void Fields_Changed(object sender, TextChangedEventArgs e) => UpdateImportEnabled();

    private void UpdateImportEnabled()
    {
        if (ImportBtn == null) return;
        ImportBtn.IsEnabled = !string.IsNullOrWhiteSpace(NameBox.Text) && !string.IsNullOrWhiteSpace(TranscriptBox.Text);
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        VoiceName = NameBox.Text.Trim();
        VoiceLanguage = LangBox.SelectedItem as string ?? "en";
        Transcript = TranscriptBox.Text.Trim();
        DialogResult = true;
    }
}
