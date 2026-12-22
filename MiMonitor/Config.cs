using System.IO;
using System.Text.Json;

namespace MiMonitor;

public class WindowPlacement
{
    public double X { get; set; } = double.NaN;
    public double Y { get; set; } = double.NaN;
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

/// <summary>Everything that survives a restart. Saved to %LOCALAPPDATA%\MiMonitor\config.json.</summary>
public class AppConfig
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiMonitor");
    static string FilePath => Path.Combine(Dir, "config.json");

    // NumberHandling: window and widget positions are NaN until first placed
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, AllowTrailingCommas = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    /// <summary>Milliseconds between sensor reads.</summary>
    public int IntervalMs { get; set; } = 1000;

    /// <summary>"PawnIo" or "Hawk". Empty: PawnIO when it is installed, otherwise HAWK.</summary>
    public string Driver { get; set; } = "";

    public bool ShowHidden { get; set; }
    /// <summary>Show VPN, Hyper-V, VMware, WAN Miniport... adapters too.</summary>
    public bool ShowVirtualNics { get; set; }
    public bool StartMinimized { get; set; }
    /// <summary>Closing the main window leaves the app in the tray (with the widget).</summary>
    public bool CloseToTray { get; set; } = true;

    public bool CpuEnabled { get; set; } = true;
    public bool GpuEnabled { get; set; } = true;
    public bool MemoryEnabled { get; set; } = true;
    public bool MotherboardEnabled { get; set; } = true;
    public bool StorageEnabled { get; set; } = true;
    public bool NetworkEnabled { get; set; } = true;
    public bool ControllerEnabled { get; set; } = true;
    public bool PsuEnabled { get; set; } = true;
    public bool BatteryEnabled { get; set; } = true;

    public WindowPlacement Window { get; set; } = new();
    public string LastHardware { get; set; } = "";

    // ---- widget ----
    public bool WidgetVisible { get; set; } = true;
    public bool WidgetTopmost { get; set; }
    public double WidgetX { get; set; } = double.NaN;
    public double WidgetY { get; set; } = double.NaN;
    /// <summary>Background opacity of the widget card, 0.5–1 (MiAgenda uses 0.85).</summary>
    public double WidgetOpacity { get; set; } = 0.85;
    /// <summary>"compact" (rows like upstream's gadget) or "cards" (MiAgenda pills, big number on top).</summary>
    public string WidgetStyle { get; set; } = "compact";
    /// <summary>Sensor identifiers on the widget, in order. The first one is the big number. Null: pick defaults.</summary>
    public List<string>? WidgetSensors { get; set; }
    /// <summary>Sensor identifiers the user renamed → new name.</summary>
    public Dictionary<string, string> Names { get; set; } = new();

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), Json) ?? new AppConfig();
        }
        catch (Exception ex)
        {
            Log.Write("config_load_failed " + ex.Message);
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
        }
        return new AppConfig();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, true);
    }
}

static class Log
{
    static readonly object Lock = new();

    public static void Write(string line)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(AppConfig.Dir);
                var path = Path.Combine(AppConfig.Dir, "log.txt");
                if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024)
                    File.Move(path, path + ".old", true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
