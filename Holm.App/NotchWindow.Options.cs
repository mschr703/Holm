using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    static TextBlock OptionHint(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Foreground = HubTheme.Dim, FontSize = 12,
    };

    static Border OptionCard(Control child) => new()
    {
        Background = HubTheme.Card, CornerRadius = new CornerRadius(HubTheme.Round(12)),
        Padding = new Thickness(14, 12), Child = child,
    };

    Button OptionRow(string tag, string label, string help, Func<bool> enabled, Action<bool> set)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var words = new StackPanel { Spacing = 3 };
        words.Children.Add(new TextBlock { Text = label, FontSize = 14, TextWrapping = TextWrapping.Wrap,
            Foreground = Look.Ink, FontWeight = FontWeight.SemiBold });
        if (help.Length > 0) words.Children.Add(OptionHint(help));
        grid.Children.Add(words);
        var toggle = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        var row = new Button
        {
            Tag = tag, Content = grid, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0, 5),
            Cursor = new Cursor(StandardCursorType.Hand), CornerRadius = new CornerRadius(HubTheme.Round(7)),
        };
        void Paint(bool animate)
        {
            bool on = enabled();
            toggle.Set(on, animate);
            AutomationProperties.SetName(row, label + " · " + (on ? L10n.T("On") : L10n.T("Off")));
        }
        row.Click += (_, _) => { set(!enabled()); Paint(_settings.Animations); };
        Paint(false);
        return row;
    }
}
