// Modified for Holm Local by mschr703 (2026).
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Holm.Platform;
using WinNotch;

namespace Holm.App.Controls;

/// <summary>A temporary view of the desktop alert. No contact lookup, image download or Discord account.</summary>
internal sealed class DiscordNoticeCard : Grid
{
    // Discord mark from Simple Icons (CC0), see THIRD-PARTY-NOTICES.txt.
    static readonly Geometry Mark = Geometry.Parse(
        "M20.317 4.3698a19.7913 19.7913 0 00-4.8851-1.5152.0741.0741 0 00-.0785.0371c-.211.3753-.4447.8648-.6083 1.2495-1.8447-" +
        ".2762-3.68-.2762-5.4868 0-.1636-.3933-.4058-.8742-.6177-1.2495a.077.077 0 00-.0785-.037 19.7363 19.7363 0 00-4.8852 1." +
        "515.0699.0699 0 00-.0321.0277C.5334 9.0458-.319 13.5799.0992 18.0578a.0824.0824 0 00.0312.0561c2.0528 1.5076 4.0413 2." +
        "4228 5.9929 3.0294a.0777.0777 0 00.0842-.0276c.4616-.6304.8731-1.2952 1.226-1.9942a.076.076 0 00-.0416-.1057c-.6528-.2" +
        "476-1.2743-.5495-1.8722-.8923a.077.077 0 01-.0076-.1277c.1258-.0943.2517-.1923.3718-.2914a.0743.0743 0 01.0776-.0105c3" +
        ".9278 1.7933 8.18 1.7933 12.0614 0a.0739.0739 0 01.0785.0095c.1202.099.246.1981.3728.2924a.077.077 0 01-.0066.1276 12." +
        "2986 12.2986 0 01-1.873.8914.0766.0766 0 00-.0407.1067c.3604.698.7719 1.3628 1.225 1.9932a.076.076 0 00.0842.0286c1.96" +
        "1-.6067 3.9495-1.5219 6.0023-3.0294a.077.077 0 00.0313-.0552c.5004-5.177-.8382-9.6739-3.5485-13.6604a.061.061 0 00-.03" +
        "12-.0286zM8.02 15.3312c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9555-2.4189 2.157-2.4189 1.2108 0 2.1757 1.0952 2" +
        ".1568 2.419 0 1.3332-.9555 2.4189-2.1569 2.4189zm7.9748 0c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9554-2.4189 2." +
        "1569-2.4189 1.2108 0 2.1757 1.0952 2.1568 2.419 0 1.3332-.946 2.4189-2.1568 2.4189Z");

    // Keep the tint on the notch surface so it continues through the two shoulders.
    internal static readonly IBrush Glow = MakeGlow();

    static IBrush MakeGlow()
    {
        bool light = Designs.Contrast(Look.Current.Ink, 0xFF000000) < 4.5;
        // Use the physical centre of the avatar. A relative gradient on this wide
        // surface would flatten the glow into a strip across the middle of the card.
        var centre = new RelativePoint(47.5, 34, RelativeUnit.Absolute);
        return new RadialGradientBrush
        {
            Center = centre, GradientOrigin = centre,
            RadiusX = new RelativeScalar(155, RelativeUnit.Absolute),
            RadiusY = new RelativeScalar(155, RelativeUnit.Absolute),
            GradientStops =
            {
                new GradientStop(Color.FromUInt32(light ? 0x9AFFBE76 : 0xEDFFAD56), 0),
                new GradientStop(Color.FromUInt32(light ? 0x6AFFC87D : 0xCB9D5228), 0.22),
                new GradientStop(Color.FromUInt32(light ? 0x38FFDD99u : 0x885B2C1Au), 0.5),
                new GradientStop(Color.FromUInt32(light ? 0x14FFDD99u : 0x3B391F16u), 0.8),
                new GradientStop(Color.FromUInt32(0x00A86236), 1),
            },
        }.ToImmutable();
    }

    internal DiscordNoticeCard(SystemNotification alert)
    {
        Margin = new Thickness(16, 0, 20, 0);
        ColumnDefinitions = new ColumnDefinitions("Auto,*");
        var name = string.IsNullOrWhiteSpace(alert.Title) ? "Discord" : alert.Title;
        Children.Add(Avatar(name));
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(Line(name, 15, FontWeight.Bold, Look.Ink));
        if (name != "Discord")
        {
            var label = Line("Discord", 11.5, FontWeight.Medium, Look.InkA(0xAD));
            label.Margin = new Thickness(12, 0, 0, 0);
            SetColumn(label, 1);
            header.Children.Add(label);
        }
        lines.Children.Add(header);
        if (!string.IsNullOrWhiteSpace(alert.Body))
            lines.Children.Add(Line(alert.Body, 13.5, FontWeight.Normal, Look.InkA(0xDD)));
        SetColumn(lines, 1);
        Children.Add(lines);
    }

    static TextBlock Line(string value, double size, FontWeight weight, IBrush ink) => new()
    {
        Text = value, Foreground = ink, FontSize = size, FontWeight = weight,
        VerticalAlignment = VerticalAlignment.Center, MaxLines = 1,
        TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
    };

    static Panel Avatar(string name)
    {
        var avatar = new Panel { Width = 48, Height = 48, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        // Desktop notification APIs expose text, not the sender's picture. Keep a whole
        // text element for a name beginning with a combining sequence or emoji.
        var initial = StringInfo.GetNextTextElement(name).ToUpperInvariant();
        avatar.Children.Add(new Border
        {
            Width = 43, Height = 43, CornerRadius = new CornerRadius(22),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            BorderBrush = Look.Brush(0x55FFFFFF), BorderThickness = new Thickness(1),
            Background = Look.VerticalGradient((0xFFE5995C, 0), (0xFFB05A46, 0.48), (0xFF4E263A, 1)),
            Child = new TextBlock
            {
                Text = initial, FontSize = 21, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                MaxLines = 1, MaxWidth = 34,
            },
        });
        var badge = Badge(22);
        badge.HorizontalAlignment = HorizontalAlignment.Right;
        badge.VerticalAlignment = VerticalAlignment.Bottom;
        badge.BorderBrush = Look.Brush(0xFF35222B);
        badge.BorderThickness = new Thickness(1.5);
        avatar.Children.Add(badge);
        return avatar;
    }

    internal static Border Badge(double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
        Background = Look.Brush(0xFF5865F2),
        Child = new Avalonia.Controls.Shapes.Path
        {
            Data = Mark, Stretch = Stretch.Uniform, Width = size * 13 / 22, Height = size / 2, Fill = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };
}
