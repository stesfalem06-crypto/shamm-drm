using System.Collections;
using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using XSportOrganizer.Core;
using XSportOrganizer.Models;
using XSportOrganizer.Views;

namespace XSportOrganizer.Capture;

internal static class CaptureProgram
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static void Main()
    {
        var root = Environment.GetEnvironmentVariable("CAPTURE_ROOT") ?? @"D:\Sport Videos";
        var outDir = Environment.GetEnvironmentVariable("CAPTURE_OUT") ?? Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(outDir);
        var log = Path.Combine(outDir, "capture-log.txt");
        void Log(string message)
        {
            var line = DateTime.Now.ToString("o") + " " + message;
            File.AppendAllText(log, line + Environment.NewLine);
            Console.WriteLine(line);
        }

        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log("DISPATCHER FAILED: " + e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log("UNHANDLED: " + e.ExceptionObject);
        };
        app.Startup += (_, _) =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                Run(app, root, outDir, Log);
                Log("Capture complete");
            }
            catch (Exception ex)
            {
                Log("FAILED: " + ex);
                Environment.ExitCode = 1;
            }
            finally
            {
                app.Shutdown();
            }
        };
        app.Run();
    }

    private static void Run(App app, string root, string outDir, Action<string> log)
    {
        var downloads = Path.Combine(root, "Downloads");
        var ready = Path.Combine(root, "Ready For Shops");
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(ready);
        CreateSamples(downloads);

        var window = new MainWindow
        {
            Width = 1240,
            Height = 760,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 20,
            Top = 20,
            ShowInTaskbar = false
        };
        window.Show();
        Pump(window);

        void Step(string name, Action action)
        {
            try
            {
                log("STATE START " + name);
                action();
                log("STATE OK " + name);
            }
            catch (Exception ex)
            {
                log("STATE FAILED " + name + ": " + ex);
            }
        }

        Step("empty", () =>
        {
            log("Empty window");
            Save(window, Path.Combine(outDir, "02-main-empty.png"),
                Highlight(window, "Add Files", 1),
                Highlight(window, "Add Folder", 2));
        });

        Step("tour", () =>
        {
            Save(window, Path.Combine(outDir, "03-main-tour.png"),
                Highlight(window, "Add Files", 1),
                Highlight(window, "Auto-Guess", 2),
                Highlight(window, "1  Highlights", 3),
                Highlight(window, "PL", 4),
                Highlight(window, "Browse", 5),
                Highlight(window, "Organize", 6),
                Highlight(window, "Check Sport Folder", 7),
                Highlight(window, "About", 8));
        });

        Step("about", () =>
        {
            var about = new AboutWindow
            {
                Owner = window,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Width = 460,
                Height = 380
            };
            about.Show();
            Pump(about);
            Save(about, Path.Combine(outDir, "04-about.png"), Highlight(about, "Close", 1));
            about.Close();
            Pump(window);
        });

        Step("add", () =>
        {
            log("Add sample files");
            Invoke(window, "AddPaths", new object[] { new[] { downloads } });
            Pump(window);
            Save(window, Path.Combine(outDir, "06-files-added.png"),
                HighlightHeader(window, "File Name", 1),
                HighlightHeader(window, "Category", 2),
                HighlightHeader(window, "League", 3),
                HighlightHeader(window, "Preview Output Path", 4));
        });

        var rows = Rows(window);
        Step("select", () =>
        {
            Select(window, rows, "Vinicius skill reel.mp4", "Salah shorts.mp4", "Champions League anthem reel.mp4");
            Pump(window);
            Save(window, Path.Combine(outDir, "07-rows-selected.png"), Highlight(window, "2  Reels", 1));
        });

        Step("assign", () =>
        {
            Invoke(window, "AssignCategory", SportCategory.Reels);
            Select(window, rows, "Vinicius skill reel.mp4");
            Invoke(window, "AssignLeague", SportLeague.LaLiga);
            Select(window, rows, "Salah shorts.mp4");
            Invoke(window, "AssignLeague", SportLeague.PremierLeague);
            Select(window, rows, "Champions League anthem reel.mp4");
            Invoke(window, "AssignLeague", SportLeague.ChampionsLeague);
            Pump(window);
            Save(window, Path.Combine(outDir, "08-category-league-assigned.png"),
                Highlight(window, "2  Reels", 1),
                Highlight(window, "La Liga", 2));
        });

        Step("guess", () =>
        {
            InvokeClick(window, "AutoGuess_Click");
            Pump(window);
            Save(window, Path.Combine(outDir, "09-auto-guess.png"), Highlight(window, "Auto-Guess", 1));
        });

        Step("fix", () =>
        {
            Select(window, rows, "Training montage.mp4");
            Invoke(window, "AssignCategory", SportCategory.News);
            Invoke(window, "AssignLeague", SportLeague.General);
            Pump(window);
            Save(window, Path.Combine(outDir, "10-fix-mistake.png"),
                Highlight(window, "3  News", 1),
                Highlight(window, "General", 2));
        });

        Step("output", () =>
        {
            var outputBox = (TextBox)window.FindName("OutputBox")!;
            outputBox.Text = ready;
            var copy = (RadioButton)window.FindName("CopyRadio")!;
            copy.IsChecked = true;
            Pump(window);
            Save(window, Path.Combine(outDir, "11-output-folder.png"), Highlight(window, "Browse", 1));
            Save(window, Path.Combine(outDir, "12-copy-move.png"),
                Highlight(window, "Copy", 1),
                Highlight(window, "Move", 2));
        });

        Step("organize", () =>
        {
            log("Organize");
            InvokeClick(window, "Organize_Click");
            WaitForIdle(window);
            Pump(window);
            Save(window, Path.Combine(outDir, "13-organize-done.png"),
                Highlight(window, "Organize", 1),
                Highlight(window, "Undo Last Batch", 2),
                Highlight(window, "Open Output Folder", 3));
        });

        var sport = Path.Combine(ready, "Sport");
        Step("check", () =>
        {
            var messyDir = Path.Combine(sport, "Highlights");
            Directory.CreateDirectory(messyDir);
            var messy = Path.Combine(messyDir, "Chelsea vs Arsenal.mp4");
            using (var fs = File.Create(messy))
                fs.SetLength(256 * 1024);

            SetField(window, "_settings", GetSettings(window, ready));
            Invoke(window, "ShowInspect", ready);
            Pump(window);
            Save(window, Path.Combine(outDir, "18-check-sport.png"),
                Highlight(window, "Clean / Retag Folder", 1),
                Highlight(window, "Rescan", 2),
                Highlight(window, "Back to Organize", 3));
        });

        Step("clean", () =>
        {
            InvokeClick(window, "CleanSport_Click");
            WaitForIdle(window);
            Pump(window);
            Save(window, Path.Combine(outDir, "19-clean-sport.png"),
                Highlight(window, "Clean / Retag Folder", 1),
                Highlight(window, "Back to Organize", 2));
        });

        Step("back", () =>
        {
            InvokeClick(window, "BackToOrganize_Click");
            Pump(window);
        });

        Step("explorer", () =>
        {
            // Optional and isolated. Check/clean shots are already saved.
            log("Trying a short Explorer capture");
            CaptureExplorer(sport, Path.Combine(outDir, "14-sport-folder.png"), log);
            var highlights = Path.Combine(sport, "Highlights", "Premier League");
            if (Directory.Exists(highlights))
                CaptureExplorer(highlights, Path.Combine(outDir, "15-highlights-pl.png"), log);
        });

        Step("undo", () =>
        {
            InvokeClick(window, "Undo_Click");
            Pump(window);
            Save(window, Path.Combine(outDir, "16-undo.png"), Highlight(window, "Undo Last Batch", 1));
        });

        try { window.Close(); } catch { }
    }

    private static void CreateSamples(string downloads)
    {
        (string Name, long Size)[] samples =
        [
            ("Arsenal vs Chelsea Extended Highlights.mp4", 48L * 1024 * 1024),
            ("Liverpool vs Manchester City Goals.mp4", 36L * 1024 * 1024),
            ("Real Madrid vs Barcelona Highlights.mp4", 42L * 1024 * 1024),
            ("Vinicius skill reel.mp4", 8L * 1024 * 1024),
            ("Salah shorts.mp4", 6L * 1024 * 1024),
            ("Arteta press conference.mp4", 14L * 1024 * 1024),
            ("Mbappe interview.mp4", 11L * 1024 * 1024),
            ("Juventus vs Napoli Highlights.mp4", 33L * 1024 * 1024),
            ("Bayern Munich goals.mp4", 29L * 1024 * 1024),
            ("PSG vs Marseille Highlights.mp4", 31L * 1024 * 1024),
            ("Al Ahly CAF final highlights.mp4", 27L * 1024 * 1024),
            ("Brazil vs Argentina World Cup highlights.mp4", 39L * 1024 * 1024),
            ("Champions League anthem reel.mp4", 7L * 1024 * 1024),
            ("Training montage.mp4", 9L * 1024 * 1024)
        ];
        foreach (var sample in samples)
        {
            var path = Path.Combine(downloads, sample.Name);
            if (File.Exists(path)) continue;
            using var fs = File.Create(path);
            fs.SetLength(sample.Size);
        }
    }

    private static ObservableCollection<OrganizeRow> Rows(MainWindow window) =>
        (ObservableCollection<OrganizeRow>)typeof(MainWindow).GetField("_rows", Private)!.GetValue(window)!;

    private static void Select(MainWindow window, ObservableCollection<OrganizeRow> rows, params string[] names)
    {
        var list = (ListView)window.FindName("FileList")!;
        list.SelectedItems.Clear();
        foreach (var name in names)
        {
            var row = rows.First(r => r.FileName == name);
            list.SelectedItems.Add(row);
        }
    }

    private static void Invoke(MainWindow window, string method, params object[] args) =>
        typeof(MainWindow).GetMethod(method, Private)!.Invoke(window, args);

    private static void InvokeClick(MainWindow window, string method) =>
        typeof(MainWindow).GetMethod(method, Private)!.Invoke(window, [window, new RoutedEventArgs()]);

    private static void SetField(MainWindow window, string field, object value) =>
        typeof(MainWindow).GetField(field, Private)!.SetValue(window, value);

    private static AppSettings GetSettings(MainWindow window, string ready)
    {
        var settings = (AppSettings)typeof(MainWindow).GetField("_settings", Private)!.GetValue(window)!;
        settings.LastSportFolder = ready;
        settings.OutputRoot = ready;
        return settings;
    }

    private static void WaitForIdle(MainWindow window)
    {
        var label = (TextBlock)window.FindName("ProgressLabel")!;
        var deadline = DateTime.UtcNow.AddSeconds(45);
        while (DateTime.UtcNow < deadline)
        {
            Pump(window);
            var busy = (bool)typeof(MainWindow).GetField("_busy", Private)!.GetValue(window)!;
            if (!busy &&
                (label.Text.StartsWith("Done.", StringComparison.Ordinal) ||
                 label.Text.StartsWith("Undo complete.", StringComparison.Ordinal) ||
                 label.Text.StartsWith("Failed.", StringComparison.Ordinal) ||
                 label.Text.StartsWith("Cancelled.", StringComparison.Ordinal)))
                return;
            Thread.Sleep(50);
        }
        throw new TimeoutException("Timed out waiting for the batch to finish. Last status: " + label.Text);
    }

    private static void Pump(DispatcherObject target)
    {
        target.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        target.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        var frame = new DispatcherFrame();
        target.Dispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(f =>
        {
            ((DispatcherFrame)f!).Continue = false;
            return null;
        }), frame);
        Dispatcher.PushFrame(frame);
    }

    private static HighlightMark? Highlight(Window window, string content, int number)
    {
        var match = FindByContent(window, content);
        return match == null ? null : new HighlightMark(match, number);
    }

    private static HighlightMark? HighlightHeader(Window window, string header, int number)
    {
        foreach (var text in FindVisualChildren<TextBlock>(window))
        {
            if (text.Text == header)
                return new HighlightMark(text, number);
        }
        return Highlight(window, header, number);
    }

    private static FrameworkElement? FindByContent(DependencyObject root, string content)
    {
        foreach (var button in FindVisualChildren<Button>(root))
        {
            var text = button.Content?.ToString() ?? "";
            if (text == content || text.StartsWith(content, StringComparison.Ordinal))
                return button;
        }
        foreach (var radio in FindVisualChildren<RadioButton>(root))
        {
            if ((radio.Content?.ToString() ?? "") == content)
                return radio;
        }
        return null;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
    }

    private static void Save(Window window, string path, params HighlightMark?[] marks)
    {
        window.UpdateLayout();
        Pump(window);
        var width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(window);

        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
        {
            dc.DrawImage(rtb, new Rect(0, 0, width, height));
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(255, 107, 44)), 3);
            var fill = new SolidColorBrush(Color.FromRgb(255, 107, 44));
            var typeface = new Typeface("Segoe UI");
            foreach (var mark in marks)
            {
                if (mark == null) continue;
                var bounds = mark.Element.TransformToAncestor(window)
                    .TransformBounds(new Rect(0, 0, mark.Element.ActualWidth, mark.Element.ActualHeight));
                bounds.Inflate(3, 3);
                dc.DrawRectangle(null, pen, bounds);
                var cx = Math.Max(12, bounds.X);
                var cy = Math.Max(12, bounds.Y);
                dc.DrawEllipse(fill, null, new Point(cx, cy), 11, 11);
                var label = new FormattedText(
                    mark.Number.ToString(),
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface, 12, Brushes.White, 1.25);
                dc.DrawText(label, new Point(cx - label.Width / 2, cy - label.Height / 2));
            }
        }

        var finalBmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        finalBmp.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(finalBmp));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void CaptureExplorer(string folder, string path, Action<string> log)
    {
        try
        {
            var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "\"" + folder + "\"",
                UseShellExecute = true
            });
            Thread.Sleep(800);
            // Explorer capture is optional. If it fails, the manual still has the app shots.
            var hwnd = FindExplorerWindow(folder);
            if (hwnd == IntPtr.Zero)
            {
                log("Explorer window not found for " + folder);
                return;
            }
            CaptureHwnd(hwnd, path);
            log("Saved " + path);
        }
        catch (Exception ex)
        {
            log("Explorer capture skipped: " + ex.Message);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private static IntPtr FindExplorerWindow(string folder)
    {
        var leaf = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var sb = new System.Text.StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            var title = sb.ToString();
            if (title.Contains(leaf, StringComparison.OrdinalIgnoreCase) ||
                title.Contains(folder, StringComparison.OrdinalIgnoreCase))
            {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void CaptureHwnd(IntPtr hwnd, string path)
    {
        GetWindowRect(hwnd, out var rect);
        var w = Math.Max(1, rect.Right - rect.Left);
        var h = Math.Max(1, rect.Bottom - rect.Top);
        using var bmp = new System.Drawing.Bitmap(w, h);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        var hdc = g.GetHdc();
        var printed = PrintWindow(hwnd, hdc, 2);
        g.ReleaseHdc(hdc);
        if (!printed)
            g.CopyFromScreen(Math.Max(0, rect.Left), Math.Max(0, rect.Top), 0, 0, new System.Drawing.Size(w, h));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private sealed record HighlightMark(FrameworkElement Element, int Number);
}
