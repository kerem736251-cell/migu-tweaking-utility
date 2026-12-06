using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Migu.Core;
using Path = System.Windows.Shapes.Path;

namespace Migu.App.Ui;

/// <summary>
/// Role styling: each Discord role has its own color and a filled, gradient "emoji-style" vector glyph.
/// Color is reserved for roles; the rest of the app stays black and white.
/// </summary>
public static class Roles
{
    public static Color Color(Tier t) => t switch
    {
        Tier.Customer => Rgb(0x3D, 0xDC, 0x97),  // emerald
        Tier.Booster => Rgb(0xF4, 0x7F, 0xFF),   // Discord Nitro pink
        Tier.Vip => Rgb(0xF5, 0xC5, 0x42),       // gold
        Tier.Developer => Rgb(0x4E, 0xA8, 0xFF), // electric blue
        Tier.Owner => Rgb(0xFF, 0x4D, 0x5E),     // crimson
        _ => Rgb(0xD9, 0xDE, 0xE5),              // silver
    };

    /// <summary>Lighter tint of the role color, for text on dark backgrounds.</summary>
    public static Color Light(Tier t) => Mix(Color(t), Colors.White, 0.35);

    public static SolidColorBrush Brush(Tier t, byte alpha = 0xFF) => Frozen(new SolidColorBrush(A(Color(t), alpha)));

    // ------------------------------------------------------------------ glyphs

    /// <summary>Filled role glyph on a 24px grid: Member seal, Customer bag, Booster gem, VIP crown, Developer code tile.</summary>
    public static FrameworkElement Glyph(Tier t, double size = 16)
    {
        var c = new Canvas { Width = 24, Height = 24 };
        switch (t)
        {
            case Tier.Customer:
                // Shopping bag with a check.
                c.Children.Add(Stroke("M8.6 8.2V6.6a3.4 3.4 0 0 1 6.8 0v1.6", Rgb(0xB8, 0xF5, 0xD6), 1.8));
                c.Children.Add(Fill("M5.4 7.6h13.2a1 1 0 0 1 1 1l-.9 11.3a1.6 1.6 0 0 1-1.6 1.5H6.9a1.6 1.6 0 0 1-1.6-1.5L4.4 8.6a1 1 0 0 1 1-1z", Grad(Rgb(0xA6, 0xF7, 0xCF), Rgb(0x3D, 0xDC, 0x97), Rgb(0x14, 0x9A, 0x62))));
                c.Children.Add(Stroke("M8.8 14.3l2.3 2.3 4.2-4.5", Colors.White, 2));
                break;
            case Tier.Booster:
                c.Children.Add(Fill("M12 2.5 20.5 9.2 12 21.5 3.5 9.2z", Grad(Rgb(0xFF, 0xB3, 0xFF), Rgb(0xF4, 0x7F, 0xFF), Rgb(0x9B, 0x5C, 0xFF))));
                c.Children.Add(Stroke("M3.5 9.2h17 M8 9.2 12 2.5l4 6.7L12 21.5z", A(Colors.White, 0x8C), 1.1));
                c.Children.Add(Fill("M12 2.5 8 9.2h8z", new SolidColorBrush(A(Colors.White, 0x55))));
                break;
            case Tier.Vip:
                c.Children.Add(Fill("M3 7.5 7.6 11.4 12 4.5l4.4 6.9L21 7.5 19.2 17.5H4.8z", Grad(Rgb(0xFF, 0xEC, 0xA8), Rgb(0xF5, 0xC5, 0x42), Rgb(0xD9, 0x8A, 0x12))));
                c.Children.Add(Fill("M4.8 18.5h14.4a.9.9 0 0 1 0 1.8H4.8a.9.9 0 0 1 0-1.8z", Grad(Rgb(0xFF, 0xD8, 0x6B), Rgb(0xE0, 0x9A, 0x1E), Rgb(0xC0, 0x7A, 0x10))));
                c.Children.Add(Fill("M12 11.2a1.5 1.5 0 1 1 0 3a1.5 1.5 0 1 1 0-3z", new SolidColorBrush(Rgb(0xFF, 0x5A, 0x6E))));
                c.Children.Add(Fill("M7.2 13.4a1 1 0 1 1 0 2a1 1 0 1 1 0-2z M16.8 13.4a1 1 0 1 1 0 2a1 1 0 1 1 0-2z", new SolidColorBrush(A(Colors.White, 0xD0))));
                break;
            case Tier.Developer:
                c.Children.Add(Fill("M6.5 3h11A3.5 3.5 0 0 1 21 6.5v11a3.5 3.5 0 0 1-3.5 3.5h-11A3.5 3.5 0 0 1 3 17.5v-11A3.5 3.5 0 0 1 6.5 3z", Grad(Rgb(0x8F, 0xD3, 0xFF), Rgb(0x4E, 0xA8, 0xFF), Rgb(0x2F, 0x5B, 0xF0))));
                c.Children.Add(Stroke("M9.3 8.6 5.9 12l3.4 3.4 M14.7 8.6 18.1 12l-3.4 3.4 M13.1 7.4l-2.2 9.2", Colors.White, 1.9));
                break;
            case Tier.Owner:
                // Five-point star on a crimson shield.
                c.Children.Add(Fill("M12 2.2 20.2 5.2v6.1c0 5-3.4 8.9-8.2 10.5C7.2 20.2 3.8 16.3 3.8 11.3V5.2z", Grad(Rgb(0xFF, 0x9A, 0xA4), Rgb(0xFF, 0x4D, 0x5E), Rgb(0xB0, 0x12, 0x2C))));
                c.Children.Add(Fill("M12 6.6l1.5 3.1 3.4.5-2.5 2.4.6 3.4L12 14.4l-3 1.6.6-3.4-2.5-2.4 3.4-.5z", new SolidColorBrush(Colors.White)));
                break;
            default:
                // Scalloped seal with a check, like a verified badge.
                c.Children.Add(Fill("M12 2.2l2.1 1.6 2.6-.3 1 2.4 2.4 1-.3 2.6 1.6 2.1-1.6 2.1.3 2.6-2.4 1-1 2.4-2.6-.3L12 21.8l-2.1-1.6-2.6.3-1-2.4-2.4-1 .3-2.6L2.6 12l1.6-2.1-.3-2.6 2.4-1 1-2.4 2.6.3z", Grad(Rgb(0xFF, 0xFF, 0xFF), Rgb(0xD9, 0xDE, 0xE5), Rgb(0x8E, 0x97, 0xA3))));
                c.Children.Add(Stroke("M8.2 12.3l2.6 2.6 5-5.4", Rgb(0x14, 0x16, 0x1A), 2.1));
                break;
        }
        return new Viewbox { Width = size, Height = size, Child = c, SnapsToDevicePixels = true };
    }

    // ------------------------------------------------------------------ badges and tiles

    /// <summary>Role pill: tinted background, colored rim, soft glow, gradient glyph.</summary>
    public static Border Badge(Tier t, bool compact = false)
    {
        var c = Color(t);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Glyph(t, compact ? 14 : 15));
        if (!compact)
            row.Children.Add(new TextBlock { Text = L.Tier(t), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Frozen(new SolidColorBrush(Light(t))), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            CornerRadius = new CornerRadius(20), Padding = compact ? new Thickness(5, 3, 5, 3) : new Thickness(7, 3, 10, 3), VerticalAlignment = VerticalAlignment.Center,
            Background = new LinearGradientBrush(A(c, 0x2E), A(c, 0x14), 0), BorderBrush = Brush(t, 0x70), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { Color = c, BlurRadius = 12, ShadowDepth = 0, Opacity = 0.35 },
            ToolTip = compact ? L.Tier(t) : null,
            Child = row,
        };
    }

    /// <summary>"Requires role" pill for locked content: lock icon plus the role glyph and name, muted.</summary>
    public static Border LockBadge(Tier t)
    {
        var c = Color(t);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Icons.Get("lock", 11, Theme.Muted, 1.9));
        var g = Glyph(t, 12);
        g.Margin = new Thickness(6, 0, 0, 0);
        g.Opacity = 0.85;
        row.Children.Add(g);
        row.Children.Add(new TextBlock { Text = L.Tier(t), FontSize = 11.5, FontWeight = FontWeights.Medium, Foreground = Brush(t, 0xC0), Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            CornerRadius = new CornerRadius(20), Padding = new Thickness(8, 3, 10, 3), VerticalAlignment = VerticalAlignment.Center,
            Background = Theme.Bg2, BorderBrush = Brush(t, 0x40), BorderThickness = new Thickness(1),
            ToolTip = L.T("lock.requires", ("role", L.Tier(t))),
            Child = row,
        };
    }

    /// <summary>Square role tile with the glyph on a tinted, glowing background.</summary>
    public static Border Tile(Tier t, double size = 34, bool lit = true)
    {
        var c = Color(t);
        var glyph = Glyph(t, size * 0.56);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3),
            Background = new LinearGradientBrush(A(c, lit ? (byte)0x30 : (byte)0x14), A(c, lit ? (byte)0x10 : (byte)0x06), 45),
            BorderBrush = Brush(t, lit ? (byte)0x66 : (byte)0x2A), BorderThickness = new Thickness(1),
            Effect = lit ? new DropShadowEffect { Color = c, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.4 } : null,
            Opacity = lit ? 1 : 0.7,
            Child = glyph,
        };
    }

    // ------------------------------------------------------------------ helpers

    static Path Fill(string d, Brush b) => new() { Data = Icons.Geo(d), Fill = b };

    static Path Stroke(string d, Color c, double w) => new()
    {
        Data = Icons.Geo(d), Stroke = new SolidColorBrush(c), StrokeThickness = w,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };

    static LinearGradientBrush Grad(Color top, Color mid, Color bottom) => Frozen(new LinearGradientBrush
    {
        StartPoint = new Point(0.2, 0), EndPoint = new Point(0.8, 1),
        GradientStops = { new GradientStop(top, 0), new GradientStop(mid, 0.5), new GradientStop(bottom, 1) },
    });

    static Color Rgb(byte r, byte g, byte b) => System.Windows.Media.Color.FromRgb(r, g, b);
    static Color A(Color c, byte a) => System.Windows.Media.Color.FromArgb(a, c.R, c.G, c.B);
    static Color Mix(Color a, Color b, double t) => System.Windows.Media.Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
