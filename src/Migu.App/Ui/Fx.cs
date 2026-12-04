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

    /// <summary>Hover state for cards: the border brightens and the card rises by 1 px (140 ms ease-out).</summary>
    public static T Lift<T>(T b) where T : Border
    {
        if (b.RenderTransform is not TranslateTransform tt) { tt = new TranslateTransform(); b.RenderTransform = tt; }
        var normal = b.BorderBrush;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        b.MouseEnter += (_, _) =>
        {
            b.BorderBrush = Theme.Line3;
            if (Theme.Animations) tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        };
        b.MouseLeave += (_, _) =>
        {
            b.BorderBrush = normal;
            if (Theme.Animations) tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        };
        return b;
    }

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
        "chrome" or "brave" => "globe",
        "obs" => "monitor",
        "steam" => "play",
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
        _ => Array.Empty<string>(),
    };

    static string ImpactIcon(string k) => k switch { "fps" => "rocket", "latency" => "zap", "privacy" => "eye", "clean" => "trash", _ => "monitor" };

    public static Border ImpactChip(string k) => new()
    {
        Background = Theme.Surface3, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), VerticalAlignment = VerticalAlignment.Center,
        Child = U.Txt(L.T("impact." + k), 10.5, Theme.Text2, FontWeights.Medium),
    };


    // ------------------------------------------------------------------ rings

    static readonly Dictionary<string, double> _last = new();

    /// <summary>Progress ring that animates from the value it last showed under <paramref name="key"/>.</summary>
    public static Grid ScoreRing(string key, double value, double size, string center, string? caption = null)
    {
        value = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);
        var from = _last.TryGetValue(key, out var v) ? v : 0;
        _last[key] = value;
        var ring = new Ring(size, Math.Max(3, size * 0.06));
        if (Theme.Animations && Math.Abs(from - value) > 0.001)
            ring.BeginAnimation(Ring.ValueProperty, new DoubleAnimation(from, value, TimeSpan.FromMilliseconds(900)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else ring.Value = value;
        var label = U.Col(0, U.Txt(center, size * 0.26, Theme.White, FontWeights.SemiBold, font: Theme.Display), caption != null ? U.Txt(caption, Math.Max(9.5, size * 0.1), Theme.Muted) : null);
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
    static readonly Pen Track = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x28)), 1));

    public Ring(double size, double thickness)
    {
        Width = size; Height = size; _thick = thickness;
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
