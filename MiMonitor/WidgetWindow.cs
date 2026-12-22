using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LibreHardwareMonitor.Hardware;

namespace MiMonitor;

/// <summary>Which sensors the widget shows, and the widget window itself.</summary>
sealed class WidgetController
{
    readonly AppConfig _cfg;
    readonly Monitor _monitor;
    WidgetWindow? _window;

    public WidgetController(AppConfig cfg, Monitor monitor)
    {
        _cfg = cfg;
        _monitor = monitor;
        _monitor.StructureChanged += () =>
        {
            if (_cfg.WidgetSensors == null && _monitor.Sensors.Count > 0)
            {
                _cfg.WidgetSensors = Defaults();
                App.SaveConfig();
            }
            Refresh();
        };
    }

    /// <summary>Raised when the list of widget sensors or the widget visibility changes.</summary>
    public event Action? Changed;
    /// <summary>Asks the app to show the main window.</summary>
    public event Action? OpenMainRequested;

    public IReadOnlyList<string> Ids => _cfg.WidgetSensors ?? (IReadOnlyList<string>)Array.Empty<string>();

    public bool Contains(SensorView s) => Ids.Contains(s.Id);
    public bool IsFeatured(SensorView s) => Shown().FirstOrDefault() == s;

    /// <summary>Widget sensors that exist right now, in order.</summary>
    public List<SensorView> Shown() =>
        Ids.Select(id => _monitor.Sensors.GetValueOrDefault(id)).OfType<SensorView>().ToList();

    public void Toggle(SensorView s)
    {
        var list = _cfg.WidgetSensors ??= new List<string>();
        if (!list.Remove(s.Id)) list.Add(s.Id);
        Commit();
    }

    public void Feature(SensorView s)
    {
        var list = _cfg.WidgetSensors ??= new List<string>();
        list.Remove(s.Id);
        list.Insert(0, s.Id);
        Commit();
    }

    public void Remove(SensorView s)
    {
        _cfg.WidgetSensors?.Remove(s.Id);
        Commit();
    }

    void Commit()
    {
        foreach (var sv in _monitor.Sensors.Values) sv.OnWidget = Ids.Contains(sv.Id);
        App.SaveConfig();
        Refresh();
        Changed?.Invoke();
    }

    public bool Visible
    {
        get => _cfg.WidgetVisible;
        set
        {
            _cfg.WidgetVisible = value;
            App.SaveConfig();
            Apply();
            Changed?.Invoke();
        }
    }

    public bool Topmost
    {
        get => _cfg.WidgetTopmost;
        set { _cfg.WidgetTopmost = value; App.SaveConfig(); _window?.ApplyTopmost(); }
    }

    public void Apply()
    {
        if (_cfg.WidgetVisible)
        {
            if (_window == null)
            {
                _window = new WidgetWindow(this, _cfg);
                _window.Closed += (_, _) => _window = null;
                _window.Rebuild(Shown(), _monitor);
            }
            _window.Show();
        }
        else _window?.Hide();
    }

    public void Refresh() => _window?.Rebuild(Shown(), _monitor);
    public void ApplyOpacity() => _window?.ApplyOpacity();
    public void RequestMain() => OpenMainRequested?.Invoke();
    public void Close() { _window?.SavePosition(); _window?.Close(); }

    public WidgetWindow? Window => _window;

    /// <summary>A useful first set: CPU and GPU temperature and load, memory load, the first drive's temperature.</summary>
    List<string> Defaults()
    {
        var all = _monitor.Hardware.SelectMany(h => h.Sensors).ToList();
        var picked = new List<string>();
        void Pick(Func<SensorView, bool> filter, params string[] names)
        {
            var candidates = all.Where(filter).ToList();
            var hit = names.Select(n => candidates.FirstOrDefault(s => s.Sensor.Name == n)).FirstOrDefault(s => s != null)
                      ?? (names.Length == 0 ? candidates.FirstOrDefault() : null);
            if (hit != null && !picked.Contains(hit.Id)) picked.Add(hit.Id);
        }
        bool Cpu(SensorView s) => s.Root.HardwareType == HardwareType.Cpu;
        bool Gpu(SensorView s) => s.Root.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;
        // the discrete card: NVIDIA first, otherwise the GPU with the most sensors (an iGPU has fewer)
        var firstGpu = _monitor.Hardware.Where(h => Gpu(h.Sensors[0]))
            .OrderBy(h => h.Hardware.HardwareType == HardwareType.GpuNvidia ? 0 : 1).ThenByDescending(h => h.Count)
            .FirstOrDefault()?.Hardware;

        Pick(s => Cpu(s) && s.Type == SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)", "Core Average", "Core Max");
        Pick(s => Cpu(s) && s.Type == SensorType.Load, "CPU Total");
        Pick(s => s.Root == firstGpu && s.Type == SensorType.Temperature, "GPU Core", "GPU Hot Spot");
        Pick(s => s.Root == firstGpu && s.Type == SensorType.Load, "GPU Core", "D3D 3D");
        Pick(s => s.Root.HardwareType == HardwareType.Memory && s.Type == SensorType.Load, "Memory");
        Pick(s => s.Root.HardwareType == HardwareType.Storage && s.Type == SensorType.Temperature, "Temperature", "Composite Temperature", "Temperature 1");
        return picked;
    }
}

/// <summary>
/// The desktop card. Same look as a MiAgenda card in the "Noche" theme: graphite card, ivory type,
/// a big light number up top (the date there, the main sensor here), coloured pills below, grouped
/// under small capitals (days there, hardware here).
/// </summary>
sealed class WidgetWindow : Window
{
    const double CardWidth = 320, CompactWidth = 270, Pad = 16;
    static readonly Color Card = Format.Rgb(0x16161A), Text = Format.Rgb(0xEDE9E3), White = Colors.White;

    readonly WidgetController _owner;
    readonly AppConfig _cfg;
    readonly StackPanel _body = new();
    readonly Border _frame;

    public WidgetWindow(WidgetController owner, AppConfig cfg)
    {
        _owner = owner;
        _cfg = cfg;
        Title = "MiMonitor Widget";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = CardWidth;
        FontFamily = (FontFamily)FindResource("TextFont");
        Foreground = new SolidColorBrush(Text);
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _frame = new Border
        {
            Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(12),
            BorderBrush = (Brush)FindResource("NightHairline"), BorderThickness = new Thickness(1),
            Padding = new Thickness(Pad, 14, Pad, Pad), Child = _body,
        };
        Content = _frame;
        ApplyOpacity();
        ContextMenu = BuildMenu();

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            try { DragMove(); } catch (InvalidOperationException) { }
            SavePosition();
        };

        if (!double.IsNaN(cfg.WidgetX) && !double.IsNaN(cfg.WidgetY) && OnScreen(cfg.WidgetX, cfg.WidgetY))
        {
            Left = cfg.WidgetX;
            Top = cfg.WidgetY;
        }
        else
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - CardWidth - 28;
            Top = area.Top + 28;
        }
        SourceInitialized += (_, _) => { Native.MakeToolWindow(this); ApplyTopmost(); };
    }

    static bool OnScreen(double x, double y) =>
        x > SystemParameters.VirtualScreenLeft - 100 && y > SystemParameters.VirtualScreenTop - 20 &&
        x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60 &&
        y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;

    public void SavePosition()
    {
        _cfg.WidgetX = Left;
        _cfg.WidgetY = Top;
        App.SaveConfig();
    }

    /// <summary>Whole-card opacity, like MiAgenda's glass mode (theme.GLASS_ALPHA).</summary>
    public void ApplyOpacity() => Opacity = Math.Clamp(_cfg.WidgetOpacity, 0.5, 1);

    /// <summary>
    /// "Fijar encima" puts the card above every window. Otherwise it is owned by the desktop
    /// window, which keeps it visible after Win+D and below normal windows.
    /// </summary>
    public void ApplyTopmost()
    {
        Topmost = _cfg.WidgetTopmost;
        Native.SetDesktopOwner(this, !_cfg.WidgetTopmost);
    }

    ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear();
            menu.Items.Add(Item("Abrir MiMonitor", "\uE8A7", _owner.RequestMain));
            menu.Items.Add(Item(_cfg.WidgetTopmost ? "Dejar de fijar encima" : "Fijar encima", _cfg.WidgetTopmost ? "\uE840" : "\uE718",
                () => _owner.Topmost = !_owner.Topmost));
            bool compact = _cfg.WidgetStyle != "cards";
            menu.Items.Add(Item(compact ? "Estilo tarjetas" : "Estilo compacto", compact ? "\uEB41" : "\uE8FD", () =>
            {
                _cfg.WidgetStyle = compact ? "cards" : "compact";
                App.SaveConfig();
                _owner.Refresh();
            }));
            menu.Items.Add(Item("Ocultar widget", "\uE711", () => _owner.Visible = false));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Salir", "\uE7E8", App.Quit));
        };
        menu.Items.Add(new MenuItem());
        return menu;
    }

    static MenuItem Item(string text, string icon, Action click)
    {
        var item = new MenuItem { Header = text, Tag = icon };
        item.Click += (_, _) => click();
        return item;
    }

    // ================= content =================

    static Binding Bind(SensorView s, string path) => new(path) { Source = s, Mode = BindingMode.OneWay };

    TextBlock T(double size, Brush brush, string font = "TextFont", FontWeight? weight = null) => new()
    {
        FontSize = size, Foreground = brush, FontFamily = (FontFamily)FindResource(font),
        FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    Brush R(string key) => (Brush)FindResource(key);

    public void Rebuild(List<SensorView> sensors, Monitor monitor)
    {
        foreach (var c in _cleanup) c();
        _cleanup.Clear();
        _body.Children.Clear();
        bool compact = _cfg.WidgetStyle != "cards";
        Width = compact ? CompactWidth : CardWidth;
        _frame.CornerRadius = new CornerRadius(compact ? 10 : 12);
        _frame.Padding = compact ? new Thickness(12, 9, 12, 10) : new Thickness(Pad, 14, Pad, Pad);
        if (compact && sensors.Count > 0)
        {
            BuildCompact(sensors);
            return;
        }
        var featured = sensors.FirstOrDefault();

        // ---- header: label + chip on the left, open / more on the right (MiAgenda's "MARTES  W48") ----
        var header = new DockPanel { Height = 26 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, -4, -6, 0) };
        var open = IconButton("\uE8A7", "Abrir MiMonitor");
        open.Click += (_, _) => _owner.RequestMain();
        var more = IconButton("\uE712", "Más opciones");
        more.Click += (_, _) => { ContextMenu.PlacementTarget = more; ContextMenu.IsOpen = true; };
        buttons.Children.Add(open);
        buttons.Children.Add(more);
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);

        var label = T(13, R("NightRed"), "TextFont", FontWeights.SemiBold);
        label.VerticalAlignment = VerticalAlignment.Center;
        var chip = new Border
        {
            CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Format.Rgb(0x2B2A2E)),
            Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        var chipText = T(12, R("NightSecondary"), "SmallFont", FontWeights.SemiBold);
        chip.Child = chipText;
        var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { label, chip } };
        header.Children.Add(left);
        _body.Children.Add(header);

        if (featured == null)
        {
            label.Text = monitor.IsOpen ? "MIMONITOR" : "DETECTANDO…";
            chip.Visibility = Visibility.Collapsed;
            var empty = T(14, R("NightSecondary"));
            empty.TextWrapping = TextWrapping.Wrap;
            empty.TextTrimming = TextTrimming.None;
            empty.Margin = new Thickness(0, 14, 0, 4);
            empty.Text = monitor.IsOpen
                ? "Abre MiMonitor y marca sensores con la estrella para verlos aquí."
                : "Leyendo los sensores…";
            _body.Children.Add(empty);
            return;
        }

        label.Text = featured.Name.ToUpperInvariant();
        chipText.SetBinding(TextBlock.TextProperty, new Binding(nameof(SensorView.MaxText))
        {
            Source = featured, Mode = BindingMode.OneWay, StringFormat = "máx {0}",
        });

        // ---- big number (the "24" of MiAgenda) with the sparkline to its right ----
        var big = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        big.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        big.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var number = new TextBlock
        {
            FontSize = 44, FontFamily = (FontFamily)FindResource("DisplayLight"), Foreground = new SolidColorBrush(White),
        };
        var unit = new TextBlock
        {
            FontSize = 18, FontFamily = (FontFamily)FindResource("Display"), Foreground = R("NightSecondary"),
            Margin = new Thickness(6, 0, 0, 9), VerticalAlignment = VerticalAlignment.Bottom,
        };
        void PaintBig()
        {
            var (n, u) = Format.Split(featured.Type, featured.Value);
            number.Text = n;
            unit.Text = u;
            number.Foreground = featured.IsHot ? R("NightRed") : new SolidColorBrush(White);
        }
        PaintBig();
        featured.Updated += PaintBig;
        _cleanup.Add(() => featured.Updated -= PaintBig);
        var numberRow = new StackPanel { Orientation = Orientation.Horizontal, Children = { number, unit } };
        var spark = Sparkline.For(featured);
        spark.Height = 40;
        spark.Margin = new Thickness(18, 10, 0, 8);
        Grid.SetColumn(spark, 1);
        big.Children.Add(numberRow);
        big.Children.Add(spark);
        _body.Children.Add(big);

        var sub = T(16, R("NightSecondary"), "Display");
        sub.Text = featured.HardwareName;
        sub.Margin = new Thickness(0, -6, 0, 0);
        _body.Children.Add(sub);

        // ---- pills, grouped by hardware like events by day ----
        foreach (var group in sensors.Skip(1).GroupBy(s => s.Root))
        {
            var section = T(11, R("NightSecondary"), "SmallFont", FontWeights.SemiBold);
            section.Text = Short(group.Key).ToUpperInvariant();
            section.Margin = new Thickness(0, 16, 0, 7);
            _body.Children.Add(section);
            foreach (var s in group) _body.Children.Add(Pill(s));
        }
    }

    readonly List<Action> _cleanup = new();

    // ================= compact style =================

    const double BarWidth = 64;

    /// <summary>
    /// Upstream's sensor gadget, in the "Noche" colours: a header per piece of hardware, then one
    /// line per sensor with the name on the left and the value on the right; loads get a thin bar.
    /// </summary>
    void BuildCompact(List<SensorView> sensors)
    {
        bool first = true;
        foreach (var group in sensors.GroupBy(s => s.Root))
        {
            var icon = new TextBlock
            {
                Text = Format.HardwareIcon(group.Key.HardwareType), FontFamily = Ui.Icons, FontSize = 13,
                Foreground = R("NightGold"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0),
            };
            var name = T(13.5, R("NightText"), "TextFont", FontWeights.SemiBold);
            name.Text = Short(group.Key);
            name.VerticalAlignment = VerticalAlignment.Center;
            var head = new DockPanel { Margin = new Thickness(0, first ? 0 : 9, 0, 3), Children = { icon, name } };
            DockPanel.SetDock(icon, Dock.Left);
            _body.Children.Add(head);
            first = false;

            var list = group.ToList();
            foreach (var s in list)
            {
                // two "GPU Core" (temperature and load) read as "Temperatura" and "Carga", like the gadget's rows
                bool twin = list.Count(o => o.Name == s.Name) > 1;
                _body.Children.Add(Row(s, twin ? Format.TypeSingular(s.Type) : null));
            }
        }
    }

    UIElement Row(SensorView s, string? label)
    {
        var name = T(12.5, R("NightSecondary"));
        if (label != null) name.Text = label;
        else name.SetBinding(TextBlock.TextProperty, Bind(s, nameof(SensorView.Name)));
        name.VerticalAlignment = VerticalAlignment.Center;
        name.ToolTip = $"{s.Name} · {Format.TypeSingular(s.Type)}";

        var value = new TextBlock
        {
            FontSize = 12.5, Foreground = R("NightText"), FontFamily = (FontFamily)FindResource("TextFont"),
            VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, MinWidth = 58,
            Margin = new Thickness(10, 0, 0, 0),
        };
        System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        value.SetBinding(TextBlock.TextProperty, Bind(s, nameof(SensorView.ValueText)));

        var grid = new Grid { Height = 21 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(name);

        Border? fill = null;
        if (s.Type is SensorType.Load or SensorType.Control or SensorType.Level)
        {
            fill = new Border { CornerRadius = new CornerRadius(2), Background = s.Brush, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            var track = new Border
            {
                Width = BarWidth, Height = 5, CornerRadius = new CornerRadius(2.5), Background = R("NightHairline"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 1, 0, 0), Child = fill,
            };
            Grid.SetColumn(track, 1);
            grid.Children.Add(track);
        }
        Grid.SetColumn(value, 2);
        grid.Children.Add(value);

        var hot = new SolidColorBrush(Format.Hot);
        void Paint()
        {
            bool isHot = s.IsHot;
            value.Foreground = isHot ? hot : R("NightText");
            if (fill != null)
            {
                fill.Width = Math.Clamp(s.Value ?? 0, 0, 100) / 100 * BarWidth;
                fill.Background = isHot ? hot : s.Brush;
            }
        }
        Paint();
        s.Updated += Paint;
        _cleanup.Add(() => s.Updated -= Paint);

        var menu = new ContextMenu();
        menu.Items.Add(Item("Quitar del widget", "\uE711", () => _owner.Remove(s)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Abrir MiMonitor", "\uE8A7", _owner.RequestMain));
        grid.ContextMenu = menu;
        grid.Background = Brushes.Transparent; // the whole row takes the right click
        return grid;
    }

    /// <summary>Section names: "Procesador · Ryzen 7 5800X" reads worse than the model alone, so only the model.</summary>
    static string Short(IHardware h)
    {
        var name = h.Name;
        foreach (var noise in new[] { "AMD ", "Intel(R) ", "Intel ", "NVIDIA ", "Core(TM) ", "(R)", "(TM)", " Processor" })
            name = name.Replace(noise, " ");
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return h.HardwareType == HardwareType.Memory ? "Memoria" : name;
    }

    Button IconButton(string glyph, string tip) => new()
    {
        Content = glyph, ToolTip = tip, Style = (Style)FindResource("GhostButton"),
        Foreground = R("NightMuted"), FontSize = 14, Width = 30, Height = 30,
    };

    /// <summary>A 44 px event pill: tinted background, a colour bar, title and a second line; the value on the right.</summary>
    UIElement Pill(SensorView s)
    {
        var colour = s.Color;
        var bg = new SolidColorBrush(Format.Mix(colour, Card, 0.20));
        var hotBg = new SolidColorBrush(Format.Mix(Format.Rgb(0xE8806F), Card, 0.30));
        var titleBrush = new SolidColorBrush(Format.Mix(colour, White, 0.35));
        var lineBrush = new SolidColorBrush(Format.Mix(colour, Text, 0.25));

        var bar = new Border
        {
            Width = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(colour),
            Margin = new Thickness(6, 7, 0, 7), HorizontalAlignment = HorizontalAlignment.Left,
        };

        var title = T(14, titleBrush, "TextFont", FontWeights.SemiBold);
        title.SetBinding(TextBlock.TextProperty, Bind(s, nameof(SensorView.Name)));
        var line2 = T(12, lineBrush);
        line2.SetBinding(TextBlock.TextProperty, new Binding(nameof(SensorView.MaxText))
        {
            Source = s, Mode = BindingMode.OneWay, StringFormat = Format.TypeSingular(s.Type) + " · máx {0}",
        });
        var texts = new StackPanel { Margin = new Thickness(16, 4, 8, 0), Children = { title, line2 } };

        var value = new TextBlock
        {
            FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = titleBrush, FontFamily = (FontFamily)FindResource("TextFont"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
        };
        value.SetBinding(TextBlock.TextProperty, Bind(s, nameof(SensorView.ValueText)));
        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 8, Height = 8, Fill = R("NightRed"), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { dot, value } };

        var col = new Grid();
        col.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        col.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(right, 1);
        col.Children.Add(texts);
        col.Children.Add(right);

        var pill = new Border
        {
            Height = 44, CornerRadius = new CornerRadius(6), Background = bg, Margin = new Thickness(0, 0, 0, 6),
            ClipToBounds = true, Child = new Grid { Children = { bar, col } },
        };

        void Paint()
        {
            bool hot = s.IsHot;
            dot.Visibility = hot ? Visibility.Visible : Visibility.Collapsed;
            value.Foreground = hot ? R("NightRed") : titleBrush;
            pill.Background = hot ? hotBg : bg;
        }
        Paint();
        s.Updated += Paint;
        _cleanup.Add(() => s.Updated -= Paint);

        var menu = new ContextMenu();
        menu.Items.Add(Item("Mostrar en grande", "\uE8A7", () => _owner.Feature(s)));
        menu.Items.Add(Item("Quitar del widget", "\uE711", () => _owner.Remove(s)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Abrir MiMonitor", "\uE8A7", _owner.RequestMain));
        pill.ContextMenu = menu;
        return pill;
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var c in _cleanup) c();
        base.OnClosed(e);
    }
}

static class Native
{
    const int GWL_EXSTYLE = -20, GWLP_HWNDPARENT = -8;
    const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? cls, string? name);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);

    /// <summary>No taskbar button and no Alt+Tab entry.</summary>
    public static void MakeToolWindow(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        long style = (long)GetWindowLongPtr(h, GWL_EXSTYLE);
        SetWindowLongPtr(h, GWL_EXSTYLE, (IntPtr)((style | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW));
    }

    /// <summary>Owned by Progman, the card survives Win+D ("Mostrar escritorio").</summary>
    public static void SetDesktopOwner(Window w, bool on)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero) return;
        var owner = on ? FindWindow("Progman", null) : IntPtr.Zero;
        SetWindowLongPtr(h, GWLP_HWNDPARENT, owner);
    }
}
