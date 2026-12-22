using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.KernelDriver;
using PawnIoDriver = LibreHardwareMonitor.KernelDriver.PawnIo.PawnIo;

namespace MiMonitor;

abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One sensor as the windows show it. Values are copied from the library on the UI thread.</summary>
sealed class SensorView : Observable
{
    public const int HistoryLength = 90;

    readonly float[] _history = new float[HistoryLength];
    int _historyCount, _historyStart;

    public SensorView(ISensor sensor)
    {
        Sensor = sensor;
        Id = sensor.Identifier.ToString();
        Type = sensor.SensorType;
        Color = Format.TypeColor(Type);
        Brush = new SolidColorBrush(Color);
        Brush.Freeze();
    }

    public ISensor Sensor { get; private set; }
    public string Id { get; }
    public SensorType Type { get; }
    public Color Color { get; }
    public SolidColorBrush Brush { get; }
    public string Icon => Format.TypeIcon(Type);

    string? _customName;
    public string? CustomName { get => _customName; set { _customName = value; Raise(nameof(Name)); } }
    public string Name => string.IsNullOrWhiteSpace(_customName) ? Sensor.Name : _customName!;
    public string HardwareName => Sensor.Hardware.Name;
    /// <summary>The top-level hardware (a Super I/O chip's mainboard), for widget sections.</summary>
    public IHardware Root { get { var h = Sensor.Hardware; while (h.Parent != null) h = h.Parent; return h; } }

    public float? Value { get; private set; }
    public string ValueText => Format.Value(Type, Value, Sensor.Name);
    public string MinText => Format.Value(Type, Sensor.Min, Sensor.Name);
    public string MaxText => Format.Value(Type, Sensor.Max, Sensor.Name);
    public bool IsHot => Format.IsHot(Type, Value);

    bool _onWidget;
    public bool OnWidget { get => _onWidget; set { if (_onWidget == value) return; _onWidget = value; Raise(); } }

    /// <summary>Raised after every read; the sparklines redraw on it.</summary>
    public event Action? Updated;

    /// <summary>A sensor object can be replaced (driver switch, hardware re-detected) while its id stays.</summary>
    public void Rebind(ISensor sensor) => Sensor = sensor;

    public void Refresh()
    {
        Value = Sensor.Value;
        if (Value is float v && !float.IsNaN(v))
        {
            int end = (_historyStart + _historyCount) % HistoryLength;
            _history[end] = v;
            if (_historyCount < HistoryLength) _historyCount++;
            else _historyStart = (_historyStart + 1) % HistoryLength;
        }
        Raise(nameof(Value));
        Raise(nameof(ValueText));
        Raise(nameof(MinText));
        Raise(nameof(MaxText));
        Raise(nameof(IsHot));
        Updated?.Invoke();
    }

    public int HistoryCount => _historyCount;
    public float HistoryAt(int i) => _history[(_historyStart + i) % HistoryLength];

    public void ClearHistory() { _historyCount = 0; _historyStart = 0; }
}

/// <summary>A top-level piece of hardware in the side bar, with the sensors of its sub-hardware too.</summary>
sealed class HardwareView : Observable
{
    public HardwareView(IHardware hardware) { Hardware = hardware; Id = hardware.Identifier.ToString(); }

    public IHardware Hardware { get; private set; }
    public string Id { get; }
    public string Name => Hardware.Name;
    public string Icon => Format.HardwareIcon(Hardware.HardwareType);
    public int Rank => Format.HardwareRank(Hardware.HardwareType);
    public List<SensorView> Sensors { get; } = new();
    public int Count => Sensors.Count;

    public void Rebind(IHardware hardware) { Hardware = hardware; Raise(nameof(Name)); }
    public void Changed() => Raise(nameof(Count));
}

/// <summary>
/// Owns the library's <see cref="Computer"/>. Reads every sensor on a background thread and
/// copies the values to the views on the UI thread.
/// </summary>
sealed class Monitor : IDisposable
{
    readonly Computer _computer = new();
    readonly object _lock = new();
    readonly Dispatcher _ui;
    readonly AppConfig _cfg;
    Thread? _thread;
    volatile bool _running;
    volatile bool _structureDirty = true;
    readonly AutoResetEvent _wake = new(false);
    string _signature = "";

    public Monitor(AppConfig cfg, Dispatcher ui)
    {
        _cfg = cfg;
        _ui = ui;
        _computer.HardwareAdded += _ => _structureDirty = true;
        _computer.HardwareRemoved += _ => _structureDirty = true;
    }

    public List<HardwareView> Hardware { get; } = new();
    public Dictionary<string, SensorView> Sensors { get; } = new();
    public bool IsOpen { get; private set; }
    public string DriverName { get; private set; } = "";
    /// <summary>The kernel driver did not open: CPU, mainboard and fan sensors are missing.</summary>
    public bool DriverMissing { get; private set; }

    /// <summary>Sensors or hardware appeared or went away. Raised on the UI thread.</summary>
    public event Action? StructureChanged;
    /// <summary>New values were copied to the views. Raised on the UI thread.</summary>
    public event Action? Updated;

    public static HardwareDriverKind WantedDriver(AppConfig cfg)
    {
        if (Enum.TryParse(cfg.Driver, true, out HardwareDriverKind kind)) return kind;
        try { return PawnIoDriver.IsInstalled ? HardwareDriverKind.PawnIo : HardwareDriverKind.Hawk; }
        catch { return HardwareDriverKind.Hawk; }
    }

    public void Start()
    {
        _running = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "MiMonitor sensors", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Read again now instead of waiting for the interval.</summary>
    public void Poke() => _wake.Set();

    public void ApplyCategories()
    {
        lock (_lock)
        {
            _computer.IsCpuEnabled = _cfg.CpuEnabled;
            _computer.IsGpuEnabled = _cfg.GpuEnabled;
            _computer.IsMemoryEnabled = _cfg.MemoryEnabled;
            _computer.IsMotherboardEnabled = _cfg.MotherboardEnabled;
            _computer.IsStorageEnabled = _cfg.StorageEnabled;
            _computer.IsNetworkEnabled = _cfg.NetworkEnabled;
            _computer.IsControllerEnabled = _cfg.ControllerEnabled;
            _computer.IsPsuEnabled = _cfg.PsuEnabled;
            _computer.IsBatteryEnabled = _cfg.BatteryEnabled;
            _structureDirty = true;
        }
        Poke();
    }

    public void ResetMinMax()
    {
        lock (_lock)
        {
            foreach (var s in Sensors.Values)
            {
                s.Sensor.ResetMin();
                s.Sensor.ResetMax();
            }
        }
        Poke();
    }

    void Run()
    {
        try
        {
            HardwareDriver.Kind = WantedDriver(_cfg);
            ApplyCategories();
            lock (_lock) _computer.Open();
            DriverName = HardwareDriver.Kind == HardwareDriverKind.PawnIo ? "PawnIO" : "HAWK";
            // the library keeps the open state internal: without elevation (or PawnIO) it cannot open
            DriverMissing = !App.IsElevated || (HardwareDriver.Kind == HardwareDriverKind.PawnIo && !PawnIoDriver.IsInstalled);
            Log.Write($"open driver={DriverName} driver_open={!DriverMissing} hardware={_computer.Hardware.Count}");
        }
        catch (Exception ex)
        {
            Log.Write("open_failed " + ex);
            DriverMissing = true;
        }
        IsOpen = true;

        var visitor = new UpdateVisitor();
        while (_running)
        {
            try
            {
                lock (_lock) _computer.Accept(visitor);
                bool structure = _structureDirty || Signature() != _signature;
                _structureDirty = false;
                _ui.Invoke(() =>
                {
                    if (structure) Rebuild();
                    foreach (var s in Sensors.Values) s.Refresh();
                    Updated?.Invoke();
                });
            }
            catch (TaskCanceledException) { break; }
            catch (Exception ex) { Log.Write("update_failed " + ex.Message); }
            _wake.WaitOne(Math.Clamp(_cfg.IntervalMs, 250, 60000));
        }
    }

    string Signature()
    {
        lock (_lock)
        {
            var sb = new System.Text.StringBuilder();
            void Add(IHardware h)
            {
                sb.Append(h.Identifier).Append(':').Append(h.Sensors.Length).Append(';');
                foreach (var sub in h.SubHardware) Add(sub);
            }
            foreach (var h in _computer.Hardware) Add(h);
            return sb.ToString();
        }
    }

    /// <summary>Re-reads the hardware tree, keeping the views (and their history) of sensors that stay.</summary>
    void Rebuild()
    {
        _signature = Signature();
        var oldHardware = Hardware.ToDictionary(h => h.Id);
        var oldSensors = new Dictionary<string, SensorView>(Sensors);
        Hardware.Clear();
        Sensors.Clear();

        List<IHardware> roots;
        lock (_lock) roots = _computer.Hardware.ToList();
        if (!_cfg.ShowVirtualNics)
        {
            var physical = PhysicalNics();
            if (physical != null)
                roots = roots.Where(h => h.HardwareType != HardwareType.Network || physical.Contains(NicGuid(h))).ToList();
        }

        foreach (var hw in roots.OrderBy(h => Format.HardwareRank(h.HardwareType))
                     .ThenBy(h => h.HardwareType == HardwareType.GpuNvidia ? 0 : 1).ThenBy(h => h.Name))
        {
            var id = hw.Identifier.ToString();
            if (oldHardware.TryGetValue(id, out var view)) view.Rebind(hw);
            else view = new HardwareView(hw);
            view.Sensors.Clear();

            void Collect(IHardware h)
            {
                foreach (var sensor in h.Sensors)
                {
                    if (sensor.IsDefaultHidden && !_cfg.ShowHidden) continue;
                    var sid = sensor.Identifier.ToString();
                    if (Sensors.ContainsKey(sid)) continue;
                    if (oldSensors.TryGetValue(sid, out var sv)) sv.Rebind(sensor);
                    else
                    {
                        sensor.ValuesTimeWindow = TimeSpan.Zero; // we keep our own short history
                        sv = new SensorView(sensor);
                    }
                    sv.CustomName = _cfg.Names.GetValueOrDefault(sid);
                    Sensors[sid] = sv;
                    view.Sensors.Add(sv);
                }
                foreach (var sub in h.SubHardware) Collect(sub);
            }
            Collect(hw);
            if (view.Sensors.Count == 0) continue;
            view.Changed();
            Hardware.Add(view);
        }
        StructureChanged?.Invoke();
    }

    /// <summary>"/nic/%7Bguid%7D" → "{GUID}" (the library URL-escapes each part of an identifier).</summary>
    static string NicGuid(IHardware h) => Uri.UnescapeDataString(h.Identifier.ToString().Split('/').Last()).ToUpperInvariant();

    /// <summary>
    /// Interface GUIDs of real network cards (MSFT_NetAdapter.HardwareInterface, as Get-NetAdapter
    /// reports it). Win32_NetworkAdapter.PhysicalAdapter is no good: it calls VMware and TAP adapters physical.
    /// Null when WMI fails, so nothing is hidden by mistake.
    /// </summary>
    static HashSet<string>? PhysicalNics()
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2",
                "SELECT InterfaceGuid FROM MSFT_NetAdapter WHERE HardwareInterface = TRUE");
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in searcher.Get())
                if (o["InterfaceGuid"] is string g) set.Add(g.ToUpperInvariant());
            return set;
        }
        catch (Exception ex)
        {
            Log.Write("nic_query_failed " + ex.Message);
            return null;
        }
    }

    public void Dispose()
    {
        _running = false;
        _wake.Set();
        _thread?.Join(3000);
        try { lock (_lock) _computer.Close(); } catch (Exception ex) { Log.Write("close_failed " + ex.Message); }
    }

    sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer computer) => computer.Traverse(this);

        public void VisitHardware(IHardware hardware)
        {
            try { hardware.Update(); }
            catch (Exception ex) { Log.Write($"hardware_update_failed {hardware.Name}: {ex.Message}"); }
            foreach (var sub in hardware.SubHardware) sub.Accept(this);
        }

        public void VisitSensor(ISensor sensor) { }
        public void VisitParameter(IParameter parameter) { }
    }
}
