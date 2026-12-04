using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace FakeLocation;

public partial class MainWindow : Window
{
    readonly ObservableCollection<Place> _places = new();
    readonly Settings _settings = Settings.Load();
    readonly System.Windows.Threading.DispatcherTimer _ipTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    System.Windows.Forms.NotifyIcon? _tray;
    bool _exiting, _ipBusy;

    public MainWindow(bool startHidden = false)
    {
        InitializeComponent();
        FitToScreen();
        // The mouse wheel scrolls the page wherever the pointer is (lists, text boxes, cards),
        // unless the control under it can still scroll itself in that direction.
        PreviewMouseWheel += (_, e) =>
        {
            for (var d = e.OriginalSource as DependencyObject; d != null && d != Scroller; d = Parent(d))
            {
                if (d is System.Windows.Controls.ComboBox { IsDropDownOpen: true }) return;
                if (d is System.Windows.Controls.ScrollViewer sv && sv.ScrollableHeight > 0 &&
                    (e.Delta > 0 ? sv.VerticalOffset > 0 : sv.VerticalOffset < sv.ScrollableHeight)) return;
            }
            Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - e.Delta * 0.6);
            e.Handled = true;
        };
        // Start at the top (keyboard focus on a lower control would otherwise scroll the page down).
        ContentRendered += (_, _) => Dispatcher.BeginInvoke(() => Scroller.ScrollToTop(), System.Windows.Threading.DispatcherPriority.ContextIdle);
        IsVisibleChanged += (_, _) => { if (IsVisible) Dispatcher.BeginInvoke(() => Scroller.ScrollToTop(), System.Windows.Threading.DispatcherPriority.ContextIdle); };
        foreach (var p in PlaceStore.BuiltIn) _places.Add(p);
        foreach (var p in PlaceStore.LoadCustom()) _places.Add(p);
        PlacesList.ItemsSource = _places;
        AutoIpBox.IsChecked = _settings.AutoIp;
        StartupBox.IsChecked = Settings.StartWithWindows;
        InitClocks();
        if (startHidden) Dispatcher.BeginInvoke(UpdateWidget); // started in the tray at Windows start-up
        Loaded += async (_, _) => await RefreshAsync();
        Closing += OnClosing;

        CreateTray();
        _ipTimer.Tick += async (_, _) => await CheckIpAsync(force: false);
        // VPN connect/disconnect changes network addresses: re-check shortly after.
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (_, _) =>
            Dispatcher.BeginInvoke(async () => { await Task.Delay(4000); await CheckIpAsync(force: false); });
        if (_settings.AutoIp)
        {
            _ipTimer.Start();
            _ = CheckIpAsync(force: startHidden);
        }
        if (_settings.LastIp != null) IpText.Text = $"آخرین IP: {_settings.LastIp}";
    }

    /// <summary>
    /// Never larger than the screen's work area (small laptops, 125–200 % scaling): the content scrolls instead.
    /// FAKELOCATION_WORKAREA=WxH simulates a smaller screen for testing.
    /// </summary>
    void FitToScreen()
    {
        var wa = SystemParameters.WorkArea;
        if (Environment.GetEnvironmentVariable("FAKELOCATION_WORKAREA") is { } sim &&
            sim.Split('x') is [var sw, var sh] && double.TryParse(sw, out var w) && double.TryParse(sh, out var h))
            wa = new Rect(0, 0, w, h);
        Width = Math.Min(Width, wa.Width - 16);
        Height = Math.Min(Height, wa.Height - 16);
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
    }

    static DependencyObject? Parent(DependencyObject d) =>
        d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
            ? System.Windows.Media.VisualTreeHelper.GetParent(d)
            : LogicalTreeHelper.GetParent(d); // Run / text elements inside a TextBlock

    static Place? FindPlace(IEnumerable<Place> places, double lat, double lon) =>
        places.Concat(IpMatch.Landmarks).FirstOrDefault(p => Math.Abs(p.Lat - lat) < 1e-5 && Math.Abs(p.Lon - lon) < 1e-5);

    // ---------- clocks ----------

    readonly System.Windows.Threading.DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    bool _clocksReady;

    void InitClocks()
    {
        var names = TimeSync.Zones.Select(z => z.Name).ToList();
        Clock2Box.ItemsSource = names;
        Clock3Box.ItemsSource = names;
        Clock2Box.SelectedItem = TimeSync.ByName(_settings.Clock2)?.Name ?? "تهران";
        Clock3Box.SelectedItem = TimeSync.ByName(_settings.Clock3)?.Name ?? "لندن";
        SyncClockBox.IsChecked = _settings.SyncClock;
        WidgetMinBox.IsChecked = _settings.FloatOnMinimize;
        WidgetAlwaysBox.IsChecked = _settings.WidgetAlways;
        TaskbarMinBox.IsChecked = _settings.TaskbarOnMinimize;
        TaskbarAlwaysBox.IsChecked = _settings.TaskbarAlways;
        _taskbar = new TaskbarClock(ClockList, _settings);
        _taskbar.OpenRequested += ShowFromTray;
        _taskbar.ClosedByUser += () =>
        {
            if (!_settings.TaskbarAlways) return;
            _settings.TaskbarAlways = false;
            _settings.Save();
            TaskbarAlwaysBox.IsChecked = false;
        };
        _widget = new ClockWidget(ClockList, _settings);
        _widget.OpenRequested += ShowFromTray;
        _widget.ClosedByUser += () =>
        {
            if (!_settings.WidgetAlways) return;
            _settings.WidgetAlways = false;
            _settings.Save();
            WidgetAlwaysBox.IsChecked = false;
        };
        _widget.IsVisibleChanged += (_, _) => UpdateToggleButtons();
        _taskbar.IsVisibleChanged += (_, _) => UpdateToggleButtons();
        StateChanged += (_, _) => UpdateWidget();
        IsVisibleChanged += (_, _) => UpdateWidget();
        UpdateToggleButtons();
        _clocksReady = true;
        try { TimeSync.SetTaskbarClocks(TimeSync.ByName(_settings.Clock2), TimeSync.ByName(_settings.Clock3)); } catch { }
        _clockTimer.Tick += (_, _) => UpdateClocks();
        _clockTimer.Start();
        UpdateClocks();
    }

    ClockWidget? _widget;

    /// <summary>Clock 1 = local time at the fake location (or this PC), then the two chosen cities.</summary>
    IReadOnlyList<(string Name, string TzId)> ClockList()
    {
        var list = new List<(string, string)>();
        if (LocationCore.GetFake() is { } f)
        {
            var z = TimeSync.ForLocation(f.Lat, f.Lon);
            list.Add(("📍 " + z.Name, z.TzId));
        }
        else list.Add(("ساعت ویندوز", TimeZoneInfo.Local.Id));
        foreach (var name in new[] { _settings.Clock2, _settings.Clock3 })
            if (TimeSync.ByName(name) is { } z) list.Add((z.Name, z.TzId));
        return list;
    }

    void UpdateClocks()
    {
        var clocks = ClockList();
        if (WindowState == WindowState.Minimized) UpdateTitle();
        var times = new[] { Clock1Time, Clock2Time, Clock3Time };
        var days = new[] { Clock1Day, Clock2Day, Clock3Day };
        Clock1Name.Text = clocks[0].Name;
        for (int i = 0; i < 3; i++)
        {
            if (i >= clocks.Count) { times[i].Text = ""; days[i].Text = ""; continue; }
            var t = TimeSync.Now(clocks[i].TzId);
            times[i].Text = t.ToString("HH:mm:ss");
            days[i].Text = TimeSync.DayLabel(t);
        }
    }

    TaskbarClock? _taskbar;

    void UpdateWidget()
    {
        if (_widget is null || _taskbar is null) return;
        bool mainShown = IsVisible && WindowState != WindowState.Minimized;
        Toggle(_widget, _settings.WidgetAlways || (_settings.FloatOnMinimize && !mainShown));
        Toggle(_taskbar, _settings.TaskbarAlways || (_settings.TaskbarOnMinimize && !mainShown));
        UpdateTitle();
    }

    static void Toggle(Window w, bool show)
    {
        if (show && !w.IsVisible) w.Show();
        else if (!show && w.IsVisible) w.Hide();
    }

    /// <summary>While minimized, the taskbar button / thumbnail title shows the three times too.</summary>
    void UpdateTitle()
    {
        Title = WindowState == WindowState.Minimized
            ? string.Join("  |  ", ClockList().Select(c => $"{c.Name.Replace("📍 ", "")} {TimeSync.Now(c.TzId):HH:mm}"))
            : "تغییر لوکیشن ویندوز";
    }

    void Widget_Click(object sender, RoutedEventArgs e)
    {
        _settings.FloatOnMinimize = WidgetMinBox.IsChecked == true;
        _settings.WidgetAlways = WidgetAlwaysBox.IsChecked == true;
        _settings.TaskbarOnMinimize = TaskbarMinBox.IsChecked == true;
        _settings.TaskbarAlways = TaskbarAlwaysBox.IsChecked == true;
        _settings.Save();
        UpdateWidget();
    }

    // On/off buttons. Turning one off also clears its "always" option, otherwise it would come straight back.
    void ShowWidget_Click(object sender, RoutedEventArgs e)
    {
        if (_widget is null) return;
        if (_widget.IsVisible)
        {
            _widget.Hide();
            if (_settings.WidgetAlways) { _settings.WidgetAlways = false; _settings.Save(); WidgetAlwaysBox.IsChecked = false; }
        }
        else _widget.Show();
        UpdateToggleButtons();
    }

    void ShowTaskbar_Click(object sender, RoutedEventArgs e)
    {
        if (_taskbar is null) return;
        if (_taskbar.IsVisible)
        {
            _taskbar.Hide();
            if (_settings.TaskbarAlways) { _settings.TaskbarAlways = false; _settings.Save(); TaskbarAlwaysBox.IsChecked = false; }
        }
        else _taskbar.Show();
        UpdateToggleButtons();
    }

    void UpdateToggleButtons()
    {
        if (_widget is null || _taskbar is null) return;
        WidgetBtn.Content = _widget.IsVisible ? "ویجت شناور: روشن ✓ (کلیک = خاموش)" : "ویجت شناور: خاموش (کلیک = روشن)";
        TaskbarBtn.Content = _taskbar.IsVisible ? "ساعت نوار ابزار: روشن ✓ (کلیک = خاموش)" : "ساعت نوار ابزار: خاموش (کلیک = روشن)";
    }

    void Clock_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!_clocksReady) return;
        _settings.Clock2 = Clock2Box.SelectedItem as string ?? _settings.Clock2;
        _settings.Clock3 = Clock3Box.SelectedItem as string ?? _settings.Clock3;
        _settings.Save();
        try { TimeSync.SetTaskbarClocks(TimeSync.ByName(_settings.Clock2), TimeSync.ByName(_settings.Clock3)); }
        catch (Exception ex) { Error(ex.Message); }
        UpdateClocks();
    }

    void SyncClock_Click(object sender, RoutedEventArgs e)
    {
        _settings.SyncClock = SyncClockBox.IsChecked == true;
        _settings.Save();
        if (_settings.SyncClock && LocationCore.GetFake() is { } f)
        {
            try { TimeSync.ApplyFor(f.Lat, f.Lon); }
            catch (Exception ex) { Error(ex.Message); }
        }
    }

    // ---------- tray ----------

    void CreateTray()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip { RightToLeft = System.Windows.Forms.RightToLeft.Yes };
        menu.Items.Add("نمایش", null, (_, _) => ShowFromTray());
        menu.Items.Add("تنظیم با IP", null, async (_, _) => await CheckIpAsync(force: true));
        menu.Items.Add("ساعت روی نوار ابزار", null, (_, _) =>
        {
            if (_taskbar is null) return;
            if (_taskbar.IsVisible) _taskbar.Hide(); else _taskbar.Show();
        });
        menu.Items.Add("ویجت شناور", null, (_, _) =>
        {
            if (_widget is null) return;
            if (_widget.IsVisible) _widget.Hide(); else _widget.Show();
        });
        menu.Items.Add("خروج", null, (_, _) => { _exiting = true; Close(); });
        _tray = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "تغییر لوکیشن",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        _ = RefreshAsync();
    }

    void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_exiting && (_settings.AutoIp || _settings.FloatOnMinimize || _settings.WidgetAlways
                          || _settings.TaskbarOnMinimize || _settings.TaskbarAlways))
        {
            // Auto-IP and the clock widget need the app running: hide to the tray instead of quitting.
            e.Cancel = true;
            Hide();
            _tray?.ShowBalloonTip(3000, "تغییر لوکیشن", "برنامه کنار ساعت ویندوز ادامه می‌دهد. برای خروج: راست‌کلیک روی آیکن › خروج.", System.Windows.Forms.ToolTipIcon.Info);
            return;
        }
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        Application.Current.Shutdown();
    }

    // ---------- VPN / IP ----------

    async Task CheckIpAsync(bool force)
    {
        if (_ipBusy || (!force && !_settings.AutoIp)) return;
        _ipBusy = true;
        IpBtn.IsEnabled = false;
        IpText.Text = "در حال پیدا کردن IP…";
        try
        {
            var ip = await IpMatch.LookupAsync();
            if (!force && ip.Ip == _settings.LastIp && LocationCore.GetFake() != null)
            {
                IpText.Text = $"IP: {ip.Ip} — {ip.City}، {ip.Country} (بدون تغییر)";
                return;
            }
            if (IpMatch.IsHomeCountry(ip, _settings.HomeCountry))
            {
                // The real (non-VPN) IP: moving the fake location there would reveal the real city.
                IpText.Text = $"IP: {ip.Ip} — {ip.City}، {ip.Country}\nاین IP مال کشور خودتان ({ip.Country}) است؛ VPN وصل نیست یا این برنامه از VPN رد نمی‌شود. لوکیشن عوض نشد.";
                return;
            }
            var m = IpMatch.Nearest(ip, _places.Where(p => !p.BuiltIn));
            LocationCore.SetFake(m.Place.Lat, m.Place.Lon);
            _settings.LastIp = ip.Ip;
            _settings.Save();
            IpText.Text = $"IP: {ip.Ip} — {ip.City}، {ip.Country}\nلوکیشن: {m.Place.Name} ({m.DistanceKm:0} کیلومتر از موقعیت IP)";
            if (!IsVisible) _tray?.ShowBalloonTip(3000, "لوکیشن عوض شد", m.Place.Name, System.Windows.Forms.ToolTipIcon.Info);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            IpText.Text = ex.Message;
        }
        finally
        {
            _ipBusy = false;
            IpBtn.IsEnabled = true;
        }
    }

    async void IpNow_Click(object sender, RoutedEventArgs e) => await CheckIpAsync(force: true);

    async void AutoIp_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoIp = AutoIpBox.IsChecked == true;
        _settings.Save();
        if (_settings.AutoIp) { _ipTimer.Start(); await CheckIpAsync(force: true); }
        else _ipTimer.Stop();
    }

    void Startup_Click(object sender, RoutedEventArgs e)
    {
        try { Settings.StartWithWindows = StartupBox.IsChecked == true; }
        catch (Exception ex) { StartupBox.IsChecked = Settings.StartWithWindows; Error(ex.Message); }
    }

    void Info(string text) => MessageBox.Show(this, text, "تغییر لوکیشن", MessageBoxButton.OK, MessageBoxImage.Information,
        MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);

    void Error(string text) => MessageBox.Show(this, text, "خطا", MessageBoxButton.OK, MessageBoxImage.Error,
        MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);

    // ---------- status ----------

    async Task RefreshAsync()
    {
        CheckBtn.IsEnabled = false;
        LockBox.IsChecked = SourceLock.IsOn;
        var fake = LocationCore.GetFake();
        var match = fake is { } f ? FindPlace(_places, f.Lat, f.Lon) : null;
        FakeText.Text = fake is not null ? "لوکیشن جعلی: " + (match?.Name ?? "مکان دلخواه") : "لوکیشن جعلی تنظیم نشده است.";
        CoordText.Text = fake is { } v ? $"{LocationCore.Fmt(v.Lat)}, {LocationCore.Fmt(v.Lon)}" : "";
        ClearBtn.IsEnabled = fake is not null;
        SeenText.Text = "در حال خواندن لوکیشنی که برنامه‌ها می‌بینند…";
        WarnBox.Visibility = Visibility.Collapsed;

        try
        {
            var access = await LocationCore.GetAccessAsync();
            if (access != "Allowed")
            {
                SeenText.Text = "دسترسی لوکیشن در ویندوز خاموش است.";
                ShowWarn("Settings › Privacy & security › Location را باز کنید و Location services و «Let desktop apps access your location» را روشن کنید.");
                return;
            }
            var r = await LocationCore.ReadWhatAppsSeeAsync();
            bool isFake = r.Source == Windows.Devices.Geolocation.PositionSource.Default;
            SeenText.Text = isFake && fake is not null
                ? $"برنامه‌های ویندوز همین لوکیشن را می‌بینند (دقت {r.Accuracy:0} متر)"
                : $"برنامه‌ها می‌بینند: ⁦{LocationCore.Fmt(r.Lat)}, {LocationCore.Fmt(r.Lon)}⁩ — منبع: {SourceName(r.Source)}، دقت {r.Accuracy:0} متر";
            if (fake is not null && !isFake)
                ShowWarn(SourceLock.IsOn
                    ? "قفل روشن است ولی ویندوز هنوز لوکیشن قبلی وای‌فای را دارد (حافظه موقت). یک بار ویندوز را ری‌استارت کنید؛ اگر باز هم ماند، تیک قفل را بردارید و دوباره بزنید."
                    : "ویندوز الان از منبع واقعی (وای‌فای/سیم‌کارت/GPS/IP) لوکیشن گرفته و لوکیشن جعلی را نادیده می‌گیرد. تیک «همیشه لوکیشن جعلی، روی همه اینترنت‌ها» را بزنید.");
        }
        catch (Exception ex)
        {
            SeenText.Text = fake is null
                ? "ویندوز الان هیچ لوکیشنی به برنامه‌ها نمی‌دهد."
                : "خواندن لوکیشن ناموفق بود: " + ex.Message;
        }
        finally { CheckBtn.IsEnabled = true; }
        if (fake is not null && FirefoxPrefs.NeedsRestart)
            ShowWarn((WarnBox.Visibility == Visibility.Visible ? WarnText.Text + "\n" : "") +
                     "Firefox باز است و هنوز لوکیشن قبلی را دارد: Firefox را کامل ببندید و دوباره باز کنید.");
    }

    static string SourceName(Windows.Devices.Geolocation.PositionSource s) => s switch
    {
        Windows.Devices.Geolocation.PositionSource.Default => "لوکیشن پیش‌فرض (جعلی)",
        Windows.Devices.Geolocation.PositionSource.WiFi => "وای‌فای",
        Windows.Devices.Geolocation.PositionSource.Satellite => "GPS",
        Windows.Devices.Geolocation.PositionSource.Cellular => "شبکه موبایل",
        Windows.Devices.Geolocation.PositionSource.IPAddress => "آدرس IP",
        _ => s.ToString(),
    };

    void ShowWarn(string text)
    {
        WarnText.Text = text;
        WarnBox.Visibility = Visibility.Visible;
    }

    async Task ApplyAsync(double lat, double lon)
    {
        try
        {
            LocationCore.SetFake(lat, lon);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "خطا", MessageBoxButton.OK, MessageBoxImage.Error,
                MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            return;
        }
        // A place picked by hand wins: stop the IP mode from replacing it on the next IP change.
        if (_settings.AutoIp)
        {
            _settings.AutoIp = false;
            _settings.Save();
            AutoIpBox.IsChecked = false;
            _ipTimer.Stop();
            IpText.Text = "هماهنگی خودکار با IP خاموش شد، چون مکان را خودتان انتخاب کردید. برای روشن کردن دوباره، تیکش را بزنید.";
        }
        await RefreshAsync();
    }

    void CoordBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var p = LocationCore.Parse(CoordBox.Text);
        ParseText.Text = p is { } v ? $"lat {LocationCore.Fmt(v.Lat)}   lon {LocationCore.Fmt(v.Lon)}"
                       : string.IsNullOrWhiteSpace(CoordBox.Text) ? "" : "مختصات پیدا نشد";
    }

    (double Lat, double Lon)? ManualCoords()
    {
        var p = LocationCore.Parse(CoordBox.Text);
        if (p is null)
            MessageBox.Show(this, "مختصات معتبر وارد کنید، مثلاً 43.6719, -79.3869", "تغییر لوکیشن",
                MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        return p;
    }

    async void ApplyManual_Click(object sender, RoutedEventArgs e)
    {
        if (ManualCoords() is { } p) await ApplyAsync(p.Lat, p.Lon);
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        if (ManualCoords() is not { } p) return;
        var name = string.IsNullOrWhiteSpace(NameBox.Text) ? $"{LocationCore.Fmt(p.Lat)}, {LocationCore.Fmt(p.Lon)}" : NameBox.Text.Trim();
        var place = new Place(name, Math.Round(p.Lat, 6), Math.Round(p.Lon, 6));
        _places.Add(place);
        PlaceStore.SaveCustom(_places);
        PlacesList.SelectedItem = place;
        PlacesList.ScrollIntoView(place);
        NameBox.Clear();
    }

    async void ApplySelected_Click(object sender, RoutedEventArgs e)
    {
        if (PlacesList.SelectedItem is Place p) await ApplyAsync(p.Lat, p.Lon);
    }

    async void PlacesList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PlacesList.SelectedItem is Place p) await ApplyAsync(p.Lat, p.Lon);
    }

    void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (PlacesList.SelectedItem is not Place p) return;
        if (p.BuiltIn)
        {
            MessageBox.Show(this, "مکان‌های پیش‌فرض حذف نمی‌شوند؛ فقط مکان‌هایی که خودتان ذخیره کرده‌اید.", "تغییر لوکیشن",
                MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            return;
        }
        _places.Remove(p);
        PlaceStore.SaveCustom(_places);
    }

    async void Clear_Click(object sender, RoutedEventArgs e)
    {
        LocationCore.ClearFake();
        await RefreshAsync();
    }

    async void Lock_Click(object sender, RoutedEventArgs e)
    {
        bool on = LockBox.IsChecked == true;
        LockBox.IsEnabled = false;
        try
        {
            await Task.Run(() => SourceLock.RunElevated(on));
        }
        catch (Exception ex) { Error(ex.Message); }
        finally { LockBox.IsEnabled = true; }
        await Task.Delay(1500); // let the location service come back up
        await RefreshAsync();
    }

    async void Check_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    void OpenMap_Click(object sender, RoutedEventArgs e)
    {
        if (LocationCore.GetFake() is not { } f) return;
        var url = $"https://www.openstreetmap.org/?mlat={LocationCore.Fmt(f.Lat)}&mlon={LocationCore.Fmt(f.Lon)}#map=17/{LocationCore.Fmt(f.Lat)}/{LocationCore.Fmt(f.Lon)}";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
