using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MiMonitor;

/// <summary>
/// `MiMonitor --preview <folder>`: reads the real sensors for a few seconds and saves PNGs of the
/// main window and the widget, without showing anything or touching config.json.
/// Run it as `dotnet MiMonitor.dll --preview dist` to skip the UAC prompt (fewer sensors then).
/// </summary>
static class Preview
{
    public static void Run(string folder)
    {
        App.PreviewMode = true;
        Directory.CreateDirectory(folder);
        var app = Application.Current;
        var cfg = new AppConfig { IntervalMs = 400, WidgetVisible = true };
        var monitor = new Monitor(cfg, app.Dispatcher);
        var widget = new WidgetController(cfg, monitor);
        var main = new MainWindow(cfg, monitor, widget) { ShowActivated = false, Width = 1180, Height = 780 };
        main.WindowStartupLocation = WindowStartupLocation.Manual;
        main.Left = -30000;
        main.Top = -30000;
        main.Show();
        widget.Apply();
        if (widget.Window is { } w) { w.Left = -30000; w.Top = -30000; }

        int reads = 0;
        monitor.Updated += () =>
        {
            if (++reads != 14) return;
            try
            {
                for (int i = 0; i < Math.Min(3, monitor.Hardware.Count); i++)
                {
                    main.SelectHardware(i);
                    main.UpdateLayout();
                    Save(Render((FrameworkElement)main.Content, Ui.Res("Bg"), 0, 1), Path.Combine(folder, $"preview-main-{i}.png"));
                }
                if (widget.Window is { } ww)
                {
                    // a dusky "wallpaper" behind the widget, as on a desktop
                    var desk = new LinearGradientBrush(Color.FromRgb(0x2B, 0x2F, 0x4A), Color.FromRgb(0x4A, 0x36, 0x52), 45);
                    foreach (var style in new[] { "compact", "cards" })
                    {
                        cfg.WidgetStyle = style;
                        widget.Refresh();
                        ww.UpdateLayout();
                        Save(Render((FrameworkElement)ww.Content, desk, 28, ww.Opacity),
                            Path.Combine(folder, style == "compact" ? "preview-widget.png" : "preview-widget-cards.png"));
                    }
                    cfg.WidgetStyle = "compact";
                }
                var settings = new SettingsWindow(main, cfg).Window;
                settings.WindowStartupLocation = WindowStartupLocation.Manual;
                settings.ShowActivated = false;
                settings.Left = -30000;
                settings.Show();
                settings.UpdateLayout();
                Save(Render((FrameworkElement)settings.Content, Ui.Res("Bg"), 0, 1), Path.Combine(folder, "preview-settings.png"));
                settings.Close();
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(folder, "preview-error.txt"), ex.ToString()); }
            monitor.Dispose();
            app.Shutdown();
        };
        monitor.Start();
    }

    static BitmapSource Render(FrameworkElement e, Brush backdrop, double margin, double opacity)
    {
        const double scale = 1.5;
        double w = e.ActualWidth + 2 * margin, h = e.ActualHeight + 2 * margin;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(backdrop, null, new Rect(0, 0, w, h));
            dc.PushOpacity(opacity);
            dc.DrawRectangle(new VisualBrush(e), null, new Rect(margin, margin, e.ActualWidth, e.ActualHeight));
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(dv);
        return bmp;
    }

    static void Save(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(path);
        enc.Save(f);
    }
}
