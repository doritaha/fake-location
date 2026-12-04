using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FakeLocation;

/// <summary>
/// Three-city clock that sits ON the Windows taskbar, just left of the notification area / system clock
/// (Windows 11 has no taskbar "deskbands", so this is a borderless topmost window kept above the taskbar).
/// Drag it sideways along the taskbar; the offset is saved.
/// </summary>
public class TaskbarClock : Window
{
    readonly Func<IReadOnlyList<(string Name, string TzId)>> _clocks;
    readonly Settings _settings;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft };
    IntPtr _hwnd;
    bool _dragging;
    int _dragStartX, _dragStartOffset;

    public event Action? OpenRequested;
    public event Action? ClosedByUser;

    public TaskbarClock(Func<IReadOnlyList<(string Name, string TzId)>> clocks, Settings settings)
    {
        _clocks = clocks;
        _settings = settings;
        Title = "FakeLocation taskbar clock";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // nearly transparent, still catches the mouse
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Segoe UI, Tahoma");
        Content = new Border { Padding = new Thickness(6, 0, 6, 0), Child = _row, Cursor = Cursors.SizeWE };
        ToolTip = "ساعت سه شهر — بکشید تا جابه‌جا شود؛ دوبار کلیک: باز کردن برنامه";

        var menu = new ContextMenu { FlowDirection = FlowDirection.RightToLeft };
        var open = new MenuItem { Header = "باز کردن برنامه" };
        open.Click += (_, _) => OpenRequested?.Invoke();
        var reset = new MenuItem { Header = "برگرداندن به کنار ساعت ویندوز" };
        reset.Click += (_, _) => { _settings.TaskbarOffset = 0; _settings.Save(); Reposition(); };
        var close = new MenuItem { Header = "بستن ساعت نوار ابزار" };
        close.Click += (_, _) => { Hide(); ClosedByUser?.Invoke(); };
        menu.Items.Add(open); menu.Items.Add(reset); menu.Items.Add(new Separator()); menu.Items.Add(close);
        ContextMenu = menu;

        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        MouseDoubleClick += (_, _) => OpenRequested?.Invoke();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            // Tool window: never in Alt+Tab, not hidden by "show desktop" as a normal app window.
            SetWindowLong(_hwnd, GWL_EXSTYLE, GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        };
        _timer.Tick += (_, _) => Tick();
        IsVisibleChanged += (_, _) => { if (IsVisible) { Tick(); _timer.Start(); } else _timer.Stop(); };
    }

    void Tick()
    {
        bool light = IsTaskbarLight();
        var fg = light ? Brushes.Black : Brushes.White;
        var sub = new SolidColorBrush(light ? Color.FromRgb(0x44, 0x44, 0x44) : Color.FromRgb(0xC8, 0xC8, 0xC8));
        _row.Children.Clear();
        var list = _clocks();
        for (int i = 0; i < list.Count; i++)
        {
            var t = TimeSync.Now(list[i].TzId);
            var cell = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var time = new TextBlock
            {
                Text = t.ToString("HH:mm"), Foreground = fg, FontSize = 13, FontWeight = i == 0 ? FontWeights.Bold : FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight,
                TextAlignment = TextAlignment.Center, MinWidth = 40,
            };
            Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
            cell.Children.Add(time);
            cell.Children.Add(new TextBlock
            {
                Text = list[i].Name.Replace("📍 ", ""), Foreground = i == 0 ? fg : sub, FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            _row.Children.Add(cell);
        }
        if (!_dragging) Reposition();
    }

    /// <summary>Puts the window on the taskbar, left of the tray, and above the taskbar in z-order.</summary>
    void Reposition()
    {
        if (_hwnd == IntPtr.Zero) return;
        UpdateLayout();
        GetWindowRect(_hwnd, out var me);
        int w = me.Right - me.Left, h = me.Bottom - me.Top;
        var tray = FindWindow("Shell_TrayWnd", null);
        int x, y;
        if (tray != IntPtr.Zero && GetWindowRect(tray, out var tb) && tb.Right - tb.Left > tb.Bottom - tb.Top)
        {
            // Horizontal taskbar (top or bottom). Anchor to the notification area if Windows exposes it.
            int anchor = tb.Right - (int)(330 * Dpi());
            var notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            if (notify != IntPtr.Zero && GetWindowRect(notify, out var nr) && nr.Right - nr.Left > 20) anchor = nr.Left;
            x = anchor - w - 8 - _settings.TaskbarOffset;
            y = tb.Top + ((tb.Bottom - tb.Top) - h) / 2;
        }
        else
        {
            // Vertical / hidden taskbar: bottom-right corner of the work area.
            var wa = SystemParameters.WorkArea;
            double s = Dpi();
            x = (int)(wa.Right * s) - w - 8 - _settings.TaskbarOffset;
            y = (int)(wa.Bottom * s) - h - 8;
        }
        // No SWP_SHOWWINDOW: showing is WPF's job, otherwise a hidden clock pops back without WPF knowing.
        if (!IsVisible) return;
        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    double Dpi() => PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;

    static bool IsTaskbarLight()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
    }

    void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1) return;
        GetCursorPos(out var p);
        _dragging = true;
        _dragStartX = p.X;
        _dragStartOffset = _settings.TaskbarOffset;
        CaptureMouse();
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        GetCursorPos(out var p);
        _settings.TaskbarOffset = Math.Max(0, _dragStartOffset - (p.X - _dragStartX));
        _dragging = false; Reposition(); _dragging = true;
    }

    void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        _settings.Save();
    }

    // ---- Win32 ----
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    static readonly IntPtr HWND_TOPMOST = new(-1);
    const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;
    const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
}
