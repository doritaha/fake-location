using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace FakeLocation;

public static class Program
{
    // Command line (same as Windows):
    //   FakeLocation set 43.6719 -79.3869 | set "<maps link>" | clear | get | auto | register | unregister
    [STAThread]
    public static int Main(string[] args)
    {
        if (NativeHost.IsLaunchedByBrowser(args))
        {
            try { NativeHost.Run(); } catch { }
            return 0;
        }
        if (args.Length > 0) return Cli(args).GetAwaiter().GetResult();

        try { NativeHost.Register(); } catch { }
        try { if (LocationCore.GetFake() is { } f) FirefoxPrefs.Apply(f.Lat, f.Lon); } catch { }
        return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace()
            .StartWithClassicDesktopLifetime(args);
    }

    static async Task<int> Cli(string[] args)
    {
        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "set":
                    var p = LocationCore.Parse(string.Join(" ", args.Skip(1))) ?? throw new ArgumentException("bad coordinates");
                    LocationCore.SetFake(p.Lat, p.Lon);
                    Console.WriteLine($"set {LocationCore.Fmt(p.Lat)}, {LocationCore.Fmt(p.Lon)}");
                    return 0;
                case "auto":
                    var m = await IpMatch.ApplyAsync(PlaceStore.LoadCustom());
                    Console.WriteLine($"ip {m.Ip.Ip} ({m.Ip.City}, {m.Ip.Country}) -> {m.Place.Name} ({m.DistanceKm:0} km)");
                    return 0;
                case "clear": LocationCore.ClearFake(); Console.WriteLine("cleared"); return 0;
                case "get":
                    var f = LocationCore.GetFake();
                    Console.WriteLine($"fake: {(f is { } v ? $"{LocationCore.Fmt(v.Lat)}, {LocationCore.Fmt(v.Lon)}" : "none")}");
                    Console.WriteLine($"system-wide (GeoClue): {LocationCore.FakeWillBeUsed}");
                    Console.WriteLine($"time zone: {TimeZoneInfo.Local.Id}");
                    return 0;
                case "register": NativeHost.Register(); Console.WriteLine("registered browser host"); return 0;
                case "unregister": NativeHost.Unregister(); Console.WriteLine("unregistered browser host"); return 0;
                default:
                    Console.WriteLine("usage: FakeLocation [set <lat> <lon> | set <maps link> | clear | get | auto | register | unregister]");
                    return 2;
            }
        }
        catch (Exception ex) { Console.WriteLine("error: " + ex.Message); return 1; }
    }
}

public class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        // App teal instead of the OS accent (orange/blue) for switches, focus and selection.
        var teal = Avalonia.Media.Color.Parse("#0E7490");
        foreach (var k in new[] { "SystemAccentColor", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorLight1" })
            Resources[k] = teal;
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
