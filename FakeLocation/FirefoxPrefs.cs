using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace FakeLocation;

/// <summary>
/// Firefox (and LibreWolf/Waterfox) ignore both the Windows location and the Chromium extension:
/// they ask their own network provider (Google, with Wi-Fi scans) or the OS provider.
/// This writes a managed block into every profile's user.js that points the network provider at a
/// data: URL holding the fake point and switches the OS providers off. Firefox reads user.js at start,
/// so a running Firefox picks the change up after it is restarted.
/// </summary>
public static class FirefoxPrefs
{
    const string Begin = "// >>> FakeLocation (managed block — do not edit)";
    const string End = "// <<< FakeLocation";

    static readonly string[] OurPrefs =
    {
        "geo.provider.network.url", "geo.provider.ms-windows-location", "geo.provider.use_corelocation",
        "geo.provider.use_geoclue", "geo.provider.use_gpsd", "geo.provider.network.scan", "geo.enabled",
    };

    /// <summary>All Firefox-family profile folders on this machine.</summary>
    public static IEnumerable<string> Profiles()
    {
        var roots = new List<string>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            roots.Add(Path.Combine(roaming, "Mozilla", "Firefox", "Profiles"));
            roots.Add(Path.Combine(roaming, "librewolf", "Profiles"));
            roots.Add(Path.Combine(roaming, "Waterfox", "Profiles"));
            var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            if (Directory.Exists(packages)) // Microsoft Store Firefox
                foreach (var d in Directory.GetDirectories(packages, "Mozilla.Firefox*"))
                    roots.Add(Path.Combine(d, "LocalCache", "Roaming", "Mozilla", "Firefox", "Profiles"));
        }
        else if (OperatingSystem.IsMacOS())
        {
            roots.Add(Path.Combine(home, "Library", "Application Support", "Firefox", "Profiles"));
            roots.Add(Path.Combine(home, "Library", "Application Support", "librewolf", "Profiles"));
        }
        else
        {
            roots.Add(Path.Combine(home, ".mozilla", "firefox"));
            roots.Add(Path.Combine(home, "snap", "firefox", "common", ".mozilla", "firefox"));
            roots.Add(Path.Combine(home, ".var", "app", "org.mozilla.firefox", ".mozilla", "firefox"));
            roots.Add(Path.Combine(home, ".librewolf"));
        }
        foreach (var root in roots.Where(Directory.Exists))
            foreach (var dir in Directory.GetDirectories(root))
                if (File.Exists(Path.Combine(dir, "prefs.js")) || File.Exists(Path.Combine(dir, "times.json")))
                    yield return dir;
    }

    public static bool AnyProfile => Profiles().Any();

    static string Block(double lat, double lon)
    {
        var inv = CultureInfo.InvariantCulture;
        var json = $"{{\\\"location\\\":{{\\\"lat\\\":{lat.ToString("0.######", inv)},\\\"lng\\\":{lon.ToString("0.######", inv)}}},\\\"accuracy\\\":20}}";
        return string.Join("\n",
            Begin,
            $"user_pref(\"geo.provider.network.url\", \"data:application/json,{json}\");",
            "user_pref(\"geo.provider.ms-windows-location\", false);",
            "user_pref(\"geo.provider.use_corelocation\", false);",
            "user_pref(\"geo.provider.use_geoclue\", false);",
            "user_pref(\"geo.provider.use_gpsd\", false);",
            "user_pref(\"geo.provider.network.scan\", false);",
            "user_pref(\"geo.enabled\", true);",
            End);
    }

    static readonly Regex BlockRe = new(Regex.Escape(Begin) + @"[\s\S]*?" + Regex.Escape(End) + @"\r?\n?");

    /// <summary>Writes the fake point into every profile. Returns how many profiles were updated.</summary>
    public static int Apply(double lat, double lon)
    {
        int n = 0;
        foreach (var dir in Profiles())
        {
            try
            {
                var path = Path.Combine(dir, "user.js");
                var text = File.Exists(path) ? BlockRe.Replace(File.ReadAllText(path), "") : "";
                if (text.Length > 0 && !text.EndsWith('\n')) text += "\n";
                File.WriteAllText(path, text + Block(lat, lon) + "\n");
                n++;
            }
            catch { /* locked or read-only profile: skip */ }
        }
        return n;
    }

    /// <summary>Removes our block and the values Firefox copied into prefs.js (works fully when Firefox is closed).</summary>
    public static void Remove()
    {
        foreach (var dir in Profiles())
        {
            try
            {
                var user = Path.Combine(dir, "user.js");
                if (File.Exists(user))
                {
                    var t = BlockRe.Replace(File.ReadAllText(user), "");
                    if (t.Trim().Length == 0) File.Delete(user); else File.WriteAllText(user, t);
                }
                var prefs = Path.Combine(dir, "prefs.js");
                if (File.Exists(prefs) && !IsRunning)
                {
                    var lines = File.ReadAllLines(prefs).Where(l => !OurPrefs.Any(p => l.StartsWith($"user_pref(\"{p}\"")));
                    File.WriteAllLines(prefs, lines);
                }
            }
            catch { }
        }
    }

    static IEnumerable<Process> FirefoxProcesses() =>
        new[] { "firefox", "librewolf", "waterfox" }.SelectMany(Process.GetProcessesByName);

    public static bool IsRunning => FirefoxProcesses().Any();

    /// <summary>True when a running Firefox was started before our last write, so it still has the old location.</summary>
    public static bool NeedsRestart
    {
        get
        {
            try
            {
                var lastWrite = Profiles().Select(d => Path.Combine(d, "user.js")).Where(File.Exists)
                                          .Select(File.GetLastWriteTime).DefaultIfEmpty(DateTime.MinValue).Max();
                return FirefoxProcesses().Any(p => { try { return p.StartTime < lastWrite; } catch { return false; } });
            }
            catch { return false; }
        }
    }
}
