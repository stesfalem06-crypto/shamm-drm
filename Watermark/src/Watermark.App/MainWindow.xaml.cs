using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Watermark.Core;

namespace Watermark.App;

public partial class MainWindow : Window
{
    private readonly string _dataDir;
    private readonly LocalKeyStore _keyStore;
    private readonly MarkLog _log;
    private byte[] _key;
    private readonly List<string> _sources = [];
    private readonly ObservableCollection<ReadRow> _readRows = [];
    private CancellationTokenSource? _markCts;
    private IReadOnlyList<ReadResult> _lastRead = [];

    public MainWindow()
    {
        InitializeComponent();
        _dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "9Multimedia", "ShammWatermark");
        Directory.CreateDirectory(_dataDir);
        _keyStore = new LocalKeyStore(_dataDir);
        _log = new MarkLog(Path.Combine(_dataDir, "mark-log.jsonl"));
        _key = _keyStore.LoadOrCreate(out var created);
        RefreshKeyUi();
        ReadGrid.ItemsSource = _readRows;
        RefreshLog();

        if (created)
        {
            MessageBox.Show(this,
                "A new owner key was created on this PC.\n\nBack it up now from the Key tab. Other computers need this same key to read shop codes.",
                "Shamm Watermark",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void AddVideos_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "Videos|*.mp4;*.m4v;*.mov;*.3gp;*.mkv;*.webm;*.avi|All files|*.*"
        };
        if (dlg.ShowDialog(this) == true)
            AddSources(dlg.FileNames);
    }

    private void AddSourceFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose a folder of videos" };
        if (dlg.ShowDialog(this) == true)
            AddSources([dlg.FolderName]);
    }

    private void ClearSources_Click(object sender, RoutedEventArgs e)
    {
        _sources.Clear();
        RefreshSources();
    }

    private void ImportShops_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Shop lists|*.txt;*.csv|All files|*.*" };
        if (dlg.ShowDialog(this) != true)
            return;
        var shops = ShopList.ParseFile(dlg.FileName);
        ShopBox.Text = string.Join(Environment.NewLine, shops);
    }

    private void ChooseOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the output folder" };
        if (dlg.ShowDialog(this) == true)
            OutputBox.Text = dlg.FolderName;
    }

    private async void Mark_Click(object sender, RoutedEventArgs e)
    {
        var shops = ShopList.ParseText(ShopBox.Text);
        if (_sources.Count == 0)
        {
            MessageBox.Show(this, "Add at least one video or a folder.", "Shamm Watermark");
            return;
        }
        if (shops.Count == 0)
        {
            MessageBox.Show(this, "Enter at least one shop name.", "Shamm Watermark");
            return;
        }
        if (string.IsNullOrWhiteSpace(OutputBox.Text))
        {
            MessageBox.Show(this, "Choose an output folder.", "Shamm Watermark");
            return;
        }

        _markCts = new CancellationTokenSource();
        MarkButton.IsEnabled = false;
        CancelMarkButton.IsEnabled = true;
        MarkProgress.Value = 0;

        var engine = new MarkEngine(_key, _log);
        var progress = new Progress<MarkProgress>(p =>
        {
            MarkProgress.Maximum = Math.Max(1, p.Total);
            MarkProgress.Value = p.Completed;
            MarkStatus.Text = $"{p.Completed}/{p.Total}  {p.Status}";
        });

        try
        {
            await engine.MarkAsync(_sources, shops, OutputBox.Text, progress, _markCts.Token);
            MarkStatus.Text = "Finished. Marked copies are in the output folder.";
            RefreshLog();
        }
        catch (OperationCanceledException)
        {
            MarkStatus.Text = "Cancelled.";
        }
        catch (Exception ex)
        {
            MarkStatus.Text = "Failed.";
            MessageBox.Show(this, ex.Message, "Shamm Watermark", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            MarkButton.IsEnabled = true;
            CancelMarkButton.IsEnabled = false;
            _markCts.Dispose();
            _markCts = null;
        }
    }

    private void CancelMark_Click(object sender, RoutedEventArgs e) => _markCts?.Cancel();

    private void ReadVideo_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Videos|*.mp4;*.m4v;*.mov;*.3gp;*.mkv;*.webm;*.avi|All files|*.*" };
        if (dlg.ShowDialog(this) == true)
            ShowReadResults([ContainerMarker.Read(dlg.FileName, _key)]);
    }

    private void ReadFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose a folder of suspect videos" };
        if (dlg.ShowDialog(this) != true)
            return;

        var files = VideoFiles.Collect([dlg.FolderName]);
        var engine = new MarkEngine(_key);
        var results = engine.ReadMany(files, null, CancellationToken.None);
        ShowReadResults(results);
    }

    private void ExportReadCsv_Click(object sender, RoutedEventArgs e)
    {
        if (_lastRead.Count == 0)
        {
            MessageBox.Show(this, "Read a video or folder first.", "Shamm Watermark");
            return;
        }

        var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "watermark-read.csv" };
        if (dlg.ShowDialog(this) == true)
        {
            MarkLog.ExportReadResults(dlg.FileName, _lastRead);
            ReadStatusText.Text = "Exported " + dlg.FileName;
        }
    }

    private void RefreshLog_Click(object sender, RoutedEventArgs e) => RefreshLog();

    private void ExportLog_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "watermark-log.csv" };
        if (dlg.ShowDialog(this) == true)
            _log.ExportCsv(dlg.FileName);
    }

    private void ExportKey_Click(object sender, RoutedEventArgs e)
    {
        var pwd = new PasswordWindow("Choose a password for the key backup file.", confirm: true) { Owner = this };
        if (pwd.ShowDialog() != true)
            return;

        var dlg = new SaveFileDialog
        {
            Filter = "Watermark key|*.shwmkey",
            FileName = "shamm-watermark-key.shwmkey"
        };
        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            KeyFile.Export(dlg.FileName, _key, pwd.Password);
            MessageBox.Show(this, "Key backup saved. Keep the file and password in a safe place.", "Shamm Watermark");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Shamm Watermark", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportKey_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Watermark key|*.shwmkey|All files|*.*" };
        if (dlg.ShowDialog(this) != true)
            return;

        var pwd = new PasswordWindow("Enter the backup password for this key file.", confirm: false) { Owner = this };
        if (pwd.ShowDialog() != true)
            return;

        try
        {
            var imported = KeyFile.Import(dlg.FileName, pwd.Password);
            if (MessageBox.Show(this,
                    "Replace the key on this PC with the imported key? Marks made with the old key will no longer read here.",
                    "Shamm Watermark",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            _key = imported;
            _keyStore.Save(_key);
            RefreshKeyUi();
            MessageBox.Show(this, "Key imported.", "Shamm Watermark");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Shamm Watermark", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AddSources(IEnumerable<string> inputs)
    {
        foreach (var file in VideoFiles.Collect(inputs))
        {
            if (!_sources.Contains(file, StringComparer.OrdinalIgnoreCase))
                _sources.Add(file);
        }
        RefreshSources();
    }

    private void RefreshSources()
    {
        SourceList.ItemsSource = null;
        SourceList.ItemsSource = _sources.Select(Path.GetFileName).ToList();
        SourceHint.Text = _sources.Count == 0 ? "No videos selected." : $"{_sources.Count} video(s) selected.";
    }

    private void ShowReadResults(IReadOnlyList<ReadResult> results)
    {
        _lastRead = results;
        _readRows.Clear();
        foreach (var result in results)
        {
            _readRows.Add(new ReadRow
            {
                File = result.Path,
                Status = MarkLog.StatusLabel(result.Status),
                Shop = result.Payload?.Shop ?? "",
                Movie = result.Payload?.Movie ?? "",
                MarkedAt = result.Payload?.MarkedAtUtc ?? "",
                Message = result.Message
            });
        }

        if (results.Count == 1)
        {
            var one = results[0];
            ReadStatusText.Text = one.Status switch
            {
                ReadStatus.Found => $"Shop: {one.Payload!.Shop}    Movie: {one.Payload.Movie}    Marked: {one.Payload.MarkedAtUtc}",
                ReadStatus.NoCode => "No code.",
                ReadStatus.Damaged => one.Message,
                _ => one.Message
            };
        }
        else
        {
            var found = results.Count(r => r.Status == ReadStatus.Found);
            ReadStatusText.Text = $"Read {results.Count} file(s). {found} with a valid shop code.";
        }
    }

    private void RefreshLog()
    {
        LogGrid.ItemsSource = _log.ReadAll().Reverse().ToList();
    }

    private void RefreshKeyUi()
    {
        var fp = MarkCrypto.Fingerprint(_key);
        KeyStatusText.Text = "Key " + fp;
        KeyFingerprintText.Text = "Key fingerprint: " + fp;
    }

    public sealed class ReadRow
    {
        public string File { get; set; } = "";
        public string Status { get; set; } = "";
        public string Shop { get; set; } = "";
        public string Movie { get; set; } = "";
        public string MarkedAt { get; set; } = "";
        public string Message { get; set; } = "";
    }
}
