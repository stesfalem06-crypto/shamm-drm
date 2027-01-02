using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using XamaMaster.Models;
using XamaMaster.Services;
// FirstRunBootstrap creates Library on startup

namespace XamaMaster;

public partial class MainWindow : Window
{
    private readonly VideoEncryptor _encryptor = new();
    private readonly ObservableCollection<VideoMetadata> _library = new();
    private string? _selectedFile;

    private readonly string _outputDir = XamaMaster.Services.FirstRunBootstrap.LibraryDir;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => Services.UpdateChecker.OfferIfNewer(this), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Directory.CreateDirectory(_outputDir);
        LibraryList.ItemsSource = _library;
        _library.CollectionChanged += (_, _) => UpdateEmptyState();
        LoadExistingLibrary();
        UpdateEmptyState();
        LoadChoices();
    }

    private string ChoicePath => Path.Combine(FirstRunBootstrap.DocsRoot, "encrypt-choice.json");

    private void LoadChoices()
    {
        foreach (var d in PackageSeal.Distributors)
            DistributorBox.Items.Add(d.Code + "  " + d.Name);
        TierBox.Items.Add(PackageSeal.TierLabel(1));
        TierBox.Items.Add(PackageSeal.TierLabel(2));
        TierBox.Items.Add(PackageSeal.TierLabel(3));
        DistributorBox.SelectedIndex = 0;
        TierBox.SelectedIndex = 0;
        try
        {
            if (!File.Exists(ChoicePath)) return;
            var saved = System.Text.Json.JsonSerializer.Deserialize<Choice>(File.ReadAllText(ChoicePath));
            if (saved == null) return;
            if (saved.Distributor >= 0 && saved.Distributor < DistributorBox.Items.Count) DistributorBox.SelectedIndex = saved.Distributor;
            if (saved.Tier >= 0 && saved.Tier < TierBox.Items.Count) TierBox.SelectedIndex = saved.Tier;
        }
        catch { }
    }

    private void SaveChoices()
    {
        try
        {
            Directory.CreateDirectory(FirstRunBootstrap.DocsRoot);
            File.WriteAllText(ChoicePath, System.Text.Json.JsonSerializer.Serialize(new Choice
            {
                Distributor = DistributorBox.SelectedIndex,
                Tier = TierBox.SelectedIndex,
            }));
        }
        catch { }
    }

    private sealed class Choice
    {
        public int Distributor { get; set; }
        public int Tier { get; set; }
    }

    private (string Code, int Tier) SelectedSeal()
    {
        var index = Math.Max(0, DistributorBox.SelectedIndex);
        var tier = Math.Max(0, TierBox.SelectedIndex) + 1;
        return (PackageSeal.Distributors[index].Code, tier);
    }

    private void UpdateEmptyState()
    {
        LibraryEmpty.Visibility = _library.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadExistingLibrary()
    {
        _library.Clear();
        if (!Directory.Exists(_outputDir)) return;
        foreach (var metaFile in Directory.GetFiles(_outputDir, "*.shammmeta"))
        {
            try
            {
                var json = File.ReadAllText(metaFile);
                var meta = System.Text.Json.JsonSerializer.Deserialize<VideoMetadata>(json);
                if (meta != null) _library.Add(meta);
            }
            catch { /* skip corrupt */ }
        }
        StatusText.Text = _library.Count == 0
            ? "Ready. Encrypt your first video to start the catalog."
            : $"Loaded {_library.Count} item(s) from library.";
        UpdateEmptyState();
    }

    private void ChooseFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Videos and PDFs (*.mp4;*.mkv;*.mov;*.avi;*.webm;*.pdf)|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.pdf|" +
                     "Video files (*.mp4;*.mkv;*.mov;*.avi;*.webm)|*.mp4;*.mkv;*.mov;*.avi;*.webm|" +
                     "PDF documents (*.pdf)|*.pdf|All files|*.*",
            Title = "Select a video or PDF to encrypt"
        };
        if (dlg.ShowDialog() == true)
        {
            _selectedFile = dlg.FileName;
            if (string.IsNullOrWhiteSpace(TitleBox.Text))
                TitleBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
            StatusText.Text = $"Selected: {Path.GetFileName(dlg.FileName)}";
        }
    }

    private async void Encrypt_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedFile == null)
        {
            StatusText.Text = "Choose a video or PDF file first.";
            return;
        }
        var seal = SelectedSeal();
        SaveChoices();
        var title = string.IsNullOrWhiteSpace(TitleBox.Text)
            ? Path.GetFileNameWithoutExtension(_selectedFile)
            : TitleBox.Text.Trim();
        var isVertical = VerticalCheck.IsChecked == true;
        var source = _selectedFile;

        try
        {
            EncryptButton.IsEnabled = false;
            ProgressPanel.Visibility = Visibility.Visible;
            ProgressLabel.Text = $"Encrypting \"{title}\"… this can take a while for large files.";
            StatusText.Text = ProgressLabel.Text;

            var isPdf = VideoEncryptor.IsPdfPath(source);
            var meta = await Task.Run(() => isPdf
                ? _encryptor.EncryptPdf(source, title, seal.Code, seal.Tier, _outputDir)
                : _encryptor.EncryptVideo(source, title, seal.Code, seal.Tier, _outputDir, isVertical));

            _library.Add(meta);
            UpdateEmptyState();
            StatusText.Text = $"Encrypted \"{meta.Title}\" — {PackageSeal.DistributorLabel(meta.DistributorCode)} · {PackageSeal.TierLabel(meta.PriceTier)}. Ready to distribute to shops.";
            _selectedFile = null;
            TitleBox.Text = "";
            VerticalCheck.IsChecked = false;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Encryption failed: {ex.Message}";
        }
        finally
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            EncryptButton.IsEnabled = true;
        }
    }

    private async void EncryptFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose a folder of videos and PDFs" };
        if (dlg.ShowDialog() != true) return;
        var seal = SelectedSeal();
        SaveChoices();
        var files = Directory.GetFiles(dlg.FolderName)
            .Where(f => VideoEncryptor.IsPdfPath(f) || new[] { ".mp4", ".mkv", ".mov", ".avi", ".webm" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .ToList();
        if (files.Count == 0)
        {
            StatusText.Text = "That folder has no videos or PDFs.";
            return;
        }
        EncryptButton.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        var done = 0;
        try
        {
            foreach (var source in files)
            {
                var title = Path.GetFileNameWithoutExtension(source);
                ProgressLabel.Text = $"Encrypting {done + 1}/{files.Count}: {title}";
                StatusText.Text = ProgressLabel.Text;
                var meta = await Task.Run(() => VideoEncryptor.IsPdfPath(source)
                    ? _encryptor.EncryptPdf(source, title, seal.Code, seal.Tier, _outputDir)
                    : _encryptor.EncryptVideo(source, title, seal.Code, seal.Tier, _outputDir, isVertical: false));
                _library.Add(meta);
                done++;
            }
            StatusText.Text = $"Encrypted {done} file(s) for {PackageSeal.DistributorLabel(seal.Code)} · {PackageSeal.TierLabel(seal.Tier)}.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Batch encryption stopped after {done}: {ex.Message}";
        }
        finally
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            EncryptButton.IsEnabled = true;
            UpdateEmptyState();
        }
    }

    private void OpenPlatformTools_Click(object sender, RoutedEventArgs e)
    {
        try { Views.PlatformToolsWindow.Show(this); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Xama Master"); }
    }

    private void OpenFeedback_Click(object sender, RoutedEventArgs e)
    {
        try { Views.FeedbackWindow.Show(this); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Xama Master"); }
    }

    private void OpenSettlement_Click(object sender, RoutedEventArgs e)
    {
        var window = new SettlementWindow { Owner = this };
        window.ShowDialog();
    }
}
