using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace FakeLocation;

/// <summary>
/// Finds where the current public IP (e.g. the VPN exit) is, then picks the nearest
/// well-known landmark so the fake GPS agrees with the IP's city.
/// </summary>
public static class IpMatch
{
    public record IpInfo(string Ip, double Lat, double Lon, string City, string Country);
    public record Match(IpInfo Ip, Place Place, double DistanceKm);

    // VPN clients often block IPv6 / dual-mode sockets (leak protection), which makes the
    // default HttpClient fail with WSAEACCES. Connect over plain IPv4 first, then fall back.
    static readonly HttpClient Http = new(new System.Net.Http.SocketsHttpHandler
    {
        ConnectCallback = async (ctx, ct) =>
        {
            foreach (var family in new[] { System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.AddressFamily.InterNetworkV6 })
            {
                var s = new System.Net.Sockets.Socket(family, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await s.ConnectAsync(ctx.DnsEndPoint.Host, ctx.DnsEndPoint.Port, ct);
                    return new System.Net.Sockets.NetworkStream(s, ownsSocket: true);
                }
                catch (Exception) when (family == System.Net.Sockets.AddressFamily.InterNetwork && !ct.IsCancellationRequested)
                {
                    s.Dispose();
                }
            }
            throw new System.Net.Sockets.SocketException();
        },
    })
    { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>If no landmark is this close, use the IP's own coordinates.</summary>
    const double MaxLandmarkKm = 120;

    // One famous spot (a library where there is one) per city that VPN exits commonly map to.
    public static readonly Place[] Landmarks =
    {
        // Canada
        new("کتابخانه مرجع تورنتو (Toronto Reference Library)", 43.67193, -79.38689, true),
        new("کتابخانه مرکزی میسیساگا", 43.58960, -79.64320, true),
        new("کتابخانه مرکزی همیلتون", 43.25720, -79.87000, true),
        new("کتابخانه دانا پورتر، دانشگاه واترلو", 43.46990, -80.54200, true),
        new("کتابخانه ولدون، دانشگاه وسترن (لندن، انتاریو)", 43.00960, -81.27630, true),
        new("کتابخانه پارلمان کانادا، اتاوا", 45.42533, -75.70047, true),
        new("کتابخانه بزرگ مونترال (Grande Bibliothèque)", 45.51536, -73.56226, true),
        new("شاتو فرانتناک، کبک", 46.81180, -71.20540, true),
        new("کتابخانه مرکزی هلیفکس", 44.64250, -63.57630, true),
        new("کتابخانه مرکزی وینیپگ (Millennium Library)", 49.89220, -97.14330, true),
        new("ساختمان مجلس ساسکاچوان، رجاینا", 50.43260, -104.61530, true),
        new("موزه رمای مدرن، ساسکاتون", 52.12560, -106.66930, true),
        new("کتابخانه مرکزی کلگری", 51.04530, -114.05360, true),
        new("کتابخانه استنلی میلنر، ادمونتون", 53.54250, -113.48990, true),
        new("کتابخانه مرکزی ونکوور", 49.27968, -123.11558, true),
        new("ساختمان پارلمان بریتیش کلمبیا، ویکتوریا", 48.41970, -123.37030, true),
        // USA
        new("کتابخانه عمومی نیویورک", 40.75318, -73.98225, true),
        new("کتابخانه کنگره، واشنگتن", 38.88873, -77.00472, true),
        new("کتابخانه هارولد واشنگتن، شیکاگو", 41.87630, -87.62820, true),
        new("کتابخانه مرکزی لس‌آنجلس", 34.05030, -118.25480, true),
        new("کتابخانه اصلی سان‌فرانسیسکو", 37.77890, -122.41590, true),
        new("کتابخانه مرکزی سیاتل", 47.60670, -122.33250, true),
        new("کتابخانه مرکزی دالاس", 32.77830, -96.79730, true),
        new("کتابخانه اصلی میامی", 25.77550, -80.19580, true),
        new("کتابخانه مرکزی آتلانتا", 33.75760, -84.38720, true),
        // Europe and elsewhere
        new("کتابخانه بریتانیا، لندن", 51.52990, -0.12720, true),
        new("کتابخانه ملی فرانسه، پاریس", 48.83350, 2.37580, true),
        new("کتابخانه مرکزی آمستردام (OBA)", 52.37620, 4.90820, true),
        new("خانه گوته، فرانکفورت", 50.11120, 8.67760, true),
        new("موزه ملی ژرمن، نورنبرگ", 49.44790, 11.07580, true),
        new("کتابخانه دولتی برلین", 52.51760, 13.39340, true),
        new("کتابخانه مرکزی زوریخ", 47.37440, 8.54460, true),
        new("کتابخانه ملی اتریش، وین", 48.20640, 16.36670, true),
        new("کتابخانه عمومی استکهلم", 59.34340, 18.05460, true),
        new("کتابخانه اودی، هلسینکی", 60.17380, 24.93800, true),
        new("ایاصوفیه، استانبول", 41.00860, 28.98020, true),
        new("برج خلیفه، دبی", 25.19720, 55.27440, true),
        new("میدان آزادی، تهران", 35.69970, 51.33780, true),
        new("کتابخانه ملی رژیم (National Diet Library)، توکیو", 35.67820, 139.74430, true),
        new("کتابخانه ملی سنگاپور", 1.29760, 103.85410, true),
        new("کتابخانه ایالتی نیو ساوت ولز، سیدنی", -33.86600, 151.21300, true),
    };

    public static async Task<IpInfo> LookupAsync(CancellationToken ct = default)
    {
        var errors = new List<string>();
        foreach (var source in new Func<CancellationToken, Task<IpInfo>>[] { FromIpInfo, FromIpWho, FromIpApi })
        {
            try { return await source(ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { errors.Add(ex.Message); }
        }
        throw new InvalidOperationException("پیدا کردن موقعیت IP ناموفق بود: " + string.Join(" | ", errors));
    }

    static async Task<JsonElement> GetJson(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd("FakeLocation/1.0");
        req.Headers.Accept.ParseAdd("application/json");
        using var res = await Http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement.Clone();
    }

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static async Task<IpInfo> FromIpInfo(CancellationToken ct)
    {
        var j = await GetJson("https://ipinfo.io/json", ct);
        var loc = Str(j, "loc").Split(',');
        return new IpInfo(Str(j, "ip"),
            double.Parse(loc[0], CultureInfo.InvariantCulture), double.Parse(loc[1], CultureInfo.InvariantCulture),
            Str(j, "city"), Str(j, "country"));
    }

    static async Task<IpInfo> FromIpWho(CancellationToken ct)
    {
        var j = await GetJson("https://ipwho.is/", ct);
        if (j.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False)
            throw new InvalidOperationException(Str(j, "message"));
        return new IpInfo(Str(j, "ip"), j.GetProperty("latitude").GetDouble(), j.GetProperty("longitude").GetDouble(),
            Str(j, "city"), Str(j, "country_code"));
    }

    static async Task<IpInfo> FromIpApi(CancellationToken ct)
    {
        var j = await GetJson("http://ip-api.com/json/", ct);
        if (Str(j, "status") != "success") throw new InvalidOperationException(Str(j, "message"));
        return new IpInfo(Str(j, "query"), j.GetProperty("lat").GetDouble(), j.GetProperty("lon").GetDouble(),
            Str(j, "city"), Str(j, "countryCode"));
    }

    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371;
        double dLat = (lat2 - lat1) * Math.PI / 180, dLon = (lon2 - lon1) * Math.PI / 180;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Sqrt(a));
    }

    /// <summary>Nearest landmark, or the IP's own point (named after its city) when none is close.</summary>
    public static Match Nearest(IpInfo ip, IEnumerable<Place>? extra = null)
    {
        var best = Landmarks.Concat(extra ?? Enumerable.Empty<Place>())
            .Select(p => (p, d: DistanceKm(ip.Lat, ip.Lon, p.Lat, p.Lon)))
            .MinBy(x => x.d);
        if (best.p != null && best.d <= MaxLandmarkKm) return new Match(ip, best.p, best.d);
        var name = string.IsNullOrEmpty(ip.City) ? "موقعیت IP" : $"مرکز {ip.City}، {ip.Country}";
        return new Match(ip, new Place(name, Math.Round(ip.Lat, 5), Math.Round(ip.Lon, 5)), 0);
    }

    /// <summary>True when the IP is in the user's own country (VPN off): the fake location must not follow it.</summary>
    public static bool IsHomeCountry(IpInfo ip, string? home) =>
        !string.IsNullOrWhiteSpace(home) && string.Equals(ip.Country.Trim(), home.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Look up the IP and set the location to its nearest landmark (never in the home country).</summary>
    public static async Task<Match> ApplyAsync(IEnumerable<Place>? extra = null, CancellationToken ct = default, string? home = "IR")
    {
        var ip = await LookupAsync(ct);
        if (IsHomeCountry(ip, home))
            throw new InvalidOperationException($"IP {ip.Ip} is in {ip.Country} (VPN off?) — location not changed");
        var m = Nearest(ip, extra);
        LocationCore.SetFake(m.Place.Lat, m.Place.Lon);
        return m;
    }
}
