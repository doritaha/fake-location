using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FakeLocation;

public record Place(string Name, double Lat, double Lon, bool BuiltIn = false)
{
    public override string ToString() => Name;
}

/// <summary>
/// Linux / macOS side of the fake location.
/// The chosen point is kept in ~/.config/FakeLocation/location.json (read by the browser extension
/// through the native host, the clocks and the time-zone sync).
/// Linux: also handed to the whole desktop through GeoClue's static source (/etc/geolocation).
/// macOS: Core Location cannot be overridden without disabling SIP, so the browser extension
/// and the time zone are what change there.
/// </summary>
public static class LocationCore
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static string ConfigDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FakeLocation");
    static string StatePath => Path.Combine(ConfigDir, "location.json");

    record State(double Lat, double Lon);

    public static (double Lat, double Lon)? GetFake()
    {
        try
        {
            if (File.Exists(StatePath) && JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath)) is { } s)
                return (s.Lat, s.Lon);
        }
        catch { }
        return null;
    }

    public static void SetFake(double lat, double lon)
    {
        Validate(lat, lon);
        Directory.CreateDirectory(ConfigDir);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(new State(lat, lon)));
        if (OperatingSystem.IsLinux() && GeoClue.IsSetUp) GeoClue.Write(lat, lon);
        try { FirefoxPrefs.Apply(lat, lon); } catch { }
        if (Settings.Load().SyncClock)
        {
            try { TimeSync.ApplyFor(lat, lon); } catch { /* user cancelled the password prompt */ }
        }
    }

    public static void ClearFake()
    {
        if (File.Exists(StatePath)) File.Delete(StatePath);
        try { FirefoxPrefs.Remove(); } catch { }
        if (OperatingSystem.IsLinux() && GeoClue.IsSetUp) GeoClue.Clear();
    }

    /// <summary>True when the desktop (not only the browser) gets the fake point.</summary>
    public static bool FakeWillBeUsed => OperatingSystem.IsLinux() && GeoClue.IsSetUp && GetFake() is not null;

    public static void Validate(double lat, double lon)
    {
        if (double.IsNaN(lat) || lat < -90 || lat > 90) throw new ArgumentException("عرض جغرافیایی باید بین ‎-90 و 90 باشد.");
        if (double.IsNaN(lon) || lon < -180 || lon > 180) throw new ArgumentException("طول جغرافیایی باید بین ‎-180 و 180 باشد.");
    }

    static readonly Regex[] Patterns =
    {
        new(@"!3d(-?\d+(?:\.\d+)?)!4d(-?\d+(?:\.\d+)?)"),
        new(@"@(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)"),
        new(@"[?&](?:q|ll|query|center|mlat)=(-?\d+(?:\.\d+)?)(?:,|%2C|&mlon=)(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase),
        new(@"#map=\d+/(-?\d+(?:\.\d+)?)/(-?\d+(?:\.\d+)?)"),
        new(@"(-?\d+(?:\.\d+)?)\s*[,،;\s]\s*(-?\d+(?:\.\d+)?)"),
    };

    public static (double Lat, double Lon)? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = Uri.UnescapeDataString(NormalizeDigits(text.Trim()));
        foreach (var re in Patterns)
        {
            var m = re.Match(text);
            if (!m.Success) continue;
            if (double.TryParse(m.Groups[1].Value, NumberStyles.Float, Inv, out var lat) &&
                double.TryParse(m.Groups[2].Value, NumberStyles.Float, Inv, out var lon) &&
                lat is >= -90 and <= 90 && lon is >= -180 and <= 180)
                return (lat, lon);
        }
        return null;
    }

    public static string NormalizeDigits(string s)
    {
        var chars = s.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            char c = chars[i];
            if (c >= '۰' && c <= '۹') chars[i] = (char)('0' + (c - '۰'));
            else if (c >= '٠' && c <= '٩') chars[i] = (char)('0' + (c - '٠'));
            else if (c == '٫') chars[i] = '.';
            else if (c == '−') chars[i] = '-';
        }
        return new string(chars);
    }

    public static string Fmt(double v) => v.ToString("0.######", Inv);
}

/// <summary>
/// GeoClue 2.6+ "static source": every GeoClue client (GNOME Maps/Weather, Firefox with geoclue,
/// KDE…) gets the point in /etc/geolocation. One-time setup with pkexec makes that file owned by
/// the user (so later changes need no password) and turns the Wi-Fi/3G/modem sources off.
/// </summary>
public static class GeoClue
{
    const string File_ = "/etc/geolocation";
    const string Conf = "/etc/geoclue/conf.d/90-fakelocation.conf";

    public static bool IsSetUp => File.Exists(Conf) && File.Exists(File_) && CanWrite(File_);

    static bool CanWrite(string path)
    {
        try { using var _ = File.Open(path, FileMode.Open, FileAccess.Write); return true; }
        catch { return false; }
    }

    public static void Setup()
    {
        var user = Environment.UserName;
        var script =
            "set -e\n" +
            "mkdir -p /etc/geoclue/conf.d\n" +
            $"cat > {Conf} <<'EOF'\n" +
            "# written by FakeLocation — remove this file (and /etc/geolocation) to undo\n" +
            "[static-source]\nenable=true\n[wifi]\nenable=false\n[3g]\nenable=false\n[cdma]\nenable=false\n" +
            "[modem-gps]\nenable=false\n[network-nmea]\nenable=false\n[compass]\nenable=false\n" +
            "EOF\n" +
            // older GeoClue reads only geoclue.conf: add the static source there too if it is missing
            "if [ -f /etc/geoclue/geoclue.conf ] && ! grep -q '^\\[static-source\\]' /etc/geoclue/geoclue.conf; then printf '\\n[static-source]\\nenable=true\\n' >> /etc/geoclue/geoclue.conf; fi\n" +
            $"touch {File_}\n" +
            $"chown {user} {File_}\n" +
            $"chmod 644 {File_}\n" +
            "systemctl restart geoclue 2>/dev/null || true\n";
        Run("pkexec", "sh", "-c", script);
        if (LocationCore.GetFake() is { } f) Write(f.Lat, f.Lon);
    }

    public static void Remove()
    {
        Run("pkexec", "sh", "-c", $"rm -f {Conf} {File_}; systemctl restart geoclue 2>/dev/null || true");
    }

    public static void Write(double lat, double lon) =>
        File.WriteAllText(File_,
            "# FakeLocation\n" +
            $"{LocationCore.Fmt(lat)}   # latitude\n{LocationCore.Fmt(lon)}   # longitude\n0   # altitude\n10   # accuracy (m)\n");

    public static void Clear() => File.WriteAllText(File_, "");

    static void Run(string file, params string[] args)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException("انجام نشد (رمز وارد نشد یا GeoClue نصب نیست).");
    }
}

public static class PlaceStore
{
    public static readonly Place[] BuiltIn =
    {
        new("کتابخانه مرجع تورنتو (Toronto Reference Library)", 43.671930, -79.386890, true),
        new("کتابخانه رابارتس، دانشگاه تورنتو", 43.664490, -79.399530, true),
        new("کتابخانه کتاب‌های نایاب فیشر، تورنتو", 43.664620, -79.398940, true),
        new("برج سی‌ان، تورنتو", 43.642570, -79.387060, true),
        new("کتابخانه پارلمان کانادا، اتاوا", 45.425330, -75.700470, true),
        new("کتابخانه عمومی نیویورک", 40.753180, -73.982250, true),
        new("کتابخانه بریتانیا، لندن", 51.529900, -0.127200, true),
        new("میدان آزادی، تهران", 35.699700, 51.337800, true),
    };

    static string FilePath => Path.Combine(LocationCore.ConfigDir, "places.json");

    public static List<Place> LoadCustom()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<List<Place>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { }
        return new();
    }

    public static void SaveCustom(IEnumerable<Place> places)
    {
        Directory.CreateDirectory(LocationCore.ConfigDir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(places.Where(p => !p.BuiltIn).ToList(),
            new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}

public class Settings
{
    public bool AutoIp { get; set; }
    public string? LastIp { get; set; }
    /// <summary>Real (non-VPN) country: IP mode never moves the location there.</summary>
    public string HomeCountry { get; set; } = "IR";
    // macOS asks for the admin password on every time-zone change, so it is opt-in there.
    public bool SyncClock { get; set; } = !OperatingSystem.IsMacOS();
    public string Clock2 { get; set; } = "تهران";
    public string Clock3 { get; set; } = "لندن";
    public bool BarOnMinimize { get; set; } = true;
    public bool BarAlways { get; set; }
    public int? BarX { get; set; }
    public int? BarY { get; set; }

    static string FilePath => Path.Combine(LocationCore.ConfigDir, "settings.json");

    public static Settings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(LocationCore.ConfigDir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
