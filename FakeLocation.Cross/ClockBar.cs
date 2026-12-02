using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace FakeLocation;

/// <summary>
/// Borderless always-on-top bar with the three clocks. Starts at the bottom-right corner (next to the
/// panel / Dock); drag it anywhere — e.g. onto the panel — and the spot is remembered.
/// </summary>
public class ClockBar : Window
{
    readonly Func<IReadOnlyList<(string Name, string TzId)>> _clocks;
    readonly Settings _settings;
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = 16, FlowDirection = FlowDirection.RightToLeft };
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    public event Action? OpenRequested;

    public ClockBar(Func<IReadOnlyList<(string Name, string TzId)>> clocks, Settings settings)
    {
        _clocks = clocks;
        _settings = settings;
        Title = "FakeLocation clocks";
        SystemDecorations = SystemDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        FontFamily = Ui.Font;
        Content = new Border
        {
            Background = Ui.HeaderBg,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 5),
            Child = _row,
        };
        ToolTip.SetTip(this, "بکشید تا جابه‌جا شود — دوبار کلیک: باز کردن برنامه");

        var menu = new ContextMenu();
        var open = new MenuItem { Header = "باز کردن برنامه" }; open.Click += (_, _) => OpenRequested?.Invoke();
        var hide = new MenuItem { Header = "بستن نوار ساعت" }; hide.Click += (_, _) => Hide();
        menu.Items.Add(open); menu.Items.Add(hide);
        ContextMenu = menu;

        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount > 1) { OpenRequested?.Invoke(); return; }
            BeginMoveDrag(e);
        };
        WindowStartupLocation = WindowStartupLocation.Manual;
        PositionChanged += (_, _) =>
        {
            // only remember spots the user dragged to, not the window manager's first placement
            if (!_placed || !IsVisible) return;
            _settings.BarX = Position.X; _settings.BarY = Position.Y;
            _settings.Save();
        };
        Opened += (_, _) => Dispatcher.UIThread.Post(Place, DispatcherPriority.Background);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    bool _placed;

    void Place()
    {
        _placed = false;
        var screen = Screens.Primary;
        if (_settings.BarX is int x && _settings.BarY is int y &&
            Screens.All.Any(s => s.Bounds.Contains(new PixelPoint(x + 10, y + 10))))
        {
            Position = new PixelPoint(x, y);
        }
        else if (screen is not null)
        {
            var wa = screen.WorkingArea;
            var size = PixelSize.FromSize(Bounds.Size, screen.Scaling);
            Position = new PixelPoint(wa.Right - size.Width - 12, wa.Bottom - size.Height - 12);
        }
        Dispatcher.UIThread.Post(() => _placed = true, DispatcherPriority.Background);
    }

    void Tick()
    {
        _row.Children.Clear();
        var list = _clocks();
        for (int i = 0; i < list.Count; i++)
        {
            var t = TimeSync.Now(list[i].TzId);
            var cell = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            cell.Children.Add(new TextBlock
            {
                Text = t.ToString("HH:mm"), Foreground = Brushes.White, FontSize = i == 0 ? 16 : 14,
                FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight,
                // tabular digits + fixed width: the bar must not resize when a digit changes
                FontFeatures = Ui.Tabular, TextAlignment = TextAlignment.Center, MinWidth = i == 0 ? 50 : 44,
            });
            cell.Children.Add(new TextBlock
            {
                Text = list[i].Name.Replace("📍 ", ""), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = new SolidColorBrush(Color.Parse(i == 0 ? "#FFFFFF" : "#CCE0F2FE")),
            });
            _row.Children.Add(cell);
        }
    }
}
