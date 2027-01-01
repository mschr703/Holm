// Modified for Holm Local by mschr703 (2027).
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using WinNotch;

namespace Holm.App.Controls;

// No chat content, app-supplied icons, links or actions enter this view.
internal sealed class ChatGptNoticeCard : Grid
{
    readonly Path _ring = new() { Width = 26, Height = 26, StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round };
    internal IBrush Glow { get; }
    internal bool NeedsInput { get; }

    internal static string Label(ChatGptStatus status) => L10n.T(status switch
    {
        ChatGptStatus.Question => "Question for you",
        ChatGptStatus.Approval => "Approval needed",
        ChatGptStatus.Ready => "Response ready",
        _ => "New response",
    });

    internal ChatGptNoticeCard(ChatGptStatus status, bool codex)
    {
        NeedsInput = status is ChatGptStatus.Question or ChatGptStatus.Approval;
        bool light = Designs.Contrast(Look.Current.Ink, 0xFFFFFFFF) >= Designs.Contrast(Look.Current.Ink, 0xFF000000);
        var (bright, dark, hue) = status switch
        {
            ChatGptStatus.Question => (0xFFD4C2FFu, 0xFF523093u, 0x009A69FFu),
            ChatGptStatus.Approval => (0xFFFFCF84u, 0xFF814008u, 0x00FFAA39u),
            _ => (0xFF82F1CCu, 0xFF006348u, 0x0023D6A4u),
        };
        var accent = Look.Brush(light ? dark : bright);
        var center = new RelativePoint(45, 30, RelativeUnit.Absolute);
        Glow = new RadialGradientBrush
        {
            Center = center, GradientOrigin = center,
            RadiusX = new RelativeScalar(155, RelativeUnit.Absolute),
            RadiusY = new RelativeScalar(125, RelativeUnit.Absolute),
            GradientStops =
            {
                new GradientStop(Color.FromUInt32((light ? 0x52000000u : 0x71000000u) | hue), 0),
                new GradientStop(Color.FromUInt32((light ? 0x23000000u : 0x28000000u) | hue), 0.43),
                new GradientStop(Color.FromUInt32(hue), 1),
            },
        }.ToImmutable();

        Margin = new Thickness(16, 0, 20, 0);
        ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
        var mark = new Border
        {
            Width = 37, Height = 37, CornerRadius = new CornerRadius(19),
            Background = Look.VerticalGradient((0xDFFFFFFF, 0), (bright, 1)),
            BorderThickness = new Thickness(1), BorderBrush = Look.Brush(0x77FFFFFF),
            VerticalAlignment = VerticalAlignment.Center,
            Child = AiMarks.For(AiTool.Codex, 24, Look.Brush(0xFF12161A)),
        };
        var brand = codex ? "Codex" : "ChatGPT";
        string label = Label(status);
        AutomationProperties.SetName(this, brand + " · " + label);
        var lines = new StackPanel
        {
            Margin = new Thickness(12, 0, 8, 0), Spacing = 1, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = brand, FontSize = 11.5, Foreground = Look.InkA(0xB8), FontWeight = FontWeight.Medium },
                new TextBlock { Text = label, FontSize = 15, Foreground = Look.Ink, FontWeight = FontWeight.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 },
            },
        };
        _ring.Stroke = accent;
        var symbol = new Path
        {
            Width = 26, Height = 26, Stroke = accent, StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            Data = Geometry.Parse(status switch
            {
                ChatGptStatus.Question => "M 10,10 C 10,6 16,6 16,10 C 16,13 13,12.5 13,15 M 13,18 L 13,18.2",
                ChatGptStatus.Approval => "M 13,7.8 L 13,14.4 M 13,18 L 13,18.2",
                _ => "M 7.8,13.2 L 11.5,16.7 L 18.5,9.4",
            }),
        };
        var badge = new Grid
        {
            Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Center,
            Children = { new Ellipse { Fill = Look.Brush(0x16000000 | hue) }, _ring, symbol },
        };
        SetColumn(lines, 1);
        SetColumn(badge, 2);
        Children.AddRange([mark, lines, badge]);
        DrawRing(1);
    }

    internal void DrawRing(double progress) => _ring.Data = UsageRing.Arc(13, 11.6, 100 * progress);
}
