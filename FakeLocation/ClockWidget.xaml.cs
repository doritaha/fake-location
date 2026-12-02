using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace FakeLocation;

/// <summary>Small always-on-top, draggable clock card (fake location + two chosen cities).</summary>
public partial class ClockWidget : Window
{
    public record Row(string Name, string Time, string Day, double Size, Visibility DayVisibility)
    {
        // Room for the widest time ("00:00:00" with tabular digits) so the card never changes size.
        public double TimeWidth => Size * (Time.Length > 5 ? 4.6 : 3.0);
    }

    readonly Func<IReadOnlyList<(string Name, string TzId)>> _clocks;
    readonly Settings _settings;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public event Action? OpenRequested;
    public event Action? ClosedByUser;

    public ClockWidget(Func<IReadOnlyList<(string Name, string TzId)>> clocks, Settings settings)
    {
        InitializeComponent();
        _clocks = clocks;
        _settings = settings;
        CompactItem.IsChecked = settings.WidgetCompact;
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => PlaceOnScreen();
        IsVisibleChanged += (_, _) => { if (IsVisible) { Tick(); _timer.Start(); } else _timer.Stop(); };
        MouseDoubleClick += (_, _) => OpenRequested?.Invoke();
        Tick();
    }

    void Tick()
    {
        bool compact = _settings.WidgetCompact;
        Rows.ItemsSource = _clocks().Select((c, i) =>
        {
            var t = TimeSync.Now(c.TzId);
            return new Row(c.Name,
                compact ? t.ToString("HH:mm") : t.ToString("HH:mm:ss"),
                TimeSync.DayLabel(t),
                compact ? 17 : (i == 0 ? 24 : 20),
                compact ? Visibility.Collapsed : Visibility.Visible);
        }).ToList();
    }

    void PlaceOnScreen()
    {
        var wa = SystemParameters.WorkArea;
        UpdateLayout();
        double left = _settings.WidgetLeft ?? wa.Right - ActualWidth - 4;
        double top = _settings.WidgetTop ?? wa.Bottom - ActualHeight - 4;
        // Keep it on a visible screen if the saved spot is off-screen (monitor removed, resolution changed).
        var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                          SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!vs.Contains(new Point(left + 20, top + 20))) { left = wa.Right - ActualWidth - 4; top = wa.Bottom - ActualHeight - 4; }
        Left = left;
        Top = top;
    }

    void Frame_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1) return;
        try { DragMove(); } catch (InvalidOperationException) { return; }
        _settings.WidgetLeft = Left;
        _settings.WidgetTop = Top;
        _settings.Save();
    }

    void Open_Click(object sender, RoutedEventArgs e) => OpenRequested?.Invoke();

    void Compact_Click(object sender, RoutedEventArgs e)
    {
        _settings.WidgetCompact = CompactItem.IsChecked;
        _settings.Save();
        Tick();
    }

    void Close_Click(object sender, RoutedEventArgs e) => UserClose();
    void CloseBtn_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) { e.Handled = true; UserClose(); }

    void UserClose()
    {
        Hide();
        ClosedByUser?.Invoke();
    }
}
