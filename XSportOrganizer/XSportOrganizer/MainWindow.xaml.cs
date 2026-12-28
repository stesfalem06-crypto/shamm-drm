using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using XSportOrganizer.Core;
using XSportOrganizer.Models;
using XSportOrganizer.Views;

namespace XSportOrganizer;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<OrganizeRow> _rows = [];
    private readonly ObservableCollection<InspectDisplayRow> _inspectRows = [];
    private AppSettings _settings = new();
    private List<UndoEntry> _lastUndo = [];
    private OrganizeMode _lastMode = OrganizeMode.Copy;
    private bool _busy;
    private CancellationTokenSource? _cts;

    public MainWindow()
    {
        InitializeComponent();
        FileList.ItemsSource = _rows;
        CheckList.ItemsSource = _inspectRows;
        _rows.CollectionChanged += (_, _) => EmptyHint.Visibility = _rows.Count == 0 && CheckPanel.Visibility != Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;

        _settings = SettingsStore.Load();
        if (!string.IsNullOrWhiteSpace(_settings.OutputRoot))
            OutputBox.Text = _settings.OutputRoot;
        if (_settings.OrganizeMode == OrganizeMode.Move)
            MoveRadio.IsChecked = true;
        else
            CopyRadio.IsChecked = true;
    }

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            AddPaths(paths);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;
        if (_busy) return;

        if (e.Key == Key.D1 || e.Key == Key.NumPad1) { AssignCategory(SportCategory.Highlights); e.Handled = true; }
        else if (e.Key == Key.D2 || e.Key == Key.NumPad2) { AssignCategory(SportCategory.Reels); e.Handled = true; }
        else if (e.Key == Key.D3 || e.Key == Key.NumPad3) { AssignCategory(SportCategory.News); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Alt)
        {
            SportLeague? league = e.SystemKey switch
            {
                Key.D1 or Key.NumPad1 => SportLeague.PremierLeague,
                Key.D2 or Key.NumPad2 => SportLeague.ChampionsLeague,
                Key.D3 or Key.NumPad3 => SportLeague.LaLiga,
                Key.D4 or Key.NumPad4 => SportLeague.SerieA,
                Key.D5 or Key.NumPad5 => SportLeague.Bundesliga,
                Key.D6 or Key.NumPad6 => SportLeague.Ligue1,
                Key.D7 or Key.NumPad7 => SportLeague.CAF,
                Key.D8 or Key.NumPad8 => SportLeague.International,
                Key.D0 or Key.NumPad0 => SportLeague.General,
                _ => null
            };
            if (league is { } value)
            {
                AssignLeague(value);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Delete)
        {
            RemoveSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FileList.SelectAll();
            e.Handled = true;
        }
    }

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "Videos|*.mp4;*.mkv;*.mov;*.webm;*.avi;*.m4v|All files|*.*",
            Title = "Add sport videos"
        };
        if (dlg.ShowDialog(this) == true)
            AddPaths(dlg.FileNames);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Add a folder of sport videos" };
        if (dlg.ShowDialog(this) == true)
            AddPaths([dlg.FolderName]);
    }

    private void AddPaths(IEnumerable<string> paths)
    {
        var files = VideoScan.Collect(paths);
        var existing = new HashSet<string>(_rows.Select(r => r.SourcePath), StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var file in files)
        {
            if (!existing.Add(file)) continue;
            _rows.Add(CreateRow(file));
            added++;
        }
        StatusText.Text = added == 0
            ? "No new video files found."
            : $"Added {added} video{(added == 1 ? "" : "s")}. Select rows, then press 1 / 2 / 3 or Auto-Guess.";
        EmptyHint.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static OrganizeRow CreateRow(string path)
    {
        var info = new FileInfo(path);
        var parsed = SportFileName.Parse(info.Name);
        var category = parsed.Category ?? SportGuess.GuessCategory(info.Name, info.DirectoryName);
        var league = parsed.HadLeagueTag
            ? parsed.League
            : SportGuess.GuessLeague(info.Name, info.DirectoryName) ?? SportLeague.General;

        var row = new OrganizeRow
        {
            SourcePath = info.FullName,
            FileName = info.Name,
            SizeLabel = SportInspector.FormatSize(info.Exists ? info.Length : 0),
            CleanTitle = parsed.CleanTitle,
            Category = category,
            League = league
        };
        row.RefreshPreview();
        return row;
    }

    private void Remove_Click(object sender, RoutedEventArgs e) => RemoveSelected();

    private void RemoveSelected()
    {
        var selected = FileList.SelectedItems.Cast<OrganizeRow>().ToList();
        foreach (var row in selected)
            _rows.Remove(row);
        StatusText.Text = $"{_rows.Count} video{(_rows.Count == 1 ? "" : "s")} in the list.";
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _rows.Clear();
        StatusText.Text = "List cleared.";
    }

    private void AutoGuess_Click(object sender, RoutedEventArgs e)
    {
        var targets = SelectedOrAll();
        foreach (var row in targets)
        {
            var dir = Path.GetDirectoryName(row.SourcePath);
            row.Category = SportGuess.GuessCategory(row.FileName, dir) ?? row.Category;
            row.League = SportGuess.GuessLeague(row.FileName, dir) ?? row.League;
            row.RefreshPreview();
        }
        StatusText.Text = $"Auto-guessed {targets.Count} video{(targets.Count == 1 ? "" : "s")}. Edit any row before organizing.";
        FileList.Items.Refresh();
    }

    private void Category_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<SportCategory>(tag, out var category))
            AssignCategory(category);
    }

    private void League_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<SportLeague>(tag, out var league))
            AssignLeague(league);
    }

    private void AssignCategory(SportCategory category)
    {
        var targets = SelectedOrAll();
        foreach (var row in targets)
        {
            row.Category = category;
            row.RefreshPreview();
        }
        FileList.Items.Refresh();
        StatusText.Text = $"Set {SportContract.CategoryLabel(category)} on {targets.Count} video{(targets.Count == 1 ? "" : "s")}.";
    }

    private void AssignLeague(SportLeague league)
    {
        var targets = SelectedOrAll();
        foreach (var row in targets)
        {
            row.League = league;
            row.RefreshPreview();
        }
        FileList.Items.Refresh();
        StatusText.Text = $"Set {SportContract.LeagueLabel(league)} on {targets.Count} video{(targets.Count == 1 ? "" : "s")}.";
    }

    private List<OrganizeRow> SelectedOrAll()
    {
        var selected = FileList.SelectedItems.Cast<OrganizeRow>().ToList();
        return selected.Count > 0 ? selected : _rows.ToList();
    }

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the output root folder" };
        if (!string.IsNullOrWhiteSpace(OutputBox.Text) && Directory.Exists(OutputBox.Text))
            dlg.FolderName = OutputBox.Text;
        if (dlg.ShowDialog(this) == true)
        {
            OutputBox.Text = dlg.FolderName;
            SaveSettings();
        }
    }

    private async void Organize_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var output = OutputBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(output))
        {
            MessageBox.Show(this, "Choose an output root folder first.", "X Sport Organizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var ready = _rows.Where(r => r.Category is not null).ToList();
        if (ready.Count == 0)
        {
            MessageBox.Show(this, "Add videos and assign Highlights, Reels, or News first.", "X Sport Organizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var missing = _rows.Count - ready.Count;
        if (missing > 0)
        {
            var answer = MessageBox.Show(this,
                $"{missing} video{(missing == 1 ? " has" : "s have")} no category and will be skipped. Continue?",
                "X Sport Organizer", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
        }

        var mode = MoveRadio.IsChecked == true ? OrganizeMode.Move : OrganizeMode.Copy;
        var requests = ready.Select(r => new OrganizeRequest
        {
            SourcePath = r.SourcePath,
            Category = r.Category!.Value,
            League = r.League
        }).ToList();

        SaveSettings();
        await RunBatchAsync(() =>
        {
            var progress = new Progress<(int Done, int Total, string File)>(p =>
            {
                ProgressBar.Value = p.Total == 0 ? 0 : 100.0 * p.Done / p.Total;
                ProgressLabel.Text = $"{p.Done} / {p.Total}  {p.File}";
            });
            return SportOrganizer.Run(requests, output, mode, progress, _cts!.Token);
        }, mode, ready);
    }

    private async Task RunBatchAsync(Func<OrganizeBatchResult> work, OrganizeMode mode, List<OrganizeRow>? organizedRows)
    {
        _busy = true;
        OrganizeButton.IsEnabled = false;
        UndoButton.IsEnabled = false;
        _cts = new CancellationTokenSource();
        ProgressBar.Value = 0;
        ProgressLabel.Text = "Working…";

        try
        {
            var result = await Task.Run(work);
            _lastUndo = result.UndoLog;
            _lastMode = mode;
            UndoButton.IsEnabled = _lastUndo.Count > 0;

            if (organizedRows != null && mode == OrganizeMode.Move)
            {
                foreach (var row in organizedRows)
                    _rows.Remove(row);
            }

            var collisions = result.Collisions == 0 ? "" : $" {result.Collisions} renamed to avoid overwrite.";
            ProgressLabel.Text = $"Done. {result.Succeeded} organized, {result.Failed} failed.{collisions}";
            StatusText.Text = ProgressLabel.Text + " Undo Last Batch reverses this run.";
            if (result.Failed > 0)
            {
                var first = result.Items.First(i => i.Status == "error");
                MessageBox.Show(this, first.Error ?? "Some files failed.", "X Sport Organizer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            ProgressLabel.Text = "Cancelled.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "X Sport Organizer", MessageBoxButton.OK, MessageBoxImage.Error);
            ProgressLabel.Text = "Failed.";
        }
        finally
        {
            _busy = false;
            OrganizeButton.IsEnabled = true;
            _cts.Dispose();
            _cts = null;
        }
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_lastUndo.Count == 0 || _busy) return;
        try
        {
            SportOrganizer.Undo(_lastUndo);
            StatusText.Text = _lastMode == OrganizeMode.Copy
                ? "Undo finished. Copied output files were removed."
                : "Undo finished. Moved files were restored to their original folders.";
            _lastUndo = [];
            UndoButton.IsEnabled = false;
            ProgressLabel.Text = "Undo complete.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Undo failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenOutput_Click(object sender, RoutedEventArgs e)
    {
        var output = OutputBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(output))
        {
            MessageBox.Show(this, "Choose an output root folder first.", "X Sport Organizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var sport = SportPaths.ResolveSportRoot(output);
        Directory.CreateDirectory(sport);
        Process.Start(new ProcessStartInfo { FileName = sport, UseShellExecute = true });
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }

    private void CheckSport_Click(object sender, RoutedEventArgs e)
    {
        var folder = PickSportFolder();
        if (folder is null) return;
        _settings.LastSportFolder = folder;
        SaveSettings();
        ShowInspect(folder);
    }

    private void RescanSport_Click(object sender, RoutedEventArgs e)
    {
        var folder = _settings.LastSportFolder;
        if (string.IsNullOrWhiteSpace(folder)) folder = OutputBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(folder)) return;
        ShowInspect(folder);
    }

    private async void CleanSport_Click(object sender, RoutedEventArgs e)
    {
        var folder = _settings.LastSportFolder;
        if (string.IsNullOrWhiteSpace(folder) || _busy) return;
        await RunBatchAsync(() =>
        {
            var progress = new Progress<(int Done, int Total, string File)>(p =>
            {
                ProgressBar.Value = p.Total == 0 ? 0 : 100.0 * p.Done / p.Total;
                ProgressLabel.Text = $"{p.Done} / {p.Total}  {p.File}";
            });
            return SportInspector.Clean(folder, progress, _cts!.Token);
        }, OrganizeMode.Move, null);
        ShowInspect(folder);
    }

    private void BackToOrganize_Click(object sender, RoutedEventArgs e)
    {
        CheckPanel.Visibility = Visibility.Collapsed;
        EmptyHint.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private string? PickSportFolder()
    {
        var start = !string.IsNullOrWhiteSpace(_settings.LastSportFolder)
            ? _settings.LastSportFolder
            : OutputBox.Text.Trim();
        var dlg = new OpenFolderDialog { Title = "Choose the Sport folder or its parent output root" };
        if (!string.IsNullOrWhiteSpace(start) && Directory.Exists(start))
            dlg.FolderName = start;
        return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
    }

    private void ShowInspect(string folder)
    {
        var rows = SportInspector.Scan(folder);
        _inspectRows.Clear();
        foreach (var row in rows)
            _inspectRows.Add(InspectDisplayRow.From(row));
        CheckTitle.Text = "Sport folder  ·  " + SportPaths.ResolveSportRoot(folder);
        var issues = rows.Count(r => r.NeedsClean);
        CheckStatus.Text = rows.Count == 0
            ? "No videos found in this Sport folder."
            : $"{rows.Count} video{(rows.Count == 1 ? "" : "s")}, {issues} need cleaning.";
        CheckPanel.Visibility = Visibility.Visible;
        EmptyHint.Visibility = Visibility.Collapsed;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e) => SaveSettings();

    private void SaveSettings()
    {
        _settings.OutputRoot = OutputBox.Text.Trim();
        _settings.Mode = MoveRadio.IsChecked == true ? "Move" : "Copy";
        try { SettingsStore.Save(_settings); } catch { }
    }
}

public sealed class InspectDisplayRow
{
    public required string FileName { get; init; }
    public required string SizeLabel { get; init; }
    public required string CategoryLabel { get; init; }
    public required string LeagueLabel { get; init; }
    public required string Issue { get; init; }

    public static InspectDisplayRow From(InspectRow row) => new()
    {
        FileName = row.FileName,
        SizeLabel = row.SizeLabel,
        CategoryLabel = row.Category is { } c ? SportContract.CategoryLabel(c) : "—",
        LeagueLabel = SportContract.LeagueLabel(row.League),
        Issue = row.Issue
    };
}
