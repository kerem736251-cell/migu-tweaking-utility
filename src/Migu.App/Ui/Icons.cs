using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Migu.App.Ui;

/// <summary>Custom Migu icon set (24px grid, 1.6 stroke, rounded joins), plus the Discord and X brand marks and the M+star logo.</summary>
public static class Icons
{
    static readonly Dictionary<string, string> P = new()
    {
        ["taskbar"] = "M3 4.5h18v15H3z M3 15.5h18 M6.5 17.6h2 M10.8 17.6h2.4",
        ["mouse"] = "M12 3a6 6 0 0 1 6 6v6a6 6 0 0 1-12 0V9a6 6 0 0 1 6-6z M12 7v3.5",
        ["wifi"] = "M2.8 9.2a13 13 0 0 1 18.4 0 M5.7 12.4a8.8 8.8 0 0 1 12.6 0 M8.6 15.6a4.6 4.6 0 0 1 6.8 0 M12 19.2h.01",
        ["home"] = "M3.5 10.6 12 3.8l8.5 6.8 M5.5 9.1V18.5a2 2 0 0 0 2 2h9a2 2 0 0 0 2-2V9.1 M10 20.5V16a2 2 0 0 1 4 0v4.5",
        ["bios"] = "M8 5.5h8A2.5 2.5 0 0 1 18.5 8v8a2.5 2.5 0 0 1-2.5 2.5H8A2.5 2.5 0 0 1 5.5 16V8A2.5 2.5 0 0 1 8 5.5z M10.6 9.6h2.8a1 1 0 0 1 1 1v2.8a1 1 0 0 1-1 1h-2.8a1 1 0 0 1-1-1v-2.8a1 1 0 0 1 1-1z M9.5 2.5v3 M14.5 2.5v3 M9.5 18.5v3 M14.5 18.5v3 M2.5 9.5h3 M2.5 14.5h3 M18.5 9.5h3 M18.5 14.5h3",
        ["gpu"] = "M2.5 4.5v15 M2.5 7h15.5a3 3 0 0 1 3 3v4a3 3 0 0 1-3 3H2.5 M7 17v2.5 M10.5 17v2.5 M14 17v2.5 M11.3 12a2.9 2.9 0 1 0 5.8 0a2.9 2.9 0 1 0-5.8 0 M6.5 10.5v3",
        ["debloat"] = "M12 3.5l8.5 4.5L12 12.5 3.5 8z M3.5 12l8.5 4.5 8.5-4.5 M3.5 16l8.5 4.5 8.5-4.5",
        ["windows"] = "M5 4h14a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M3 13.5h18 M8.5 21h7 M12 17v4",
        ["cleanup"] = "M20 4l-6.6 6.6 M12.2 9.6l2.2 2.2a1.5 1.5 0 0 1 0 2.1l-.8.8-4.3-4.3.8-.8a1.5 1.5 0 0 1 2.1 0z M9.3 10.4 4 15.7l4.3 4.3 5.3-5.3 M6.6 18.2l2.6-2.6 M5 3.5v3.5 M3.25 5.25h3.5",
        ["logs"] = "M7 3h7.5L19 7.5V19a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M14.5 3v4.5H19 M8.5 12h7 M8.5 15.5h7 M8.5 19h4",
        ["settings"] = "M12 15.2a3.2 3.2 0 1 0 0-6.4 3.2 3.2 0 0 0 0 6.4z M19.4 13.5a7.6 7.6 0 0 0 0-3l2-1.6-2-3.4-2.4 1a7.5 7.5 0 0 0-2.6-1.5L14 2.5h-4l-.4 2.5A7.5 7.5 0 0 0 7 6.5l-2.4-1-2 3.4 2 1.6a7.6 7.6 0 0 0 0 3l-2 1.6 2 3.4 2.4-1a7.5 7.5 0 0 0 2.6 1.5l.4 2.5h4l.4-2.5a7.5 7.5 0 0 0 2.6-1.5l2.4 1 2-3.4z",
        ["community"] = "M9 11.5a3.5 3.5 0 1 0 0-7a3.5 3.5 0 1 0 0 7z M2.5 20.5c.5-3.5 3.1-5.5 6.5-5.5s6 2 6.5 5.5 M15.5 4.6a3.5 3.5 0 0 1 0 6.3 M18 15.2c1.9.8 3.1 2.6 3.5 5.3",
        ["lock"] = "M6 11h12v9H6z M8.5 11V8a3.5 3.5 0 0 1 7 0v3 M12 14.5v2",
        ["check"] = "M5 12.5 10 17 19 7",
        ["checkCircle"] = "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z M8 12.3l2.7 2.7L16 9.5",
        ["warning"] = "M12 3.5 21.5 20h-19z M12 10v4.5 M12 17.3h.01",
        ["info"] = "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z M12 11v5.5 M12 7.7h.01",
        ["error"] = "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z M9 9l6 6 M15 9l-6 6",
        ["refresh"] = "M20 11a8 8 0 0 0-14.6-4.5L4 8 M4 4v4h4 M4 13a8 8 0 0 0 14.6 4.5L20 16 M20 20v-4h-4",
        ["download"] = "M12 4v11 M7.5 10.5 12 15l4.5-4.5 M4.5 19.5h15",
        ["cpu"] = "M7 7h10v10H7z M10 3v4 M14 3v4 M10 17v4 M14 17v4 M3 10h4 M3 14h4 M17 10h4 M17 14h4",
        ["ram"] = "M3 8h18v8H3z M7 11v2 M11 11v2 M15 11v2 M6 16v3 M18 16v3 M12 16v3",
        ["monitor"] = "M3 4.5h18v12H3z M8.5 20.5h7 M12 16.5v4",
        ["shield"] = "M12 3 4.5 6v5.5c0 4.6 3.2 8.2 7.5 9.5 4.3-1.3 7.5-4.9 7.5-9.5V6z M8.8 12l2.2 2.2 4.2-4.4",
        ["star"] = "M12 2.5c.5 4.6 2.4 6.5 7 7-4.6.5-6.5 2.4-7 7-.5-4.6-2.4-6.5-7-7 4.6-.5 6.5-2.4 7-7z M18.5 15.5c.2 1.9 1 2.7 3 3-2 .3-2.8 1.1-3 3-.2-1.9-1-2.7-3-3 2-.3 2.8-1.1 3-3z",
        ["restart"] = "M4.5 12a7.5 7.5 0 1 0 2.2-5.3L4.5 9 M4.5 4.5V9H9",
        ["search"] = "M10.5 17.5a7 7 0 1 0 0-14 7 7 0 0 0 0 14z M20.5 20.5l-5-5",
        ["filter"] = "M3.5 5h17l-6.5 7.5V19l-4 1.5v-8z",
        ["export"] = "M12 15V3.5 M7.5 8 12 3.5 16.5 8 M5 13v6.5h14V13",
        ["chevronRight"] = "M9.5 5.5 16 12l-6.5 6.5",
        ["chevronDown"] = "M5.5 9.5 12 16l6.5-6.5",
        ["external"] = "M14 4h6v6 M20 4l-9 9 M18 14v5.5H4.5V6H10",
        ["user"] = "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8z M4.5 20.5c.8-3.8 3.7-6 7.5-6s6.7 2.2 7.5 6",
        ["crown"] = "M3.5 8.5 7.5 12 12 5l4.5 7 4-3.5-1.8 10H5.3z M5.5 21h13",
        ["boost"] = "M12 2.5 19 9.5 12 21.5 5 9.5z M5 9.5h14 M12 2.5v19",
        ["code"] = "M8.5 7 3.5 12l5 5 M15.5 7l5 5-5 5 M13.5 4.5l-3 15",
        ["member"] = "M12 3l2.3 4.7 5.2.8-3.8 3.6.9 5.2L12 14.9l-4.6 2.4.9-5.2L4.5 8.5l5.2-.8z",
        ["trash"] = "M4.5 6.5h15 M9.5 6.5V4h5v2.5 M6.5 6.5l1 13.5h9l1-13.5 M10 10.5v6 M14 10.5v6",
        ["undo"] = "M9 14 4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 0 11H11",
        ["folder"] = "M3.5 6.5a1.5 1.5 0 0 1 1.5-1.5h4l2 2.5h8a1.5 1.5 0 0 1 1.5 1.5v9a1.5 1.5 0 0 1-1.5 1.5H5a1.5 1.5 0 0 1-1.5-1.5z",
        ["clock"] = "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z M12 7.5V12l3 2",
        ["bell"] = "M6 16.5V11a6 6 0 0 1 12 0v5.5l1.5 2h-15z M10 20.5a2 2 0 0 0 4 0",
        ["globe"] = "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z M3.5 12h17 M12 3c2.5 2.6 3.7 5.6 3.7 9s-1.2 6.4-3.7 9c-2.5-2.6-3.7-5.6-3.7-9S9.5 5.6 12 3z",
        ["power"] = "M12 3.5V12 M17.3 6.7a7.5 7.5 0 1 1-10.6 0",
        ["zap"] = "M13 2.5 4.5 13.5H12l-1 8 8.5-11H12z",
        ["minimize"] = "M5 12h14",
        ["maximize"] = "M5.5 5.5h13v13h-13z",
        ["restore"] = "M8 8h11v11H8z M5 16V5h11",
        ["close"] = "M6 6l12 12 M18 6 6 18",
        ["plus"] = "M12 5v14 M5 12h14",
        ["sliders"] = "M4 7h9 M17 7h3 M4 17h3 M11 17h9 M15 4.5v5 M9 14.5v5",
        ["rocket"] = "M13.5 15.5 8.5 10.5c1.8-4.5 5.6-7.3 11.5-7.5-.2 5.9-3 9.7-7.5 11.5z M8.5 10.5H5l-1.5 3 4.5 1 M13.5 15.5V19l-3 1.5-1-4.5 M15.5 8.5h.01",
        ["layers"] = "M12 3 3.5 7.5 12 12l8.5-4.5z M3.5 12 12 16.5 20.5 12",
        ["play"] = "M7 4.5v15l12.5-7.5z",
        ["eye"] = "M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12z M12 14.8a2.8 2.8 0 1 0 0-5.6 2.8 2.8 0 0 0 0 5.6z",
        ["megaphone"] = "M3.5 10v4h3l7.5 4.5v-13L6.5 10z M17.5 9a4 4 0 0 1 0 6 M8 14l1 5.5h3",
        ["support"] = "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z M12 15.5a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7z M5.6 5.6l3.9 3.9 M14.5 14.5l3.9 3.9 M18.4 5.6l-3.9 3.9 M9.5 14.5l-3.9 3.9",
        ["verified"] = "M12 2.8l2.3 1.7 2.8-.1.9 2.7 2.3 1.6-.9 2.7.9 2.7-2.3 1.6-.9 2.7-2.8-.1L12 21.2l-2.3-1.7-2.8.1-.9-2.7-2.3-1.6.9-2.7-.9-2.7L6 6.1l.9-2.7 2.8.1z M8.8 12.2l2.2 2.2 4.3-4.6",
        ["thermometer"] = "M10 13.5V5a2 2 0 0 1 4 0v8.5a4 4 0 1 1-4 0z M12 9v7",
        ["storage"] = "M4 5.5h16v5H4z M4 13.5h16v5H4z M7.5 8h.01 M7.5 16h.01",
    };

    const string DiscordPath = "M20.32 4.37a19.8 19.8 0 0 0-4.89-1.52.07.07 0 0 0-.08.04c-.21.38-.44.87-.61 1.25a18.27 18.27 0 0 0-5.49 0 12.6 12.6 0 0 0-.62-1.25.08.08 0 0 0-.08-.04 19.74 19.74 0 0 0-4.88 1.52.07.07 0 0 0-.03.03C.53 9.05-.32 13.58.1 18.06a.08.08 0 0 0 .03.06 19.9 19.9 0 0 0 5.99 3.03.08.08 0 0 0 .08-.03c.46-.63.87-1.3 1.23-1.99a.08.08 0 0 0-.04-.11 13.1 13.1 0 0 1-1.87-.89.08.08 0 0 1-.01-.13c.13-.09.25-.19.37-.29a.07.07 0 0 1 .08-.01c3.93 1.79 8.18 1.79 12.06 0a.07.07 0 0 1 .08.01c.12.1.25.2.37.29a.08.08 0 0 1-.01.13c-.6.35-1.22.65-1.87.89a.08.08 0 0 0-.04.11c.36.7.77 1.36 1.22 1.99a.08.08 0 0 0 .09.03 19.84 19.84 0 0 0 6-3.03.08.08 0 0 0 .03-.06c.5-5.18-.84-9.67-3.55-13.66a.06.06 0 0 0-.03-.03zM8.02 15.33c-1.18 0-2.16-1.09-2.16-2.42 0-1.33.96-2.42 2.16-2.42 1.21 0 2.18 1.1 2.16 2.42 0 1.33-.96 2.42-2.16 2.42zm7.97 0c-1.18 0-2.15-1.09-2.15-2.42 0-1.33.95-2.42 2.15-2.42 1.21 0 2.18 1.1 2.16 2.42 0 1.33-.95 2.42-2.16 2.42z";
    const string XPath = "M18.24 2.25h3.31l-7.23 8.26 8.5 11.24h-6.65l-5.21-6.82-5.96 6.82H1.68l7.73-8.84L1.25 2.25h6.83l4.71 6.23zm-1.16 17.52h1.83L7.08 4.13H5.12z";

    static readonly Dictionary<string, Geometry> Cache = new();
    static readonly Regex Tokens = new(@"[A-Za-z]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.Compiled);

    /// <summary>Parses SVG path data. Numbers are re-spaced first so compact forms such as ".07.07" parse reliably.</summary>
    public static Geometry Geo(string d)
    {
        if (Cache.TryGetValue(d, out var g)) return g;
        var sb = new StringBuilder();
        foreach (Match m in Tokens.Matches(d)) sb.Append(m.Value).Append(' ');
        try { g = Geometry.Parse(sb.ToString()); }
        catch { g = Geometry.Parse("M12 3a9 9 0 1 0 0.01 0z"); }
        g.Freeze();
        Cache[d] = g;
        return g;
    }

    /// <summary>Stroke icon. Without an explicit brush it follows the inherited foreground (so hover colours apply).</summary>
    public static FrameworkElement Get(string name, double size = 18, Brush? brush = null, double stroke = 1.6)
    {
        var path = new Path
        {
            Data = Geo(P.TryGetValue(name, out var d) ? d : P["info"]),
            StrokeThickness = stroke,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        if (brush != null) path.Stroke = brush;
        else path.SetBinding(Shape.StrokeProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        return Box(path, 24, size);
    }

    static Viewbox Box(UIElement child, double grid, double size) => new()
    {
        Width = size, Height = size, Stretch = Stretch.Uniform, SnapsToDevicePixels = true,
        Child = new Canvas { Width = grid, Height = grid, Children = { child } },
    };

    public static FrameworkElement Brand(string brand, double size = 18, Brush? brush = null)
    {
        var path = new Path { Data = Geo(brand == "discord" ? DiscordPath : XPath) };
        if (brush != null) path.Fill = brush;
        else path.SetBinding(Shape.FillProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        return Box(path, 24, size);
    }

    static ImageSource? _mark;

    /// <summary>The chrome M+star mark (transparent PNG, embedded as "logo-mark.png").</summary>
    public static ImageSource? Mark
    {
        get
        {
            if (_mark != null) return _mark;
            try
            {
                using var s = typeof(Icons).Assembly.GetManifestResourceStream("logo-mark.png");
                if (s == null) return null;
                var b = new System.Windows.Media.Imaging.BitmapImage();
                b.BeginInit(); b.StreamSource = s; b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.EndInit();
                b.Freeze();
                return _mark = b;
            }
            catch { return null; }
        }
    }

    /// <summary>Migu logo: the chrome M+star mark on a dark rounded tile with a hairline rim.</summary>
    public static FrameworkElement Logo(double size = 32)
    {
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.26), BorderThickness = new Thickness(size >= 48 ? 1.5 : 1),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), 90),
            Background = new LinearGradientBrush(Color.FromRgb(0x1C, 0x1C, 0x21), Color.FromRgb(0x05, 0x05, 0x07), 90),
        };
        if (Mark is { } m)
        {
            var img = new Image { Source = m, Stretch = Stretch.Uniform, Margin = new Thickness(size * 0.07) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            tile.Child = img;
        }
        return tile;
    }
}
