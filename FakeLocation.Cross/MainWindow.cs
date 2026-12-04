using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace FakeLocation;

public class MainWindow : Window
{
    readonly Settings _settings = Settings.Load();
    readonly ObservableCollection<Place> _places = new();
    readonly ClockBar _bar;
    readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer _ipTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    bool _ipBusy;

    readonly TextBlock _fakeText = new() { Foreground = Brushes.White, FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _coordText = new() { Foreground = new SolidColorBrush(Color.Parse("#E0F2FE")), FontSize = 13, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock _statusText = new() { Foreground = new SolidColorBrush(Color.Parse("#D6E4F0")), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _ipText = Ui.Hint("");
    readonly TextBlock _parseText = Ui.Hint("");
    readonly TextBlock _geoText = Ui.Hint("");
    readonly TextBox _coordBox = new() { Watermark = "43.6719, -79.3869  یا لینک نقشه", FlowDirection = FlowDirection.LeftToRight };
    readonly TextBox _nameBox = new() { Watermark = "نام (اختیاری)" };
    readonly ListBox _list = new(); // full height: the page scrolls, not a small box inside it
    readonly ComboBox _c2 = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ComboBox _c3 = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBlock[] _names = new TextBlock[3], _times = new TextBlock[3], _days = new TextBlock[3];
    Button? _ipBtn, _geoBtn;

    public MainWindow()
    {
        Title = "تغییر لوکیشن — FakeLocation";
        Width = 700; Height = 860; MinWidth = 560; MinHeight = 500;
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = Ui.Font;
        Background = new SolidColorBrush(Color.Parse("#EEF2F7"));

        foreach (var p in PlaceStore.BuiltIn) _places.Add(p);
        foreach (var p in PlaceStore.LoadCustom()) _places.Add(p);

        _bar = new ClockBar(ClockList, _settings);
        _bar.OpenRequested += () => { Show(); WindowState = WindowState.Normal; Activate(); };

        Content = new ScrollViewer { Content = new StackPanel { Margin = new Thickness(18), Children = { Header(), ClocksCard(), SystemCard(), ManualCard(), PlacesCard() } } };

        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) UpdateBar(); };
        Opened += (_, _) => { FitToScreen(); Refresh(); UpdateBar(); };
        _bar.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) UpdateBarButton(); };
        Closing += (_, _) => _bar.Close();

        _clockTimer.Tick += (_, _) => UpdateClocks();
        _clockTimer.Start();
        _ipTimer.Tick += async (_, _) => await CheckIpAsync(false);
        if (_settings.AutoIp) { _ipTimer.Start(); _ = CheckIpAsync(false); }
        if (_settings.LastIp != null) _ipText.Text = "آخرین IP: " + _settings.LastIp;
    }

    /// <summary>Never larger than the screen's work area; content scrolls instead. FAKELOCATION_WORKAREA=WxH simulates a small screen.</summary>
    void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;
        double w = screen.WorkingArea.Width / screen.Scaling, h = screen.WorkingArea.Height / screen.Scaling;
        if (Environment.GetEnvironmentVariable("FAKELOCATION_WORKAREA") is { } sim &&
            sim.Split('x') is [var sw, var sh] && double.TryParse(sw, out var tw) && double.TryParse(sh, out var th)) { w = tw; h = th; }
        // Width/Height are the client area: leave room for the title bar and borders too.
        double frameW = Math.Max(0, (FrameSize?.Width ?? Bounds.Width) - ClientSize.Width);
        double frameH = Math.Max(0, (FrameSize?.Height ?? Bounds.Height) - ClientSize.Height);
        Width = Math.Min(Width, w - 16 - frameW);
        Height = Math.Min(Height, h - 16 - frameH);
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
        var wa = screen.WorkingArea;
        Position = new PixelPoint(wa.X + (int)((wa.Width - Width * screen.Scaling) / 2), wa.Y + (int)((wa.Height - Height * screen.Scaling) / 2));
    }

    Button? _barBtn;

    void UpdateBarButton()
    {
        if (_barBtn != null)
            _barBtn.Content = _bar.IsVisible ? "نوار ساعت: روشن ✓ (کلیک = خاموش)" : "نوار ساعت: خاموش (کلیک = روشن)";
    }

    void ToggleBar()
    {
        if (_bar.IsVisible)
        {
            _bar.Hide();
            if (_settings.BarAlways) { _settings.BarAlways = false; _settings.Save(); if (_barAlwaysBox != null) _barAlwaysBox.IsChecked = false; }
        }
        else _bar.Show();
        UpdateBarButton();
    }

    ToggleSwitch? _barAlwaysBox;
    ToggleSwitch? _autoIpBox;

    // ---------- sections ----------

    Control Header()
    {
        var head = new StackPanel { Spacing = 4 };
        head.Children.Add(new TextBlock { Text = "📍 تغییر لوکیشن", Foreground = Brushes.White, FontSize = 21, FontWeight = FontWeight.Bold });
        head.Children.Add(_fakeText);
        head.Children.Add(_coordText);
        head.Children.Add(_statusText);
        var buttons = Ui.Row(
            OnHeader(Ui.Btn("حذف لوکیشن جعلی", () => { LocationCore.ClearFake(); Refresh(); })),
            OnHeader(Ui.Btn("نمایش روی نقشه", OpenMap)));
        buttons.Margin = new Thickness(0, 10, 0, 0);
        head.Children.Add(buttons);
        return new Border { Background = Ui.HeaderBg, CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 18), Margin = new Thickness(0, 0, 0, 12), Child = head };
    }

    static Button OnHeader(Button b)
    {
        b.Background = new SolidColorBrush(Color.Parse("#26FFFFFF"));
        b.BorderBrush = new SolidColorBrush(Color.Parse("#59FFFFFF"));
        b.BorderThickness = new Thickness(1);
        b.Foreground = Brushes.White;
        return b;
    }

    Control ClocksCard()
    {
        var names = TimeSync.Zones.Select(z => z.Name).ToList();
        _c2.ItemsSource = names; _c3.ItemsSource = names;
        _c2.SelectedItem = TimeSync.ByName(_settings.Clock2)?.Name ?? "تهران";
        _c3.SelectedItem = TimeSync.ByName(_settings.Clock3)?.Name ?? "لندن";
        _c2.SelectionChanged += (_, _) => { _settings.Clock2 = _c2.SelectedItem as string ?? _settings.Clock2; _settings.Save(); UpdateClocks(); };
        _c3.SelectionChanged += (_, _) => { _settings.Clock3 = _c3.SelectedItem as string ?? _settings.Clock3; _settings.Save(); UpdateClocks(); };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), Margin = new Thickness(0, 6, 0, 0) };
        for (int i = 0; i < 3; i++)
        {
            _names[i] = new TextBlock { FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = i == 0 ? Ui.Accent : Ui.Ink };
            _times[i] = new TextBlock { FontSize = 28, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, Foreground = i == 0 ? Ui.Accent : Ui.Ink, FontFeatures = Ui.Tabular };
            _days[i] = new TextBlock { FontSize = 12, Foreground = Ui.Muted, HorizontalAlignment = HorizontalAlignment.Center };
            Control top = i switch { 1 => _c2, 2 => _c3, _ => _names[0] };
            var tile = new Border
            {
                Background = new SolidColorBrush(Color.Parse(i == 0 ? "#ECFEFF" : "#F8FAFC")),
                BorderBrush = new SolidColorBrush(Color.Parse(i == 0 ? "#A5F3FC" : "#E2E8F0")),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8), Margin = new Thickness(4, 0),
                Child = new StackPanel { Spacing = 4, Children = { top, new Viewbox { Child = _times[i], StretchDirection = StretchDirection.DownOnly }, _days[i] } },
            };
            Grid.SetColumn(tile, i);
            grid.Children.Add(tile);
        }
        UpdateClocks();

        string tzHint = OperatingSystem.IsMacOS()
            ? "ساعت سیستم با منطقه زمانی لوکیشن جعلی هماهنگ شود (مک هر بار رمز ادمین می‌خواهد)"
            : "ساعت سیستم خودکار با منطقه زمانی لوکیشن جعلی هماهنگ شود";
        _barBtn = Ui.Btn("نوار ساعت: خاموش (کلیک = روشن)", ToggleBar);
        var barAlwaysRow = Ui.Check("نوار سه ساعت همیشه روی صفحه باشد", _settings.BarAlways, v => { _settings.BarAlways = v; _settings.Save(); UpdateBar(); }, out var barSw);
        _barAlwaysBox = barSw;
        return Ui.Card(
            new WrapPanel { Children = { Ui.Title("🕒 ساعت‌ها"), new Border { Width = 16 }, _barBtn } },
            grid,
            Ui.Check(tzHint, _settings.SyncClock, v =>
            {
                _settings.SyncClock = v; _settings.Save();
                if (v && LocationCore.GetFake() is { } f) Try(() => TimeSync.ApplyFor(f.Lat, f.Lon));
            }),
            Ui.Check("وقتی برنامه کوچک شد، نوار سه ساعت روی صفحه بیاید", _settings.BarOnMinimize, v => { _settings.BarOnMinimize = v; _settings.Save(); UpdateBar(); }),
            barAlwaysRow,
            Ui.Hint(OperatingSystem.IsMacOS()
                ? "نوار ساعت را با موس کنار Dock یا زیر نوار منو بکشید؛ جایش ذخیره می‌شود."
                : "نوار ساعت را با موس روی پنل یا هر جای صفحه بکشید؛ جایش ذخیره می‌شود."));
    }

    Control SystemCard()
    {
        var items = new List<Control> { Ui.Title("🛡 سیستم و VPN") };
        if (OperatingSystem.IsLinux())
        {
            _geoBtn = Ui.Btn("", ToggleGeoClue, primary: true);
            items.Add(Ui.Hint("GeoClue: لوکیشن کل سیستم (GNOME Maps/Weather، Firefox، KDE…) روی لوکیشن جعلی؛ وای‌فای و مودم خاموش می‌شوند. یک بار رمز می‌خواهد. نیاز به GeoClue ۲.۶ یا جدیدتر."));
            items.Add(Ui.Row(_geoBtn, _geoText));
        }
        else if (OperatingSystem.IsMacOS())
        {
            items.Add(Ui.Hint("در مک، اپل اجازه نمی‌دهد لوکیشن کل سیستم (Core Location) عوض شود مگر با خاموش کردن SIP. اینجا افزونه مرورگر، منطقه زمانی و ساعت‌ها با لوکیشن جعلی هماهنگ می‌شوند. «Set time zone automatically» را در System Settings › General › Date & Time خاموش کنید."));
        }
        items.Add(Ui.Check("هر وقت IP (سرور VPN) عوض شد، لوکیشن روی مکان معروف همان شهر برود", _settings.AutoIp, v =>
        {
            _settings.AutoIp = v; _settings.Save();
            if (v) { _ipTimer.Start(); _ = CheckIpAsync(true); } else _ipTimer.Stop();
        }, out var autoSw));
        _autoIpBox = autoSw;
        _ipBtn = Ui.Btn("الان با IP تنظیم کن", async () => await CheckIpAsync(true), primary: true);
        items.Add(Ui.Row(_ipBtn, _ipText));
        items.Add(Ui.Hint("Chrome / Edge / Brave: افزونه FakeLocation (پوشه extension) را با Load unpacked نصب کنید؛ خودکار با همین برنامه هماهنگ می‌شود."));
        return Ui.Card(items.ToArray());
    }

    Control ManualCard()
    {
        _coordBox.TextChanged += (_, _) =>
        {
            var p = LocationCore.Parse(_coordBox.Text ?? "");
            _parseText.Text = p is { } v ? $"lat {LocationCore.Fmt(v.Lat)}   lon {LocationCore.Fmt(v.Lon)}" : string.IsNullOrWhiteSpace(_coordBox.Text) ? "" : "مختصات پیدا نشد";
        };
        _nameBox.Width = 260;
        return Ui.Card(
            Ui.Title("✏ لوکیشن دلخواه"),
            Ui.Hint("مختصات یا لینک گوگل‌مپ / OpenStreetMap را بچسبانید."),
            _coordBox, _parseText,
            Ui.Row(_nameBox,
                Ui.Btn("اعمال", () => { if (Manual() is { } p) Apply(p.Lat, p.Lon); }, primary: true),
                Ui.Btn("ذخیره در لیست", SaveManual)));
    }

    Control PlacesCard()
    {
        _list.ItemsSource = _places;
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        _list.ItemTemplate = new FuncDataTemplate<Place>((p, _) => new StackPanel
        {
            Margin = new Thickness(4, 3),
            Children =
            {
                new TextBlock { Text = "📍 " + p?.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = p is null ? "" : $"{LocationCore.Fmt(p.Lat)}, {LocationCore.Fmt(p.Lon)}", FontSize = 12, Foreground = Ui.Muted, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left },
            },
        });
        _list.DoubleTapped += (_, _) => { if (_list.SelectedItem is Place p) Apply(p.Lat, p.Lon); };
        return Ui.Card(
            Ui.Title("⭐ مکان‌ها (دوبار کلیک = اعمال)"),
            _list,
            Ui.Row(
                Ui.Btn("اعمال مکان انتخاب‌شده", () => { if (_list.SelectedItem is Place p) Apply(p.Lat, p.Lon); }, primary: true),
                Ui.Btn("حذف از لیست", () =>
                {
                    if (_list.SelectedItem is Place { BuiltIn: false } p) { _places.Remove(p); PlaceStore.SaveCustom(_places); }
                })));
    }

    // ---------- behaviour ----------

    IReadOnlyList<(string Name, string TzId)> ClockList()
    {
        var list = new List<(string, string)>();
        if (LocationCore.GetFake() is { } f) { var z = TimeSync.ForLocation(f.Lat, f.Lon); list.Add(("📍 " + z.Name, z.TzId)); }
        else list.Add(("ساعت سیستم", TimeZoneInfo.Local.Id));
        foreach (var n in new[] { _settings.Clock2, _settings.Clock3 })
            if (TimeSync.ByName(n) is { } z) list.Add((z.Name, z.TzId));
        return list;
    }

    void UpdateClocks()
    {
        var c = ClockList();
        _names[0].Text = c[0].Name;
        for (int i = 0; i < 3 && i < c.Count; i++)
        {
            var t = TimeSync.Now(c[i].TzId);
            _times[i].Text = t.ToString("HH:mm:ss");
            _days[i].Text = TimeSync.DayLabel(t);
        }
    }

    void UpdateBar()
    {
        bool show = _settings.BarAlways || (_settings.BarOnMinimize && WindowState == WindowState.Minimized);
        if (show && !_bar.IsVisible) _bar.Show();
        else if (!show && _bar.IsVisible) _bar.Hide();
    }

    void Refresh()
    {
        var f = LocationCore.GetFake();
        var match = f is { } v0 ? _places.Concat(IpMatch.Landmarks).FirstOrDefault(p => Math.Abs(p.Lat - v0.Lat) < 1e-5 && Math.Abs(p.Lon - v0.Lon) < 1e-5) : null;
        _fakeText.Text = f is null ? "لوکیشن جعلی تنظیم نشده است." : "لوکیشن جعلی: " + (match?.Name ?? "مکان دلخواه");
        _coordText.Text = f is { } v ? $"{LocationCore.Fmt(v.Lat)}, {LocationCore.Fmt(v.Lon)}" : "";
        _statusText.Text = OperatingSystem.IsLinux()
            ? (LocationCore.FakeWillBeUsed ? "کل سیستم (GeoClue) و مرورگرها همین لوکیشن را می‌گیرند." : "مرورگرها (با افزونه) این لوکیشن را می‌گیرند. برای کل سیستم، GeoClue را پایین روشن کنید.")
            : "مرورگرها (با افزونه) و ساعت‌ها با این لوکیشن هماهنگ‌اند.";
        if (_geoBtn != null)
        {
            bool on = GeoClue.IsSetUp;
            _geoBtn.Content = on ? "خاموش کردن لوکیشن کل سیستم" : "روشن کردن لوکیشن کل سیستم";
            _geoText.Text = on ? "روشن" : "خاموش";
        }
        UpdateClocks();
    }

    void ToggleGeoClue()
    {
        Try(() => { if (GeoClue.IsSetUp) GeoClue.Remove(); else GeoClue.Setup(); });
        Refresh();
    }

    void Apply(double lat, double lon)
    {
        Try(() => LocationCore.SetFake(lat, lon));
        // A place picked by hand wins: stop the IP mode from replacing it.
        if (_settings.AutoIp)
        {
            _settings.AutoIp = false; _settings.Save(); _ipTimer.Stop();
            if (_autoIpBox != null) _autoIpBox.IsChecked = false;
            _ipText.Text = "هماهنگی خودکار با IP خاموش شد، چون مکان را خودتان انتخاب کردید.";
        }
        Refresh();
    }

    (double Lat, double Lon)? Manual()
    {
        var p = LocationCore.Parse(_coordBox.Text ?? "");
        if (p is null) _parseText.Text = "مختصات معتبر وارد کنید، مثلاً 43.6719, -79.3869";
        return p;
    }

    void SaveManual()
    {
        if (Manual() is not { } p) return;
        var name = string.IsNullOrWhiteSpace(_nameBox.Text) ? $"{LocationCore.Fmt(p.Lat)}, {LocationCore.Fmt(p.Lon)}" : _nameBox.Text.Trim();
        var place = new Place(name, Math.Round(p.Lat, 6), Math.Round(p.Lon, 6));
        _places.Add(place);
        PlaceStore.SaveCustom(_places);
        _list.SelectedItem = place;
        _nameBox.Text = "";
    }

    async Task CheckIpAsync(bool force)
    {
        if (_ipBusy || (!force && !_settings.AutoIp)) return;
        _ipBusy = true;
        if (_ipBtn != null) _ipBtn.IsEnabled = false;
        _ipText.Text = "در حال پیدا کردن IP…";
        try
        {
            var ip = await IpMatch.LookupAsync();
            if (!force && ip.Ip == _settings.LastIp && LocationCore.GetFake() != null)
            {
                _ipText.Text = $"IP: {ip.Ip} — {ip.City}، {ip.Country} (بدون تغییر)";
                return;
            }
            if (IpMatch.IsHomeCountry(ip, _settings.HomeCountry))
            {
                _ipText.Text = $"IP: {ip.Ip} — {ip.City}، {ip.Country}\nاین IP مال کشور خودتان ({ip.Country}) است؛ VPN وصل نیست. لوکیشن عوض نشد.";
                return;
            }
            var m = IpMatch.Nearest(ip, _places.Where(p => !p.BuiltIn));
            await Task.Run(() => LocationCore.SetFake(m.Place.Lat, m.Place.Lon));
            _settings.LastIp = ip.Ip; _settings.Save();
            _ipText.Text = $"IP: {ip.Ip} — {ip.City}، {ip.Country}\nلوکیشن: {m.Place.Name} ({m.DistanceKm:0} کیلومتر)";
            Refresh();
        }
        catch (Exception ex) { _ipText.Text = ex.Message; }
        finally { _ipBusy = false; if (_ipBtn != null) _ipBtn.IsEnabled = true; }
    }

    void OpenMap()
    {
        if (LocationCore.GetFake() is not { } f) return;
        var url = $"https://www.openstreetmap.org/?mlat={LocationCore.Fmt(f.Lat)}&mlon={LocationCore.Fmt(f.Lon)}#map=17/{LocationCore.Fmt(f.Lat)}/{LocationCore.Fmt(f.Lon)}";
        try { Process.Start(OperatingSystem.IsMacOS() ? "open" : "xdg-open", url); } catch { }
    }

    void Try(Action a)
    {
        try { a(); }
        catch (Exception ex) { _statusText.Text = "خطا: " + ex.Message; }
    }
}
