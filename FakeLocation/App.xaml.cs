using System.Runtime.InteropServices;
using System.Windows;

namespace FakeLocation;

public partial class App : Application
{
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

    const string MutexName = @"Local\FakeLocation.Gui";
    const string ShowEventName = @"Local\FakeLocation.Show";
    static Mutex? _guiMutex;

    // Command line:
    //   FakeLocation set 43.6719 -79.3869 | set "<google maps link>" | clear | get
    //   FakeLocation auto          match the current (VPN) IP once
    //   FakeLocation --tray        start hidden in the tray (used at Windows start-up)
    //   FakeLocation register | unregister   browser extension link
    async void OnStartup(object sender, StartupEventArgs e)
    {
        if (NativeHost.IsLaunchedByBrowser(e.Args))
        {
            try { NativeHost.Run(); } catch { /* browser closed the pipe */ }
            Shutdown(0);
            return;
        }

        if (e.Args.Length == 0 || e.Args[0] == "--tray")
        {
            StartGui(hidden: e.Args.Length > 0);
            return;
        }

        AttachConsole(-1);
        int code = 0;
        try
        {
            switch (e.Args[0].ToLowerInvariant())
            {
                case "set":
                    var p = LocationCore.Parse(string.Join(" ", e.Args.Skip(1)))
                            ?? throw new ArgumentException("مختصات نامعتبر است.");
                    LocationCore.SetFake(p.Lat, p.Lon);
                    Console.WriteLine($"\nset {LocationCore.Fmt(p.Lat)}, {LocationCore.Fmt(p.Lon)}");
                    break;
                case "auto":
                    var m = await IpMatch.ApplyAsync(PlaceStore.LoadCustom());
                    Console.WriteLine($"\nip {m.Ip.Ip} ({m.Ip.City}, {m.Ip.Country}: {LocationCore.Fmt(m.Ip.Lat)}, {LocationCore.Fmt(m.Ip.Lon)})");
                    Console.WriteLine($"set {LocationCore.Fmt(m.Place.Lat)}, {LocationCore.Fmt(m.Place.Lon)} ({m.DistanceKm:0} km from IP)");
                    break;
                case "lock":
                    var arg = e.Args.Length > 1 ? e.Args[1].ToLowerInvariant() : "status";
                    if (arg == "status") { Console.WriteLine($"\nlock: {(SourceLock.IsOn ? "on" : "off")}"); break; }
                    if (arg == "scripts") { foreach (var s in SourceLock.DebugScripts()) Console.WriteLine("\n" + s); break; }
                    if (!SourceLock.IsAdmin)
                    {
                        // Ask for admin (UAC) and run this same command elevated.
                        if (!SourceLock.RunElevated(arg == "on")) throw new OperationCanceledException("admin permission refused");
                        Console.WriteLine($"\nlock: {(SourceLock.IsOn ? "on" : "off")}");
                        break;
                    }
                    Console.WriteLine("\n" + (arg == "on" ? SourceLock.Enable() : SourceLock.Disable()));
                    break;
                case "register":
                    NativeHost.Register();
                    Console.WriteLine("\nregistered browser host for Chrome/Edge/Brave");
                    break;
                case "unregister":
                    NativeHost.Unregister();
                    Console.WriteLine("\nunregistered browser host");
                    break;
                case "clear":
                    LocationCore.ClearFake();
                    Console.WriteLine("\ncleared");
                    break;
                case "get":
                    var f = LocationCore.GetFake();
                    Console.WriteLine($"\nfake: {(f is { } v ? $"{LocationCore.Fmt(v.Lat)}, {LocationCore.Fmt(v.Lon)}" : "none")}");
                    Console.WriteLine($"fake used by Windows: {LocationCore.FakeWillBeUsed}");
                    await LocationCore.GetAccessAsync();
                    var r = await LocationCore.ReadWhatAppsSeeAsync();
                    Console.WriteLine($"apps see: {LocationCore.Fmt(r.Lat)}, {LocationCore.Fmt(r.Lon)} (±{r.Accuracy:0}m, source {r.Source})");
                    break;
                default:
                    Console.WriteLine("\nusage: FakeLocation [set <lat> <lon> | set <maps link> | clear | get | auto | lock on|off|status | --tray | register | unregister]");
                    code = 2;
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("\nerror: " + ex.Message);
            code = 1;
        }
        Shutdown(code);
    }

    void StartGui(bool hidden)
    {
        _guiMutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            // Already running (maybe in the tray): bring that window up instead.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown(0);
            return;
        }
        try { NativeHost.Register(); } catch { /* browser link is optional */ }
        // Location set by an older version: make sure Firefox profiles have it too.
        try { if (LocationCore.GetFake() is { } f) FirefoxPrefs.Apply(f.Lat, f.Lon); } catch { }

        var win = new MainWindow(startHidden: hidden);
        var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        new Thread(() =>
        {
            while (showEvent.WaitOne()) Dispatcher.Invoke(win.ShowFromTray);
        }) { IsBackground = true }.Start();
        if (!hidden) win.Show();
    }

}
