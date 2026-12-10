using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace YiWei.Windows;

/// <summary>Design tokens of the native windows (same palette as Android's Ui.java: dark surfaces, brand red #C8102E / #FF5468).</summary>
internal static class Ui
{
    public static readonly SolidColorBrush Bg = Brush(0x12, 0x12, 0x12);
    public static readonly SolidColorBrush Surface = Brush(0x1E, 0x1E, 0x1E);
    public static readonly SolidColorBrush Surface2 = Brush(0x26, 0x26, 0x26);
    public static readonly SolidColorBrush LineBrush = Brush(0x2E, 0x2E, 0x2E);
    public static readonly SolidColorBrush Fg = Brush(0xFF, 0xFF, 0xFF);
    public static readonly SolidColorBrush Fg2 = Brush(0xB3, 0xB3, 0xB3);
    public static readonly SolidColorBrush Accent = Brush(0xC8, 0x10, 0x2E);
    public static readonly SolidColorBrush AccentInk = Brush(0xFF, 0x54, 0x68);
    public static readonly FontFamily Font = new("Microsoft YaHei UI, Segoe UI");

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var x = new SolidColorBrush(Color.FromRgb(r, g, b));
        x.Freeze();
        return x;
    }

    public static void Dark(Window w)
    {
        w.Background = Bg;
        w.Foreground = Fg;
        w.FontFamily = Font;
        w.FontSize = 14;
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
        w.SourceInitialized += (_, _) => Native.DarkTitleBar(new WindowInteropHelper(w).Handle, true);
    }

    public static TextBlock Text(string s, double size = 14, bool bold = false) => new()
    {
        Text = s, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Fg, TextWrapping = TextWrapping.Wrap
    };

    public static TextBlock Sub(string s) => new()
    {
        Text = s, FontSize = 12.5, Foreground = Fg2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
    };

    public static Button Button(string s, bool primary)
    {
        var b = new Button
        {
            Content = s, MinWidth = 96, Height = 34, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 0, 14, 0),
            Foreground = Fg, Background = primary ? Accent : Surface2, BorderBrush = primary ? Accent : LineBrush, Cursor = System.Windows.Input.Cursors.Hand
        };
        return b;
    }

    /// <summary>A section card: title above a bordered column.</summary>
    public static StackPanel Card(Panel parent, string? title)
    {
        if (title != null)
            parent.Children.Add(new TextBlock { Text = title, Foreground = Fg2, FontSize = 12.5, Margin = new Thickness(4, 18, 0, 6) });
        var col = new StackPanel();
        parent.Children.Add(new Border
        {
            Background = Surface, BorderBrush = LineBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 6, 16, 6), Child = col
        });
        return col;
    }

    /// <summary>Title + explanation on the left, a control on the right.</summary>
    public static Grid Row(string title, string? sub, UIElement? right)
    {
        var g = new Grid { Margin = new Thickness(0, 10, 0, 10) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Text(title));
        if (!string.IsNullOrEmpty(sub)) left.Children.Add(Sub(sub));
        g.Children.Add(left);
        if (right != null)
        {
            if (right is FrameworkElement fe) { fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(16, 0, 0, 0); }
            // screen readers announce the row title for the switch / list / button on its right (win-v1.0.2)
            if (string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(right)))
                System.Windows.Automation.AutomationProperties.SetName(right, right is Button b && b.Content is string label ? title + "：" + label : title);
            if (!string.IsNullOrEmpty(sub)) System.Windows.Automation.AutomationProperties.SetHelpText(right, sub);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
        }
        return g;
    }

    public static CheckBox Switch(bool on, Action<bool> set)
    {
        var c = new CheckBox { IsChecked = on, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center };
        c.Checked += (_, _) => set(true);
        c.Unchecked += (_, _) => set(false);
        return c;
    }

    /// <summary>A drop-down of labels over values; the dark theme keeps the system-drawn list readable.</summary>
    public static ComboBox Choice<T>(string[] labels, T[] values, T current, Action<T> set)
    {
        var c = new ComboBox { MinWidth = 190, Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
        for (int i = 0; i < labels.Length; i++) c.Items.Add(new ComboBoxItem { Content = labels[i] });
        int idx = Array.IndexOf(values, current);
        c.SelectedIndex = idx < 0 ? 0 : idx;
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) set(values[c.SelectedIndex]); };
        return c;
    }
}
