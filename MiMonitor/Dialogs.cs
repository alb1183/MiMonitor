using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace MiMonitor;

// Ui is the same helper as in Soundboard (L:\Claude\soundboard\Dialogs.cs), so the dialogs look alike.
/// <summary>Helpers for the dark custom-chrome windows and small dialogs built in code.</summary>
static class Ui
{
    public static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
    public static FontFamily Icons => (FontFamily)Application.Current.FindResource("Icons");

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Rounded corners + dark frame on Windows 11 (ignored on older versions).</summary>
    public static void Polish(Window w)
    {
        void Apply()
        {
            var h = new WindowInteropHelper(w).Handle;
            int round = 2, dark = 1, border = 0x00332C2C; // COLORREF 0x00BBGGRR
            DwmSetWindowAttribute(h, 33, ref round, 4);   // DWMWA_WINDOW_CORNER_PREFERENCE = round
            DwmSetWindowAttribute(h, 20, ref dark, 4);    // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(h, 34, ref border, 4);  // DWMWA_BORDER_COLOR
        }
        if (new WindowInteropHelper(w).Handle != IntPtr.Zero) Apply();
        else w.SourceInitialized += (_, _) => Apply();
    }

    /// <summary>Gives a dialog window the app's own dark title bar and puts <paramref name="body"/> under it.</summary>
    public static void Chrome(Window w, UIElement body)
    {
        w.Background = Res("Bg");
        w.Foreground = Res("Fg");
        w.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false;
        WindowChrome.SetWindowChrome(w, new WindowChrome
        {
            CaptionHeight = 42, ResizeBorderThickness = new Thickness(0),
            GlassFrameThickness = new Thickness(0, 0, 0, 1), UseAeroCaptionButtons = false,
        });

        var close = new Button
        {
            Content = "\uE8BB", Style = (Style)Application.Current.FindResource("CloseButton"),
            HorizontalAlignment = HorizontalAlignment.Right, Height = 42,
        };
        close.Click += (_, _) => w.Close();
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);

        var title = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Window.Title)) { Source = w });

        var header = new Grid { Height = 42, Background = Res("Panel"), Children = { title, close } };
        DockPanel.SetDock(header, Dock.Top);
        w.Content = new DockPanel { Children = { header, body } };
        Polish(w);
    }

    public static Window Dialog(Window? owner, string title, double width)
    {
        var w = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        if (owner != null && owner.IsLoaded) w.Owner = owner;
        return w;
    }

    public static TextBlock Label(string text, double top = 0) => new()
    {
        Text = text, Margin = new Thickness(0, top, 0, 5), Foreground = Res("FgDim"),
    };

    public static StackPanel Buttons(Window w, string okText, Func<bool>? validate = null, bool danger = false, string? cancelText = "Cancelar")
    {
        var ok = new Button { Content = okText, IsDefault = true, MinWidth = 90, Background = Res(danger ? "Danger" : "Accent") };
        ok.Click += (_, _) => { if (validate?.Invoke() ?? true) w.DialogResult = true; };
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
        };
        if (cancelText != null)
            panel.Children.Add(new Button { Content = cancelText, IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) });
        panel.Children.Add(ok);
        return panel;
    }

    static bool Message(Window? owner, string text, string title, string icon, Brush iconBrush,
                        string okText, string? cancelText, bool danger)
    {
        var w = Dialog(owner, title, 420);
        var row = new DockPanel();
        var ico = new TextBlock
        {
            Text = icon, FontFamily = Icons, FontSize = 24, Foreground = iconBrush,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0),
        };
        DockPanel.SetDock(ico, Dock.Left);
        row.Children.Add(ico);
        row.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 20 });
        Chrome(w, new StackPanel
        {
            Margin = new Thickness(20, 18, 20, 18),
            Children = { row, Buttons(w, okText, null, danger, cancelText) },
        });
        return w.ShowDialog() == true;
    }

    public static void Alert(Window? owner, string text, string title = "MiMonitor") =>
        Message(owner, text, title, "\uE946", Res("Accent"), "Aceptar", null, false);

    public static void Warn(Window? owner, string text, string title = "MiMonitor") =>
        Message(owner, text, title, "\uE7BA", new SolidColorBrush(Color.FromRgb(0xF0, 0xA0, 0x40)), "Aceptar", null, false);

    public static bool Confirm(Window? owner, string text, string title, string okText, bool danger = true) =>
        Message(owner, text, title, danger ? "\uE7BA" : "\uE9CE", danger ? Res("Danger") : Res("Accent"), okText, "Cancelar", danger);
}

static class PromptWindow
{
    public static string? Ask(Window owner, string title, string label, string initial)
    {
        var w = Ui.Dialog(owner, title, 380);
        var box = new TextBox { Text = initial };
        Ui.Chrome(w, new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 18),
            Children = { Ui.Label(label), box, Ui.Buttons(w, "Aceptar") },
        });
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return w.ShowDialog() == true ? box.Text : null;
    }
}

