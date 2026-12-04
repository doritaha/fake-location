using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace FakeLocation;

public class Settings
{
    /// <summary>Keep the fake location on the landmark nearest to the current public (VPN) IP.</summary>
    public bool AutoIp { get; set; }
    public string? LastIp { get; set; }
    /// <summary>Country code of the real (non-VPN) connection: IP mode never moves the location there.</summary>
    public string HomeCountry { get; set; } = "IR";

    /// <summary>Windows time zone follows the fake location.</summary>
    public bool SyncClock { get; set; } = true;
    /// <summary>The two extra clocks (zone names from <see cref="TimeSync.Zones"/>).</summary>
    public string Clock2 { get; set; } = "تهران";
    public string Clock3 { get; set; } = "لندن";

    /// <summary>Floating clock widget: shown when the main window is minimized/closed, or always.</summary>
    public bool FloatOnMinimize { get; set; }
    /// <summary>Three-city clock on the taskbar (next to the Windows clock).</summary>
    public bool TaskbarOnMinimize { get; set; } = true;
    public bool TaskbarAlways { get; set; }
    public int TaskbarOffset { get; set; }
    public bool WidgetAlways { get; set; }
    public bool WidgetCompact { get; set; }
    public double? WidgetLeft { get; set; }
    public double? WidgetTop { get; set; }

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FakeLocation", "settings.json");

    public static Settings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "FakeLocation";

    public static bool StartWithWindows
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(RunName) is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue(RunName, $"\"{Environment.ProcessPath}\" --tray");
            else k.DeleteValue(RunName, false);
        }
    }

}
