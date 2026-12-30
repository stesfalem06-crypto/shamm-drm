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
    }

    private void RefreshTransferCounts()
    {
        if (TransferTotalText == null) return;
        try
        {
            var stats = _ledger.GetProtectedTransferStats();
            TransferTotalText.Text = "All time: " + stats.AllTime.ToString("N0");
            TransferTodayText.Text = "Today: " + stats.Today.ToString("N0");
            TransferPerFileText.Text = stats.PerFile.Count == 0
                ? "No encrypted transfers yet."
                : string.Join("   ", stats.PerFile.Take(8).Select(p => $"{p.Title} ×{p.Count}"));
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
            DropStaging.ScheduleDelete(staged.StageDir, TimeSpan.FromMinutes(2));
            return;
        }

        if (effect == DragDropEffects.None)
        {
            StatusText.Text = "Drag cancelled. Nothing was counted.";
            DropStaging.ScheduleDelete(staged.StageDir, TimeSpan.FromMinutes(2));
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
            DropStaging.ScheduleDelete(staged.StageDir, TimeSpan.FromMinutes(10));
            return;
        }

        var expects = staged.Encrypted
            .Select(item => PhoneArrival.FromStage(staged.StageDir!, item.Id))
            .ToList();
        StatusText.Text = $"{verb}. Waiting until the encrypted package is on {staged.Phone.Model}…";
        var phone = staged.Phone;
        _ = Task.Run(async () =>
        {
            // A package already on the phone must not count until this copy lands.
            var baseline = expects.ToDictionary(
                e => e.VideoId,
                e => PhoneArrival.PackagePresent(_mtp, _adb, phone.MtpId, phone.AdbSerial, e));
            var deadline = DateTime.UtcNow.AddMinutes(30);
            while (DateTime.UtcNow < deadline)
            {
                var allThere = expects.All(e =>
                {
                    var now = PhoneArrival.PackagePresent(_mtp, _adb, phone.MtpId, phone.AdbSerial, e);
                    if (!now) return false;
                    // New arrival counts. A package that was already there counts only
                    // after it has been absent on a later poll, which is what an overwrite looks like
                    // while Explorer is still copying.
                    return !baseline[e.VideoId];
                });
                foreach (var e in expects)
                {
                    if (baseline[e.VideoId] &&
                        !PhoneArrival.PackagePresent(_mtp, _adb, phone.MtpId, phone.AdbSerial, e))
                        baseline[e.VideoId] = false;
                }
                if (allThere)
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        FinishEncryptedDrop(staged, verb);
                        DropStaging.ScheduleDelete(staged.StageDir, TimeSpan.FromMinutes(2));
                    });
                    return;
                }
                await Task.Delay(3000);
            }
            Dispatcher.BeginInvoke(() =>
            {
                StatusText.Text = "The encrypted package was not found on " + phone.Model + ". Nothing was counted.";
                DropStaging.ScheduleDelete(staged.StageDir, TimeSpan.FromMinutes(2));
            });
        });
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
                _transfer.RecordProtectedTransfer(item, staged.Phone.Serial, staged.Phone.Model, staged.Phone.Fingerprint);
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
        if (encrypted.Count > 0)
            phone = ChooseBoundPhone();

        _staging = true;
        StatusText.Text = "Preparing files…";
        try
        {
            return await Task.Run(() => StageSelection(items, encrypted, phone));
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
