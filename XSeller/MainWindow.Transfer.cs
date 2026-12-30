using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Input;
using XSeller.Models;
using XSeller.Services;

namespace XSeller;

public partial class MainWindow
{
    private Point _dragStart;
    private bool _dragArmed;

    private sealed class BoundPhone
    {
        public byte[] Fingerprint = [];
        public string Serial = "";
        public string Model = "";
    }

    private sealed class StagedDrop
    {
        public string[] Paths = [];
        public List<LibraryItem> Encrypted = new();
        public BoundPhone? Phone;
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
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _dragArmed = false;
        if (ResultsList.SelectedItems.Count == 0) return;
        StartFileDrag();
    }

    private void StartFileDrag()
    {
        StagedDrop staged;
        try { staged = StageSelection(); }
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
        FinishEncryptedDrop(staged, "Dropped");
    }

    private void CopySelectionFiles()
    {
        if (SearchBox.IsKeyboardFocusWithin) return;
        StagedDrop staged;
        try { staged = StageSelection(); }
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

        var counted = 0;
        var data = new PasteCountData(staged.Paths, () =>
        {
            if (Interlocked.Exchange(ref counted, 1) != 0) return;
            Dispatcher.BeginInvoke(() => FinishEncryptedDrop(staged, "Pasted"));
        });
        try
        {
            Clipboard.SetDataObject(data, true);
            var enc = staged.Encrypted.Count;
            StatusText.Text = enc > 0
                ? $"Copied {staged.Paths.Length} item(s). Paste into the folder or phone. Encrypted files count when pasted."
                : $"Copied {staged.Paths.Length} item(s). Paste into the destination folder.";
        }
        catch (Exception ex) { StatusText.Text = "Copy failed: " + ex.Message; }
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

    private StagedDrop StageSelection()
    {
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
        {
            phone = RequireBoundPhone();
        }

        var stageRoot = Path.Combine(Path.GetTempPath(), "XSellerDrop", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stageRoot);
        var paths = new List<string>();
        foreach (var item in items)
        {
            if (item.IsFolder)
            {
                var dest = Path.Combine(stageRoot, SafeName(item.Name));
                StageFolder(item.FilePath, dest, phone);
                paths.Add(dest);
            }
            else if (item.IsEncrypted)
            {
                _transfer.WriteBoundPackage(item, phone!.Fingerprint, stageRoot, phone.Model);
                paths.Add(Path.Combine(stageRoot, item.Id + ".shammvid"));
                paths.Add(Path.Combine(stageRoot, item.Id + ".shammkey"));
                var thumb = Path.Combine(stageRoot, item.Id + ".shammthumb");
                if (File.Exists(thumb)) paths.Add(thumb);
                paths.Add(Path.Combine(stageRoot, item.Id + ".shammmeta"));
            }
            else if (File.Exists(item.FilePath))
            {
                paths.Add(item.FilePath);
            }
        }

        return new StagedDrop
        {
            Paths = paths.Where(p => File.Exists(p) || Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Encrypted = encrypted,
            Phone = phone,
        };
    }

    private BoundPhone RequireBoundPhone()
    {
        EnsureReadyPhonesTicked();
        var row = _deviceRows.FirstOrDefault(r => r.IsChecked && r.IsReady)
                  ?? _deviceRows.FirstOrDefault(r => r.IsReady);
        if (row == null)
            throw new InvalidOperationException("Connect the phone and open X Player once before copying an encrypted file.");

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

        var ready = _deviceRows.Count(r => r.IsChecked && r.IsReady);
        if (ready > 1)
            StatusText.Text = "Encrypted copy is bound to " + row.Model + ".";

        return new BoundPhone
        {
            Fingerprint = fp,
            Serial = string.IsNullOrWhiteSpace(row.LedgerSerial) ? row.Serial : row.LedgerSerial,
            Model = row.Model,
        };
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
                found.Add(new LibraryItem
                {
                    Id = meta.VideoId,
                    Title = meta.Title,
                    FilePath = vid,
                    MetaPath = metaPath,
                    IsEncrypted = true,
                    TokenPrice = meta.TokenPrice,
                    IsVertical = meta.IsVertical,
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
            var target = Path.Combine(dest, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }

    private static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "folder" : name;
    }

    /// <summary>Counts an encrypted clipboard copy the first time a paste target reads the files.</summary>
    private sealed class PasteCountData : System.Windows.IDataObject
    {
        private readonly DataObject _inner = new();
        private readonly Action _onRead;
        private int _seen;

        public PasteCountData(string[] paths, Action onRead)
        {
            _onRead = onRead;
            var list = new StringCollection();
            list.AddRange(paths);
            _inner.SetFileDropList(list);
        }

        public object? GetData(string format) => GetData(format, true);

        public object? GetData(Type format) => GetData(format.FullName ?? format.Name, true);

        public object? GetData(string format, bool autoConvert)
        {
            var data = _inner.GetData(format, autoConvert);
            if (IsFileDrop(format) && Interlocked.Exchange(ref _seen, 1) == 0)
            {
                try { _onRead(); } catch { }
            }
            return data;
        }

        public bool GetDataPresent(string format) => _inner.GetDataPresent(format);
        public bool GetDataPresent(Type format) => _inner.GetDataPresent(format);
        public bool GetDataPresent(string format, bool autoConvert) => _inner.GetDataPresent(format, autoConvert);
        public string[] GetFormats() => _inner.GetFormats();
        public string[] GetFormats(bool autoConvert) => _inner.GetFormats(autoConvert);
        public void SetData(object data) => _inner.SetData(data);
        public void SetData(string format, object data) => _inner.SetData(format, data);
        public void SetData(Type format, object data) => _inner.SetData(format, data);
        public void SetData(string format, object data, bool autoConvert) => _inner.SetData(format, data, autoConvert);

        private static bool IsFileDrop(string format) =>
            string.Equals(format, DataFormats.FileDrop, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(format, "FileDrop", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(format, "FileNameW", StringComparison.OrdinalIgnoreCase);
    }
}
