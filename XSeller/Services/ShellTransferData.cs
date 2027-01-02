using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;

namespace XSeller.Services;

/// <summary>
/// File-drop data object for drag and clipboard paste.
/// Reading the file list never means the copy finished. Explorer, the Paste
/// command, and clipboard history all read CF_HDROP before any paste.
/// A transfer is complete only when the shell calls SetData with
/// "Paste Succeeded" or "Performed DropEffect" set to copy or move.
/// </summary>
public sealed class ShellTransferData : System.Windows.IDataObject
{
    public const string PasteSucceeded = "Paste Succeeded";
    public const string PerformedDropEffect = "Performed DropEffect";
    public const string LogicalPerformedDropEffect = "Logical Performed DropEffect";
    public const string PreferredDropEffect = "Preferred DropEffect";

    private const int DropEffectCopy = 1;
    private const int DropEffectMove = 2;

    private readonly System.Windows.DataObject _inner = new();
    private readonly Action? _onCompleted;
    private int _completed;
    private int _failed;

    public ShellTransferData(string[] paths, Action? onCompleted = null)
    {
        _onCompleted = onCompleted;
        var list = new System.Collections.Specialized.StringCollection();
        list.AddRange(paths);
        _inner.SetFileDropList(list);
        _inner.SetData(PreferredDropEffect, BitConverter.GetBytes(DropEffectCopy));
    }

    /// <summary>True only after the shell reported a finished copy or move.</summary>
    public bool CompletedSuccessfully => Volatile.Read(ref _completed) == 1;

    /// <summary>True when the shell reported the drop or paste did not happen.</summary>
    public bool ReportedFailure => Volatile.Read(ref _failed) == 1;

    public object? GetData(string format) => GetData(format, true);
    public object? GetData(Type format) => GetData(format.FullName ?? format.Name, true);
    public object? GetData(string format, bool autoConvert) => _inner.GetData(format, autoConvert);

    public bool GetDataPresent(string format) => _inner.GetDataPresent(format);
    public bool GetDataPresent(Type format) => _inner.GetDataPresent(format);
    public bool GetDataPresent(string format, bool autoConvert) => _inner.GetDataPresent(format, autoConvert);
    public string[] GetFormats() => _inner.GetFormats();
    public string[] GetFormats(bool autoConvert) => _inner.GetFormats(autoConvert);

    public void SetData(object data) => _inner.SetData(data);
    public void SetData(string format, object data) => SetData(format, data, true);
    public void SetData(Type format, object data) => SetData(format.FullName ?? format.Name, data, true);

    public void SetData(string format, object data, bool autoConvert)
    {
        _inner.SetData(format, data, autoConvert);
        if (!IsCompletionFormat(format)) return;
        var effect = ReadEffect(data);
        if (effect == DropEffectCopy || effect == DropEffectMove)
        {
            if (Interlocked.Exchange(ref _completed, 1) == 0)
            {
                try { _onCompleted?.Invoke(); } catch { }
            }
        }
        else if (effect == 0)
        {
            Interlocked.Exchange(ref _failed, 1);
        }
    }

    private static bool IsCompletionFormat(string format) =>
        string.Equals(format, PasteSucceeded, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(format, PerformedDropEffect, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(format, LogicalPerformedDropEffect, StringComparison.OrdinalIgnoreCase);

    internal static int ReadEffect(object? data)
    {
        switch (data)
        {
            case int i: return i;
            case uint u: return unchecked((int)u);
            case byte[] bytes when bytes.Length >= 4: return BitConverter.ToInt32(bytes, 0);
            case MemoryStream ms:
                var buf = ms.ToArray();
                return buf.Length >= 4 ? BitConverter.ToInt32(buf, 0) : -1;
            case IStream stream:
                return ReadStreamEffect(stream);
            default:
                return -1;
        }
    }

    private static int ReadStreamEffect(IStream stream)
    {
        try
        {
            var bytes = new byte[4];
            var read = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                stream.Read(bytes, 4, read);
                return BitConverter.ToInt32(bytes, 0);
            }
            finally { Marshal.FreeHGlobal(read); }
        }
        catch { return -1; }
    }
}
