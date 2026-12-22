using System.Diagnostics;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;

namespace MiMonitor;

public partial class App : Application
{
    const string MutexName = "MiMonitor.SingleInstance";
    const string ShowEventName = "MiMonitor.Show";

    static Mutex? _mutex;
    static EventWaitHandle? _showEvent;
    static AppConfig _cfg = new();
    static Monitor? _monitor;
    static WidgetController? _widget;
    static Tray? _tray;
    static MainWindow? _main;

    public static bool Exiting { get; private set; }
    /// <summary>--preview: never write the user's config.</summary>
    public static bool PreviewMode { get; set; }

    public static bool IsElevated { get; } =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public static void SaveConfig()
    {
        if (PreviewMode) return;
        try { _cfg.Save(); }
        catch (Exception ex) { Log.Write("config_save_failed " + ex.Message); }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Write("unhandled " + ex.Exception);
            ex.Handled = true;
        };

        int preview = Array.IndexOf(e.Args, "--preview");
        if (preview >= 0)
        {
            Preview.Run(preview + 1 < e.Args.Length ? e.Args[preview + 1] : ".");
            return;
        }

        _mutex = new Mutex(true, MutexName, out bool first);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        if (!first)
        {
            _showEvent.Set(); // the running copy opens its window
            Shutdown();
            return;
        }
        new Thread(() =>
        {
            while (_showEvent.WaitOne())
                Dispatcher.BeginInvoke(() => _main?.ShowAndActivate());
        }) { IsBackground = true }.Start();

        _cfg = AppConfig.Load();
        _monitor = new Monitor(_cfg, Dispatcher);
        _widget = new WidgetController(_cfg, _monitor);
        _main = new MainWindow(_cfg, _monitor, _widget);
        MainWindow = _main;
        _tray = new Tray { WidgetVisible = () => _widget.Visible };
        _tray.OpenMain += () => _main.ShowAndActivate();
        _tray.ToggleWidget += () => _widget.Visible = !_widget.Visible;
        _widget.OpenMainRequested += () => _main.ShowAndActivate();
        _monitor.Updated += UpdateTrayText;

        _widget.Apply();
        bool minimized = _cfg.StartMinimized || e.Args.Contains("--autostart");
        if (!minimized || !_cfg.WidgetVisible) _main.Show();
        _monitor.Start();
        Log.Write($"start elevated={IsElevated} args={string.Join(' ', e.Args)}");
    }

    static void UpdateTrayText()
    {
        if (_tray == null || _widget == null) return;
        var parts = _widget.Shown().Take(4).Select(s => $"{s.Name}: {s.ValueText}");
        _tray.Text = "MiMonitor\n" + string.Join("\n", parts);
    }

    public static void Quit()
    {
        if (Exiting) return;
        Exiting = true;
        _main?.RememberPlacement();
        _widget?.Close();
        SaveConfig();
        _main?.Close();
        _tray?.Dispose();
        _monitor?.Dispose();
        Current.Shutdown();
    }

    /// <summary>Starts a new copy (to switch driver) once this one has let go of the driver and the lock.</summary>
    public static void Restart()
    {
        var exe = Environment.ProcessPath;
        Quit();
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        if (exe != null) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
    }
}
