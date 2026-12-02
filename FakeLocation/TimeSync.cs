using System.Diagnostics;
using Microsoft.Win32;

namespace FakeLocation;

public record Zone(string Name, double Lat, double Lon, string TzId);

/// <summary>
/// Windows time zone follows the fake location (nearest known city → its Windows time-zone id),
/// plus the two "additional clocks" of the taskbar clock flyout.
/// </summary>
public static class TimeSync
{
    public static readonly Zone[] Zones =
    [
        new("تورنتو", 43.6532, -79.3832, "Eastern Standard Time"),
        new("اتاوا", 45.4215, -75.6972, "Eastern Standard Time"),
        new("مونترال", 45.5019, -73.5674, "Eastern Standard Time"),
        new("ونکوور", 49.2827, -123.1207, "Pacific Standard Time"),
        new("کلگری", 51.0447, -114.0719, "Mountain Standard Time"),
        new("ادمونتون", 53.5461, -113.4938, "Mountain Standard Time"),
        new("وینیپگ", 49.8951, -97.1384, "Central Standard Time"),
        new("رجاینا", 50.4452, -104.6189, "Canada Central Standard Time"),
        new("هالیفکس", 44.6488, -63.5752, "Atlantic Standard Time"),
        new("سنت جانز", 47.5615, -52.7126, "Newfoundland Standard Time"),
        new("نیویورک", 40.7128, -74.0060, "Eastern Standard Time"),
        new("شیکاگو", 41.8781, -87.6298, "Central Standard Time"),
        new("دنور", 39.7392, -104.9903, "Mountain Standard Time"),
        new("فینیکس", 33.4484, -112.0740, "US Mountain Standard Time"),
        new("لس‌آنجلس", 34.0522, -118.2437, "Pacific Standard Time"),
        new("آنکوریج", 61.2181, -149.9003, "Alaskan Standard Time"),
        new("هونولولو", 21.3069, -157.8583, "Hawaiian Standard Time"),
        new("مکزیکوسیتی", 19.4326, -99.1332, "Central Standard Time (Mexico)"),
        new("سائوپائولو", -23.5505, -46.6333, "E. South America Standard Time"),
        new("بوئنوس‌آیرس", -34.6037, -58.3816, "Argentina Standard Time"),
        new("لندن", 51.5074, -0.1278, "GMT Standard Time"),
        new("دوبلین", 53.3498, -6.2603, "GMT Standard Time"),
        new("پاریس", 48.8566, 2.3522, "Romance Standard Time"),
        new("مادرید", 40.4168, -3.7038, "Romance Standard Time"),
        new("برلین", 52.5200, 13.4050, "W. Europe Standard Time"),
        new("آمستردام", 52.3676, 4.9041, "W. Europe Standard Time"),
        new("رم", 41.9028, 12.4964, "W. Europe Standard Time"),
        new("آتن", 37.9838, 23.7275, "GTB Standard Time"),
        new("استانبول", 41.0082, 28.9784, "Turkey Standard Time"),
        new("مسکو", 55.7558, 37.6173, "Russian Standard Time"),
        new("قاهره", 30.0444, 31.2357, "Egypt Standard Time"),
        new("ژوهانسبورگ", -26.2041, 28.0473, "South Africa Standard Time"),
        new("ریاض", 24.7136, 46.6753, "Arab Standard Time"),
        new("دبی", 25.2048, 55.2708, "Arabian Standard Time"),
        new("تهران", 35.6892, 51.3890, "Iran Standard Time"),
        new("باکو", 40.4093, 49.8671, "Azerbaijan Standard Time"),
        new("کابل", 34.5553, 69.2075, "Afghanistan Standard Time"),
        new("بمبئی", 19.0760, 72.8777, "India Standard Time"),
        new("بانکوک", 13.7563, 100.5018, "SE Asia Standard Time"),
        new("سنگاپور", 1.3521, 103.8198, "Singapore Standard Time"),
        new("پکن", 39.9042, 116.4074, "China Standard Time"),
        new("سئول", 37.5665, 126.9780, "Korea Standard Time"),
        new("توکیو", 35.6762, 139.6503, "Tokyo Standard Time"),
        new("سیدنی", -33.8688, 151.2093, "AUS Eastern Standard Time"),
        new("اوکلند", -36.8485, 174.7633, "New Zealand Standard Time"),
        new("UTC", 0, 0, "UTC"),
    ];

    public static Zone ForLocation(double lat, double lon) =>
        Zones.Where(z => z.TzId != "UTC").MinBy(z => IpMatch.DistanceKm(lat, lon, z.Lat, z.Lon))!;

    public static Zone? ByName(string? name) => Zones.FirstOrDefault(z => z.Name == name);

    static readonly System.Globalization.CultureInfo Fa = new("fa-IR");

    /// <summary>Persian weekday, plus "دیروز/فردا" when that city is on another calendar day than this PC.</summary>
    public static string DayLabel(DateTime t)
    {
        var day = t.ToString("dddd", Fa);
        int diff = (t.Date - DateTime.Now.Date).Days;
        return diff switch { > 0 => day + " (فردا)", < 0 => day + " (دیروز)", _ => day };
    }

    public static DateTime Now(string tzId)
    {
        try { return TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, tzId); }
        catch { return DateTime.UtcNow; }
    }

    /// <summary>IANA name (Linux/macOS) of a Windows time-zone id.</summary>
    public static string Iana(string windowsId) =>
        TimeZoneInfo.TryConvertWindowsIdToIanaId(windowsId, out var iana) ? iana! : windowsId;

    static bool SameZone(string localId, string windowsId) =>
        localId == windowsId || localId == Iana(windowsId) ||
        (TimeZoneInfo.TryConvertIanaIdToWindowsId(localId, out var w) && w == windowsId);

    /// <summary>Sets the system time zone to the one of the given location. Returns the zone used.</summary>
    public static Zone ApplyFor(double lat, double lon)
    {
        var z = ForLocation(lat, lon);
        TimeZoneInfo.ClearCachedData();
        if (SameZone(TimeZoneInfo.Local.Id, z.TzId)) return z;
        if (OperatingSystem.IsLinux())
        {
            // systemd: polkit asks for the password if this user may not change it freely.
            RunOrThrow("timedatectl", "set-timezone", Iana(z.TzId));
        }
        else if (OperatingSystem.IsMacOS())
        {
            var iana = Iana(z.TzId);
            RunOrThrow("osascript", "-e",
                $"do shell script \"/usr/sbin/systemsetup -settimezone {iana} || ln -sf /usr/share/zoneinfo/{iana} /etc/localtime\" with administrator privileges");
        }
        else
        {
            // Users hold SeTimeZonePrivilege by default, so tzutil works without admin.
            using var p = Process.Start(new ProcessStartInfo("tzutil.exe", $"/s \"{z.TzId}\"")
            { UseShellExecute = false, CreateNoWindow = true })!;
            p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidOperationException("تغییر منطقه زمانی ویندوز انجام نشد.");
        }
        TimeZoneInfo.ClearCachedData();
        return z;
    }

    static void RunOrThrow(string file, params string[] args)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException("تغییر منطقه زمانی سیستم انجام نشد.");
    }

    /// <summary>Writes the two extra clocks shown when clicking the taskbar clock (Windows only).</summary>
    public static void SetTaskbarClocks(Zone? second, Zone? third)
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (var (i, z) in new[] { (1, second), (2, third) })
        {
            using var k = Registry.CurrentUser.CreateSubKey($@"Control Panel\TimeDate\AdditionalClocks\{i}");
            k.SetValue("Enable", z is null ? 0 : 1, RegistryValueKind.DWord);
            if (z is null) continue;
            k.SetValue("DisplayName", z.Name);
            k.SetValue("TzRegKeyName", z.TzId);
        }
    }
}
