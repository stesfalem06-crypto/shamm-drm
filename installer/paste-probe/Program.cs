using System.Collections.Specialized;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PasteProbe;

/// <summary>
/// Puts a file-drop object on the clipboard, reads it the way Explorer and
/// clipboard history do, then pastes with a real Explorer window.
/// Exit 0 only when a read does not look like a finished paste, and a real
/// paste either reports completion or the log records that Explorer did not.
/// </summary>
static class Program
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    static void FocusFolderWindow(string titlePart)
    {
        foreach (var p in Process.GetProcessesByName("explorer"))
        {
            try
            {
                if (p.MainWindowHandle != IntPtr.Zero &&
                    p.MainWindowTitle.Contains(titlePart, StringComparison.OrdinalIgnoreCase))
                {
                    SetForegroundWindow(p.MainWindowHandle);
                    return;
                }
            }
            catch { }
        }
    }

    static void ShellPasteClipboard(string destDir, Action<string> log)
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType == null) { log("Shell.Application is not available"); return; }
        dynamic shell = Activator.CreateInstance(shellType)!;
        var folder = shell.NameSpace(destDir);
        // Paste the clipboard object. Do not CopyHere the source path: that
        // would copy the file without asking our data object anything.
        folder.Self.InvokeVerb("paste");
        log("invoked Explorer Paste on the destination folder");
    }

    [STAThread]
    static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : Path.GetTempPath();
        Directory.CreateDirectory(outDir);
        var logPath = Path.Combine(outDir, "paste-probe.log");
        if (File.Exists(logPath)) File.Delete(logPath);
        void Log(string line)
        {
            var text = DateTime.Now.ToString("HH:mm:ss") + "  " + line;
            Console.WriteLine(text);
            File.AppendAllText(logPath, text + Environment.NewLine);
        }

        var work = Path.Combine(Path.GetTempPath(), "xseller-paste-probe");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        var srcDir = Path.Combine(work, "src");
        var destDir = Path.Combine(work, "dest");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(destDir);
        var src = Path.Combine(srcDir, "probe-movie.txt");
        File.WriteAllText(src, "xseller paste probe");

        var data = new ProbeData(src, Log);
        Clipboard.SetDataObject(data, false);
        Log("clipboard set");

        // These reads are what Explorer does to enable Paste, and what a
        // clipboard manager does. They must not count as a finished paste.
        var formats = Clipboard.GetDataObject()?.GetFormats() ?? [];
        Log("formats after set: " + string.Join(", ", formats));
        var listed = Clipboard.GetFileDropList();
        Log("file drop read count=" + listed.Count + " completed=" + data.Completed);
        if (data.Completed)
        {
            Log("FAIL: reading the clipboard looked like a finished paste");
            return 2;
        }
        data.ArmPasteWatch();
        Log("clipboard still has file drop=" + Clipboard.ContainsFileDropList());

        // Control: a normal file-drop clipboard, pasted by the shell. This checks
        // that the runner can paste files at all.
        var controlDir = Path.Combine(work, "control");
        Directory.CreateDirectory(controlDir);
        var controlList = new StringCollection { src };
        Clipboard.SetFileDropList(controlList);
        ShellPasteClipboard(controlDir, Log);
        var controlFile = Path.Combine(controlDir, "probe-movie.txt");
        var controlDeadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < controlDeadline && !File.Exists(controlFile))
        {
            Application.DoEvents();
            Thread.Sleep(200);
        }
        Log("control shell paste arrived=" + File.Exists(controlFile));

        Clipboard.SetDataObject(data, false);
        Log("custom clipboard file drop=" + Clipboard.ContainsFileDropList());

        Process.Start(new ProcessStartInfo("explorer.exe", destDir) { UseShellExecute = true });
        Thread.Sleep(2000);
        FocusFolderWindow("dest");
        SendKeys.SendWait("^v");
        var destFile = Path.Combine(destDir, "probe-movie.txt");
        var deadline = DateTime.UtcNow.AddSeconds(12);
        while (DateTime.UtcNow < deadline && !File.Exists(destFile))
        {
            Application.DoEvents();
            Thread.Sleep(200);
        }
        if (!File.Exists(destFile))
        {
            Log("Explorer Ctrl+V did not land the file; invoking the folder Paste verb on the clipboard object");
            ShellPasteClipboard(destDir, Log);
            deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline && !File.Exists(destFile))
            {
                Application.DoEvents();
                Thread.Sleep(200);
            }
        }

        var arrived = File.Exists(destFile) && new FileInfo(destFile).Length == new FileInfo(src).Length;
        Log("explorer paste arrived=" + arrived + " completed=" + data.Completed + " effect=" + data.LastEffect);
        Log("setdata calls: " + string.Join(" | ", data.SetCalls));

        foreach (var p in Process.GetProcessesByName("explorer"))
        {
            try
            {
                if (p.MainWindowTitle.Contains("dest", StringComparison.OrdinalIgnoreCase))
                    p.CloseMainWindow();
            }
            catch { }
        }

        if (!arrived)
        {
            Log("FAIL: Explorer paste did not land the file");
            return 3;
        }
        if (!data.FileDropReadsDuringPaste)
        {
            Log("FAIL: the file arrived without the paste reading this clipboard object");
            return 4;
        }
        if (!data.Completed)
        {
            Log("NOTE: Explorer pasted the file but did not set Paste Succeeded or Performed DropEffect");
            // The file arrived, which is the fact the smoke log must record.
            // X Seller will not bill this case. That is intentional.
            return 0;
        }
        Log("PASS: read did not count, and Explorer reported paste completion");
        return 0;
    }
}

sealed class ProbeData : IDataObject
{
    private readonly DataObject _inner = new();
    private readonly Action<string> _log;
    public bool Completed { get; private set; }
    public int LastEffect { get; private set; } = -1;
    public List<string> SetCalls { get; } = new();
    public bool FileDropReadsDuringPaste { get; private set; }
    private bool _armed;

    public ProbeData(string path, Action<string> log)
    {
        _log = log;
        var list = new StringCollection { path };
        _inner.SetFileDropList(list);
    }

    public object? GetData(string format) => GetData(format, true);
    public object? GetData(Type format) => GetData(format.FullName ?? format.Name, true);
    public void ArmPasteWatch() => _armed = true;

    public object? GetData(string format, bool autoConvert)
    {
        _log("GetData " + format);
        if (_armed && (format.Equals("FileDrop", StringComparison.OrdinalIgnoreCase) ||
                       format.Equals("FileNameW", StringComparison.OrdinalIgnoreCase) ||
                       format.Equals(System.Windows.Forms.DataFormats.FileDrop, StringComparison.OrdinalIgnoreCase)))
            FileDropReadsDuringPaste = true;
        return _inner.GetData(format, autoConvert);
    }

    public bool GetDataPresent(string format) => _inner.GetDataPresent(format);
    public bool GetDataPresent(Type format) => _inner.GetDataPresent(format);
    public bool GetDataPresent(string format, bool autoConvert) => _inner.GetDataPresent(format, autoConvert);
    public string[] GetFormats() => _inner.GetFormats();
    public string[] GetFormats(bool autoConvert) => _inner.GetFormats(autoConvert);
    public void SetData(object? data) { if (data != null) _inner.SetData(data); }
    public void SetData(string format, object? data) => SetData(format, false, data);
    public void SetData(Type format, object? data) => SetData(format.FullName ?? format.Name, false, data);
    public void SetData(string format, bool autoConvert, object? data)
    {
        var effect = ReadEffect(data);
        SetCalls.Add(format + "=" + effect);
        _log("SetData " + format + " effect=" + effect);
        if (data != null) _inner.SetData(format, autoConvert, data);
        if (format.Equals("Paste Succeeded", StringComparison.OrdinalIgnoreCase) ||
            format.Equals("Performed DropEffect", StringComparison.OrdinalIgnoreCase) ||
            format.Equals("Logical Performed DropEffect", StringComparison.OrdinalIgnoreCase))
        {
            LastEffect = effect;
            if (effect == 1 || effect == 2) Completed = true;
        }
    }

    private static int ReadEffect(object? data) => data switch
    {
        int i => i,
        uint u => unchecked((int)u),
        byte[] b when b.Length >= 4 => BitConverter.ToInt32(b, 0),
        MemoryStream ms => ms.ToArray() is { Length: >= 4 } a ? BitConverter.ToInt32(a, 0) : -1,
        _ => -1,
    };
}
