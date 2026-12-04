using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace FakeLocation;

/// <summary>Small helpers so the UI can be built in code (no XAML compile step).</summary>
static class Ui
{
    public static readonly FontFamily Font = new("Vazirmatn, Noto Sans Arabic, Noto Naskh Arabic, Noto Sans, DejaVu Sans, Geeza Pro, SF Arabic, Tahoma, Arial");
    public static FontFeatureCollection Tabular => new() { FontFeature.Parse("tnum") };
    public static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#0E7490"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#64748B"));
    public static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#0F172A"));
    public static readonly IBrush HeaderBg = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#0E7490"), 0), new GradientStop(Color.Parse("#1E3A8A"), 1) },
    };

    public static Border Card(params Control[] children) => new()
    {
        Background = Brushes.White,
        CornerRadius = new CornerRadius(12),
        BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
        BorderThickness = new Thickness(1),
        Padding = new Thickness(18, 16),
        Margin = new Thickness(0, 0, 0, 12),
        Child = Stack(children),
    };

    public static StackPanel Stack(params Control[] children)
    {
        var s = new StackPanel { Spacing = 6 };
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    /// <summary>Items side by side that wrap to the next line on narrow windows.</summary>
    public static WrapPanel Row(params Control[] children)
    {
        var s = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) { c.Margin = new Thickness(0, 0, 8, 6); s.Children.Add(c); }
        return s;
    }

    public static TextBlock Title(string t) => new() { Text = t, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Ink };
    public static TextBlock Hint(string t) => new() { Text = t, FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Text(string t = "") => new() { Text = t, TextWrapping = TextWrapping.Wrap };

    public static Button Btn(string text, Action onClick, bool primary = false)
    {
        var b = new Button { Content = text, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 7) };
        if (primary) { b.Background = Accent; b.Foreground = Brushes.White; b.FontWeight = FontWeight.SemiBold; }
        b.Click += (_, _) => onClick();
        return b;
    }

    /// <summary>On/off switch with its label on the same line (label wraps), instead of a classic checkbox.</summary>
    public static Control Check(string text, bool value, Action<bool> changed) => Check(text, value, changed, out _);

    public static Control Check(string text, bool value, Action<bool> changed, out ToggleSwitch sw)
    {
        var s = new ToggleSwitch { OnContent = null, OffContent = null, IsChecked = value, VerticalAlignment = VerticalAlignment.Center, MinWidth = 0 };
        s.IsCheckedChanged += (_, _) => changed(s.IsChecked == true);
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        label.PointerPressed += (_, _) => s.IsChecked = s.IsChecked != true; // clicking the text toggles too
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 1) };
        g.Children.Add(s);
        Grid.SetColumn(label, 1);
        g.Children.Add(label);
        sw = s;
        return g;
    }
}
