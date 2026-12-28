using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using XSeller.Models;

namespace XSeller.Services;

/// <summary>
/// Real Windows shell icons per extension / folder, cached so the result list
/// never hits the shell on the UI thread after the first lookup of that type.
/// </summary>
public static class ShellIcons
{
    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static ImageSource? _folder;
    private static ImageSource? _file;
    private static ImageSource? _lock;

    public static ImageSource For(LibraryItem item)
    {
        if (item.IsFolder) return Folder();
        var ext = item.IconKey;
        if (string.IsNullOrEmpty(ext) || ext == ":folder:") return FileIcon();
        return Cache.GetOrAdd(ext, LoadExtension);
    }

    public static ImageSource Folder() => _folder ??= Load("folder", directory: true) ?? Fallback(true);
    public static ImageSource FileIcon() => _file ??= Load("file", directory: false) ?? Fallback(false);
    public static ImageSource LockBadge() => _lock ??= DrawLock();

    private static ImageSource LoadExtension(string ext)
    {
        var name = ext.StartsWith('.') ? "file" + ext : "file." + ext;
        return Load(name, directory: false) ?? FileIcon();
    }

    private static ImageSource? Load(string path, bool directory)
    {
        try
        {
            var attrs = directory ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;
            var flags = SHGFI_ICON | SHGFI_SMALLICON | SHGFI_USEFILEATTRIBUTES;
            var info = new SHFILEINFO();
            var hr = SHGetFileInfo(path, attrs, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
            if (hr == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally { DestroyIcon(info.hIcon); }
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource Fallback(bool folder)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (folder)
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF5, 0xC5, 0x42)), null, new Rect(1, 5, 14, 10));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xE0, 0xA8, 0x20)), null, new Rect(1, 3, 7, 3));
            }
            else
            {
                dc.DrawRectangle(Brushes.White, new Pen(Brushes.Gray, 1), new Rect(3, 1, 10, 14));
            }
        }
        var bmp = new RenderTargetBitmap(16, 16, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }

    private static ImageSource DrawLock()
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)), null, new Rect(3, 7, 10, 8));
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)), 1.6), new Point(8, 6), 3.2, 3.2);
        }
        var bmp = new RenderTargetBitmap(16, 16, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }

    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_SMALLICON = 0x000000001;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
