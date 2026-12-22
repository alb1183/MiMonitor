using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using LibreHardwareMonitor.Hardware;

namespace MiMonitor;

public partial class MainWindow : Window
{
    readonly AppConfig _cfg;
    readonly Monitor _monitor;
    readonly WidgetController _widget;
    bool _rebuilding;
    string? _shownHardware;

    internal MainWindow(AppConfig cfg, Monitor monitor, WidgetController widget)
    {
        InitializeComponent();
        Ui.Polish(this);
        _cfg = cfg;
        _monitor = monitor;
        _widget = widget;
        RestorePlacement();

        _monitor.StructureChanged += RefreshHardware;
        _monitor.Updated += RefreshStatus;
        _widget.Changed += () => { RefreshWidgetButton(); RefreshStars(); };
        RefreshWidgetButton();
    }

    HardwareView? Current => HardwareList.SelectedItem as HardwareView;

    void Save() => App.SaveConfig();

    // ================= window placement =================

    void RestorePlacement()
    {
        var w = _cfg.Window;
        if (w.Width > 300) Width = w.Width;
        if (w.Height > 200) Height = w.Height;
        if (!double.IsNaN(w.X) && !double.IsNaN(w.Y) &&
            w.X > SystemParameters.VirtualScreenLeft - 50 && w.Y > SystemParameters.VirtualScreenTop - 50 &&
            w.X < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            w.Y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = w.X; Top = w.Y;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (w.Maximized) WindowState = WindowState.Maximized;
    }

    public void RememberPlacement()
    {
        if (!IsLoaded) return;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _cfg.Window = new WindowPlacement
        {
            X = r.Left, Y = r.Top, Width = r.Width, Height = r.Height,
            Maximized = WindowState == WindowState.Maximized,
        };
    }

    void Window_Closing(object? sender, CancelEventArgs e)
    {
        RememberPlacement();
        Save();
        if (App.Exiting) return;
        if (_cfg.CloseToTray)
        {
            e.Cancel = true;
            Hide();
        }
        else
        {
            e.Cancel = true;
            App.Quit();
        }
    }

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    // ================= custom title bar =================

    void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Window_StateChanged(object? sender, EventArgs e)
    {
        bool max = WindowState == WindowState.Maximized;
        // a maximized custom-chrome window overhangs the screen by the resize border
        Root.Margin = max ? new Thickness(7) : new Thickness(0);
        MaxButton.Content = max ? "\uE923" : "\uE922";
    }

    // ================= toolbar =================

    void Widget_Click(object sender, RoutedEventArgs e) => _widget.Visible = !_widget.Visible;

    void RefreshWidgetButton()
    {
        WidgetButtonText.Text = _widget.Visible ? "Ocultar widget" : "Mostrar widget";
        WidgetButton.Background = _widget.Visible ? Ui.Res("Accent") : (Brush)new SolidColorBrush(Color.FromRgb(0x32, 0x32, 0x3C));
        int n = _widget.Ids.Count;
        WidgetHint.Text = n == 0
            ? "Marca un sensor con la estrella para verlo en el widget."
            : $"{n} {(n == 1 ? "sensor" : "sensores")} en el widget. El primero se muestra en grande.";
    }

    void ResetMinMax_Click(object sender, RoutedEventArgs e) => _monitor.ResetMinMax();

    void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsWindow(this, _cfg);
        if (dlg.ShowDialog() != true) return;
        Save();
        _monitor.ApplyCategories();
        if (dlg.HiddenChanged) _monitor.ApplyCategories(); // the next read rebuilds with or without hidden sensors
        _widget.ApplyOpacity();
        _widget.Refresh();
        if (dlg.DriverChanged &&
            Ui.Confirm(this, "El driver nuevo se usa al reiniciar MiMonitor.\n¿Reiniciar ahora?", "Driver", "Reiniciar", danger: false))
            App.Restart();
    }

    void RefreshStatus()
    {
        if (!_monitor.IsOpen) return;
        if (_monitor.DriverMissing)
        {
            StatusIcon.Text = "\uE7BA";
            StatusIcon.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xA0, 0x40));
            StatusText.Text = App.IsElevated
                ? "PawnIO no está instalado: faltan sensores de CPU y placa base"
                : "Sin permisos de administrador: faltan sensores";
            StatusText.Foreground = StatusIcon.Foreground;
        }
        else
        {
            StatusIcon.Text = "\uE9D9";
            StatusIcon.Foreground = Ui.Res("FgDim");
            StatusText.Foreground = Ui.Res("FgDim");
            int total = _monitor.Sensors.Count;
            StatusText.Text = $"{_monitor.DriverName} · {total} sensores · cada {_cfg.IntervalMs / 1000.0:0.#} s".Replace('.', ',');
        }
    }

    // ================= hardware list =================

    void RefreshHardware()
    {
        _rebuilding = true;
        var keep = Current?.Id ?? _cfg.LastHardware;
        HardwareList.ItemsSource = null;
        HardwareList.ItemsSource = _monitor.Hardware;
        HardwareList.SelectedItem = _monitor.Hardware.FirstOrDefault(h => h.Id == keep) ?? _monitor.Hardware.FirstOrDefault();
        _rebuilding = false;
        _shownHardware = null; // sensors may have changed under the same hardware
        ShowBoard();
    }

    void HardwareList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_rebuilding) return;
        if (Current != null) _cfg.LastHardware = Current.Id;
        ShowBoard();
        BoardScroll.ScrollToTop();
    }

    /// <summary>For --preview.</summary>
    public void SelectHardware(int index) => HardwareList.SelectedIndex = index;

    // ================= board =================

    readonly Dictionary<SensorView, Button> _stars = new();

    void ShowBoard()
    {
        var hw = Current;
        if (hw == null)
        {
            Board.Children.Clear();
            _stars.Clear();
            BoardTitle.Text = _monitor.IsOpen ? "No se ha encontrado hardware" : "Detectando hardware…";
            BoardSubtitle.Text = "";
            return;
        }
        if (_shownHardware == hw.Id) return;
        _shownHardware = hw.Id;

        Board.Children.Clear();
        _stars.Clear();
        BoardTitle.Text = hw.Name;
        BoardSubtitle.Text = $"{hw.Count} sensores";

        // sub-hardware (a Super I/O chip under the mainboard) gets its own set of sections
        foreach (var part in hw.Sensors.GroupBy(s => s.Sensor.Hardware))
        {
            if (part.Key != hw.Hardware)
                Board.Children.Add(new TextBlock
                {
                    Text = part.Key.Name, FontSize = 16, FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 22, 0, 0), FontFamily = (FontFamily)FindResource("Display"),
                });

            foreach (var type in Format.Order)
            {
                var sensors = part.Where(s => s.Type == type).OrderBy(s => s.Sensor.Index).ToList();
                if (sensors.Count == 0) continue;
                Board.Children.Add(SectionHeader(type, sensors.Count));
                var wrap = new WrapPanel();
                foreach (var s in sensors) wrap.Children.Add(Tile(s));
                Board.Children.Add(wrap);
            }
        }
    }

    UIElement SectionHeader(SensorType type, int count) => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Margin = new Thickness(2, 18, 0, 8),
        Children =
        {
            new TextBlock
            {
                Text = Format.TypeIcon(type), FontFamily = Ui.Icons, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Format.TypeColor(type)), Margin = new Thickness(0, 0, 8, 0),
            },
            new TextBlock
            {
                Text = Format.TypeName(type).ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold,
                Foreground = Ui.Res("FgDim"), VerticalAlignment = VerticalAlignment.Center,
            },
            new TextBlock
            {
                Text = count.ToString(), FontSize = 11, Foreground = Ui.Res("FgDim"), Opacity = 0.6,
                Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            },
        },
    };

    static Binding Bind(SensorView s, string path) => new(path) { Source = s, Mode = BindingMode.OneWay };

    Border Tile(SensorView s)
    {
        var name = new TextBlock
        {
            FontSize = 12.5, Foreground = Ui.Res("FgDim"), TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        name.SetBinding(TextBlock.TextProperty, Bind(s, nameof(SensorView.Name)));

        var star = new Button { Style = (Style)FindResource("GhostButton"), Width = 24, Height = 24, Margin = new Thickness(4, -4, -6, 0) };
        star.Click += (_, _) => _widget.Toggle(s);
        _stars[s] = star;
        PaintStar(s, star);

        var value = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("Display") };
        value.SetBinding(TextBlock.TextProperty, Bind(s, nameof(SensorView.ValueText)));
        var hot = new Style(typeof(TextBlock));
        var trigger = new DataTrigger { Binding = Bind(s, nameof(SensorView.IsHot)), Value = true };
        trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Format.Hot)));
        hot.Triggers.Add(trigger);
        value.Style = hot;

        var minmax = new TextBlock { FontSize = 11, Foreground = Ui.Res("FgDim"), TextTrimming = TextTrimming.CharacterEllipsis };
        var mm = new MultiBinding { StringFormat = "mín {0}  ·  máx {1}", Mode = BindingMode.OneWay };
        mm.Bindings.Add(Bind(s, nameof(SensorView.MinText)));
        mm.Bindings.Add(Bind(s, nameof(SensorView.MaxText)));
        minmax.SetBinding(TextBlock.TextProperty, mm);

        var spark = Sparkline.For(s);
        spark.Margin = new Thickness(-12, 6, -12, 0);
        spark.LineOpacity = 0.9;

        var top = new DockPanel();
        DockPanel.SetDock(star, Dock.Right);
        top.Children.Add(star);
        top.Children.Add(name);

        var grid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
            },
        };
        Grid.SetRow(value, 1);
        Grid.SetRow(minmax, 2);
        Grid.SetRow(spark, 3);
        grid.Children.Add(top);
        grid.Children.Add(value);
        grid.Children.Add(minmax);
        grid.Children.Add(spark);

        var tile = new Border
        {
            Width = 232, Height = 124, Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 0), Background = Ui.Res("Tile"), Child = grid, ClipToBounds = true,
            ToolTip = $"{s.HardwareName}\n{s.Sensor.Name}\n{s.Id}",
        };
        ToolTipService.SetInitialShowDelay(tile, 900);
        tile.MouseEnter += (_, _) => tile.Background = Ui.Res("TileHover");
        tile.MouseLeave += (_, _) => tile.Background = Ui.Res("Tile");
        tile.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) _widget.Toggle(s); };
        tile.ContextMenu = TileMenu(s);
        return tile;
    }

    ContextMenu TileMenu(SensorView s)
    {
        var menu = new ContextMenu();
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear();
            bool on = _widget.Contains(s);
            menu.Items.Add(Item(on ? "Quitar del widget" : "Añadir al widget", on ? "\uE735" : "\uE734", () => _widget.Toggle(s)));
            if (!_widget.IsFeatured(s))
                menu.Items.Add(Item("Mostrar en grande en el widget", "\uE8A7", () => _widget.Feature(s)));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Renombrar…", "\uE8AC", () => Rename(s)));
            if (s.CustomName != null)
                menu.Items.Add(Item("Volver al nombre original", "\uE72C", () => SetName(s, null)));
        };
        menu.Items.Add(new MenuItem()); // WPF only opens a menu that has items
        return menu;
    }

    static MenuItem Item(string text, string icon, Action click)
    {
        var item = new MenuItem { Header = text, Tag = icon };
        item.Click += (_, _) => click();
        return item;
    }

    void Rename(SensorView s)
    {
        var name = PromptWindow.Ask(this, "Renombrar sensor", $"Nombre (original: {s.Sensor.Name})", s.Name);
        if (name == null) return;
        SetName(s, string.IsNullOrWhiteSpace(name) || name.Trim() == s.Sensor.Name ? null : name.Trim());
    }

    void SetName(SensorView s, string? name)
    {
        if (name == null) _cfg.Names.Remove(s.Id);
        else _cfg.Names[s.Id] = name;
        s.CustomName = name;
        Save();
        _widget.Refresh();
    }

    void PaintStar(SensorView s, Button star)
    {
        bool on = _widget.Contains(s);
        star.Content = on ? "\uE735" : "\uE734";
        star.Foreground = on ? Ui.Res("NightGold") : Ui.Res("FgDim");
        star.ToolTip = on ? "Quitar del widget" : "Añadir al widget";
        star.Opacity = on ? 1 : 0.55;
    }

    void RefreshStars()
    {
        foreach (var (s, star) in _stars) PaintStar(s, star);
    }
}
