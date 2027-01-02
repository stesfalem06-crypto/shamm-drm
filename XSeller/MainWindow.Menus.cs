using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using XSeller.Models;
using XSeller.Services;
using XSeller.Views;

namespace XSeller;

public partial class MainWindow
{
    private bool _syncingUi;

    private void ApplyUiSettingsToMenus()
    {
        _syncingUi = true;
        try
        {
            MatchCaseMenu.IsChecked = _searchOpt.MatchCase;
            MatchWholeWordMenu.IsChecked = _searchOpt.MatchWholeWord;
            MatchPathMenu.IsChecked = _searchOpt.MatchPath;
            MatchDiacriticsMenu.IsChecked = _searchOpt.MatchDiacritics;
            EnableRegexMenu.IsChecked = _searchOpt.EnableRegex;
            ViewFiltersMenu.IsChecked = _ui.FiltersVisible;
            ViewPreviewMenu.IsChecked = _ui.PreviewVisible;
            ViewStatusMenu.IsChecked = _ui.StatusBarVisible;
            ViewDashboardMenu.IsChecked = _ui.DashboardOpen;
            FilterCombo.Visibility = _ui.FiltersVisible ? Visibility.Visible : Visibility.Collapsed;
            StatusBar.Visibility = _ui.StatusBarVisible ? Visibility.Visible : Visibility.Collapsed;
            if (Enum.TryParse<SortColumn>(_ui.SortColumn, out var col)) _sort = col;
            _sortDesc = _ui.SortDescending;
            SortAscMenu.IsChecked = !_sortDesc;
            SortDescMenu.IsChecked = _sortDesc;
            ApplyPreview(_ui.PreviewVisible);
        }
        finally { _syncingUi = false; }
    }

    private void PersistUiSettings()
    {
        if (!_windowReady || ViewFiltersMenu == null || ViewStatusMenu == null || ViewPreviewMenu == null) return;
        _ui.DashboardOpen = _dashboardOpen;
        _ui.FiltersVisible = ViewFiltersMenu.IsChecked;
        _ui.StatusBarVisible = ViewStatusMenu.IsChecked;
        _ui.PreviewVisible = ViewPreviewMenu.IsChecked;
        _ui.Search = _searchOpt.Clone();
        _ui.Filter = FilterLabel(_filter);
        _ui.SortColumn = _sort.ToString();
        _ui.SortDescending = _sortDesc;
        if (PhoneCol.Width.IsAbsolute && PhoneCol.Width.Value >= 240)
            _ui.DashboardWidth = PhoneCol.Width.Value;
        _ui.Save();
    }

    private void ApplyFilterFromSettings()
    {
        _filter = ParseFilter(_ui.Filter);
        SyncFilterUi();
    }

    private static FilterKind ParseFilter(string? name) => (name ?? "").Trim() switch
    {
        "Video" => FilterKind.Video,
        "Audio" => FilterKind.Audio,
        "Protected" or "Protected / Encrypted" => FilterKind.Protected,
        "Folders" => FilterKind.Folders,
        "Document" => FilterKind.Document,
        "Picture" => FilterKind.Picture,
        _ => FilterKind.Everything,
    };

    private static string FilterLabel(FilterKind kind) => kind switch
    {
        FilterKind.Video => "Video",
        FilterKind.Audio => "Audio",
        FilterKind.Protected => "Protected",
        FilterKind.Folders => "Folders",
        FilterKind.Document => "Document",
        FilterKind.Picture => "Picture",
        _ => "Everything",
    };

    private void SyncFilterUi()
    {
        _syncingUi = true;
        try
        {
            FilterEverythingMenu.IsChecked = _filter == FilterKind.Everything;
            FilterVideoMenu.IsChecked = _filter == FilterKind.Video;
            FilterAudioMenu.IsChecked = _filter == FilterKind.Audio;
            FilterProtectedMenu.IsChecked = _filter == FilterKind.Protected;
            FilterFoldersMenu.IsChecked = _filter == FilterKind.Folders;
            FilterDocumentMenu.IsChecked = _filter == FilterKind.Document;
            FilterPictureMenu.IsChecked = _filter == FilterKind.Picture;
            var label = _filter == FilterKind.Protected ? "Protected / Encrypted" : FilterLabel(_filter);
            foreach (ComboBoxItem item in FilterCombo.Items)
            {
                if (string.Equals(item.Content?.ToString(), label, StringComparison.OrdinalIgnoreCase) ||
                    (_filter == FilterKind.Everything && item.Content?.ToString() == "Everything"))
                {
                    FilterCombo.SelectedItem = item;
                    break;
                }
            }
        }
        finally { _syncingUi = false; }
    }

    private void ApplyDashboard(bool open, bool persist)
    {
        _dashboardOpen = open;
        ViewDashboardMenu.IsChecked = open;
        DashboardToggle.Content = open ? "Hide Dashboard" : "Dashboard";
        PhonePanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        DashboardSplitter.Visibility = PhonePanel.Visibility;
        if (open)
        {
            if (RefuseUnsignedCheck != null) RefuseUnsignedCheck.IsChecked = _ui.RefuseUnsigned;
            RefreshTransferCounts();
        }
        if (persist) PersistUiSettings();
    }

    private void ApplyPreview(bool open)
    {
        PreviewPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        PreviewCol.MinWidth = open ? 180 : 0;
        PreviewCol.Width = open ? new GridLength(240) : new GridLength(0);
        PreviewSplitterCol.Width = open ? new GridLength(4) : new GridLength(0);
    }

    private void UpdateStatusCounts(List<LibraryItem> results)
    {
        var selected = ResultsList.SelectedItems.Count;
        if (selected > 0)
        {
            var bytes = ResultsList.SelectedItems.Cast<LibraryItem>().Sum(i => i.SizeBytes);
            IndexCountText.Text = $"{selected} selected ({new LibraryItem { SizeBytes = bytes }.SizeLabel})";
        }
        else
        {
            IndexCountText.Text = $"{results.Count:N0} objects";
        }
        UpdatePhonePills();
    }

    private void UpdatePhonePills()
    {
        var ready = _deviceRows.Count(r => r.IsReady);
        PhonePillText.Text = ready > 0 ? $"{ready} phone{(ready == 1 ? "" : "s")} ready" : "No phone";
        var pass = _deviceRows.Select(r => r.PassBadge).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b) && b.StartsWith("Pass:", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(pass))
        {
            PassPill.Visibility = Visibility.Visible;
            PassPillText.Text = pass;
        }
        else PassPill.Visibility = Visibility.Collapsed;
    }

    private void UpdatePreview(LibraryItem it)
    {
        if (!_ui.PreviewVisible) return;
        PreviewText.Text = $"{it.Name}\n{it.FilePath}\n{it.TypeLabel}\n{it.SizeLabel}\n{it.ModifiedLabel}";
        PreviewImage.Source = null;
        if (!string.IsNullOrWhiteSpace(it.PosterBase64))
        {
            try
            {
                var bytes = Convert.FromBase64String(it.PosterBase64);
                var bmp = new BitmapImage();
                using var ms = new MemoryStream(bytes);
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                PreviewImage.Source = bmp;
            }
            catch { }
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (e.Key == Key.F8) { ApplyDashboard(!_dashboardOpen, persist: true); e.Handled = true; }
        else if (e.Key == Key.F5) { MenuRefresh_Click(sender, e); e.Handled = true; }
        else if (e.Key == Key.F9) { _ = SendSelectionNow(); e.Handled = true; }
        else if (e.Key == Key.F && ctrl) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else if (e.Key == Key.C && ctrl && !shift && !SearchBox.IsKeyboardFocusWithin && ResultsList.SelectedItems.Count > 0)
        { CopySelectionFiles(); e.Handled = true; }
        else if (e.Key == Key.N && ctrl) { MenuNewWindow_Click(sender, e); e.Handled = true; }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocusWithin && !string.IsNullOrEmpty(SearchBox.Text))
        { SearchBox.Clear(); e.Handled = true; }
        else if (e.Key == Key.Enter && ctrl && shift) { _ = QueueAndSend(); e.Handled = true; }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Alt) != 0) { MenuProperties_Click(sender, e); e.Handled = true; }
    }

    private void DashboardToggle_Click(object sender, RoutedEventArgs e) => ApplyDashboard(!_dashboardOpen, persist: true);

    private void RefuseUnsigned_Click(object sender, RoutedEventArgs e)
    {
        _ui.RefuseUnsigned = RefuseUnsignedCheck.IsChecked == true;
        UiSettings.RefuseUnsignedPackages = _ui.RefuseUnsigned;
        _ui.Save();
        StatusText.Text = _ui.RefuseUnsigned
            ? "Unsigned old packages will be refused."
            : "Unsigned old packages stay sendable under Unassigned.";
    }
    private void ViewDashboard_Click(object sender, RoutedEventArgs e) => ApplyDashboard(ViewDashboardMenu.IsChecked, persist: true);

    private void ViewFilters_Click(object sender, RoutedEventArgs e)
    {
        FilterCombo.Visibility = ViewFiltersMenu.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        PersistUiSettings();
    }

    private void ViewPreview_Click(object sender, RoutedEventArgs e)
    {
        _ui.PreviewVisible = ViewPreviewMenu.IsChecked;
        ApplyPreview(_ui.PreviewVisible);
        if (ResultsList.SelectedItem is LibraryItem it) UpdatePreview(it);
        PersistUiSettings();
    }

    private void ViewStatus_Click(object sender, RoutedEventArgs e)
    {
        StatusBar.Visibility = ViewStatusMenu.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        PersistUiSettings();
    }

    private void SearchOption_Click(object sender, RoutedEventArgs e)
    {
        _searchOpt.MatchCase = MatchCaseMenu.IsChecked;
        _searchOpt.MatchWholeWord = MatchWholeWordMenu.IsChecked;
        _searchOpt.MatchPath = MatchPathMenu.IsChecked;
        _searchOpt.MatchDiacritics = MatchDiacriticsMenu.IsChecked;
        _searchOpt.EnableRegex = EnableRegexMenu.IsChecked;
        PersistUiSettings();
        ApplySearch();
    }

    private void FilterPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag }) SetFilter(ParseFilter(tag));
    }

    private void FilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // ComboBox selects its first item while XAML is still loading, before later
        // named controls exist. Ignore that event so startup cannot crash.
        if (!_windowReady || _syncingUi) return;
        if (FilterCombo.SelectedItem is ComboBoxItem item)
            SetFilter(ParseFilter(item.Content?.ToString()));
    }

    private void SortName_Click(object sender, RoutedEventArgs e) => SetSort(SortColumn.Name);
    private void SortPath_Click(object sender, RoutedEventArgs e) => SetSort(SortColumn.Path);
    private void SortSize_Click(object sender, RoutedEventArgs e) => SetSort(SortColumn.Size);
    private void SortModified_Click(object sender, RoutedEventArgs e) => SetSort(SortColumn.Modified);
    private void SortType_Click(object sender, RoutedEventArgs e) => SetSort(SortColumn.Type);

    private void SetSort(SortColumn col)
    {
        if (_sort == col) _sortDesc = !_sortDesc;
        else { _sort = col; _sortDesc = col is SortColumn.Size or SortColumn.Modified; }
        PersistUiSettings();
        ApplySearch(keepSelection: true);
    }

    private void MenuRefresh_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Rebuilding index…";
        Task.Run(() => { _index.FullRescan(); Dispatcher.BeginInvoke(() => ApplySearch(keepSelection: true)); });
    }

    private void MenuNewWindow_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch (Exception ex) { StatusText.Text = "Could not open a new window: " + ex.Message; }
    }

    private void MenuOpenPath_Click(object sender, RoutedEventArgs e)
    {
        var path = Views.AdminWindow.Prompt(this, "Open path:");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            path = path.Trim().Trim('"');
            if (Directory.Exists(path) || File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else StatusText.Text = "Path not found.";
        }
        catch (Exception ex) { StatusText.Text = "Could not open path: " + ex.Message; }
    }

    private void MenuCopyName_Click(object sender, RoutedEventArgs e)
    {
        var items = SelectedItems();
        if (items.Count == 0) return;
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, items.Select(i => i.Name)));
            StatusText.Text = $"Copied {items.Count} name(s).";
        }
        catch (Exception ex) { StatusText.Text = "Copy failed: " + ex.Message; }
    }

    private void MenuCopy_Click(object sender, RoutedEventArgs e) => CopySelectionFiles();
    private void MenuCut_Click(object sender, RoutedEventArgs e) => CopySelectionFiles();

    private void MenuPaste_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Paste in the destination folder or on the phone shown in Explorer (Ctrl+V).";
    }

    private void MenuOpenFileList_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "File list (*.txt;*.csv;*.efu)|*.txt;*.csv;*.efu|All files|*.*", Title = "Open File List" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var lines = File.ReadAllLines(dlg.FileName)
                .Select(l => l.Trim().Trim('"'))
                .Where(l => l.Length > 0 && (File.Exists(l) || Directory.Exists(l)))
                .ToList();
            StatusText.Text = lines.Count == 0
                ? "That file list has no paths X Seller can open."
                : $"File list: {lines.Count} path(s). First: {lines[0]}";
            if (lines.Count > 0)
            {
                _searchOpt.MatchPath = true;
                MatchPathMenu.IsChecked = true;
                SearchBox.Text = Path.GetFileName(lines[0].TrimEnd('\\', '/'));
            }
        }
        catch (Exception ex) { StatusText.Text = "Could not open file list: " + ex.Message; }
    }

    private void MenuDelete_Click(object sender, RoutedEventArgs e)
    {
        var items = SelectedItems();
        if (items.Count == 0) return;
        if (MessageBox.Show(this, $"Delete {items.Count} selected item(s) from disk?", "Delete",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var n = 0;
        foreach (var it in items)
        {
            try
            {
                if (it.IsFolder) Directory.Delete(it.FilePath, true);
                else File.Delete(it.FilePath);
                n++;
            }
            catch (Exception ex) { StatusText.Text = "Delete failed: " + ex.Message; }
        }
        StatusText.Text = $"Deleted {n} item(s).";
        MenuRefresh_Click(sender, e);
    }

    private void MenuRename_Click(object sender, RoutedEventArgs e)
    {
        if (ResultsList.SelectedItem is not LibraryItem it) return;
        var name = Views.AdminWindow.Prompt(this, "Rename:", false, it.Name);
        if (string.IsNullOrWhiteSpace(name) || name == it.Name) return;
        try
        {
            var dest = Path.Combine(it.Folder, name);
            if (it.IsFolder) Directory.Move(it.FilePath, dest);
            else File.Move(it.FilePath, dest);
            _undo.Push((dest, it.FilePath));
            StatusText.Text = "Renamed to " + name;
            MenuRefresh_Click(sender, e);
        }
        catch (Exception ex) { StatusText.Text = "Rename failed: " + ex.Message; }
    }

    private void MenuHelp_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(this,
            "Type to search file and folder names.\n" +
            "Search → Match Path also searches parent folders.\n\n" +
            "Select files, then:\n" +
            "  F9 or right-click Send to Phone\n" +
            "  Drag into a folder or a phone in Explorer\n" +
            "  Ctrl+C, then Ctrl+V in the destination\n\n" +
            "Plain files copy normally and are not counted.\n" +
            "Encrypted files need the phone connected. They are counted only after a successful transfer.\n" +
            "F8 shows the Shop Dashboard and encrypted transfer counts.",
            "X Seller Help", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private readonly Stack<(string From, string To)> _undo = new();
    private readonly List<string> _searchHistory = new();
    private ViewBase? _detailsView;

    private void RememberSearch(string query)
    {
        query = query.Trim();
        if (query.Length < 2) return;
        _searchHistory.RemoveAll(q => string.Equals(q, query, StringComparison.OrdinalIgnoreCase));
        _searchHistory.Insert(0, query);
        if (_searchHistory.Count > 15) _searchHistory.RemoveAt(_searchHistory.Count - 1);
        if (SearchHistoryMenu == null) return;
        SearchHistoryMenu.Items.Clear();
        foreach (var q in _searchHistory)
        {
            var item = new MenuItem { Header = q };
            item.Click += (_, _) => { SearchBox.Text = q; };
            SearchHistoryMenu.Items.Add(item);
        }
    }

    private void MenuCloseFileList_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        ResultsList.ItemsSource = null;
        _lastResults = new List<LibraryItem>();
        StatusText.Text = "File list closed.";
    }

    private void MenuPrint_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new System.Windows.Controls.PrintDialog();
        if (dlg.ShowDialog() != true) return;
        var text = string.Join(Environment.NewLine, _lastResults.Take(500).Select(i => i.Name + "\t" + i.FilePath));
        var doc = new System.Windows.Documents.FlowDocument(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run(text)));
        dlg.PrintDocument(((System.Windows.Documents.IDocumentPaginatorSource)doc).DocumentPaginator, "X Seller");
    }

    private void MenuUndo_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0) { StatusText.Text = "Nothing to undo."; return; }
        var (from, to) = _undo.Pop();
        try
        {
            if (Directory.Exists(from)) Directory.Move(from, to);
            else if (File.Exists(from)) File.Move(from, to);
            StatusText.Text = "Undo finished.";
            MenuRefresh_Click(sender, e);
        }
        catch (Exception ex) { StatusText.Text = "Undo failed: " + ex.Message; }
    }

    private void ViewDetails_Click(object sender, RoutedEventArgs e)
    {
        ViewDetailsMenu.IsChecked = true;
        ViewThumbMenu.IsChecked = false;
        ResultsList.ItemTemplate = null;
        ResultsList.ClearValue(ItemsControl.ItemsPanelProperty);
        if (_detailsView != null) ResultsList.View = _detailsView;
    }

    private void ThumbImage_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Image image) return;
        if (image.DataContext is not LibraryItem item) return;
        image.Source = ShellIcons.For(item);
        var path = item.FilePath;
        _ = Task.Run(() =>
        {
            var thumb = ShellThumbnails.Get(path);
            if (thumb == null) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (image.DataContext is LibraryItem current && current.FilePath == path)
                    image.Source = thumb;
            });
        });
    }

    private void ViewThumb_Click(object sender, RoutedEventArgs e)
    {
        _detailsView ??= ResultsList.View;
        ViewThumbMenu.IsChecked = true;
        ViewDetailsMenu.IsChecked = false;
        ResultsList.View = null;
        var panel = new FrameworkElementFactory(typeof(WrapPanel));
        ResultsList.ItemsPanel = new ItemsPanelTemplate(panel);
        var template = new DataTemplate(typeof(LibraryItem));
        var stack = new FrameworkElementFactory(typeof(StackPanel));
        stack.SetValue(FrameworkElement.WidthProperty, 88.0);
        stack.SetValue(FrameworkElement.MarginProperty, new Thickness(4));
        var image = new FrameworkElementFactory(typeof(System.Windows.Controls.Image));
        image.SetValue(FrameworkElement.WidthProperty, 64.0);
        image.SetValue(FrameworkElement.HeightProperty, 64.0);
        image.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(ThumbImage_Loaded));
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name"));
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        text.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
        stack.AppendChild(image);
        stack.AppendChild(text);
        template.VisualTree = stack;
        ResultsList.ItemTemplate = template;
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => FontSize = Math.Min(20, FontSize + 1);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => FontSize = Math.Max(10, FontSize - 1);
    private void WindowSmall_Click(object sender, RoutedEventArgs e) { WindowState = WindowState.Normal; Width = 800; Height = 560; }
    private void WindowMedium_Click(object sender, RoutedEventArgs e) { WindowState = WindowState.Normal; Width = 1024; Height = 700; }
    private void WindowLarge_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Maximized;

    private void MenuGoTo_Click(object sender, RoutedEventArgs e)
    {
        var path = Views.AdminWindow.Prompt(this, "Go to folder:");
        if (string.IsNullOrWhiteSpace(path)) return;
        _searchOpt.MatchPath = true;
        MatchPathMenu.IsChecked = true;
        SearchBox.Text = path.Trim().Trim('"');
    }

    private void MenuSearchSyntax_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(this,
            "Words are matched together. movie 2024 finds names that contain both.\n" +
            "* and ? are wildcards. *.mp4 matches names that end in .mp4.\n" +
            "Search → Match Path also searches parent folder names.\n" +
            "Search → Enable Regex treats the box as a regular expression.",
            "Search Syntax", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ViewOnTop_Click(object sender, RoutedEventArgs e)
    {
        Topmost = ViewOnTopMenu.IsChecked;
    }

    private void SortAsc_Click(object sender, RoutedEventArgs e)
    {
        _sortDesc = false;
        SortAscMenu.IsChecked = true;
        SortDescMenu.IsChecked = false;
        PersistUiSettings();
        ApplySearch(keepSelection: true);
    }

    private void SortDesc_Click(object sender, RoutedEventArgs e)
    {
        _sortDesc = true;
        SortAscMenu.IsChecked = false;
        SortDescMenu.IsChecked = true;
        PersistUiSettings();
        ApplySearch(keepSelection: true);
    }

    private void MenuSelectAll_Click(object sender, RoutedEventArgs e) => ResultsList.SelectAll();

    private void MenuInvertSelection_Click(object sender, RoutedEventArgs e)
    {
        var selected = ResultsList.SelectedItems.Cast<LibraryItem>().ToHashSet();
        ResultsList.SelectedItems.Clear();
        foreach (var it in _lastResults)
            if (!selected.Contains(it)) ResultsList.SelectedItems.Add(it);
    }

    private void MenuProperties_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in SelectedItems().Take(5))
        {
            try
            {
                Process.Start(new ProcessStartInfo(it.FilePath) { Verb = "properties", UseShellExecute = true });
            }
            catch
            {
                MessageBox.Show(this,
                    $"{it.Name}\n{it.FilePath}\n{it.TypeLabel}\n{it.SizeLabel}\n{it.ModifiedLabel}",
                    "Properties", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }

    private void MenuExport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv|Text (*.txt)|*.txt", FileName = "xseller-results.csv" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("Name,Path,Size,Date Modified,Type");
            foreach (var it in _lastResults)
                sb.AppendLine($"\"{it.Name.Replace("\"", "\"\"")}\",\"{it.FilePath.Replace("\"", "\"\"")}\",{it.SizeBytes},{it.ModifiedLabel},\"{it.TypeLabel}\"");
            File.WriteAllText(dlg.FileName, sb.ToString());
            StatusText.Text = $"Exported {_lastResults.Count} row(s).";
        }
        catch (Exception ex) { StatusText.Text = "Export failed: " + ex.Message; }
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuAbout_Click(object sender, RoutedEventArgs e)
    {
        var ver = UpdateChecker.Current;
        MessageBox.Show(this,
            $"X Seller {ver}\n\nDeveloped by 9 Multimedia and IT Solutions (Shamm Tesfalem), 07162947",
            "About X Seller", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuOptions_Click(object sender, RoutedEventArgs e)
    {
        var packs = PackRootsStore.Load();
        var win = Ui.Dialog("Shop Settings", 560, 420, this);
        var shop = new TextBox { Text = _shopName, Margin = new Thickness(0, 0, 0, 8) };
        var trailers = new TextBox { Text = packs.TrailersDir, Margin = new Thickness(0, 0, 0, 8) };
        var sport = new TextBox { Text = packs.SportDir, Margin = new Thickness(0, 0, 0, 8) };
        win.Content = Ui.Scroll(Ui.Stack(
            Ui.Text("Shop name"), shop,
            Ui.Text("Trailers folder (offline)"), trailers,
            Ui.Row(Ui.Button("Browse…", (_, _) =>
            {
                var d = new OpenFolderDialog { Title = "Trailers folder" };
                if (d.ShowDialog() == true) trailers.Text = d.FolderName;
            })),
            Ui.Text("Sport pack folder (sport-pack.json + highlights / reels)"), sport,
            Ui.Row(Ui.Button("Browse…", (_, _) =>
            {
                var d = new OpenFolderDialog { Title = "Sport pack folder" };
                if (d.ShowDialog() == true) sport.Text = d.FolderName;
            })),
            Ui.Text("Trailers and Sport Pack copy only when you click Sync Trailers & Sport Pack.", fg: Ui.Muted),
            Ui.Row(
                Ui.Button("Save", (_, _) =>
                {
                    var name = shop.Text.Trim();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        _shopName = name;
                        ShopNameText.Text = _shopName;
                        try { File.WriteAllText(_shopNamePath, _shopName); } catch { }
                        try { Accounts.Instance.Set("shop_name", _shopName); } catch { }
                    }
                    packs.TrailersDir = trailers.Text.Trim();
                    packs.SportDir = sport.Text.Trim();
                    PackRootsStore.Save(packs);
                    try { Directory.CreateDirectory(packs.TrailersDir); Directory.CreateDirectory(packs.SportDir); } catch { }
                    win.DialogResult = true;
                }, true),
                Ui.Button("Cancel", (_, _) => win.DialogResult = false))));
        win.ShowDialog();
    }

    private void MenuBackup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            BackupService.Run();
            var h = BackupService.GetHealth();
            StatusText.Text = "Backup: " + h.Summary;
        }
        catch (Exception ex) { StatusText.Text = "Backup failed: " + ex.Message; }
    }

    private void MenuSyncFeedback_Click(object sender, RoutedEventArgs e)
    {
        var n = 0;
        foreach (var r in _deviceRows.Where(r => r.MtpId != null && r.IsReady))
        {
            _ = Task.Run(() => SyncFeedbackFromPhone(r.MtpId!, r.DeviceId, r.Model, force: true));
            n++;
        }
        FeedbackStatusText.Text = n == 0
            ? "Ratings & feedback: no ready phone."
            : $"Ratings & feedback: syncing {n} phone(s)…";
        StatusText.Text = FeedbackStatusText.Text;
    }

    private async void MenuSyncPacks_Click(object sender, RoutedEventArgs e)
    {
        // Manual only — never invoked from USB plug-in, identity, or feedback sync.
        var roots = PackRootsStore.Load();
        var plan = PackSync.BuildPlan(roots.TrailersDir, roots.SportDir);
        StatusText.Text = "Sync Trailers & Sport Pack: " + plan.Summary;
        EnsureReadyPhonesTicked();
        var phones = _deviceRows.Where(r => r.IsReady && (r.IsChecked || !_deviceRows.Any(x => x.IsChecked && x.IsReady)))
            .Select(r => (r.Model, r.MtpId, r.AdbSerial)).ToList();
        if (phones.Count == 0)
        {
            StatusText.Text = "No ready phone. Plug in, unlock, and choose File transfer.";
            return;
        }
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressLabel.Text = "Copying Trailers & Sport Pack…";
        try
        {
            var result = await Task.Run(() => PackSync.SyncToPhones(_mtp, _adb, phones, plan, msg =>
                Dispatcher.BeginInvoke(() => { StatusText.Text = msg; ProgressLabel.Text = msg; })));
            StatusText.Text = result.Message;
        }
        catch (Exception ex) { StatusText.Text = "Pack sync failed: " + ex.Message; }
        finally { ProgressPanel.Visibility = Visibility.Collapsed; }
    }

    private void BookmarkAdd_Click(object sender, RoutedEventArgs e)
    {
        var path = ResultsList.SelectedItem is LibraryItem it
            ? (it.IsFolder ? it.FilePath : it.Folder)
            : null;
        if (string.IsNullOrWhiteSpace(path))
        {
            var d = new OpenFolderDialog { Title = "Bookmark a shop folder" };
            if (d.ShowDialog() != true) return;
            path = d.FolderName;
        }
        var name = Path.GetFileName(path.TrimEnd('\\', '/'));
        if (string.IsNullOrWhiteSpace(name)) name = path;
        if (_ui.Bookmarks.Any(b => string.Equals(b.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText.Text = "Already bookmarked.";
            return;
        }
        _ui.Bookmarks.Add(new UiSettings.ShopBookmark { Name = name, Path = path });
        PersistUiSettings();
        RebuildBookmarksMenu();
        StatusText.Text = "Bookmarked " + name;
    }

    private void BookmarkOrganize_Click(object sender, RoutedEventArgs e)
    {
        var win = Ui.Dialog("Organize Bookmarks", 520, 360, this);
        var list = new ListBox { MinHeight = 200 };
        void Reload()
        {
            list.Items.Clear();
            foreach (var b in _ui.Bookmarks) list.Items.Add(b.Name + "  —  " + b.Path);
        }
        Reload();
        win.Content = Ui.Scroll(Ui.Stack(list, Ui.Row(
            Ui.Button("Remove", (_, _) =>
            {
                if (list.SelectedIndex < 0) return;
                _ui.Bookmarks.RemoveAt(list.SelectedIndex);
                PersistUiSettings();
                Reload();
                RebuildBookmarksMenu();
            }),
            Ui.Button("Close", (_, _) => win.Close(), true))));
        win.ShowDialog();
    }

    private void RebuildBookmarksMenu()
    {
        while (BookmarksMenu.Items.Count > 3) BookmarksMenu.Items.RemoveAt(3);
        foreach (var b in _ui.Bookmarks)
        {
            var item = new MenuItem { Header = b.Name, Tag = b.Path, ToolTip = b.Path };
            item.Click += (_, _) =>
            {
                var path = item.Tag as string;
                if (string.IsNullOrWhiteSpace(path)) return;
                SearchBox.Text = "";
                _searchOpt.MatchPath = true;
                MatchPathMenu.IsChecked = true;
                SearchBox.Text = path;
            };
            BookmarksMenu.Items.Add(item);
        }
    }

    private async void MenuQueueAndSend_Click(object sender, RoutedEventArgs e) => await QueueAndSend();

    private async Task QueueAndSend()
    {
        QueueSelection();
        await SendSelectionNow();
    }

    private async Task SendSelectionNow()
    {
        EnsureReadyPhonesTicked();
        var items = SelectedItems().Where(i => !i.IsFolder).ToList();
        if (items.Count == 0 && _queue.Count > 0) items = _queue.Where(i => !i.IsFolder).ToList();
        await SendAsync(items);
    }

    private void EnsureReadyPhonesTicked()
    {
        if (_deviceRows.Any(r => r.IsChecked && r.IsReady)) return;
        foreach (var r in _deviceRows.Where(r => r.IsReady)) r.IsChecked = true;
    }
}
