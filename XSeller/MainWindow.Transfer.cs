using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using XSeller.Models;
using XSeller.Services;
using XSeller.Views;

namespace XSeller;

public partial class MainWindow
{
    private Point _dragStart;
    private bool _dragArmed;
    private bool _staging;

    private sealed class BoundPhone
    {
        public byte[] Fingerprint = [];
        public string Serial = "";
        public string Model = "";
        public string? MtpId;
        public string? AdbSerial;
    }

    private sealed class StagedDrop
    {
        public string[] Paths = [];
        public List<LibraryItem> Encrypted = new();
        public BoundPhone? Phone;
        public string? StageDir;
        public Dictionary<string, string> BaselineKeys = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly List<PhoneArrival.Pending> _pendingArrivals = PhoneArrival.Load();
    private int _arrivalPollBusy;
    private int _arrivalDelayMs = 2000;

    private void RefreshTransferCounts()
    {
        if (TransferTotalText == null) return;
        try
        {
            var stats = _ledger.GetProtectedTransferStats();
            TransferTotalText.Text = "All time: " + stats.AllTime.ToString("N0");
            TransferTodayText.Text = "Today: " + stats.Today.ToString("N0");
            var report = _ledger.GetDistributorReport();
            TransferPerFileText.Text = report.Nakfa.ToString("N0") + " Nakfa owed";
            if (DistributorStats != null)
            {
                DistributorStats.ItemsSource = report.Distributors.Select(d =>
                    d.Name + "  ·  " + d.Total + " total  ·  " + d.Today + " today  ·  " + d.Nakfa + " Nakfa" +
                    (d.Movies.Count == 0 ? "" : "\n    " + string.Join("\n    ", d.Movies.Take(6).Select(m => m.Title + "  ×" + m.Transfers + "  " + m.Nakfa + " Nakfa")))
                ).ToList();
            }
            if (DebtText != null) DebtText.Text = report.Nakfa.ToString("N0") + " Nakfa";
        }
        catch (Exception ex)
        {
            TransferPerFileText.Text = "Could not read transfer counts: " + ex.Message;
        }
    }

    private void ResultsList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragArmed = true;
    }

    private void ResultsList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed || _staging) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _dragArmed = false;
        if (ResultsList.SelectedItems.Count == 0) return;
        _ = StartFileDragAsync();
    }

    private async Task StartFileDragAsync()
    {
        StagedDrop staged;
        try { staged = await StageSelectionAsync(); }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            return;
        }
        if (staged.Paths.Length == 0) return;

        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, staged.Paths);
        DragDropEffects effect;
        try { effect = DragDrop.DoDragDrop(ResultsList, data, DragDropEffects.Copy); }
        catch (Exception ex)
        {
            StatusText.Text = "Drag failed: " + ex.Message;
            return;
        }

        if (effect == DragDropEffects.None)
        {
            StatusText.Text = "Drag cancelled. Nothing was counted.";
            return;
        }

        // An accepted drop is not a finished copy. Count only after the package
        // is actually on the bound phone.
        BeginArrivalWatch(staged, "Dropped");
    }

    private async void CopySelectionFiles()
    {
        if (SearchBox.IsKeyboardFocusWithin) return;
        StagedDrop staged;
        try { staged = await StageSelectionAsync(); }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            return;
        }
        if (staged.Paths.Length == 0)
        {
            StatusText.Text = "Select files or folders to copy.";
            return;
        }

        // A normal file-drop list, so Explorer and phones can paste ordinary files.
        // Reading the clipboard does not count. The encrypted count waits until
        // the package is found on the bound phone.
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, staged.Paths);
        try
        {
            Clipboard.SetDataObject(data, true);
            var enc = staged.Encrypted.Count;
            StatusText.Text = enc > 0
                ? $"Copied {staged.Paths.Length} item(s) for {staged.Phone?.Model}. Paste onto that phone. Encrypted files count only after the package is on the phone."
                : $"Copied {staged.Paths.Length} item(s). Paste into the destination folder.";
            if (enc > 0) BeginArrivalWatch(staged, "Pasted");
        }
        catch (Exception ex) { StatusText.Text = "Copy failed: " + ex.Message; }
    }

    private void BeginArrivalWatch(StagedDrop staged, string verb)
    {
        if (staged.Encrypted.Count == 0 || staged.Phone == null || string.IsNullOrWhiteSpace(staged.StageDir))
        {
            StatusText.Text = $"{verb} {staged.Paths.Length} item(s).";
            return;
        }

        var added = 0;
        foreach (var item in staged.Encrypted)
        {
            // One pending watch per phone and file. A second copy of the same file
            // waits until the first watch finishes, so it cannot be counted twice.
            var fpHex = Convert.ToHexString(staged.Phone.Fingerprint);
            if (_transfer.AlreadyCounted(item.Id, fpHex))
                continue;
            if (_pendingArrivals.Any(p => !p.Counted &&
                    string.Equals(p.FingerprintHex, fpHex, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(p.VideoId, item.Id, StringComparison.OrdinalIgnoreCase)))
                continue;

            var expect = PhoneArrival.FromStage(staged.StageDir!, item.Id);
            staged.BaselineKeys.TryGetValue(item.Id, out var baseline);
            _pendingArrivals.Add(new PhoneArrival.Pending
            {
                Id = Guid.NewGuid().ToString("N"),
                VideoId = item.Id,
                Title = item.Title,
                PhoneSerial = staged.Phone.Serial,
                PhoneModel = staged.Phone.Model,
                MtpId = staged.Phone.MtpId,
                AdbSerial = staged.Phone.AdbSerial,
                FingerprintHex = Convert.ToHexString(staged.Phone.Fingerprint),
                VidSize = expect.Vid,
                KeySize = expect.Key,
                MetaSize = expect.Meta,
                BaselineKeyHex = baseline ?? "",
                KeySha256 = PhoneArrival.Sha256File(staged.StageDir!, item.Id),
                StageDir = staged.StageDir!,
                StartedUtc = DateTime.UtcNow,
                TokenPrice = item.TokenPrice,
                DistributorCode = item.DistributorCode,
                PriceTier = item.PriceTier,
                MetaPath = item.MetaPath,
            });
            added++;
        }
        PhoneArrival.Save(_pendingArrivals);
        if (added == 0)
        {
            StatusText.Text = "Already on this phone, not counted again.";
            return;
        }
        StatusText.Text = $"{verb}. Waiting until each encrypted package is on {staged.Phone.Model}…";
        EnsureArrivalPoller();
    }

    private void EnsureArrivalPoller()
    {
        if (Interlocked.CompareExchange(ref _arrivalPollBusy, 1, 0) != 0) return;
        _ = Task.Run(ArrivalPollLoop);
    }

    private async Task ArrivalPollLoop()
    {
        try
        {
            while (_pendingArrivals.Any(p => !p.Counted))
            {
                var countedNow = new List<PhoneArrival.Pending>();
                var open = _pendingArrivals.Where(p => !p.Counted).ToList();
                RefreshPendingPhones(open);
                ScanArrivalFolders(open);
                ScanAdbFolders(open);
                foreach (var pending in open)
                {
                    try
                    {
                        if (!pending.Counted && !PhoneArrival.Arrived(_mtp, _adb, pending) && !_scanHits.Contains(pending.Id)) continue;
                        pending.Counted = true;
                        countedNow.Add(pending);
                    }
                    catch (Exception ex) { AdbService.Log("arrival poll: " + ex.Message); }
                }
                if (countedNow.Count > 0)
                {
                    PhoneArrival.Save(_pendingArrivals);
                    Dispatcher.BeginInvoke(() =>
                    {
                        foreach (var pending in countedNow)
                            RecordArrived(pending);
                    });
                    _arrivalDelayMs = 2000;
                }
                else
                {
                    _arrivalDelayMs = Math.Min(8000, _arrivalDelayMs + 1000);
                }
                DropStaging.CleanupUnwatched(_pendingArrivals.Where(p => !p.Counted).Select(p => p.StageDir));
                await Task.Delay(_arrivalDelayMs);
            }
        }
        finally { Interlocked.Exchange(ref _arrivalPollBusy, 0); }
    }

    private void RefreshPendingPhones(List<PhoneArrival.Pending> open)
    {
        List<(string Serial, string Ledger, string? MtpId, string? AdbSerial)> rows = [];
        Dispatcher.Invoke(() =>
        {
            rows = _deviceRows.Select(r => (r.Serial, r.LedgerSerial, r.MtpId, r.AdbSerial)).ToList();
        });
        foreach (var pending in open)
        {
            var row = rows.FirstOrDefault(r =>
                string.Equals(r.Ledger, pending.PhoneSerial, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.Serial, pending.PhoneSerial, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.AdbSerial, pending.AdbSerial, StringComparison.OrdinalIgnoreCase));
            if (row.Serial == null && row.Ledger == null) continue;
            if (!string.IsNullOrWhiteSpace(row.MtpId)) pending.MtpId = row.MtpId;
            if (!string.IsNullOrWhiteSpace(row.AdbSerial)) pending.AdbSerial = row.AdbSerial;
        }
    }

    private void ScanAdbFolders(List<PhoneArrival.Pending> open)
    {
        foreach (var group in open.GroupBy(p => p.AdbSerial ?? ""))
        {
            if (string.IsNullOrWhiteSpace(group.Key)) continue;
            string listing;
            try
            {
                listing = _adb.Run($"-s {group.Key} shell find /sdcard /storage -maxdepth 3 -name \"*.shammvid\"", 12_000);
            }
            catch (Exception ex) { AdbService.Log("adb scan: " + ex.Message); continue; }

            foreach (var line in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (line.Contains("/Android/", StringComparison.OrdinalIgnoreCase)) continue;
                var slash = line.LastIndexOf('/');
                if (slash < 0) continue;
                var name = line[(slash + 1)..];
                if (!name.EndsWith(".shammvid", StringComparison.OrdinalIgnoreCase)) continue;
                var videoId = name[..^".shammvid".Length];
                var dir = line[..slash];
                foreach (var pending in group.Where(p => string.Equals(p.VideoId, videoId, StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        if (AdbSize(pending, dir + "/" + videoId + ".shammvid") != pending.VidSize) continue;
                        if (AdbSize(pending, dir + "/" + videoId + ".shammkey") != pending.KeySize) continue;
                        if (AdbSize(pending, dir + "/" + videoId + ".shammmeta") != pending.MetaSize) continue;
                        if (pending.BaselineKeyHex.Length == 0) { _scanHits.Add(pending.Id); continue; }
                        var key = _adb.Run($"-s {pending.AdbSerial} shell xxd -p \"{dir}/{videoId}.shammkey\"", 8_000)
                            .Replace("\n", "").Replace("\r", "").Trim();
                        if (key.Length >= 16 && !string.Equals(key, pending.BaselineKeyHex, StringComparison.OrdinalIgnoreCase))
                            _scanHits.Add(pending.Id);
                    }
                    catch { }
                }
            }
        }
    }

    private long AdbSize(PhoneArrival.Pending pending, string remote)
    {
        var text = _adb.Run($"-s {pending.AdbSerial} shell stat -c %s \"{remote}\"", 8_000).Trim();
        return long.TryParse(text, out var n) ? n : -1;
    }

    private readonly HashSet<string> _scanHits = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Queue<(string Dir, int Depth)>> _scanQueues = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Visit a few folders per poll: each storage root and two levels of user folders.</summary>
    private void ScanArrivalFolders(List<PhoneArrival.Pending> open)
    {
        foreach (var group in open.GroupBy(p => p.MtpId ?? ""))
        {
            if (string.IsNullOrWhiteSpace(group.Key) || !_mtp.IsReady(group.Key)) continue;
            if (!_scanQueues.TryGetValue(group.Key, out var queue) || queue.Count == 0)
            {
                queue = new Queue<(string Dir, int Depth)>();
                try
                {
                    foreach (var root in _mtp.StorageRoots(group.Key))
                        queue.Enqueue((root, 0));
                }
                catch (Exception ex) { AdbService.Log("arrival roots: " + ex.Message); }
                _scanQueues[group.Key] = queue;
            }

            var budget = 24;
            while (budget-- > 0 && queue.Count > 0)
            {
                var (dir, depth) = queue.Dequeue();
                foreach (var pending in group)
                {
                    try
                    {
                        if (!_mtp.PackageAt(group.Key, dir, pending.VideoId, pending.VidSize, pending.KeySize, pending.MetaSize))
                            continue;
                        if (pending.BaselineKeyHex.Length == 0) { _scanHits.Add(pending.Id); continue; }
                        var key = _mtp.TryReadAbsolute(group.Key, dir.TrimEnd('\\') + "\\" + pending.VideoId + ".shammkey");
                        if (key != null && !string.Equals(Convert.ToHexString(key), pending.BaselineKeyHex, StringComparison.OrdinalIgnoreCase))
                            _scanHits.Add(pending.Id);
                    }
                    catch { }
                }
                if (depth >= 2) continue;
                try
                {
                    foreach (var child in _mtp.ChildDirectories(group.Key, dir))
                    {
                        var leaf = child.TrimEnd('\\');
                        var slash = leaf.LastIndexOf('\\');
                        var name = slash >= 0 ? leaf[(slash + 1)..] : leaf;
                        if (name.StartsWith('.') ||
                            name.Equals("Android", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("cache", StringComparison.OrdinalIgnoreCase))
                            continue;
                        queue.Enqueue((child, depth + 1));
                    }
                }
                catch { }
            }
        }
    }

    private void RecordArrived(PhoneArrival.Pending pending)
    {
        try
        {
            var item = new LibraryItem
            {
                Id = pending.VideoId,
                Title = pending.Title,
                IsEncrypted = true,
                TokenPrice = pending.TokenPrice,
                DistributorCode = pending.DistributorCode,
                PriceTier = pending.PriceTier,
                MetaPath = pending.MetaPath,
                FilePath = pending.VideoId + ".shammvid",
            };
            var fp = Convert.FromHexString(pending.FingerprintHex);
            var counted = _transfer.RecordProtectedTransfer(item, pending.PhoneSerial, pending.PhoneModel, fp);
            RefreshDebt();
            RefreshTransferCounts();
            StatusText.Text = counted
                ? "Counted encrypted transfer of " + pending.Title + " on " + pending.PhoneModel + "."
                : "Already on this phone, not counted again.";
        }
        catch (Exception ex) { AdbService.Log("count arrived transfer: " + ex.Message); }
    }

    private void FinishEncryptedDrop(StagedDrop staged, string verb)
    {
        if (staged.Encrypted.Count == 0 || staged.Phone == null)
        {
            StatusText.Text = $"{verb} {staged.Paths.Length} item(s).";
            return;
        }
        var ok = 0;
        foreach (var item in staged.Encrypted)
        {
            try
            {
                if (_transfer.RecordProtectedTransfer(item, staged.Phone.Serial, staged.Phone.Model, staged.Phone.Fingerprint))
                    ok++;
            }
            catch (Exception ex) { AdbService.Log("count encrypted transfer failed: " + ex.Message); }
        }
        RefreshDebt();
        RefreshTransferCounts();
        StatusText.Text = $"{verb} {staged.Paths.Length} item(s). Counted {ok} encrypted transfer(s) for {staged.Phone.Model}.";
    }

    private async Task<StagedDrop> StageSelectionAsync()
    {
        if (_staging) throw new InvalidOperationException("A copy is already being prepared.");
        var items = SelectedItems();
        if (items.Count == 0) return new StagedDrop();

        var encrypted = new List<LibraryItem>();
        foreach (var item in items)
        {
            if (item.IsEncrypted) encrypted.Add(item);
            else if (item.IsFolder) encrypted.AddRange(FindEncryptedInside(item.FilePath));
        }

        BoundPhone? phone = null;
        var baselines = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (encrypted.Count > 0)
        {
            phone = ChooseBoundPhone();
            // Baseline before the copy starts, so a fast paste is not treated as pre-existing.
            foreach (var item in encrypted)
            {
                var probe = new PhoneArrival.Pending
                {
                    VideoId = item.Id,
                    MtpId = phone.MtpId,
                    AdbSerial = phone.AdbSerial,
                };
                baselines[item.Id] = PhoneArrival.ReadKeyHex(_mtp, _adb, probe);
            }
        }

        _staging = true;
        StatusText.Text = "Preparing files…";
        try
        {
            var staged = await Task.Run(() => StageSelection(items, encrypted, phone));
            staged.BaselineKeys = baselines;
            return staged;
        }
        finally { _staging = false; }
    }

    private StagedDrop StageSelection(List<LibraryItem> items, List<LibraryItem> encrypted, BoundPhone? phone)
    {
        var needStage = items.Any(i => i.IsFolder || i.IsEncrypted);
        string? stageRoot = null;
        if (needStage)
        {
            var bytes = encrypted.Sum(i => Math.Max(0, i.SizeBytes));
            foreach (var folder in items.Where(i => i.IsFolder))
                bytes += FolderBytes(folder.FilePath);
            DropStaging.EnsureSpace(bytes);
            stageRoot = DropStaging.NewStageDir();
        }

        var paths = new List<string>();
        try
        {
            foreach (var item in items)
            {
                if (item.IsFolder)
                {
                    var dest = Path.Combine(stageRoot!, SafeName(item.Name));
                    StageFolder(item.FilePath, dest, phone);
                    paths.Add(dest);
                }
                else if (item.IsEncrypted)
                {
                    _transfer.WriteBoundPackage(item, phone!.Fingerprint, stageRoot!, phone.Model);
                    paths.Add(Path.Combine(stageRoot!, item.Id + ".shammvid"));
                    paths.Add(Path.Combine(stageRoot!, item.Id + ".shammkey"));
                    var thumb = Path.Combine(stageRoot!, item.Id + ".shammthumb");
                    if (File.Exists(thumb)) paths.Add(thumb);
                    paths.Add(Path.Combine(stageRoot!, item.Id + ".shammmeta"));
                }
                else if (File.Exists(item.FilePath))
                {
                    paths.Add(item.FilePath);
                }
            }
        }
        catch
        {
            DropStaging.DeleteStage(stageRoot);
            throw;
        }

        return new StagedDrop
        {
            Paths = paths.Where(p => File.Exists(p) || Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Encrypted = encrypted,
            Phone = phone,
            StageDir = stageRoot,
        };
    }

    private BoundPhone ChooseBoundPhone()
    {
        var ready = _deviceRows.Where(r => r.IsReady).ToList();
        if (ready.Count == 0)
            throw new InvalidOperationException("Connect the phone and open X Player once before copying an encrypted file.");

        DeviceRow row;
        if (ready.Count == 1)
        {
            row = ready[0];
        }
        else
        {
            var picked = AskPhone(ready);
            if (picked == null)
                throw new InvalidOperationException("Encrypted copy cancelled. Choose the phone that will play the file.");
            row = picked;
        }

        byte[]? fp = null;
        try
        {
            if (row.MtpId != null && _mtp.ReadDeviceFile(row.MtpId) is { } file)
                fp = MtpService.FingerprintFrom(file);
        }
        catch (Exception ex) { AdbService.Log("mtp fingerprint: " + ex.Message); }
        if (fp == null && !string.IsNullOrWhiteSpace(row.AdbSerial))
        {
            try { fp = _adb.GetHardwareFingerprint(row.AdbSerial); }
            catch (Exception ex) { AdbService.Log("adb fingerprint: " + ex.Message); }
        }
        if (fp == null || fp.Length == 0)
            throw new InvalidOperationException("Open X Player once on " + row.Model + " so this phone can be identified, then copy again.");

        StatusText.Text = "Encrypted copy is for " + row.Model + ".";
        return new BoundPhone
        {
            Fingerprint = fp,
            Serial = string.IsNullOrWhiteSpace(row.LedgerSerial) ? row.Serial : row.LedgerSerial,
            Model = row.Model,
            MtpId = row.MtpId,
            AdbSerial = row.AdbSerial,
        };
    }

    private DeviceRow? AskPhone(List<DeviceRow> ready)
    {
        DeviceRow? chosen = null;
        var win = Ui.Dialog("Choose the phone", 420, 320, this);
        var list = new ListBox { MinHeight = 160, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var row in ready)
            list.Items.Add(row.Model + "  ·  " + row.Transport);
        list.SelectedIndex = 0;
        win.Content = Ui.Stack(
            Ui.Text("Several phones are connected. The encrypted file will play only on the phone you choose."),
            list,
            Ui.Row(
                Ui.Button("Use this phone", (_, _) =>
                {
                    if (list.SelectedIndex >= 0) chosen = ready[list.SelectedIndex];
                    win.DialogResult = chosen != null;
                }, true),
                Ui.Button("Cancel", (_, _) => win.DialogResult = false)));
        return win.ShowDialog() == true ? chosen : null;
    }

    private List<LibraryItem> FindEncryptedInside(string folder)
    {
        var found = new List<LibraryItem>();
        if (!Directory.Exists(folder)) return found;
        IEnumerable<string> metas;
        try { metas = Directory.EnumerateFiles(folder, "*.shammmeta", SearchOption.AllDirectories); }
        catch { return found; }
        foreach (var metaPath in metas)
        {
            try
            {
                var meta = System.Text.Json.JsonSerializer.Deserialize<VideoMetadata>(File.ReadAllText(metaPath));
                if (meta == null || string.IsNullOrWhiteSpace(meta.VideoId)) continue;
                var vid = Path.Combine(Path.GetDirectoryName(metaPath) ?? folder, meta.VideoId + ".shammvid");
                if (!File.Exists(vid)) continue;
                var info = new FileInfo(vid);
                found.Add(new LibraryItem
                {
                    Id = meta.VideoId,
                    Title = meta.Title,
                    FilePath = vid,
                    MetaPath = metaPath,
                    IsEncrypted = true,
                    TokenPrice = meta.TokenPrice,
                    IsVertical = meta.IsVertical,
                    SizeBytes = info.Length,
                    IvBase64 = meta.IvBase64,
                    WrappedContentKeyForShopsBase64 = meta.WrappedContentKeyForShopsBase64,
                    PosterBase64 = meta.PosterBase64,
                    ContentType = meta.ContentType,
                });
            }
            catch { }
        }
        return found;
    }

    private void StageFolder(string source, string dest, BoundPhone? phone)
    {
        Directory.CreateDirectory(dest);
        var encryptedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in FindEncryptedInside(source))
        {
            if (phone == null) continue;
            var relDir = Path.GetRelativePath(source, Path.GetDirectoryName(item.FilePath) ?? source);
            var targetDir = relDir == "." ? dest : Path.Combine(dest, relDir);
            _transfer.WriteBoundPackage(item, phone.Fingerprint, targetDir, phone.Model);
            encryptedNames.Add(item.Id + ".shammvid");
            encryptedNames.Add(item.Id + ".shammkey");
            encryptedNames.Add(item.Id + ".shammmeta");
            encryptedNames.Add(item.Id + ".shammthumb");
        }

        foreach (var dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, dir);
            Directory.CreateDirectory(Path.Combine(dest, rel));
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            if (encryptedNames.Contains(name)) continue;
            var ext = Path.GetExtension(file);
            if (ext.Equals(".shammkey", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".shammmeta", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".shammthumb", StringComparison.OrdinalIgnoreCase))
                continue;
            var rel = Path.GetRelativePath(source, file);
            DropStaging.PlaceFile(file, Path.Combine(dest, rel));
        }
    }

    private static long FolderBytes(string folder)
    {
        try
        {
            long n = 0;
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                try { n += new FileInfo(file).Length; } catch { }
            }
            return n;
        }
        catch { return 0; }
    }

    private static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "folder" : name;
    }
}
