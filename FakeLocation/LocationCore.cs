using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Windows.Devices.Geolocation;

namespace FakeLocation;

public record Place(string Name, double Lat, double Lon, bool BuiltIn = false)
{
    public override string ToString() => Name;
}

/// <summary>
/// Windows "Default location" (Settings › Privacy › Location › Default location).
/// Windows hands it to every app (Geolocator, Edge/Chrome, Maps, Weather…) whenever
/// it cannot get a better fix from GPS / Wi-Fi / cell. Setting it needs no admin rights.
/// </summary>
public static class LocationCore
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static (double Lat, double Lon)? GetFake()
    {
        var d = Geolocator.DefaultGeoposition;
        return d.HasValue ? (d.Value.Latitude, d.Value.Longitude) : null;
    }

    public static void SetFake(double lat, double lon)
    {
        Validate(lat, lon);
        Geolocator.DefaultGeoposition = new BasicGeoposition { Latitude = lat, Longitude = lon };
        try { FirefoxPrefs.Apply(lat, lon); } catch { /* Firefox not installed */ }
        // Keep the Windows clock on the fake location's local time (all paths: GUI, IP, CLI, browser).
        if (Settings.Load().SyncClock)
        {
            try { TimeSync.ApplyFor(lat, lon); } catch { /* clock sync is best-effort */ }
        }
    }

    public static void ClearFake()
    {
        Geolocator.DefaultGeoposition = null;
        try { FirefoxPrefs.Remove(); } catch { }
    }

    /// <summary>True = Windows has no better source, so apps will get the fake location.</summary>
    public static bool FakeWillBeUsed => Geolocator.IsDefaultGeopositionRecommended;

    public static async Task<string> GetAccessAsync() => (await Geolocator.RequestAccessAsync()).ToString();

    public record Reading(double Lat, double Lon, double Accuracy, PositionSource Source);

    /// <summary>What an ordinary app gets from Windows right now.</summary>
    public static async Task<Reading> ReadWhatAppsSeeAsync()
    {
        var g = new Geolocator { DesiredAccuracy = PositionAccuracy.High };
        var p = await g.GetGeopositionAsync(TimeSpan.Zero, TimeSpan.FromSeconds(15));
        var c = p.Coordinate;
        return new Reading(c.Point.Position.Latitude, c.Point.Position.Longitude, c.Accuracy, c.PositionSource);
    }

    public static void Validate(double lat, double lon)
    {
        if (double.IsNaN(lat) || lat < -90 || lat > 90) throw new ArgumentException("عرض جغرافیایی باید بین ‎-90 و 90 باشد.");
        if (double.IsNaN(lon) || lon < -180 || lon > 180) throw new ArgumentException("طول جغرافیایی باید بین ‎-180 و 180 باشد.");
    }

    static readonly Regex[] Patterns =
    {
        new(@"!3d(-?\d+(?:\.\d+)?)!4d(-?\d+(?:\.\d+)?)"),              // google maps place data
        new(@"@(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)"),                   // google maps @lat,lon,zoom
        new(@"[?&](?:q|ll|query|center|mlat)=(-?\d+(?:\.\d+)?)(?:,|%2C|&mlon=)(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase),
        new(@"#map=\d+/(-?\d+(?:\.\d+)?)/(-?\d+(?:\.\d+)?)"),           // openstreetmap
        new(@"(-?\d+(?:\.\d+)?)\s*[,،;\s]\s*(-?\d+(?:\.\d+)?)"),        // plain "lat, lon"
    };

    /// <summary>Accepts "43.67, -79.38", a Google Maps / OSM link, Persian digits too.</summary>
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

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FakeLocation", "places.json");

    public static List<Place> LoadCustom()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<List<Place>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* corrupt file: start fresh */ }
        return new();
    }

    public static void SaveCustom(IEnumerable<Place> places)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(places.Where(p => !p.BuiltIn).ToList(),
            new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
