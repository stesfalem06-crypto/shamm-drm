using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using XSeller.Models;
using XSeller.Services;


namespace XSeller;

public partial class MainWindow : Window
{
    private enum FilterKind { Everything, Video, Audio, Protected, Folders, Document, Picture }

    private readonly AdbService _adb = new();
    private readonly LedgerDatabase _ledger = new();
    private readonly TransferService _transfer;
    private readonly SettlementExporter _settlement;
    private readonly Closings _closings;
    private readonly Passes _passes;
    private readonly FamilyGroups _families;
    private readonly FeedbackStore _feedback;
    private readonly Dictionary<string, DateTime> _identityTried = new();
    private readonly Dictionary<string, DateTime> _feedbackTried = new();
    private readonly LibraryIndex _index = new();

    private readonly BatchSender _batch;
    private readonly MtpService _mtp = new();
    private List<MtpPhone> _mtpPhones = new();
    private readonly System.Collections.ObjectModel.ObservableCollection<DeviceRow> _deviceRows = new();
    private readonly List<LibraryItem> _queue = new();
    private FilterKind _filter = FilterKind.Everything;
    private string _shopName = "Shop";
    private SortColumn _sort = SortColumn.Name;
    private bool _sortDesc;
    private CancellationTokenSource? _searchCts;
    private bool _sending;
    private readonly UiSettings _ui = UiSettings.Load();
    private SearchOptions _searchOpt = new();
    private bool _dashboardOpen;
    private bool _windowReady;
    private bool _servicesStarted;
    private List<LibraryItem> _lastResults = new();

    private readonly string _shopNamePath = Path.Combine(FirstRunBootstrap.DocsRoot, "shopname.txt");

    public MainWindow()
    {
        try { InitializeComponent(); }
        catch (Exception ex)
        {
            StartupLog.Write(ex, "MainWindow XAML");
            throw;
        }
        _windowReady = true;
        StartupLog.Write("MainWindow XAML loaded");
        try
        {
        Accounts.Init(_ledger);
        BackupService.LogRestoreIfAny(_ledger);
        BackupService.StartPeriodic();
        _closings = new Closings(_ledger);
        _passes = new Passes(_ledger);
        _families = new FamilyGroups(_ledger);
        _feedback = new FeedbackStore(_ledger.DbPath);
        _passes.Changed += () => Dispatcher.BeginInvoke(() => { UpdatePassBadges(); RefreshDebt(); });
        _families.Changed += () => Dispatcher.BeginInvoke(UpdatePassBadges);
        var passTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        passTimer.Tick += (_, _) => UpdatePassBadges();
        passTimer.Start();
        Session.Changed += () => Dispatcher.BeginInvoke(UpdateUserUi);
        UpdateUserUi();
        _transfer = new TransferService(_adb, _ledger);
        _batch = new BatchSender(_adb, _mtp, _transfer);
        LoadShopName();
        _settlement = new SettlementExporter(_ledger, _shopName);
        ShopNameText.Text = _shopName;
        _searchOpt = _ui.Search?.Clone() ?? new SearchOptions();
        ApplyUiSettingsToMenus();
        RebuildBookmarksMenu();
        try { Accounts.Instance.Set("shop_name", _shopName); } catch { }

        // Ensure canonical Library/Plain folders always exist for drops even if removed from index.
        try { Directory.CreateDirectory(FirstRunBootstrap.LibraryDir); } catch { }
        try { Directory.CreateDirectory(FirstRunBootstrap.PlainDir); } catch { }

        // Persisted roots (seeds defaults on first run). Cache loads + rescan run in the background.
        _index.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            RefreshRootsList();
            ApplySearch(keepSelection: true);
        });
        try
        {
            _index.ScanEverything = LibraryRootsStore.LoadScanEverything();
            ScanEverythingCheck.IsChecked = _index.ScanEverything;
            RefreshRootsList();
            ApplyFilterFromSettings();
            RefreshDebt();
            // Collapsed on every launch. The shop opens it from the bottom Dashboard button.
            ApplyDashboard(false, persist: false);
            RefreshTransferCounts();
            DropStaging.CleanupUnwatched(_pendingArrivals.Where(p => !p.Counted).Select(p => p.StageDir));
            if (_pendingArrivals.Any(p => !p.Counted)) EnsureArrivalPoller();
        }
        catch (Exception ex) { StartupLog.Write(ex, "MainWindow settings"); }

        DevicesList.ItemsSource = _deviceRows;
        StatusText.Text = "Loading index… type to search instantly.";
        SourceInitialized += (_, _) => FitToWorkArea();
        SizeChanged += (_, _) => ApplyResponsive();
        Loaded += (_, _) =>
        {
            ApplyResponsive();
            StartBackgroundServices();
            if (Accounts.Instance.Enabled && !SignIn(allowCancel: false)) { Close(); return; }
            SearchBox.Focus(); Keyboard.Focus(SearchBox);
            Dispatcher.BeginInvoke(() => UpdateChecker.OfferIfNewer(this), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            try
            {
                var warn = Integrity.Warnings(_ledger, _closings);
                if (warn.Count > 0) StatusText.Text = "⚠ Tamper warning: " + warn[0] + (warn.Count > 1 ? $" (+{warn.Count - 1} more — see Admin dashboard)" : "");
            }
            catch (Exception ex) { StartupLog.Write(ex, "Integrity check"); }
        };
        SearchBox.PreviewKeyDown += SearchBox_PreviewKeyDown;
        Closed += (_, _) =>
        {
            PersistUiSettings();
            _usbTimer?.Stop(); _mtp.Dispose(); _adb.Dispose(); _index.Dispose();
        };
        StartupLog.Write("MainWindow constructor finished");
        }
        catch (Exception ex)
        {
            StartupLog.Write(ex, "MainWindow constructor");
            if (Environment.GetEnvironmentVariable("XSELLER_SMOKE") != "1")
            {
                try
                {
                    MessageBox.Show(
                        "X Seller could not finish starting.\n\n" + ex.Message +
                        "\n\nDetails were written to:\n" + StartupLog.PrimaryPath,
                        "X Seller", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch { }
            }
            throw;
        }
    }

    // ---------------------------------------------------------------- USB / WMI hints

    private System.Windows.Threading.DispatcherTimer? _usbTimer;
    private bool _usbScanBusy;

    private void StartUsbScan()
    {
        _usbTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _usbTimer.Tick += async (_, _) => await ScanUsbAsync();
        _usbTimer.Start();
        _ = ScanUsbAsync();
    }

    private List<ConnectedDevice> _adbDevices = new();
    private List<UsbPhoneDetector.PnpPhone> _pnpPhones = new();
    private bool _driverPromptedThisSession;

    private async Task ScanUsbAsync()
    {
        if (_usbScanBusy) return;
        _usbScanBusy = true;
        try
        {
            _pnpPhones = await Task.Run(UsbPhoneDetector.Scan);
            RebuildDeviceRows();
            var driverMissing = _pnpPhones.FirstOrDefault(p => p.State == UsbPhoneDetector.PnpPhoneState.DriverMissing);
            if (driverMissing != null && !_mtpPhones.Any(m => m.StorageReady) && !_driverPromptedThisSession && !DriverInstaller.Installed &&
                !DriverInstaller.AttemptedBefore && DriverInstaller.Bundled)
            {
                // Plug-and-play: first time a phone lacks a driver, install ours automatically (one UAC prompt).
                _driverPromptedThisSession = true;
                await InstallDriversAsync($"Installing USB driver for {driverMissing.Name} — click Yes on the Windows prompt…");
            }
        }
        catch (Exception ex) { AdbService.Log("usb scan error: " + ex.Message); }
        finally { _usbScanBusy = false; }
    }

    private async Task InstallDriversAsync(string message)
    {
        StatusText.Text = message;
        var ok = await Task.Run(DriverInstaller.InstallElevated);
        StatusText.Text = ok ? "Phone drivers installed. Re-plug the phone if it does not appear within a few seconds."
                             : DriverInstaller.Bundled ? "Driver install was cancelled or failed — click “Install phone drivers” to retry."
                                                       : "Driver files are missing from this X Seller folder — reinstall X Seller.";
        _adb.Refresh();
    }

    private async void InstallDrivers_Click(object sender, MouseButtonEventArgs e)
    {
        _driverPromptedThisSession = true;
        await InstallDriversAsync("Installing phone USB drivers — click Yes on the Windows prompt…");
    }

    private async void Diagnostics_Click(object sender, MouseButtonEventArgs e)
    {
        StatusText.Text = "Collecting diagnostics…";
        try
        {
            var text = await Task.Run(() => Diagnostics.Collect(_adb, _mtp));
            Directory.CreateDirectory(FirstRunBootstrap.DocsRoot);
            File.WriteAllText(Diagnostics.DiagPath, text);
            try { Clipboard.SetText(text); } catch { }
            StatusText.Text = $"Diagnostics copied to clipboard and saved to {Diagnostics.DiagPath} — send it to support.";
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{Diagnostics.DiagPath}\"") { UseShellExecute = true }); } catch { }
        }
        catch (Exception ex) { StatusText.Text = "Diagnostics failed: " + ex.Message; }
    }

    private void RefreshPhones_Click(object sender, MouseButtonEventArgs e)
    {
        AdbStatusText.Text = "adb: restarting server…";
        _adb.Refresh();
        _mtp.Trigger();
        _ = ScanUsbAsync();
    }

    // WM_DEVICECHANGE: react instantly to USB plug/unplug.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            if (System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle) is { } src)
                src.AddHook(WndProc);
        }
        catch (Exception ex) { AdbService.Log("WndProc hook failed: " + ex.Message); }
    }

    private DateTime _lastDevChange;
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_DEVICECHANGE = 0x0219;
        if (msg == WM_DEVICECHANGE && (DateTime.UtcNow - _lastDevChange).TotalMilliseconds > 300)
        {
            _lastDevChange = DateTime.UtcNow;
            AdbService.Log($"WM_DEVICECHANGE 0x{wParam.ToInt64():X}");
            _mtp.Trigger();
            _adb.TriggerPoll();
            Dispatcher.BeginInvoke(async () =>
            {
                await ScanUsbAsync();
                await Task.Delay(2000); // composite phones enumerate their interfaces in stages
                await ScanUsbAsync();
            });
        }
        return IntPtr.Zero;
    }

    // ---------------------------------------------------------------- scan everything / phone index

    private void ScanEverything_Click(object sender, RoutedEventArgs e)
    {
        var on = ScanEverythingCheck.IsChecked == true;
        _index.ScanEverything = on;
        if (on) foreach (var d in ShopDrives()) _index.AddRoot(d);
        LibraryRootsStore.SaveScanEverything(on, _index.Roots);
        RefreshRootsList();
        StatusText.Text = on
            ? "Scanning everything: all fixed drives, including hidden and system folders. Results appear as they are found."
            : "Back to normal scanning (hidden/system folders and C:\\Windows skipped unless you add them).";
        Task.Run(_index.FullRescan);
    }

    private void TryAddRoot(string? path, bool persist)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (_index.AddRoot(path) && persist) PersistRoots();
        }
        catch { }
    }

    private void PersistRoots()
    {
        try { LibraryRootsStore.Save(_index.Roots); }
        catch { /* disk full / ACL — index still works in-session */ }
    }

    private void RefreshRootsList()
    {
        var roots = _index.Roots.ToList();
        if (RootsList.Items.Count != roots.Count || !roots.SequenceEqual(RootsList.Items.Cast<object>().Select(o => o?.ToString() ?? "")))
            RootsList.ItemsSource = roots;
        var fixedDrives = ShopDrives();
        AllDrivesCheck.IsChecked = fixedDrives.Count > 0 &&
            fixedDrives.All(d => roots.Any(r => string.Equals(r, d, StringComparison.OrdinalIgnoreCase)));
    }

    private static List<string> ShopDrives()
    {
        try
        {
            return DriveInfo.GetDrives()
                .Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable)
                .Select(d => d.RootDirectory.FullName)
                .ToList();
        }
        catch { return new List<string>(); }
    }

    private void AllDrives_Click(object sender, RoutedEventArgs e)
    {
        var on = AllDrivesCheck.IsChecked == true;
        foreach (var d in ShopDrives())
        {
            if (on) _index.AddRoot(d);
            else _index.RemoveRoot(d);
        }
        PersistRoots();
        RefreshRootsList();
        StatusText.Text = on
            ? "Indexing fixed and removable drives in the background — results appear as they are found."
            : "Stopped indexing whole drives.";
    }

    private void LoadShopName()
    {
        try
        {
            if (File.Exists(_shopNamePath))
            {
                var s = File.ReadAllText(_shopNamePath).Trim();
                if (!string.IsNullOrWhiteSpace(s)) { _shopName = s; return; }
            }
            _shopName = Environment.MachineName;
            Directory.CreateDirectory(Path.GetDirectoryName(_shopNamePath)!);
            File.WriteAllText(_shopNamePath, _shopName);
        }
        catch { _shopName = "Shop"; }
    }

    private void StartBackgroundServices()
    {
        if (_servicesStarted) return;
        _servicesStarted = true;
        try
        {
            _index.Start(LibraryRootsStore.LoadOrSeed());
            RefreshRootsList();
            ApplySearch();
        }
        catch (Exception ex)
        {
            StartupLog.Write(ex, "Index start");
            StatusText.Text = "Index could not start. Search will retry after Refresh.";
        }
        try
        {
            _adb.DevicesChanged += devices => Dispatcher.BeginInvoke(() => OnDevices(devices));
            _adb.StatusChanged += st => Dispatcher.BeginInvoke(() => AdbStatusText.Text = st);
            AdbStatusText.Text = _adb.AdbPath == null ? "adb: not found" : $"adb: {_adb.AdbPath} | starting server…";
            _mtp.PhonesChanged += phones => Dispatcher.BeginInvoke(() =>
            {
                _mtpPhones = phones;
                RebuildDeviceRows();
                if (_pendingArrivals.Any(p => !p.Counted))
                {
                    _arrivalDelayMs = 2000;
                    EnsureArrivalPoller();
                }
            });
            _mtp.Start(2000);
            _adb.StartWatching(1000);
            StartUsbScan();
        }
        catch (Exception ex) { StartupLog.Write(ex, "Phone watchers"); }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_windowReady) return;
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text)
            ? Visibility.Visible : Visibility.Collapsed;
        _searchDebounce ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _searchDebounce.Stop();
        _searchDebounce.Tick -= SearchDebounce_Tick;
        _searchDebounce.Tick += SearchDebounce_Tick;
        _searchDebounce.Start();
    }

    // ---------------------------------------------------------------- responsive layout

    private void FitToWorkArea()
    {
        var wa = SystemParameters.WorkArea; // DIPs, current DPI aware
        if (wa.Width < 1300 || wa.Height < 820)
        {
            WindowState = WindowState.Maximized;
        }
        else
        {
            Width = Math.Min(wa.Width * 0.9, 1800);
            Height = Math.Min(wa.Height * 0.9, 1100);
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + (wa.Height - Height) / 2;
        }
        MinWidth = Math.Min(MinWidth, wa.Width);
        MinHeight = Math.Min(MinHeight, wa.Height);
    }

    private void ApplyResponsive()
    {
        ApplyDashboard(_dashboardOpen, persist: false);
        ApplyPreview(_ui.PreviewVisible);
    }

    private void PhonesToggle_Click(object sender, RoutedEventArgs e)
    {
        ApplyDashboard(!_dashboardOpen, persist: true);
    }

    private void PhoneDock_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Keep the phone list visible: secondary actions scroll instead of squeezing it.
        ActionsScroll.MaxHeight = Math.Max(90, PhoneDock.ActualHeight * 0.45);
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Everything-style: arrows/Enter jump from the search box into the results.
        if (e.Key == Key.Escape)
        {
            if (!string.IsNullOrEmpty(SearchBox.Text)) { SearchBox.Clear(); e.Handled = true; }
            return;
        }
        if (e.Key is Key.Down or Key.Enter && ResultsList.Items.Count > 0)
        {
            if (ResultsList.SelectedIndex < 0) ResultsList.SelectedIndex = 0;
            ResultsList.UpdateLayout();
            if (ResultsList.ItemContainerGenerator.ContainerFromIndex(ResultsList.SelectedIndex) is ListViewItem lvi)
                lvi.Focus();
            else ResultsList.Focus();
            if (e.Key == Key.Enter) QueueSelection();
            e.Handled = true;
        }
    }

    private System.Windows.Threading.DispatcherTimer? _searchDebounce;

    private void SearchDebounce_Tick(object? sender, EventArgs e)
    {
        _searchDebounce?.Stop();
        ApplySearch();
    }

    private Func<LibraryItem, bool>? CurrentFilter() => _filter switch
    {
        FilterKind.Protected => i => !i.IsFolder && (i.Kind == MediaKind.Protected || i.IsEncrypted),
        FilterKind.Video => i => !i.IsFolder && (i.Kind == MediaKind.Video || (i.IsEncrypted && !i.IsProtectedPdf)),
        FilterKind.Audio => i => !i.IsFolder && i.Kind == MediaKind.Audio,
        FilterKind.Folders => i => i.IsFolder,
        FilterKind.Document => i => LibraryIndex.IsDocument(i),
        FilterKind.Picture => i => !i.IsFolder && i.Kind == MediaKind.Image,
        _ => null,
    };

    /// <summary>Runs the search on a background thread; a newer keystroke cancels the older one.</summary>
    private async void ApplySearch(bool keepSelection = false)
    {
        if (!_windowReady || ResultsList == null || SearchBox == null) return;
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        var q = SearchBox.Text;
        var filter = CurrentFilter();
        var sort = _sort;
        var desc = _sortDesc;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        List<LibraryItem> results;
        try
        {
            var opt = _searchOpt.Clone();
            results = await Task.Run(() => _index.Search(q, filter, sort, desc, cts.Token, opt), cts.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { StatusText.Text = $"Search error: {ex.Message}"; return; }
        if (cts.IsCancellationRequested || !ReferenceEquals(cts, _searchCts)) return;
        sw.Stop();

        HashSet<string>? keep = null;
        if (keepSelection && ResultsList.SelectedItems.Count > 0)
            keep = ResultsList.SelectedItems.Cast<LibraryItem>().Select(i => i.FilePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _lastResults = results;
        ResultsList.ItemsSource = results;
        if (keep != null && keep.Count <= 2000)
        {
            foreach (var it in results)
                if (keep.Contains(it.FilePath)) ResultsList.SelectedItems.Add(it);
        }
        LibraryEmpty.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateStatusCounts(results);
        SearchFlagsText.Text = _searchOpt.StatusFlags(FilterLabel(_filter));
        RememberSearch(q);
        if (Environment.GetEnvironmentVariable("XSELLER_SMOKE") == "1")
        {
            try { File.AppendAllText(Path.Combine(FirstRunBootstrap.DocsRoot, "search-timing.txt"), $"{sw.Elapsed.TotalMilliseconds:F1} ms  hits={results.Count}  q={q}{Environment.NewLine}"); } catch { }
        }
        if (!_sending && StatusText.Text.StartsWith("Loading index"))
            StatusText.Text = _index.IsScanning ? "Loading index… type to search instantly." : $"Indexed {_index.Count:N0} items.";
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sending) return;
        if (ResultsList.SelectedItem is not LibraryItem it) return;
        var n = ResultsList.SelectedItems.Count;
        StatusText.Text = n == 1
            ? $"{it.Name}  ·  {it.FilePath}"
            : $"{n} selected  ·  {it.Name}  ·  {it.FilePath}";
        UpdateStatusCounts(_lastResults);
        UpdatePreview(it);
    }

    private void ResultsHeader_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader h || h.Tag is not string tag) return;
        if (!Enum.TryParse<SortColumn>(tag, out var col)) return;
        if (_sort == col) _sortDesc = !_sortDesc;
        else { _sort = col; _sortDesc = col is SortColumn.Size or SortColumn.Modified; }
        foreach (var c in ((GridView)ResultsList.View).Columns)
            if (c.Header is GridViewColumnHeader ch && ch.Tag is string t)
                ch.Content = HeaderText(t) + (t == tag ? (_sortDesc ? "  ▼" : "  ▲") : "");
        ApplySearch(keepSelection: true);
    }

    private static string HeaderText(string tag) => tag switch
    {
        "Modified" => "Date Modified",
        _ => tag,
    };

    // ---------------------------------------------------------------- results actions

    private List<LibraryItem> SelectedItems() =>
        ResultsList.SelectedItems.Cast<LibraryItem>().ToList();

    private void ResultsList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (e.Key == Key.F9) { _ = SendSelectionNow(); e.Handled = true; }
        else if (e.Key == Key.Enter && ctrl && shift) { _ = QueueAndSend(); e.Handled = true; }
        else if (e.Key == Key.Enter && ctrl) { OpenItems(SelectedItems()); e.Handled = true; }
        else if (e.Key == Key.Enter) { QueueSelection(); e.Handled = true; }
        else if (e.Key == Key.C && ctrl && shift) { CopyPaths(); e.Handled = true; }
        else if (e.Key == Key.C && ctrl) { CopySelectionFiles(); e.Handled = true; }
        else if (e.Key == Key.V && ctrl) { MenuPaste_Click(sender, e); e.Handled = true; }
        else if (e.Key == Key.A && ctrl) { ResultsList.SelectAll(); e.Handled = true; }
        else if (e.Key == Key.Escape || (e.Key == Key.F && ctrl)) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else if (!ctrl && e.Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or Key.Space or Key.Back)
        {
            // Typing anywhere goes back to the search box, like Everything.
            SearchBox.Focus();
            SearchBox.CaretIndex = SearchBox.Text.Length;
        }
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResultsList.SelectedItem is LibraryItem it) OpenItems(new List<LibraryItem> { it });
    }

    private void OpenItems(List<LibraryItem> items)
    {
        foreach (var it in items.Take(10))
        {
            try
            {
                if (it.IsFolder)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(it.FilePath) { UseShellExecute = true });
                    continue;
                }
                if (it.IsEncrypted)
                {
                    // Protected packages are not playable on the PC; show them in Explorer instead.
                    OpenFolder(it);
                    continue;
                }
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(it.FilePath) { UseShellExecute = true });
            }
            catch (Exception ex) { StatusText.Text = $"Could not open {it.Name}: {ex.Message}"; }
        }
    }

    private static void OpenFolder(LibraryItem it)
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{it.FilePath}\"")
        { UseShellExecute = true });
    }

    private void CopyPaths()
    {
        var items = SelectedItems();
        if (items.Count == 0) return;
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, items.Select(i => i.FilePath)));
            StatusText.Text = $"Copied {items.Count} path(s).";
        }
        catch (Exception ex) { StatusText.Text = $"Copy failed: {ex.Message}"; }
    }

    private void QueueSelection()
    {
        var added = 0;
        var skippedFolders = 0;
        foreach (var it in SelectedItems())
        {
            if (it.IsFolder) { skippedFolders++; continue; }
            if (_queue.Any(q => string.Equals(q.FilePath, it.FilePath, StringComparison.OrdinalIgnoreCase))) continue;
            _queue.Add(it);
            added++;
        }
        UpdateQueueText();
        StatusText.Text = added > 0 ? $"Added {added} file(s) to the send queue."
            : skippedFolders > 0 ? "Folders stay in the search results; queue a file inside the folder to send it."
            : "Already queued.";
    }

    private void UpdateQueueText()
    {
        if (_queue.Count == 0) { QueueText.Text = "Queue empty · Enter adds selection"; return; }
        var prot = _queue.Count(q => q.IsEncrypted);
        var bytes = _queue.Sum(q => q.SizeBytes);
        QueueText.Text = $"Queue: {_queue.Count} file(s) · {new LibraryItem { SizeBytes = bytes }.SizeLabel}"
                         + (prot > 0 ? $" · {prot} protected" : "");
    }

    private void ClearQueue_Click(object sender, MouseButtonEventArgs e)
    {
        _queue.Clear();
        UpdateQueueText();
    }

    private void MenuOpen_Click(object sender, RoutedEventArgs e) => OpenItems(SelectedItems());
    private void MenuOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in SelectedItems().Take(5))
        {
            try { OpenFolder(it); } catch (Exception ex) { StatusText.Text = $"Could not open folder: {ex.Message}"; }
        }
    }
    private void MenuCopyPath_Click(object sender, RoutedEventArgs e) => CopyPaths();
    private void MenuQueue_Click(object sender, RoutedEventArgs e) => QueueSelection();
    private async void MenuSend_Click(object sender, RoutedEventArgs e) => await SendSelectionNow();

    private void SetFilter(FilterKind kind)
    {
        _filter = kind;
        SyncFilterUi();
        ApplySearch();
        PersistUiSettings();
    }

    private void OnDevices(List<ConnectedDevice> devices)
    {
        _adbDevices = devices;
        RebuildDeviceRows();
        if (_pendingArrivals.Any(p => !p.Counted))
        {
            _arrivalDelayMs = 2000;
            EnsureArrivalPoller();
        }
    }

    /// <summary>
    /// Merge adb devices and Windows-PnP phones into the phone panel. A plugged phone
    /// always gets a row: adb state when adb sees it, otherwise the PnP state
    /// (Needs USB debugging / USB driver missing / Connecting…).
    /// </summary>
    private sealed class Wanted
    {
        public string Key = "";
        public string Model = "";
        public string State = "";
        public string? MtpId;
        public string? AdbSerial;
        public string Ledger = "";
        public string Transport = "";
    }

    private static bool SameSerial(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void RebuildDeviceRows()
    {
        var wanted = new List<Wanted>();
        // 1) MTP phones (primary, no USB debugging needed).
        foreach (var m in _mtpPhones)
        {
            var name = !string.IsNullOrWhiteSpace(m.Model) && !m.Name.Contains(m.Model, StringComparison.OrdinalIgnoreCase)
                ? $"{m.Name} ({m.Model})" : m.Name;
            wanted.Add(new Wanted
            {
                Key = "mtp:" + m.Id, Model = name, MtpId = m.Id,
                State = m.StorageReady ? "device" : "locked",
                Ledger = string.IsNullOrWhiteSpace(m.Serial) ? m.Id : m.Serial,
                Transport = "MTP",
            });
        }
        // 2) adb devices: merge into the MTP row with the same USB serial, else own row.
        foreach (var d in _adbDevices)
        {
            var match = wanted.FirstOrDefault(w => w.MtpId != null &&
                SameSerial(_mtpPhones.First(m => m.Id == w.MtpId).Serial, d.Serial));
            if (match == null && _mtpPhones.Count == 1 && _adbDevices.Count == 1 && wanted.Count == 1)
                match = wanted[0]; // one phone each way: same phone (serial formats can differ)
            if (match != null)
            {
                match.AdbSerial = d.Serial;
                if (d.State == "device") { match.State = "device"; match.Transport = match.Transport == "MTP" ? "MTP + ADB" : "ADB"; }
                continue;
            }
            wanted.Add(new Wanted { Key = d.Serial, Model = d.Model, State = d.State, AdbSerial = d.Serial, Ledger = d.Serial, Transport = "ADB" });
        }
        // 3) Windows PnP phones neither MTP nor adb can talk to (charge-only, locked, driver issue).
        // Rows that no PnP phone matches by serial; serial-less / differently formatted PnP phones pair with these.
        var unmatched = wanted.Count(w => !_pnpPhones.Any(p => SameSerial(p.Serial, w.Ledger) || SameSerial(p.Serial, w.AdbSerial)));
        foreach (var p in _pnpPhones)
        {
            if (wanted.Any(w => SameSerial(w.Ledger, p.Serial) || SameSerial(w.AdbSerial, p.Serial))) continue;
            if (unmatched > 0) { unmatched--; continue; }
            var state = p.State switch
            {
                UsbPhoneDetector.PnpPhoneState.DriverMissing => "driver-missing",
                UsbPhoneDetector.PnpPhoneState.AdbInterface => "adb-interface",
                _ => "charge-only",
            };
            wanted.Add(new Wanted { Key = p.Key, Model = p.Name, State = state, Ledger = p.Serial ?? p.Key, Transport = "USB" });
        }

        var seen = new HashSet<string>();
        foreach (var w in wanted)
        {
            if (!seen.Add(w.Key)) continue;
            var row = _deviceRows.FirstOrDefault(r => r.Serial == w.Key);
            if (row == null)
            {
                row = new DeviceRow(w.Key) { Model = w.Model, State = w.State };
                row.IsChecked = row.IsReady; // new ready phones are ticked by default
                _deviceRows.Add(row);
            }
            else
            {
                var wasReady = row.IsReady;
                row.Model = w.Model;
                row.State = w.State;
                if (!wasReady && row.IsReady && !row.Busy) row.IsChecked = true; // flipped to ready (unlocked / allowed)
            }
            row.MtpId = w.MtpId;
            row.AdbSerial = w.AdbSerial;
            row.LedgerSerial = w.Ledger;
            row.Transport = w.Transport;
            if (!row.IsReady && !row.Busy) row.IsChecked = false;
        }
        for (var i = _deviceRows.Count - 1; i >= 0; i--)
        {
            var row = _deviceRows[i];
            if (seen.Contains(row.Serial)) continue;
            if (row.Busy) { row.State = "disconnected"; continue; } // keep visible while its send winds down
            _deviceRows.RemoveAt(i);
        }

        ResolveIdentities();
        UpdatePassBadges();
        DevicesEmpty.Visibility = _deviceRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var ready = _deviceRows.Count(r => r.IsReady);
        var locked = _deviceRows.Count(r => r.State is "locked" or "charge-only" or "needs-debugging");
        var unauthorized = _deviceRows.Count(r => r.State is "unauthorized" or "adb-interface" or "no permissions");
        var driver = _deviceRows.Count(r => r.State == "driver-missing");
        UsbHintText.Visibility = Visibility.Collapsed;
        DeviceBanner.Visibility = Visibility.Visible;
        if (locked > 0)
            DeviceBanner.Text = "Phone detected — unlock it, pull down the notification bar, tap “USB” and choose “File transfer”. Tap Allow if asked.";
        else if (ready > 0)
            DeviceBanner.Text = $"{ready} phone(s) ready. Select files, press F9 to send, or Enter to queue.";
        else if (unauthorized > 0)
            DeviceBanner.Text = "Phone detected — unlock the screen and tap Allow. X Seller will connect automatically.";
        else if (driver > 0)
            DeviceBanner.Text = "Phone detected but Windows has no driver for it — click “Install phone drivers”, or switch the phone to File transfer.";
        else
            DeviceBanner.Visibility = Visibility.Collapsed;
        UpdatePhonePills();
    }

    private void RefreshDebt()
    {
        try
        {
            var p = _closings.Pending(_shopName);
            DebtText.Text = Views.Ui.Money(p.PlatformDue);
            DebtText.ToolTip = $"Since closing #{p.Number - 1}: {p.SalesCount} sale(s), revenue {Views.Ui.Money(p.Revenue)}. Settle with the platform agent via “Closing”.";
        }
        catch { DebtText.Text = "0"; }
    }

    // ---------------- accounts / admin / closing

    private void UpdateUserUi()
    {
        var on = Accounts.Instance.Enabled;
        UserButton.Content = on ? $"👤 {Session.UserName}{(Session.IsAdmin ? " (admin)" : "")}" : "👤 Accounts off";
        AdminButton.Visibility = Session.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        AdminMenu.Visibility = Session.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        SetPriceMenu.Visibility = Session.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        UserMenu.Content = on ? Session.UserName + (Session.IsAdmin ? " (admin)" : "") : "Accounts off";
    }

    private bool SignIn(bool allowCancel)
    {
        var u = Views.LoginWindow.Show(this, _shopName, allowCancel);
        if (u == null) return false;
        Session.SignIn(u);
        StatusText.Text = $"Signed in as {u.Name}.";
        return true;
    }

    private void UserButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = UserButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        MenuItem Item(string h, Action a) { var m = new MenuItem { Header = h }; m.Click += (_, _) => a(); menu.Items.Add(m); return m; }
        if (Accounts.Instance.Enabled)
        {
            Item("Switch user…", () => SignIn(allowCancel: true));
            Item("Log out", () =>
            {
                Session.SignOut();
                if (!SignIn(allowCancel: false)) Close();
            });
        }
        else
        {
            Item("Enable accounts (owner + employees)…", () =>
            {
                if (Accounts.Instance.ListUsers().Any(u => u.Role == UserRole.Admin && !u.Disabled))
                {
                    Accounts.Instance.Set("accounts_enabled", "1");
                    if (!SignIn(allowCancel: true)) { Accounts.Instance.DisableAccounts(); }
                }
                else
                {
                    var admin = Views.LoginWindow.EnableAccounts(this);
                    if (admin != null) Session.SignIn(admin);
                }
                UpdateUserUi();
            });
        }
        menu.IsOpen = true;
    }

    private void Admin_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.IsAdmin) { StatusText.Text = "Admin only."; return; }
        Views.AdminWindow.Show(this, _ledger, _closings, _shopName, () => Dispatcher.BeginInvoke(() => { RefreshDebt(); UpdateUserUi(); }));
        RefreshDebt();
    }

    private void Closing_Click(object sender, RoutedEventArgs e)
    {
        Views.ClosingWindow.Show(this, _closings, _ledger, _shopName, () => Dispatcher.BeginInvoke(RefreshDebt));
        RefreshDebt();
    }

    private void MenuSetPrice_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.IsAdmin) return;
        var items = SelectedItems().Where(i => !i.IsEncrypted && !i.IsFolder).ToList();
        if (items.Count == 0) { StatusText.Text = "Pick plain (unprotected) items — protected videos carry their own price."; return; }
        var cur = Prices.GetItem(items[0].FilePath);
        var ans = Views.AdminWindow.Prompt(this, $"Price for {items.Count} item(s) (empty = use the category price):", false, cur?.ToString() ?? "");
        if (ans == null) return;
        int? price = null;
        if (!string.IsNullOrWhiteSpace(ans))
        {
            if (!int.TryParse(ans.Trim(), out var v) || v < 0) { StatusText.Text = "Price must be a whole number ≥ 0."; return; }
            price = v;
        }
        foreach (var i in items) Prices.SetItem(i.FilePath, price);
        StatusText.Text = price == null ? "Per-item price cleared." : $"Price {price} set for {items.Count} item(s).";
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        var items = (_queue.Count > 0 ? _queue.ToList() : SelectedItems()).Where(i => !i.IsFolder).ToList();
        var fromQueue = _queue.Count > 0;
        if (await SendAsync(items) && fromQueue)
        {
            _queue.Clear();
            UpdateQueueText();
        }
    }

    /// <summary>Send files to every ticked ready phone, with per-phone/per-file progress.</summary>
    private async Task<bool> SendAsync(List<LibraryItem> items)
    {
        if (_sending) { StatusText.Text = "A send is already running."; return false; }
        if (items.Count == 0)
        {
            StatusText.Text = "Select files in the list (or queue them with Enter) first.";
            return false;
        }
        EnsureReadyPhonesTicked();
        var rows = _deviceRows.Where(r => r.IsChecked && r.IsReady).ToList();
        if (rows.Count == 0)
        {
            StatusText.Text = _deviceRows.Any(r => r.State is "locked" or "charge-only" or "unauthorized")
                ? "Phone not ready — unlock it and choose File transfer (tap Allow if asked)."
                : "Tick at least one ready phone. Plug the phone in, unlock it and choose File transfer.";
            return false;
        }
        var devices = rows.Select(r => new SendTarget(r.Serial, r.Model, r.MtpId, r.AdbSerial,
            string.IsNullOrWhiteSpace(r.LedgerSerial) ? r.Serial : r.LedgerSerial)).ToList();
        var bySerial = rows.ToDictionary(r => r.Serial);
        foreach (var r in rows)
        {
            if (r.MtpId == null) continue;
            var mtpId = r.MtpId; var deviceId = r.DeviceId; var model = r.Model;
            _ = Task.Run(() => SyncFeedbackFromPhone(mtpId, deviceId, model, force: true));
        }

        _sending = true;
        SendButton.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressLabel.Text = $"Sending {items.Count} file(s) to {devices.Count} phone(s)…";
        StatusText.Text = ProgressLabel.Text;
        foreach (var r in rows) { r.Busy = true; r.Progress = 0; r.ProgressText = "Queued"; }

        var progress = new Progress<SendProgress>(p =>
        {
            if (!bySerial.TryGetValue(p.Serial, out var row)) return;
            row.ProgressText = p.Status;
            row.Progress = p.FileCount == 0 ? 100 : 100.0 * Math.Min(p.FileCount, p.FileIndex + p.FileFraction) / p.FileCount;
        });
        try
        {
            var results = await _batch.SendAsync(items, devices, progress, CancellationToken.None);
            var sent = results.Sum(r => r.Sent);
            var failed = results.Sum(r => r.Failed);
            var already = results.Sum(r => r.Already);
            var dropped = results.Where(r => r.Disconnected).Select(r => r.Model).ToList();
            StatusText.Text = already > 0 && sent == already && failed == 0
                ? "Already on this phone, not counted again."
                : $"Sent {sent} file transfer(s) to {results.Length} phone(s)"
                  + (already > 0 ? $" · {already} already on this phone, not counted again" : "")
                  + (failed > 0 ? $" · {failed} failed" : "")
                  + (dropped.Count > 0 ? $" · disconnected: {string.Join(", ", dropped)}" : "") + ".";
            if (items.Any(i => i.IsEncrypted)) { RefreshDebt(); RefreshTransferCounts(); }
            return failed == 0 && dropped.Count == 0;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Send failed: {ex.Message}";
            return false;
        }
        finally
        {
            foreach (var r in rows) { r.Busy = false; }
            _sending = false;
            ProgressPanel.Visibility = Visibility.Collapsed;
            SendButton.IsEnabled = true;
            RebuildDeviceRows();
        }
    }


    private void CopyUsb_Click(object sender, RoutedEventArgs e)
    {
        if (ResultsList.SelectedItem is not LibraryItem item)
        {
            StatusText.Text = "Select a file first.";
            return;
        }
        if (item.IsFolder)
        {
            StatusText.Text = "Select a file, not a folder.";
            return;
        }
        var wpf = new Microsoft.Win32.OpenFolderDialog { Title = "Select USB drive or folder" };
        if (wpf.ShowDialog() != true) return;
        try
        {
            if (item.IsEncrypted)
            {
                var phone = ChooseBoundPhone();
                _transfer.WriteBoundPackage(item, phone.Fingerprint, wpf.FolderName, phone.Model);
                var counted = _transfer.RecordProtectedTransfer(item, phone.Serial, phone.Model, phone.Fingerprint);
                RefreshDebt();
                RefreshTransferCounts();
                StatusText.Text = counted
                    ? $"Copied encrypted package for {phone.Model} to {wpf.FolderName}."
                    : "Already on this phone, not counted again.";
            }
            else
            {
                _transfer.CopyToFolder(item, wpf.FolderName);
                StatusText.Text = $"Copied open file to {wpf.FolderName}.";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Copy failed: {ex.Message}";
        }
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Add folder to search index" };
        if (dlg.ShowDialog() != true) return;
        var before = _index.Roots.Count;
        TryAddRoot(dlg.FolderName, persist: true);
        RefreshRootsList();
        if (_index.Roots.Count == before)
            StatusText.Text = $"Already indexing {dlg.FolderName}.";
        else
            StatusText.Text = $"Indexing {dlg.FolderName}… {_index.Count} files in index.";
    }

    private void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if (RootsList.SelectedItem is not string path)
        {
            StatusText.Text = "Select a media folder in the list to remove.";
            return;
        }
        if (!_index.RemoveRoot(path))
        {
            StatusText.Text = "Could not remove that folder.";
            return;
        }
        PersistRoots();
        RefreshRootsList();
        StatusText.Text = $"Removed folder from index: {path}";
    }

    private void ExportForAgent_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select USB drive for ledger export" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var path = _settlement.ExportForAgent(dlg.FolderName);
            StatusText.Text = $"Exported ledger: {Path.GetFileName(path)}";
        }
        catch (Exception ex) { StatusText.Text = $"Export failed: {ex.Message}"; }
    }

    private void ImportSettlement_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Settlement (*.shammack)|*.shammack",
            Title = "Import settlement acknowledgment"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var n = _settlement.ApplySettlementAck(dlg.FileName);
            RefreshDebt();
            StatusText.Text = $"Settlement applied: {n} sale(s) marked paid.";
        }
        catch (Exception ex) { StatusText.Text = $"Import failed: {ex.Message}"; }
    }

    // ---------------- weekly pass

    /// <summary>Read each ready phone's Xama deviceId in the background (MTP xama-device.json, else adb), then show its pass
    /// badge and (re)write the display-only pass file on the phone — i.e. on every plug-in.</summary>
    private void ResolveIdentities()
    {
        foreach (var row in _deviceRows)
        {
            if (!row.IsReady || row.DeviceId != null || row.IdentityPending) continue;
            if (_identityTried.TryGetValue(row.Serial, out var t) && DateTime.UtcNow - t < TimeSpan.FromSeconds(20)) continue;
            _identityTried[row.Serial] = DateTime.UtcNow;
            row.IdentityPending = true;
            var mtpId = row.MtpId; var adb = row.AdbSerial;
            Task.Run(() =>
            {
                string? id = null;
                try
                {
                    if (mtpId != null && _mtp.IsReady(mtpId) && _mtp.ReadDeviceFile(mtpId) is { } f)
                        id = Convert.ToHexString(MtpService.FingerprintFrom(f)).ToLowerInvariant();
                    else if (adb != null)
                        id = Convert.ToHexString(_adb.GetHardwareFingerprint(adb)).ToLowerInvariant();
                }
                catch (Exception ex) { AdbService.Log("pass identity: " + ex.Message); }
                if (id != null && mtpId != null)
                {
                    _passes.WriteToPhone(_mtp, mtpId, id, _shopName);
                    FamilyGroups.Instance?.WriteToPhone(_mtp, mtpId, id, _shopName);
                    SyncFeedbackFromPhone(mtpId, id, row.Model);
                }
                else if (mtpId != null)
                {
                    SyncFeedbackFromPhone(mtpId, id, row.Model);
                }
                Dispatcher.BeginInvoke(() =>
                {
                    row.IdentityPending = false;
                    row.DeviceId = id;
                    UpdatePassBadges();
                });
            });
        }
    }

    /// <summary>Pull ratings/comments from a ready phone. Missing file never blocks a transfer.</summary>
    private void SyncFeedbackFromPhone(string mtpId, string? deviceId, string? model, bool force = false)
    {
        if (!force && _feedbackTried.TryGetValue(mtpId, out var t) && DateTime.UtcNow - t < TimeSpan.FromSeconds(25))
            return;
        _feedbackTried[mtpId] = DateTime.UtcNow;
        try
        {
            var result = FeedbackSync.FromMtp(_mtp, mtpId, _feedback, deviceId, model);
            if (!result.Found) return;
            Dispatcher.BeginInvoke(() =>
            {
                FeedbackStatusText.Text = "Ratings & feedback: " + result.Message;
                if (result.Counts != null && (result.Counts.RatingsUpserted > 0 || result.Counts.CommentsInserted > 0))
                    StatusText.Text = result.Message;
            });
        }
        catch (Exception ex) { AdbService.Log("feedback sync: " + ex.Message); }
    }

    private static readonly SolidColorBrush PassBrushGreen = FreezeBrush(0x1E, 0x7E, 0x34);
    private static readonly SolidColorBrush PassBrushAmber = FreezeBrush(0xB2, 0x6A, 0x00);
    private static readonly SolidColorBrush PassBrushRed = FreezeBrush(0xC6, 0x28, 0x28);
    private static readonly SolidColorBrush PassBrushGrey = FreezeBrush(0x5A, 0x5A, 0x66);
    private static SolidColorBrush FreezeBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private void UpdatePassBadges()
    {
        var now = _passes.Now();
        foreach (var row in _deviceRows)
        {
            if (row.DeviceId == null)
            {
                row.PassBadge = row.IsReady && !row.IdentityPending && _identityTried.ContainsKey(row.Serial) ? "No pass" : "";
                row.PassColor = PassBrushGrey;
                row.PassDetail = row.PassBadge == "" ? "" : "open Xama once to identify";
                continue;
            }
            var a = _passes.ActiveFor(row.DeviceId);
            if (a != null)
            {
                var d = a.DaysLeft(now);
                row.PassBadge = $"Pass: {d} day{(d == 1 ? "" : "s")} left";
                row.PassColor = d <= 1 ? PassBrushAmber : PassBrushGreen;
                row.PassDetail = $"Phones {a.ActivePhones.Count()}/{Passes.MaxPhones} · until {a.ExpiresUtc.ToLocalTime():ddd dd MMM HH:mm}";
            }
            else if (_passes.LatestFor(row.DeviceId) is { } old)
            {
                row.PassBadge = "Pass expired";
                row.PassColor = PassBrushRed;
                row.PassDetail = $"ended {old.ExpiresUtc.ToLocalTime():ddd dd MMM HH:mm}";
            }
            else
            {
                row.PassBadge = "No pass";
                row.PassColor = PassBrushGrey;
                row.PassDetail = "";
            }
        }
        UpdatePhonePills();
    }

    private List<Views.ConnectedPhone> IdentifiedPhones() =>
        _deviceRows.Where(r => r.DeviceId != null).Select(r => new Views.ConnectedPhone(r.DeviceId!, r.Model, r.MtpId)).ToList();

    private void WeeklyPass_Click(object sender, RoutedEventArgs e)
    {
        var pre = _deviceRows.FirstOrDefault(r => r.IsChecked && r.DeviceId != null)?.DeviceId;
        if (!_deviceRows.Any(r => r.DeviceId != null))
            StatusText.Text = "No identified phone yet — plug in (File transfer) and open Xama once; you can still view the passes list.";
        void RefreshNow()
        {
            UpdatePassBadges();
            RefreshDebt();
        }
        Views.PassWindow.Show(this, _passes, IdentifiedPhones, pre, pass =>
        {
            // Write the display-only pass file immediately (blocking a short moment so the phone shows it).
            foreach (var r in _deviceRows.Where(r => r.MtpId != null && r.DeviceId != null && pass.Phones.Any(p => p.DeviceId == r.DeviceId)).ToList())
            {
                var mtpId = r.MtpId!; var id = r.DeviceId!;
                try { _passes.WriteToPhone(_mtp, mtpId, id, _shopName); }
                catch (Exception ex) { AdbService.Log("pass file immediate write: " + ex.Message); }
            }
            RefreshNow();
        }, refreshUi: RefreshNow);
        RefreshNow();
    }

    private void FamilyGroup_Click(object sender, RoutedEventArgs e)
    {
        var pre = _deviceRows.FirstOrDefault(r => r.IsChecked && r.DeviceId != null)?.DeviceId;
        Views.FamilyWindow.Show(this, _families, _passes, IdentifiedPhones, pre, _shopName, g =>
        {
            if (g == null) return;
            foreach (var r in _deviceRows.Where(r => r.MtpId != null && r.DeviceId != null && g.Phones.Any(p => p.DeviceId == r.DeviceId)).ToList())
            {
                try { _families.WriteToPhone(_mtp, r.MtpId!, r.DeviceId!, _shopName); }
                catch (Exception ex) { AdbService.Log("family file: " + ex.Message); }
            }
            UpdatePassBadges();
        });
    }
}
