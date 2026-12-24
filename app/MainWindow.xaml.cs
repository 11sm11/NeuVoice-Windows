using System.ComponentModel;
using System.IO;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.Wave;
using NeuVoice.Core;
using VoiceInfo = NeuVoice.Core.VoiceInfo;

namespace NeuVoice.App;

public partial class MainWindow : Window
{
    private readonly string _appDir;
    private readonly VoiceStore _store;
    private readonly NeuVoiceEngine _engine;

    private List<VoiceInfo> _allVoices = new();
    private VoiceInfo? _selectedVoice;
    private bool _suppressSelection;

    private CancellationTokenSource? _speakCts;
    private WaveOutEvent? _waveOut;

    private WaveInEvent? _waveIn;
    private WaveFileWriter? _waveWriter;
    private string? _cloneWavPath;
    private DateTime _recordStart;
    private readonly DispatcherTimer _recordTimer;
    private AudioFileReader? _previewReader;
    private WaveOutEvent? _previewOut;

    public MainWindow()
    {
        InitializeComponent();

        _appDir = AppContext.BaseDirectory;
        _store = new VoiceStore(Path.Combine(_appDir, "voices"));
        _engine = new NeuVoiceEngine(Path.Combine(_appDir, "models"), Path.Combine(_appDir, "neutts-data"));

        _recordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _recordTimer.Tick += (_, _) =>
        {
            var elapsed = DateTime.UtcNow - _recordStart;
            CloneAudioStatus.Text = "Recording... " + elapsed.ToString(@"mm\:ss\.f");
        };

        InitLanguageSelectors();
        CheckSapiRegistration();
        ReloadVoices();
    }

    private void InitLanguageSelectors()
    {
        var langs = new[] { "en", "en-GB", "de", "es", "fr", "it", "pt", "zh", "ja" };
        CloneLangBox.ItemsSource = langs;
        CloneLangBox.SelectedIndex = 0;
    }

    private void CheckSapiRegistration()
    {
        bool registered = false;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Speech\Voices\Tokens\NeuVoice");
            registered = key != null;
        }
        catch { }

        if (registered)
        {
            SapiStatusText.Text = "SAPI 5 Registered";
            SapiStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
        }
        else
        {
            SapiStatusText.Text = "SAPI 5 Not Registered";
            SapiStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        }
    }

    private void ReloadVoices(string? selectId = null)
    {
        _allVoices = _store.LoadAllVoices();

        var langList = new List<string> { "All" };
        langList.AddRange(_allVoices.Select(v => v.Language).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s));
        var prevLang = LanguageFilter.SelectedItem as string ?? "All";
        LanguageFilter.ItemsSource = langList;
        LanguageFilter.SelectedItem = langList.Contains(prevLang) ? prevLang : "All";

        if (selectId != null)
        {
            _selectedVoice = _allVoices.FirstOrDefault(v => string.Equals(v.Id, selectId, StringComparison.OrdinalIgnoreCase));
        }
        _selectedVoice ??= _store.ResolveSelectedVoice(_allVoices);

        ApplyFilter();
        UpdateActiveVoiceDisplay();
    }

    private void ApplyFilter()
    {
        var q = SearchBox.Text?.Trim() ?? "";
        var lang = LanguageFilter.SelectedItem as string ?? "All";

        var filtered = _allVoices.Where(v =>
            (lang == "All" || string.Equals(v.Language, lang, StringComparison.OrdinalIgnoreCase)) &&
            (q.Length == 0 ||
             v.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
             v.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
             v.Language.Contains(q, StringComparison.OrdinalIgnoreCase))
        ).ToList();

        _suppressSelection = true;
        VoicesList.ItemsSource = filtered;
        if (_selectedVoice != null)
        {
            VoicesList.SelectedItem = filtered.FirstOrDefault(v =>
                string.Equals(v.Id, _selectedVoice.Id, StringComparison.OrdinalIgnoreCase));
        }
        _suppressSelection = false;
    }

    private void UpdateActiveVoiceDisplay()
    {
        if (_selectedVoice == null)
        {
            ActiveVoiceTitle.Text = "None selected";
            ActiveVoiceMeta.Text = "No voices found in voices/ folder.";
            return;
        }
        ActiveVoiceTitle.Text = _selectedVoice.DisplayName;
        ActiveVoiceMeta.Text = "Language: " + _selectedVoice.Language + " • " + _selectedVoice.BadgeText + " • Synced to Windows SAPI 5";
    }

    private void Filter_Changed(object sender, EventArgs e) => ApplyFilter();

    private void VoicesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (VoicesList.SelectedItem is VoiceInfo v)
        {
            _selectedVoice = v;
            _store.SaveActiveVoice(v);
            UpdateActiveVoiceDisplay();
            StatusBarText.Text = "Active voice set to '" + v.DisplayName + "' (synced with Windows SAPI 5).";
        }
    }

    private void ImportMtv_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "NeuVoice Voice Files (*.mtv)|*.mtv|All Files (*.*)|*.*",
            Title = "Select .mtv Voice File"
        };
        if (dlg.ShowDialog(this) != true) return;

        var languages = (CloneLangBox.ItemsSource as IEnumerable<string>) ?? new[] { "en" };
        var importDlg = new ImportMtvDialog(Path.GetFileName(dlg.FileName), languages) { Owner = this };
        if (importDlg.ShowDialog() != true) return;

        try
        {
            var imported = _store.ImportMtvVoice(dlg.FileName, importDlg.VoiceName, importDlg.VoiceLanguage, importDlg.Transcript);
            ReloadVoices(selectId: imported.Id);
            _store.SaveActiveVoice(imported);
            StatusBarText.Text = "Imported voice \"" + imported.DisplayName + "\" (active in app & SAPI 5).";
        }
        catch (Exception ex)
        {
            StatusBarText.Text = "Import failed: " + ex.Message;
            MessageBox.Show(this, ex.Message, "Import .mtv Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteVoice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string voiceId)
        {
            var confirm = MessageBox.Show(this, "Delete this custom cloned voice?", "Delete Voice",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            _store.DeleteCustomVoice(voiceId);
            if (_selectedVoice?.Id == voiceId) _selectedVoice = null;
            ReloadVoices();
            if (_selectedVoice != null) _store.SaveActiveVoice(_selectedVoice);
            StatusBarText.Text = "Custom voice deleted.";
        }
    }

    private async void Speak_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedVoice == null)
        {
            MessageBox.Show(this, "Select a voice first.", "NeuVoice", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var text = TestTextBox.Text?.Trim() ?? "";
        if (text.Length == 0) return;

        StopPlayback();
        var voice = _selectedVoice;
        _speakCts = new CancellationTokenSource();
        var ct = _speakCts.Token;

        SpeakBtn.IsEnabled = false;
        StopBtn.IsEnabled = true;
        StatusBarText.Text = "Synthesizing with " + voice.DisplayName + "...";

        try
        {
            var waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(NeuTtsNative.SampleRate, 1);
            var buffered = new BufferedWaveProvider(waveFormat)
            {
                BufferDuration = TimeSpan.FromSeconds(30),
                DiscardOnBufferOverflow = false
            };
            var waveOut = new WaveOutEvent();
            _waveOut = waveOut;
            waveOut.Init(buffered);
            waveOut.Play();

            await Task.Run(() =>
            {
                _engine.SynthesizeStreaming(voice, text, samples =>
                {
                    var bytes = new byte[samples.Length * sizeof(float)];
                    Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
                    while (!ct.IsCancellationRequested && buffered.BufferLength - buffered.BufferedBytes < bytes.Length)
                    {
                        Thread.Sleep(25);
                    }
                    if (!ct.IsCancellationRequested)
                    {
                        buffered.AddSamples(bytes, 0, bytes.Length);
                    }
                }, ct);

                while (!ct.IsCancellationRequested && buffered.BufferedBytes > 0)
                {
                    Thread.Sleep(40);
                }
            }, ct);

            StatusBarText.Text = ct.IsCancellationRequested ? "Playback stopped." : "Done speaking.";
        }
        catch (OperationCanceledException)
        {
            StatusBarText.Text = "Playback stopped.";
        }
        catch (Exception ex)
        {
            StatusBarText.Text = "Playback error: " + ex.Message;
            MessageBox.Show(this, ex.Message, "Synthesis Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            StopPlayback();
            SpeakBtn.IsEnabled = true;
            StopBtn.IsEnabled = false;
        }
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        StopPlayback();
        StatusBarText.Text = "Stopped.";
    }

    private void StopPlayback()
    {
        try { _speakCts?.Cancel(); } catch { }
        try { _waveOut?.Stop(); } catch { }
        try { _waveOut?.Dispose(); } catch { }
        _waveOut = null;
    }

    private async void SapiTest_Click(object sender, RoutedEventArgs e)
    {
        var text = TestTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(text)) text = "Hello from NeuVoice on Windows SAPI 5.";

        SapiTestBtn.IsEnabled = false;
        StatusBarText.Text = "Speaking via Windows SAPI 5 (NeuVoice)...";
        try
        {
            await Task.Run(() =>
            {
                using var synth = new SpeechSynthesizer();
                synth.SelectVoice("NeuVoice");
                synth.Speak(text);
            });
            StatusBarText.Text = "Windows SAPI 5 test completed successfully.";
        }
        catch (Exception ex)
        {
            StatusBarText.Text = "SAPI 5 test failed: " + ex.Message;
            MessageBox.Show(this,
                "Could not speak via Windows SAPI 5 'NeuVoice'. Make sure NeuVoiceSapi.dll is registered.\n\n" + ex.Message,
                "SAPI 5 Test", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            SapiTestBtn.IsEnabled = true;
        }
    }

    private void Record_Click(object sender, RoutedEventArgs e)
    {
        if (_waveIn != null)
        {
            StopRecording();
            return;
        }

        try
        {
            StopPreview();
            var tmpPath = Path.Combine(Path.GetTempPath(), "neuvoice_rec_" + Guid.NewGuid().ToString("N") + ".wav");
            var fmt = new WaveFormat(24000, 16, 1);
            _waveWriter = new WaveFileWriter(tmpPath, fmt);
            _waveIn = new WaveInEvent { WaveFormat = fmt };
            _waveIn.DataAvailable += (_, args) =>
            {
                _waveWriter?.Write(args.Buffer, 0, args.BytesRecorded);
            };
            _waveIn.RecordingStopped += (_, _) =>
            {
                _waveWriter?.Dispose();
                _waveWriter = null;
                _waveIn?.Dispose();
                _waveIn = null;
                Dispatcher.Invoke(() =>
                {
                    _recordTimer.Stop();
                    RecordBtn.Content = "Start Recording";
                    _cloneWavPath = tmpPath;
                    PreviewBtn.IsEnabled = true;
                    var dur = DateTime.UtcNow - _recordStart;
                    CloneAudioStatus.Text = "Recorded " + dur.TotalSeconds.ToString("F1") + "s clip (" + Path.GetFileName(tmpPath) + ")";
                });
            };
            _recordStart = DateTime.UtcNow;
            _waveIn.StartRecording();
            _recordTimer.Start();
            RecordBtn.Content = "Stop Recording";
            PreviewBtn.IsEnabled = false;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Microphone error: " + ex.Message, "Recording Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void StopRecording()
    {
        try { _waveIn?.StopRecording(); } catch { }
    }

    private void BrowseWav_Click(object sender, RoutedEventArgs e)
    {
        StopRecording();
        StopPreview();
        var dlg = new OpenFileDialog
        {
            Filter = "WAV Audio Files (*.wav)|*.wav|All Files (*.*)|*.*",
            Title = "Select Reference WAV Clip"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _cloneWavPath = dlg.FileName;
            PreviewBtn.IsEnabled = true;
            CloneAudioStatus.Text = "Selected: " + Path.GetFileName(_cloneWavPath);
        }
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_cloneWavPath) || !File.Exists(_cloneWavPath)) return;
        StopPreview();
        try
        {
            _previewReader = new AudioFileReader(_cloneWavPath);
            _previewOut = new WaveOutEvent();
            _previewOut.Init(_previewReader);
            _previewOut.Play();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not play preview: " + ex.Message, "Preview Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StopPreview()
    {
        try { _previewOut?.Stop(); } catch { }
        try { _previewOut?.Dispose(); } catch { }
        try { _previewReader?.Dispose(); } catch { }
        _previewOut = null;
        _previewReader = null;
    }

    private async void Clone_Click(object sender, RoutedEventArgs e)
    {
        StopRecording();
        StopPreview();

        if (string.IsNullOrEmpty(_cloneWavPath) || !File.Exists(_cloneWavPath))
        {
            MessageBox.Show(this, "Record from your microphone or select a WAV file first.", "Clone Voice", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var name = CloneNameBox.Text?.Trim() ?? "";
        var transcript = CloneTranscriptBox.Text?.Trim() ?? "";
        var lang = CloneLangBox.SelectedItem as string ?? "en";

        if (name.Length == 0 || transcript.Length == 0)
        {
            MessageBox.Show(this, "Please enter both a Voice Name and the exact Reference Transcript.", "Clone Voice", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        CloneBtn.IsEnabled = false;
        CloneStatusText.Text = "Encoding voice on-device...";
        StatusBarText.Text = "Cloning voice...";

        try
        {
            var wavPath = _cloneWavPath;
            var id = VoiceStore.SanitizeVoiceId(name);
            var outMtv = Path.Combine(_store.CustomVoicesDir, id + ".mtv");

            var warnings = await Task.Run(() =>
            {
                var wav = WavUtils.ReadMonoFloat(wavPath);
                return _engine.CloneVoice(wav.Samples, wav.SampleRate, transcript, lang, outMtv);
            });

            var newVoice = new VoiceInfo
            {
                Id = id,
                DisplayName = name,
                Language = lang,
                Transcript = transcript,
                FilePath = outMtv,
                IsCustom = true
            };
            _store.AddCustomVoice(newVoice);
            _store.SaveActiveVoice(newVoice);
            ReloadVoices(selectId: id);

            var warnText = FormatWarnings(warnings);
            CloneStatusText.Text = string.IsNullOrEmpty(warnText)
                ? "Cloned '" + name + "' and set as active!"
                : "Cloned '" + name + "' (note: " + warnText + ")";
            StatusBarText.Text = "Cloned custom voice '" + name + "' (active in app & SAPI 5).";
        }
        catch (Exception ex)
        {
            CloneStatusText.Text = "Cloning failed.";
            StatusBarText.Text = "Cloning error: " + ex.Message;
            MessageBox.Show(this, ex.Message, "Voice Cloning Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            CloneBtn.IsEnabled = true;
        }
    }

    private static string FormatWarnings(NeuttsVoiceWarnings w)
    {
        var list = new List<string>();
        if (w.HasFlag(NeuttsVoiceWarnings.Short)) list.Add("clip under 3s");
        if (w.HasFlag(NeuttsVoiceWarnings.Long)) list.Add("clip over 15s");
        if (w.HasFlag(NeuttsVoiceWarnings.EdgeNoise)) list.Add("edge noise detected");
        if (w.HasFlag(NeuttsVoiceWarnings.Timing)) list.Add("word timing may be slightly off");
        return string.Join(", ", list);
    }

    private void Licenses_Click(object sender, RoutedEventArgs e)
    {
        var win = new LicensesWindow(_appDir) { Owner = this };
        win.ShowDialog();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        StopRecording();
        StopPreview();
        StopPlayback();
        _engine.Dispose();
    }
}
