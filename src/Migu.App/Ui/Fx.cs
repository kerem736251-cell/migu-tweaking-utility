using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Migu.Core;

namespace Migu.App.Ui;

/// <summary>Neon effects, progress rings and per-group icons and impact tags used by the tweak pages and Home.</summary>
public static class Fx
{
    public static DropShadowEffect Glow(double blur = 12, double opacity = 0.5, Color? c = null) =>
        new() { Color = c ?? Colors.White, BlurRadius = blur, ShadowDepth = 0, Opacity = opacity };

    /// <summary>Hover lift: the card rises 2 px, its border brightens and a soft glow appears.</summary>
    public static T Lift<T>(T b) where T : Border
    {
        if (b.RenderTransform is not TranslateTransform tt) { tt = new TranslateTransform(); b.RenderTransform = tt; }
        var normal = b.BorderBrush;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        b.MouseEnter += (_, _) =>
        {
            b.BorderBrush = Theme.Line3;
            if (!Theme.Animations) return;
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            b.Effect = Glow(22, 0.0);
            ((DropShadowEffect)b.Effect).BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.10, TimeSpan.FromMilliseconds(200)));
        };
        b.MouseLeave += (_, _) =>
        {
            b.BorderBrush = normal;
            if (!Theme.Animations) return;
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            b.Effect = null;
        };
        return b;
    }

    /// <summary>Icon tile with a white neon edge, used as the head of group cards.</summary>
    public static Border GlowTile(string icon, double size = 38, bool lit = true)
    {
        var inner = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3),
            Background = lit ? new LinearGradientBrush(Color.FromRgb(0x34, 0x34, 0x38), Color.FromRgb(0x12, 0x12, 0x14), 90) : new LinearGradientBrush(Color.FromRgb(0x1E, 0x1E, 0x21), Color.FromRgb(0x0E, 0x0E, 0x10), 90),
            BorderBrush = lit ? new LinearGradientBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 90) : Theme.Line2, BorderThickness = new Thickness(1),
            Child = Icons.Get(icon, size * 0.47, lit ? Theme.White : Theme.Text2),
        };
        if (lit) inner.Effect = Glow(14, 0.35);
        return inner;
    }

    /// <summary>Gradient card background shared by headers and score cards.</summary>
    public static Brush HeroBg() => new LinearGradientBrush
    {
        StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
        GradientStops = { new GradientStop(Color.FromRgb(0x1D, 0x1D, 0x21), 0), new GradientStop(Color.FromRgb(0x11, 0x11, 0x13), 0.45), new GradientStop(Color.FromRgb(0x0A, 0x0A, 0x0B), 1) },
    };

    /// <summary>Brighter top-left edge for hero cards.</summary>
    public static Brush HeroEdge() => new LinearGradientBrush
    {
        StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
        GradientStops = { new GradientStop(Color.FromArgb(0x6A, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), 0.4), new GradientStop(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF), 1) },
    };

    // ------------------------------------------------------------------ groups

    public static string GroupIcon(string group) => group switch
    {
        "privacy" or "winprivacy" => "eye",
        "telemetry" => "monitor",
        "ads" => "megaphone",
        "background" => "layers",
        "services" => "settings",
        "edge" => "globe",
        "updates" => "download",
        "taskbar" => "taskbar",
        "start" => "windows",
        "explorer" => "folder",
        "visuals" => "eye",
        "responsiveness" => "zap",
        "gaming" or "games" => "play",
        "experimental" => "code",
        "network" => "wifi",
        "input" => "mouse",
        "cpu" => "cpu",
        "memory" => "ram",
        "storage" => "storage",
        "wingfx" => "monitor",
        "nvdriver" => "gpu",
        "nvsystem" => "sliders",
        "discord" => "community",
        "chrome" => "globe",
        "brave" => "shield",
        "launchers" => "rocket",
        "obs" => "monitor",
        "steam" => "play",
        "powersave" => "zap",
        "latency" => "mouse",
        _ => "sliders",
    };

    public static string PresetIcon(string id) => id switch
    {
        "preset.network" => "wifi",
        "preset.fps" => "rocket",
        "preset.competitive" or "preset.nv-esports" => "zap",
        "preset.gaming" => "play",
        "preset.clean-desktop" => "taskbar",
        "preset.no-nags" => "megaphone",
        "preset.privacy" => "eye",
        "preset.lean" => "layers",
        "preset.max-debloat" => "trash",
        "preset.nv-balanced" => "gpu",
        "preset.no-powersave" => "zap",
        "preset.input-delay" => "mouse",
        _ => "sliders",
    };

    /// <summary>What a group mainly improves: fps, latency, privacy, clean or visual.</summary>
    public static string[] Impacts(string group) => group switch
    {
        "privacy" or "winprivacy" => new[] { "privacy" },
        "telemetry" => new[] { "privacy", "clean" },
        "ads" => new[] { "clean" },
        "background" or "services" => new[] { "fps", "clean" },
        "edge" => new[] { "clean", "privacy" },
        "updates" => new[] { "clean" },
        "taskbar" or "start" => new[] { "visual", "clean" },
        "explorer" => new[] { "visual" },
        "visuals" => new[] { "visual", "fps" },
        "responsiveness" => new[] { "latency" },
        "gaming" or "games" or "memory" or "experimental" => new[] { "fps" },
        "network" or "input" or "nvsystem" => new[] { "latency" },
        "cpu" or "wingfx" or "nvdriver" => new[] { "fps", "latency" },
        "storage" => new[] { "latency", "clean" },
        "discord" or "steam" => new[] { "fps", "clean" },
        "chrome" or "brave" => new[] { "privacy", "clean" },
        "obs" => new[] { "fps", "latency" },
        "powersave" => new[] { "fps", "latency" },
        "latency" => new[] { "latency" },
        _ => Array.Empty<string>(),
    };

    static string ImpactIcon(string k) => k switch { "fps" => "rocket", "latency" => "zap", "privacy" => "eye", "clean" => "trash", _ => "monitor" };

    public static Border ImpactChip(string k)
    {
        var c = U.Chip(L.T("impact." + k), ImpactIcon(k), Theme.Text2, Theme.Transparent, Theme.Line2);
        c.Padding = new Thickness(7, 1, 7, 2);
        return c;
    }

    /// <summary>The "Recommended" tag with a neon edge.</summary>
    public static Border RecommendedChip()
    {
        var c = U.Chip(L.T("tweak.recommended"), "star", Theme.White, new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)));
        c.Effect = Glow(10, 0.45);
        return c;
    }

    // ------------------------------------------------------------------ rings

    static readonly Dictionary<string, double> _last = new();

    /// <summary>Progress ring that animates from the value it last showed under <paramref name="key"/>.</summary>
    public static Grid ScoreRing(string key, double value, double size, string center, string? caption = null)
    {
        value = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);
        var from = _last.TryGetValue(key, out var v) ? v : 0;
        _last[key] = value;
        var ring = new Ring(size, Math.Max(4, size * 0.075));
        if (Theme.Animations && Math.Abs(from - value) > 0.001)
            ring.BeginAnimation(Ring.ValueProperty, new DoubleAnimation(from, value, TimeSpan.FromMilliseconds(900)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else ring.Value = value;
        var label = U.Col(0, U.Txt(center, size * 0.24, Theme.White, FontWeights.SemiBold, font: Theme.Display), caption != null ? U.Txt(caption, Math.Max(9.5, size * 0.1), Theme.Muted) : null);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        foreach (var c in label.Children.OfType<FrameworkElement>()) c.HorizontalAlignment = HorizontalAlignment.Center;
        return new Grid { Width = size, Height = size, Children = { ring, label } };
    }
}

/// <summary>Circular progress (0..1) with a glowing white arc.</summary>
public sealed class Ring : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Ring),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    readonly double _thick;
    static readonly Pen Track = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22)), 1));

    public Ring(double size, double thickness)
    {
        Width = size; Height = size; _thick = thickness;
        Effect = Fx.Glow(14, 0.55);
    }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    static Pen Freeze(Pen p) { p.Freeze(); return p; }

    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = (Math.Min(ActualWidth, ActualHeight) - _thick) / 2;
        dc.DrawEllipse(null, new Pen(Track.Brush, _thick), c, r, r);
        var v = Math.Clamp(Value, 0, 1);
        if (v <= 0.001) return;
        var pen = new Pen(Brushes.White, _thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (v >= 0.999) { dc.DrawEllipse(null, pen, c, r, r); return; }
        var a = v * 2 * Math.PI;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(c.X, c.Y - r), false, false);
            ctx.ArcTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), new Size(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}
