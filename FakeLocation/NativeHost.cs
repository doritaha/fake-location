using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace FakeLocation;

/// <summary>
/// Chrome/Edge native-messaging host: lets the browser extension read and set the
/// Windows default location. Registered per user (HKCU), no admin needed.
/// </summary>
public static class NativeHost
{
    public const string Name = "com.fakelocation.host";
    public const string ExtensionId = "khgemblgebcbophnlobnjpaiefgkbcik";

    static readonly string[] BrowserKeys =
    {
        @"Software\Google\Chrome\NativeMessagingHosts\" + Name,
        @"Software\Microsoft\Edge\NativeMessagingHosts\" + Name,
        @"Software\Chromium\NativeMessagingHosts\" + Name,
        @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts\" + Name,
    };

    static string ManifestPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FakeLocation", Name + ".json");

    public static bool IsLaunchedByBrowser(string[] args) =>
        args.Any(a => a.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase));

    /// <summary>Writes the host manifest and registry keys (idempotent).</summary>
    public static void Register()
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("exe path unknown");
        var manifest = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["name"] = Name,
            ["description"] = "FakeLocation – Windows default location bridge",
            ["path"] = exe,
            ["type"] = "stdio",
            ["allowed_origins"] = new[] { $"chrome-extension://{ExtensionId}/" },
        }, new JsonSerializerOptions { WriteIndented = true });

        if (!OperatingSystem.IsWindows())
        {
            // Linux / macOS: the manifest file itself goes into each browser's NativeMessagingHosts folder.
            foreach (var dir in UnixHostDirs())
            {
                if (!Directory.Exists(Path.GetDirectoryName(dir))) continue; // browser not installed
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, Name + ".json"), manifest);
            }
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath)!);
        if (!File.Exists(ManifestPath) || File.ReadAllText(ManifestPath) != manifest)
            File.WriteAllText(ManifestPath, manifest);

        foreach (var key in BrowserKeys)
        {
            using var k = Registry.CurrentUser.CreateSubKey(key);
            if (k.GetValue(null) as string != ManifestPath) k.SetValue(null, ManifestPath);
        }
    }

    static IEnumerable<string> UnixHostDirs()
    {
        var home = Environment.GetEnvironmentVariable("HOME") ?? "";
        string[] browsers = OperatingSystem.IsMacOS()
            ? ["Library/Application Support/Google/Chrome", "Library/Application Support/Chromium",
               "Library/Application Support/Microsoft Edge", "Library/Application Support/BraveSoftware/Brave-Browser"]
            : [".config/google-chrome", ".config/chromium", ".config/microsoft-edge", ".config/BraveSoftware/Brave-Browser"];
        return browsers.Select(b => Path.Combine(home, b, "NativeMessagingHosts"));
    }

    public static void Unregister()
    {
        if (!OperatingSystem.IsWindows())
        {
            foreach (var dir in UnixHostDirs())
            {
                var f = Path.Combine(dir, Name + ".json");
                if (File.Exists(f)) File.Delete(f);
            }
            return;
        }
        foreach (var key in BrowserKeys) Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
        if (File.Exists(ManifestPath)) File.Delete(ManifestPath);
    }

    /// <summary>Handles one message per launch (chrome.runtime.sendNativeMessage).</summary>
    public static void Run()
    {
        using var stdin = Console.OpenStandardInput();
        using var stdout = Console.OpenStandardOutput();
        while (Read(stdin) is { } request)
            Write(stdout, Handle(request));
    }

    static object Handle(JsonElement req)
    {
        try
        {
            var cmd = req.TryGetProperty("cmd", out var c) ? c.GetString() : "get";
            switch (cmd)
            {
                case "set":
                    LocationCore.SetFake(req.GetProperty("lat").GetDouble(), req.GetProperty("lon").GetDouble());
                    break;
                case "clear":
                    LocationCore.ClearFake();
                    break;
                case "get":
                    break;
                default:
                    return new { error = "unknown cmd" };
            }
            var f = LocationCore.GetFake();
            return f is { } v
                ? new { ok = true, lat = (double?)v.Lat, lon = (double?)v.Lon, used = LocationCore.FakeWillBeUsed }
                : new { ok = true, lat = (double?)null, lon = (double?)null, used = LocationCore.FakeWillBeUsed };
        }
        catch (Exception ex)
        {
            return new { error = ex.Message };
        }
    }

    static JsonElement? Read(Stream s)
    {
        var len = new byte[4];
        if (!ReadExact(s, len)) return null;
        int n = BitConverter.ToInt32(len, 0);
        if (n <= 0 || n > 1 << 20) return null;
        var buf = new byte[n];
        if (!ReadExact(s, buf)) return null;
        return JsonDocument.Parse(buf).RootElement.Clone();
    }

    static bool ReadExact(Stream s, byte[] buf)
    {
        int off = 0;
        while (off < buf.Length)
        {
            int r = s.Read(buf, off, buf.Length - off);
            if (r <= 0) return false;
            off += r;
        }
        return true;
    }

    static void Write(Stream s, object msg)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg));
        s.Write(BitConverter.GetBytes(bytes.Length));
        s.Write(bytes);
        s.Flush();
    }
}
