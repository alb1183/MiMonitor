using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MiMonitor;

/// <summary>Ajustes, built in code like Soundboard's dialogs.</summary>
sealed class SettingsWindow
{
    static readonly (string text, int ms)[] Intervals = { ("0,5 s", 500), ("1 s", 1000), ("2 s", 2000), ("5 s", 5000) };
    static readonly (string text, string value)[] Drivers =
    {
        ("Automático (PawnIO si está instalado)", ""), ("PawnIO", "PawnIo"), ("HAWK", "Hawk"),
    };

    readonly Window _w;
    readonly AppConfig _cfg;
    readonly ComboBox _interval = new(), _driver = new();
    readonly CheckBox _hidden, _virtualNics, _startup, _minimized, _tray;
    readonly ComboBox _style = new();
    readonly Slider _opacity;
    readonly List<(CheckBox box, Action<bool> set)> _hardware = new();

    public SettingsWindow(Window owner, AppConfig cfg)
    {
        _cfg = cfg;
        _w = Ui.Dialog(owner, "Ajustes", 460);

        foreach (var (text, _) in Intervals) _interval.Items.Add(text);
        _interval.SelectedIndex = Math.Max(0, Array.FindIndex(Intervals, i => i.ms == cfg.IntervalMs));
        foreach (var (text, _) in Drivers) _driver.Items.Add(text);
        _driver.SelectedIndex = Math.Max(0, Array.FindIndex(Drivers, d => string.Equals(d.value, cfg.Driver, StringComparison.OrdinalIgnoreCase)));

        var read = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(120) }, new ColumnDefinition { Width = new GridLength(12) }, new ColumnDefinition() } };
        var a = new StackPanel { Children = { Ui.Label("Actualizar cada"), _interval } };
        var b = new StackPanel { Children = { Ui.Label("Driver (al reiniciar)"), _driver } };
        Grid.SetColumn(b, 2);
        read.Children.Add(a);
        read.Children.Add(b);

        var hw = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = new GridLength(24) }, new ColumnDefinition() } };
        void Hw(string text, bool value, Action<bool> set)
        {
            var box = new CheckBox { Content = text, IsChecked = value };
            int i = _hardware.Count;
            if (i % 2 == 0) hw.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(box, i / 2);
            Grid.SetColumn(box, i % 2 == 0 ? 0 : 2);
            hw.Children.Add(box);
            _hardware.Add((box, set));
        }
        Hw("Procesador", cfg.CpuEnabled, v => cfg.CpuEnabled = v);
        Hw("Tarjeta gráfica", cfg.GpuEnabled, v => cfg.GpuEnabled = v);
        Hw("Memoria", cfg.MemoryEnabled, v => cfg.MemoryEnabled = v);
        Hw("Placa base", cfg.MotherboardEnabled, v => cfg.MotherboardEnabled = v);
        Hw("Almacenamiento", cfg.StorageEnabled, v => cfg.StorageEnabled = v);
        Hw("Red", cfg.NetworkEnabled, v => cfg.NetworkEnabled = v);
        Hw("Refrigeración", cfg.ControllerEnabled, v => cfg.ControllerEnabled = v);
        Hw("Fuente de alimentación", cfg.PsuEnabled, v => cfg.PsuEnabled = v);
        Hw("Batería", cfg.BatteryEnabled, v => cfg.BatteryEnabled = v);

        _hidden = new CheckBox { Content = "Mostrar sensores ocultos", IsChecked = cfg.ShowHidden };
        _virtualNics = new CheckBox { Content = "Mostrar adaptadores de red virtuales", IsChecked = cfg.ShowVirtualNics };
        _style.Items.Add("Compacto (filas)");
        _style.Items.Add("Tarjetas (número grande y pastillas)");
        _style.SelectedIndex = cfg.WidgetStyle == "cards" ? 1 : 0;
        _startup = new CheckBox { Content = "Iniciar con Windows", IsChecked = Autostart.Enabled };
        _minimized = new CheckBox { Content = "Al iniciar, mostrar solo el widget", IsChecked = cfg.StartMinimized };
        _tray = new CheckBox { Content = "Al cerrar la ventana, seguir en la bandeja", IsChecked = cfg.CloseToTray };

        var opacityLabel = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, Foreground = Ui.Res("FgDim"), VerticalAlignment = VerticalAlignment.Center };
        _opacity = new Slider { Minimum = 50, Maximum = 100, Value = Math.Round(cfg.WidgetOpacity * 100), VerticalAlignment = VerticalAlignment.Center };
        _opacity.ValueChanged += (_, _) => opacityLabel.Text = $"{_opacity.Value:0} %";
        opacityLabel.Text = $"{_opacity.Value:0} %";
        var opacityRow = new DockPanel { Children = { opacityLabel, _opacity } };
        DockPanel.SetDock(opacityLabel, Dock.Right);

        var openData = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 8, 12, 8),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = "\uE838", FontFamily = Ui.Icons, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) },
                    new TextBlock { Text = "Abrir carpeta de datos" },
                },
            },
        };
        openData.Click += (_, _) =>
        {
            System.IO.Directory.CreateDirectory(AppConfig.Dir);
            Process.Start("explorer.exe", AppConfig.Dir);
        };

        Ui.Chrome(_w, new StackPanel
        {
            Margin = new Thickness(20, 12, 20, 18),
            Children =
            {
                Section("LECTURA", 0), read,
                Section("HARDWARE"), hw,
                Section("SENSORES"), _hidden, _virtualNics,
                Section("WIDGET"), Ui.Label("Estilo"), _style, Ui.Label("Opacidad", 12), opacityRow,
                Section("VENTANA"), _startup, _minimized, _tray,
                Section("DATOS"), openData,
                Ui.Buttons(_w, "Guardar", Validate),
            },
        });
    }

    static TextBlock Section(string text, double top = 18) => new()
    {
        Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("FgDim"),
        Margin = new Thickness(0, top, 0, 8),
    };

    public bool DriverChanged { get; private set; }
    public bool HiddenChanged { get; private set; }

    bool Validate()
    {
        var driver = Drivers[Math.Max(0, _driver.SelectedIndex)].value;
        DriverChanged = !string.Equals(driver, _cfg.Driver, StringComparison.OrdinalIgnoreCase);
        HiddenChanged = _hidden.IsChecked == true != _cfg.ShowHidden || _virtualNics.IsChecked == true != _cfg.ShowVirtualNics;
        _cfg.ShowVirtualNics = _virtualNics.IsChecked == true;
        _cfg.WidgetStyle = _style.SelectedIndex == 1 ? "cards" : "compact";

        _cfg.IntervalMs = Intervals[Math.Max(0, _interval.SelectedIndex)].ms;
        _cfg.Driver = driver;
        foreach (var (box, set) in _hardware) set(box.IsChecked == true);
        _cfg.ShowHidden = _hidden.IsChecked == true;
        _cfg.StartMinimized = _minimized.IsChecked == true;
        _cfg.CloseToTray = _tray.IsChecked == true;
        _cfg.WidgetOpacity = _opacity.Value / 100;

        bool startup = _startup.IsChecked == true;
        if (startup != Autostart.Enabled)
        {
            try { Autostart.Enabled = startup; }
            catch (Exception ex)
            {
                Ui.Warn(_w, "No se pudo cambiar el inicio con Windows:\n" + ex.Message, "Ajustes");
                return false;
            }
        }
        return true;
    }

    public bool? ShowDialog() => _w.ShowDialog();

    /// <summary>For --preview.</summary>
    internal Window Window => _w;
}

/// <summary>
/// "Iniciar con Windows" through Task Scheduler, as upstream does: a Run key cannot start an
/// elevated app without a UAC prompt, a task with the highest run level can.
/// </summary>
static class Autostart
{
    const string TaskName = "MiMonitor";

    public static bool Enabled
    {
        get => Run("/Query /TN " + TaskName, out _) == 0;
        set
        {
            if (!value)
            {
                if (Run($"/Delete /TN {TaskName} /F", out var err) != 0) throw new InvalidOperationException(err);
                return;
            }
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Ruta del ejecutable desconocida.");
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            // schtasks /Create /SC ONLOGON would stop the app after 72 h and on battery, hence the XML
            var xml = $"""
                <?xml version="1.0" encoding="UTF-16"?>
                <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                  <RegistrationInfo><Description>Inicia MiMonitor al iniciar sesión.</Description></RegistrationInfo>
                  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{Esc(user)}</UserId></LogonTrigger></Triggers>
                  <Principals><Principal id="Author"><UserId>{Esc(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
                  <Settings>
                    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                    <Priority>5</Priority>
                  </Settings>
                  <Actions Context="Author"><Exec><Command>{Esc(exe)}</Command><Arguments>--autostart</Arguments></Exec></Actions>
                </Task>
                """;
            var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"MiMonitor_task_{Guid.NewGuid():N}.xml");
            try
            {
                System.IO.File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
                if (Run($"/Create /TN {TaskName} /XML \"{file}\" /F", out var err) != 0) throw new InvalidOperationException(err);
            }
            finally { try { System.IO.File.Delete(file); } catch { } }
        }
    }

    static string Esc(string s) => System.Security.SecurityElement.Escape(s) ?? s;

    static int Run(string args, out string error)
    {
        using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true,
        })!;
        p.StandardOutput.ReadToEnd();
        error = p.StandardError.ReadToEnd().Trim();
        p.WaitForExit();
        return p.ExitCode;
    }
}
