using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using XamaMaster.Services;

namespace XamaMaster.Views;

/// <summary>Import shop rating exports, compile per-movie averages, export producer files, and view a producer file.</summary>
public static class FeedbackWindow
{
    public static void Show(Window owner)
    {
        var compiler = new FeedbackCompiler();
        var win = new Window
        {
            Title = "Ratings and comments",
            Width = 980,
            Height = 700,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White,
            Foreground = Brushes.Black,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
        };
        var root = new DockPanel { Margin = new Thickness(12) };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(status);

        var movies = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column, SelectionMode = DataGridSelectionMode.Single,
            Height = 240,
        };
        movies.Columns.Add(new DataGridTextColumn { Header = "Movie", Binding = new System.Windows.Data.Binding("Title"), Width = 260 });
        movies.Columns.Add(new DataGridTextColumn { Header = "Average", Binding = new System.Windows.Data.Binding("AverageRating"), Width = 80 });
        movies.Columns.Add(new DataGridTextColumn { Header = "Ratings", Binding = new System.Windows.Data.Binding("RatingCount"), Width = 80 });
        movies.Columns.Add(new DataGridTextColumn { Header = "Comments", Binding = new System.Windows.Data.Binding("CommentCount"), Width = 90 });
        movies.Columns.Add(new DataGridTextColumn { Header = "Video ID", Binding = new System.Windows.Data.Binding("VideoId"), Width = 280 });

        var comments = new ListBox { Height = 180, Margin = new Thickness(0, 8, 0, 0) };

        void Reload()
        {
            var list = compiler.Compile();
            movies.ItemsSource = list;
            status.Text = $"{compiler.ShopFilesImported} shop file(s) · {compiler.RatingCount} rating(s) · {compiler.CommentCount} comment(s) · {list.Count} movie(s).";
        }

        movies.SelectionChanged += (_, _) =>
        {
            comments.Items.Clear();
            if (movies.SelectedItem is not FeedbackCompiler.ProducerMovie m) return;
            foreach (var c in m.Comments)
                comments.Items.Add($"{c.CreatedAtUtc}  {c.ShopName}: {c.Text}");
            if (m.Comments.Count == 0) comments.Items.Add("No comments for this movie.");
        };

        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        Button B(string text, RoutedEventHandler click)
        {
            var b = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 6) };
            b.Click += click;
            return b;
        }
        buttons.Children.Add(B("Import shop export…", (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "Shop feedback (*.json)|*.json|All files|*.*", Multiselect = true, Title = "Import shop ratings and comments" };
            if (dlg.ShowDialog(win) != true) return;
            var added = 0;
            foreach (var path in dlg.FileNames)
            {
                try { added += compiler.ImportShopFile(path); }
                catch (Exception ex) { MessageBox.Show(win, Path.GetFileName(path) + ": " + ex.Message, "Import failed"); }
            }
            Reload();
            status.Text += $" Imported {added} new row(s).";
        }));
        buttons.Children.Add(B("Export all movies…", (_, _) => SaveProducer(win, compiler, null)));
        buttons.Children.Add(B("Export selected movie…", (_, _) =>
        {
            if (movies.SelectedItem is not FeedbackCompiler.ProducerMovie m)
            {
                MessageBox.Show(win, "Select a movie first.", "Ratings and comments");
                return;
            }
            SaveProducer(win, compiler, m.VideoId);
        }));
        buttons.Children.Add(B("Open producer file…", (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "Producer feedback (*.json)|*.json", Title = "Open producer feedback file" };
            if (dlg.ShowDialog(win) != true) return;
            var doc = FeedbackCompiler.ParseProducerFile(File.ReadAllText(dlg.FileName));
            if (doc == null) { MessageBox.Show(win, "This is not a producer feedback file.", "Open failed"); return; }
            movies.ItemsSource = doc.Movies;
            status.Text = $"Viewing {Path.GetFileName(dlg.FileName)} · {doc.Movies.Count} movie(s). Format {doc.Format} v{doc.Version}.";
        }));

        var hint = new TextBlock
        {
            Text = "Shops export ratings from X Seller Admin → Ratings, copy the JSON to USB, and bring it here. " +
                   "Export a producer file for one movie or for all movies. The format is documented in docs/FEEDBACK.md.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
            Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x60)),
        };
        DockPanel.SetDock(buttons, Dock.Top);
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(buttons);
        root.Children.Add(hint);
        var body = new StackPanel();
        body.Children.Add(movies);
        body.Children.Add(new TextBlock { Text = "Comments for the selected movie", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
        body.Children.Add(comments);
        root.Children.Add(body);
        win.Content = root;
        Reload();
        win.ShowDialog();
    }

    static void SaveProducer(Window win, FeedbackCompiler compiler, string? videoId)
    {
        var dlg = new SaveFileDialog
        {
            FileName = videoId == null ? "producer-feedback-all.json" : "producer-feedback-movie.json",
            Filter = "Producer feedback (*.json)|*.json",
        };
        if (dlg.ShowDialog(win) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, System.Text.Json.JsonSerializer.Serialize(
                compiler.BuildProducerFile(videoId),
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
            MessageBox.Show(win, "Saved " + dlg.FileName, "Ratings and comments");
        }
        catch (Exception ex) { MessageBox.Show(win, ex.Message, "Export failed"); }
    }
}
