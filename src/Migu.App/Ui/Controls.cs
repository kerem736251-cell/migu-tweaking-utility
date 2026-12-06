using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Migu.Core;
using Path = System.Windows.Shapes.Path;

namespace Migu.App.Ui;

public enum BtnKind { Primary, Secondary, Ghost, Danger, Discord }

/// <summary>Small helpers for building the code-only UI.</summary>
public static class U
{
    public static TextBlock Txt(string text, double size = 13.5, Brush? fg = null, FontWeight? weight = null, bool wrap = false, FontFamily? font = null)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis };
        if (fg != null) t.Foreground = fg;
        if (wrap) t.TextWrapping = TextWrapping.Wrap;
        if (font != null) t.FontFamily = font;
        return t;
    }

    public static TextBlock H(string text, double size = 15) => Txt(text, size, Theme.Text, FontWeights.SemiBold);
    public static TextBlock Muted(string text, double size = 12.5, bool wrap = true) => Txt(text, size, Theme.Muted, wrap: wrap);
    public static TextBlock Mono(string text, double size = 11.5, Brush? fg = null) => Txt(text, size, fg ?? Theme.Muted, font: Theme.Mono);

    public static StackPanel Row(double gap, params UIElement?[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var first = true;
        foreach (var c in children)
        {
            if (c == null) continue;
            if (!first && c is FrameworkElement fe) fe.Margin = new Thickness(gap, fe.Margin.Top, fe.Margin.Right, fe.Margin.Bottom);
            if (c is FrameworkElement f2) f2.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(c);
            first = false;
        }
        return p;
    }

    public static StackPanel Col(double gap, params UIElement?[] children)
    {
        var p = new StackPanel();
        var first = true;
        foreach (var c in children)
        {
            if (c == null) continue;
            if (!first && c is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, gap, fe.Margin.Right, fe.Margin.Bottom);
            p.Children.Add(c);
            first = false;
        }
        return p;
    }

    /// <summary>Content on the left (stretching), extra elements on the right.</summary>
    public static Grid Split(UIElement left, params UIElement?[] right)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(left);
        var r = Row(8, right);
        r.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(r, 1);
        g.Children.Add(r);
        return g;
    }

    /// <summary>Equal-width columns that wrap to fewer columns on narrow windows.</summary>
    public static UniformGrid Cols(int columns, IEnumerable<UIElement> items, double gap = 14)
    {
        var g = new UniformGrid { Columns = columns, Margin = new Thickness(-gap / 2) };
        foreach (var i in items)
        {
            if (i is FrameworkElement fe) fe.Margin = new Thickness(gap / 2);
            g.Children.Add(i);
        }
        return g;
    }

    public static Border Box(UIElement child, Brush? bg = null, Brush? border = null, double radius = 14, Thickness? pad = null) => new()
    {
        Child = child,
        Background = bg ?? Theme.CardBg,
        BorderBrush = border ?? Theme.Edge,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius),
        Padding = pad ?? new Thickness(18),
    };

    public static Border IconTile(string icon, double size = 36, double iconSize = 17, Brush? fg = null) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3),
        Background = new LinearGradientBrush(Color.FromRgb(0x24, 0x24, 0x27), Color.FromRgb(0x10, 0x10, 0x12), 90), BorderBrush = Theme.Edge, BorderThickness = new Thickness(1),
        Child = Icons.Get(icon, iconSize, fg ?? Theme.Text),
    };

    public static Border Card(string? title, string? icon, UIElement body, params UIElement?[] actions)
    {
        var col = new StackPanel();
        if (title != null || actions.Any(a => a != null))
        {
            var head = Row(9, icon != null ? Icons.Get(icon, 16, Theme.Text2) : null, title != null ? Txt(title, 14, Theme.Text, FontWeights.SemiBold) : null);
            var split = Split(head, actions);
            split.Margin = new Thickness(0, 0, 0, 14);
            col.Children.Add(split);
        }
        col.Children.Add(body);
        return Box(col, pad: new Thickness(20, 18, 20, 20));
    }

    public static Border Chip(string text, string? icon = null, Brush? fg = null, Brush? bg = null, Brush? border = null)
    {
        var f = fg ?? Theme.Text2;
        return new Border
        {
            Background = bg ?? Theme.Surface3, BorderBrush = border ?? Theme.Line2, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20),
            Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Center,
            Child = Row(5, icon != null ? Icons.Get(icon, 11, f, 1.9) : null, Txt(text, 11.5, f, FontWeights.Medium)),
        };
    }

    public static string TierIcon(Tier t) => t switch { Tier.Member => "member", Tier.Customer => "verified", Tier.Booster => "boost", Tier.Vip => "crown", Tier.Owner => "star", _ => "code" };

    public static Border TierBadge(Tier t, bool compact = false) => Roles.Badge(t, compact);

    public static Border LockBadge(Tier t) => Roles.LockBadge(t);

    public static Border StatusPill(TweakStatus s)
    {
        var key = s switch
        {
            TweakStatus.Applied => "applied", TweakStatus.NotApplied => "not_applied", TweakStatus.Partial => "partial",
            TweakStatus.Unavailable => "unavailable", TweakStatus.Locked => "locked", _ => "unknown",
        };
        var dot = s switch { TweakStatus.Applied => Theme.White, TweakStatus.Partial => Theme.Warn, _ => Theme.Dim };
        return new Border
        {
            CornerRadius = new CornerRadius(20), Padding = new Thickness(8, 2, 9, 3), VerticalAlignment = VerticalAlignment.Center,
            Background = s == TweakStatus.Applied ? Theme.Surface4 : Theme.Transparent, BorderBrush = Theme.Line2, BorderThickness = new Thickness(1),
            Child = Row(6, new Ellipse { Width = 6, Height = 6, Fill = dot }, Txt(L.T("status." + key), 11.5, s == TweakStatus.Applied ? Theme.Text : Theme.Muted, FontWeights.Medium)),
        };
    }

    public static Border Callout(string icon, string? title, string body, bool warn = false, UIElement? action = null)
    {
        var text = Col(3, title != null ? Txt(title, 13, Theme.Text, FontWeights.SemiBold, wrap: true) : null, Txt(body, 12.5, Theme.Text2, wrap: true));
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ic = Icons.Get(icon, 16, warn ? Theme.Warn : Theme.Text2);
        ic.VerticalAlignment = VerticalAlignment.Top;
        ic.Margin = new Thickness(0, 1, 12, 0);
        g.Children.Add(ic);
        Grid.SetColumn(text, 1); g.Children.Add(text);
        if (action is FrameworkElement a) { a.Margin = new Thickness(14, 0, 0, 0); a.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(a, 2); g.Children.Add(a); }
        return new Border { Background = warn ? Theme.WarnBg : Theme.Surface2, BorderBrush = warn ? new SolidColorBrush(Color.FromArgb(0x40, 0xD9, 0xC2, 0x7A)) : Theme.Line2, BorderThickness = new Thickness(1), CornerRadius = Theme.RadiusSm, Padding = new Thickness(14, 12, 14, 12), Child = g };
    }

    /// <summary>Page titles: bright white fading to silver.</summary>
    public static readonly Brush TitleBrush = new Func<Brush>(() => { var b = new LinearGradientBrush(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xB4, 0xB4, 0xBA), 90); b.Freeze(); return b; })();

    public static FrameworkElement PageHeader(string icon, string title, string? subtitle, params UIElement?[] actions)
    {
        var t = Txt(title, 28, TitleBrush, FontWeights.SemiBold, font: Theme.Display);
        t.Effect = Fx.Glow(18, 0.18);
        var tile = Fx.GlowTile(icon, 48);
        tile.VerticalAlignment = VerticalAlignment.Center;
        var left = Row(16, tile, Col(3, t, subtitle != null ? Muted(subtitle, 13) : null));
        var s = Split(left, actions);
        s.Margin = new Thickness(0, 0, 0, 4);
        return s;
    }

    public static FrameworkElement Empty(string icon, string title, string? body = null, UIElement? action = null)
    {
        var tile = IconTile(icon, 46, 22, Theme.Muted);
        tile.HorizontalAlignment = HorizontalAlignment.Center;
        var col = Col(10, tile, new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
            body != null ? new TextBlock { Text = body, FontSize = 12.5, Foreground = Theme.Muted, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 } : null);
        if (action is FrameworkElement a) { a.HorizontalAlignment = HorizontalAlignment.Center; a.Margin = new Thickness(0, 6, 0, 0); col.Children.Add(a); }
        col.HorizontalAlignment = HorizontalAlignment.Center;
        col.Margin = new Thickness(20, 26, 20, 26);
        return col;
    }

    public static FrameworkElement LockedPanel(Tier tier, string feature)
    {
        var tile = Roles.Tile(tier, 56);
        tile.HorizontalAlignment = HorizontalAlignment.Center;
        var lockDot = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Theme.Surface3, BorderBrush = Theme.Bg, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -6, -6),
            Child = Icons.Get("lock", 11, Theme.Text2, 2),
        };
        var tileWrap = new Grid { HorizontalAlignment = HorizontalAlignment.Center, Children = { tile, lockDot } };
        var badge = TierBadge(tier);
        badge.HorizontalAlignment = HorizontalAlignment.Center;
        var col = Col(12, tileWrap,
            new TextBlock { Text = L.T("lock.title", ("feature", feature)), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, TextAlignment = TextAlignment.Center },
            new TextBlock { Text = L.T("lock.body", ("role", L.Tier(tier))), FontSize = 13, Foreground = Theme.Muted, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 },
            badge);
        col.HorizontalAlignment = HorizontalAlignment.Center;
        return Box(col, pad: new Thickness(30, 40, 30, 40));
    }

    /// <summary>Label/value rows.</summary>
    public static Grid Kv(params (string Label, UIElement Value)[] rows)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < rows.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = Txt(rows[i].Label, 12.5, Theme.Muted);
            l.Margin = new Thickness(0, 5, 10, 5);
            Grid.SetRow(l, i); g.Children.Add(l);
            if (rows[i].Value is FrameworkElement fe) fe.Margin = new Thickness(0, 5, 0, 5);
            Grid.SetRow(rows[i].Value, i); Grid.SetColumn(rows[i].Value, 1); g.Children.Add(rows[i].Value);
        }
        return g;
    }

    public static (string, UIElement) KvText(string label, string value, bool mono = false) =>
        (label, mono ? Mono(value, 11.5, Theme.Text) : Txt(value, 13, Theme.Text, FontWeights.Medium, wrap: true));

    public static Border Divider(double top = 14, double bottom = 14) => new() { Height = 1, Background = Theme.Line, Margin = new Thickness(0, top, 0, bottom) };

    /// <summary>A list row: icon tile, title + subtitle, optional right side.</summary>
    public static Grid ListRow(string icon, string title, string? sub, UIElement? right = null, Brush? iconFg = null, bool wrapSub = false)
    {
        var tile = IconTile(icon, 30, 14, iconFg ?? Theme.Text2);
        tile.Margin = new Thickness(0, 0, 12, 0);
        tile.VerticalAlignment = VerticalAlignment.Top;
        var text = Col(1, Txt(title, 13, Theme.Text, FontWeights.Medium), sub != null ? Txt(sub, 12, Theme.Muted, wrap: wrapSub) : null);
        text.VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(tile);
        Grid.SetColumn(text, 1); g.Children.Add(text);
        if (right is FrameworkElement r) { r.Margin = new Thickness(12, 0, 0, 0); r.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(r, 2); g.Children.Add(r); }
        return g;
    }

    /// <summary>Header that shows or hides its content when clicked.</summary>
    public static StackPanel Collapsible(string header, UIElement content)
    {
        var host = new ContentControl { Content = content, Visibility = Visibility.Collapsed, Focusable = false };
        var chev = new ContentControl { Content = Icons.Get("chevronRight", 14), Focusable = false };
        var head = Row(6, chev, Txt(header, 12.5, null, FontWeights.SemiBold));
        head.Cursor = Cursors.Hand;
        head.Background = Theme.Transparent;
        TextElement.SetForeground(head, Theme.Text2);
        head.MouseLeftButtonUp += (_, _) =>
        {
            var open = host.Visibility != Visibility.Visible;
            host.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chev.Content = Icons.Get(open ? "chevronDown" : "chevronRight", 14);
        };
        head.HorizontalAlignment = HorizontalAlignment.Left;
        return new StackPanel { Children = { head, host } };
    }

    public static void FadeIn(UIElement e, double dy = 8, int delayMs = 0)
    {
        if (!Theme.Animations) return;
        var tt = new TranslateTransform(0, dy);
        e.RenderTransform = tt;
        e.Opacity = 0;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var begin = TimeSpan.FromMilliseconds(delayMs);
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { BeginTime = begin, EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, TimeSpan.FromMilliseconds(260)) { BeginTime = begin, EasingFunction = ease });
    }

    public static void Open(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}

/// <summary>Rotating arc used as a loading indicator.</summary>
public sealed class Spinner : Viewbox
{
    public Spinner(double size = 16, Brush? brush = null)
    {
        Width = size; Height = size;
        var arc = new Path
        {
            Data = Icons.Geo("M12 3a9 9 0 1 1-9 9"), StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Stroke = brush ?? Theme.Text, RenderTransformOrigin = new Point(0.5, 0.5),
        };
        var track = new Ellipse { Width = 18, Height = 18, Stroke = Theme.Line2, StrokeThickness = 2.4 };
        Canvas.SetLeft(track, 3); Canvas.SetTop(track, 3);
        var rot = new RotateTransform();
        arc.RenderTransform = rot;
        Child = new Canvas { Width = 24, Height = 24, Children = { track, arc } };
        rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(800)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}

/// <summary>Button with icon, label and busy state.</summary>
public sealed class Btn : Border
{
    readonly BtnKind _kind;
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    readonly string? _icon;
    readonly TextBlock? _label;
    bool _busy, _hover, _down;
    public event Action? Click;

    public Btn(string? text, string? icon = null, BtnKind kind = BtnKind.Secondary, Action? onClick = null, bool big = false)
    {
        _kind = kind;
        _icon = icon;
        CornerRadius = new CornerRadius(big ? 12 : 9);
        BorderThickness = new Thickness(1);
        Padding = text == null ? new Thickness(8) : big ? new Thickness(22, 12, 22, 12) : new Thickness(13, 7, 14, 8);
        Cursor = Cursors.Hand;
        Focusable = true;
        FocusVisualStyle = null;
        VerticalAlignment = VerticalAlignment.Center;
        SnapsToDevicePixels = true;
        if (text != null) _label = new TextBlock { Text = text, FontSize = big ? 14.5 : 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        Child = _row;
        Rebuild();
        if (onClick != null) Click += onClick;
        MouseEnter += (_, _) => { _hover = true; Paint(); };
        MouseLeave += (_, _) => { _hover = false; _down = false; Paint(); };
        MouseLeftButtonDown += (_, e) => { _down = true; Paint(); e.Handled = true; };
        MouseLeftButtonUp += (_, e) => { if (_down) { _down = false; Paint(); Fire(); } e.Handled = true; };
        KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { Fire(); e.Handled = true; } };
        IsEnabledChanged += (_, _) => Paint();
        Paint();
    }

    void Fire() { if (IsEnabled && !_busy) Click?.Invoke(); }

    public string Text { set { if (_label != null) _label.Text = value; } }

    public bool Busy
    {
        get => _busy;
        set { _busy = value; Rebuild(); Paint(); }
    }

    void Rebuild()
    {
        _row.Children.Clear();
        var size = _label?.FontSize > 14 ? 18 : 15;
        if (_busy) _row.Children.Add(new Spinner(size - 1, Foreground()));
        else if (_icon == "discord") _row.Children.Add(Icons.Brand("discord", size + 3));
        else if (_icon != null) _row.Children.Add(Icons.Get(_icon, size));
        if (_label != null)
        {
            if (_row.Children.Count > 0) _label.Margin = new Thickness(8, 0, 0, 0);
            _row.Children.Add(_label);
        }
    }

    Brush Foreground() => _kind switch { BtnKind.Primary => Theme.Black, BtnKind.Discord => Theme.White, BtnKind.Danger => Theme.Err, BtnKind.Ghost => _hover ? Theme.White : Theme.Text2, _ => Theme.Text };

    static readonly Brush PrimaryBg = new Func<Brush>(() => { var b = new LinearGradientBrush(Colors.White, Color.FromRgb(0xDE, 0xDE, 0xE2), 90); b.Freeze(); return b; })();
    static readonly Brush SecondaryBg = new Func<Brush>(() => { var b = new LinearGradientBrush(Color.FromRgb(0x22, 0x22, 0x25), Color.FromRgb(0x16, 0x16, 0x18), 90); b.Freeze(); return b; })();

    void Paint()
    {
        Brush bg, border;
        switch (_kind)
        {
            case BtnKind.Primary: bg = _down ? new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xD8)) : _hover ? Theme.White : PrimaryBg; border = Theme.White; break;
            case BtnKind.Discord: bg = _hover ? new SolidColorBrush(Color.FromRgb(0x47, 0x52, 0xC4)) : new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)); border = Theme.Transparent; break;
            case BtnKind.Danger: bg = _hover ? Theme.ErrBg : Theme.Transparent; border = new SolidColorBrush(Color.FromArgb(0x55, 0xE0, 0x7A, 0x7A)); break;
            case BtnKind.Ghost: bg = _hover ? Theme.Surface3 : Theme.Transparent; border = _hover ? Theme.Line2 : Theme.Transparent; break;
            default: bg = _hover ? Theme.Surface4 : SecondaryBg; border = _hover ? Theme.Line3 : Theme.Edge; break;
        }
        Effect = _kind == BtnKind.Primary && IsEnabled && !_busy ? Fx.Glow(_hover ? 20 : 14, _hover ? 0.35 : 0.18) : null;
        Background = bg;
        BorderBrush = border;
        TextElement.SetForeground(this, Foreground());
        Opacity = IsEnabled ? (_busy ? 0.8 : 1) : 0.4;
        Cursor = IsEnabled && !_busy ? Cursors.Hand : Cursors.Arrow;
    }
}

/// <summary>On/off switch. The change handler runs the real operation; the switch only shows the confirmed state.</summary>
public sealed class Toggle : Border
{
    readonly Border _knob;
    readonly TranslateTransform _move = new();
    bool _on, _busy;
    public event Action<bool>? Changed;

    public Toggle(bool on, Action<bool>? onChange = null, string? label = null)
    {
        Width = 40; Height = 23; CornerRadius = new CornerRadius(12); BorderThickness = new Thickness(1);
        Cursor = Cursors.Hand; VerticalAlignment = VerticalAlignment.Center; Focusable = true; FocusVisualStyle = null;
        if (label != null) System.Windows.Automation.AutomationProperties.SetName(this, label);
        _knob = new Border { Width = 15, Height = 15, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 0, 0), RenderTransform = _move };
        Child = _knob;
        _on = on;
        if (onChange != null) Changed += onChange;
        MouseLeftButtonUp += (_, e) => { Fire(); e.Handled = true; };
        KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { Fire(); e.Handled = true; } };
        IsEnabledChanged += (_, _) => Paint(false);
        Paint(false);
    }

    void Fire() { if (IsEnabled && !_busy) Changed?.Invoke(!_on); }

    public bool On { get => _on; set { _on = value; Paint(true); } }
    public bool Busy { get => _busy; set { _busy = value; _knob.Child = value ? new Spinner(11, _on ? Theme.White : Theme.Black) : null; Paint(false); } }

    void Paint(bool animate)
    {
        Background = _on ? Theme.White : Theme.Surface3;
        BorderBrush = _on ? Theme.White : Theme.Line3;
        _knob.Background = _on ? Theme.Black : Theme.Muted;
        Effect = _on && IsEnabled ? Fx.Glow(12, 0.45) : null;
        var x = _on ? 17.0 : 0.0;
        if (animate && Theme.Animations) _move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase() });
        else { _move.BeginAnimation(TranslateTransform.XProperty, null); _move.X = x; }
        Opacity = IsEnabled ? 1 : 0.35;
        Cursor = IsEnabled && !_busy ? Cursors.Hand : Cursors.Arrow;
    }
}

/// <summary>Checkbox with an optional label.</summary>
public sealed class Check : StackPanel
{
    readonly Border _box;
    bool _on;
    public event Action<bool>? Changed;

    public Check(bool on, string? label = null, Action<bool>? onChange = null)
    {
        Orientation = Orientation.Horizontal; Cursor = Cursors.Hand; Background = Theme.Transparent; VerticalAlignment = VerticalAlignment.Center;
        _box = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
        Children.Add(_box);
        if (label != null) { var t = U.Txt(label, 12.5, Theme.Text2, wrap: true); t.Margin = new Thickness(9, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; Children.Add(t); }
        _on = on;
        if (onChange != null) Changed += onChange;
        MouseLeftButtonUp += (_, e) => { if (IsEnabled) { On = !_on; Changed?.Invoke(_on); } e.Handled = true; };
        Paint();
    }

    public bool On { get => _on; set { _on = value; Paint(); } }

    void Paint()
    {
        _box.Background = _on ? Theme.White : Theme.Bg2;
        _box.BorderBrush = _on ? Theme.White : Theme.Line3;
        _box.Child = _on ? Icons.Get("check", 13, Theme.Black, 2.6) : null;
    }
}

/// <summary>Text input with icon and placeholder.</summary>
public sealed class SearchBox : Border
{
    public readonly TextBox Box;
    public event Action<string>? Changed;

    public SearchBox(string? placeholder = null, Action<string>? onChange = null, double width = 230, string icon = "search", string text = "")
    {
        Width = width; CornerRadius = new CornerRadius(9); BorderThickness = new Thickness(1); BorderBrush = Theme.Line2; Background = Theme.Bg2;
        Padding = new Thickness(10, 0, 6, 0); Height = 34; VerticalAlignment = VerticalAlignment.Center;
        Box = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.Text, CaretBrush = Theme.White,
            SelectionBrush = Theme.Line3, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Text = text,
        };
        var ph = new TextBlock { Text = placeholder ?? L.T("common.search"), Foreground = Theme.Dim, FontSize = 13, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) };
        var clear = new Btn(null, "close", BtnKind.Ghost) { Padding = new Thickness(4), Visibility = Visibility.Collapsed };
        clear.Click += () => Box.Text = "";
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ic = Icons.Get(icon, 15, Theme.Muted);
        ic.Margin = new Thickness(0, 0, 6, 0);
        g.Children.Add(ic);
        var host = new Grid { Children = { Box, ph } };
        Grid.SetColumn(host, 1); g.Children.Add(host);
        Grid.SetColumn(clear, 2); g.Children.Add(clear);
        Child = g;
        ph.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
        if (onChange != null) Changed += onChange;
        Box.TextChanged += (_, _) =>
        {
            ph.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = Box.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            Changed?.Invoke(Box.Text);
        };
        Box.GotKeyboardFocus += (_, _) => BorderBrush = Theme.Line3;
        Box.LostKeyboardFocus += (_, _) => BorderBrush = Theme.Line2;
    }

    public string Text { get => Box.Text; set => Box.Text = value; }
}

/// <summary>Dropdown built from a button and a popup list (no system combo box chrome).</summary>
public sealed class Dropdown<T> : Border
{
    readonly List<(T Value, string Label)> _items;
    readonly TextBlock _label = new() { FontSize = 12.5, Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Popup _popup;
    T _value;
    public event Action<T>? Changed;

    public Dropdown(IEnumerable<(T Value, string Label)> items, T value, Action<T>? onChange = null, double width = 170)
    {
        _items = items.ToList();
        _value = value;
        Width = width; Height = 34; CornerRadius = new CornerRadius(9); BorderThickness = new Thickness(1); BorderBrush = Theme.Line2; Background = Theme.Bg2;
        Padding = new Thickness(11, 0, 9, 0); Cursor = Cursors.Hand; VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(_label);
        var chev = Icons.Get("chevronDown", 14, Theme.Muted);
        Grid.SetColumn(chev, 1); g.Children.Add(chev);
        Child = g;
        _popup = new Popup { PlacementTarget = this, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4, PopupAnimation = PopupAnimation.Fade };
        if (onChange != null) Changed += onChange;
        MouseEnter += (_, _) => BorderBrush = Theme.Line3;
        MouseLeave += (_, _) => BorderBrush = Theme.Line2;
        MouseLeftButtonUp += (_, e) => { if (IsEnabled) Open(); e.Handled = true; };
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.4;
        Sync();
    }

    public T Value { get => _value; set { _value = value; Sync(); } }

    void Sync() => _label.Text = _items.FirstOrDefault(i => EqualityComparer<T>.Default.Equals(i.Value, _value)).Label ?? "";

    void Open()
    {
        var list = new StackPanel();
        foreach (var (v, text) in _items)
        {
            var sel = EqualityComparer<T>.Default.Equals(v, _value);
            var row = new Border
            {
                Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(7), Cursor = Cursors.Hand, Background = sel ? Theme.Surface4 : Theme.Transparent,
                Child = U.Split(U.Txt(text, 12.5, sel ? Theme.White : Theme.Text2), sel ? Icons.Get("check", 13, Theme.White, 2) : null),
            };
            row.MouseEnter += (_, _) => { if (!sel) row.Background = Theme.Surface3; };
            row.MouseLeave += (_, _) => { if (!sel) row.Background = Theme.Transparent; };
            row.MouseLeftButtonUp += (_, _) => { _popup.IsOpen = false; if (!EqualityComparer<T>.Default.Equals(v, _value)) { _value = v; Sync(); Changed?.Invoke(v); } };
            list.Children.Add(row);
        }
        _popup.Child = new Border
        {
            Background = Theme.Surface2, BorderBrush = Theme.Line3, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(4),
            MinWidth = ActualWidth, Child = new ScrollViewer { Content = list, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
        _popup.IsOpen = true;
    }
}

/// <summary>Tab strip with an underline on the active tab.</summary>
public sealed class Tabs : StackPanel
{
    public Tabs(IEnumerable<(string Id, string Label, string? Icon, bool Locked)> tabs, string active, Action<string> onChange)
    {
        Orientation = Orientation.Horizontal;
        foreach (var (id, label, icon, locked) in tabs)
        {
            var on = id == active;
            var fg = on ? Theme.White : Theme.Muted;
            var content = U.Row(7, icon != null ? Icons.Get(icon, 15, fg) : null, U.Txt(label, 13, fg, FontWeights.SemiBold), locked ? Icons.Get("lock", 12, Theme.Dim) : null);
            var underline = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = on ? Theme.White : Theme.Transparent, Margin = new Thickness(0, 9, 0, 0) };
            var tab = new StackPanel { Margin = new Thickness(0, 0, 24, 0), Cursor = Cursors.Hand, Background = Theme.Transparent, Children = { content, underline } };
            tab.MouseEnter += (_, _) => { if (!on) TextElement.SetForeground(tab, Theme.Text); };
            tab.MouseLeftButtonUp += (_, _) => { if (!on) onChange(id); };
            Children.Add(tab);
        }
    }
}

/// <summary>Segmented control (e.g. language).</summary>
public sealed class Segmented : Border
{
    public Segmented(IEnumerable<(string Id, string Label)> items, Func<string, bool> isOn, Action<string> onClick)
    {
        CornerRadius = new CornerRadius(11); BorderThickness = new Thickness(1); BorderBrush = Theme.Line2; Background = Theme.Bg2; Padding = new Thickness(4); VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, label) in items)
        {
            var on = isOn(id);
            var b = new Border
            {
                CornerRadius = new CornerRadius(7), Padding = new Thickness(11, 5, 11, 6), Cursor = Cursors.Hand,
                Background = on ? new LinearGradientBrush(Color.FromRgb(0x2E, 0x2E, 0x33), Color.FromRgb(0x1A, 0x1A, 0x1D), 90) : Theme.Transparent,
                BorderBrush = on ? Theme.Edge : Theme.Transparent, BorderThickness = new Thickness(1),
                Effect = on ? Fx.Glow(10, 0.12) : null,
                Child = U.Txt(label, 12.5, on ? Theme.White : Theme.Muted, FontWeights.SemiBold),
            };
            if (!on)
            {
                b.MouseEnter += (_, _) => b.Background = Theme.Hover;
                b.MouseLeave += (_, _) => b.Background = Theme.Transparent;
            }
            b.MouseLeftButtonUp += (_, _) => onClick(id);
            row.Children.Add(b);
        }
        Child = row;
    }
}

/// <summary>Horizontal progress bar (0..1).</summary>
public sealed class Progress : Border
{
    readonly Border _fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = new LinearGradientBrush(Color.FromRgb(0x9A, 0x9A, 0xA0), Colors.White, 0), Effect = Fx.Glow(8, 0.55) };
    double _value;
    public Progress(double value = 0, bool danger = false, double height = 6)
    {
        Height = height; CornerRadius = new CornerRadius(3); Background = Theme.Surface3; Child = _fill;
        if (danger) { _fill.Background = Theme.Err; _fill.Effect = null; }
        _value = value;
        SizeChanged += (_, _) => Update();
    }
    public double Value { get => _value; set { _value = Math.Clamp(value, 0, 1); Update(); } }
    void Update() => _fill.Width = Math.Max(0, ActualWidth * _value);
}

/// <summary>Re-renders its content from a function; used for parts of a page that change.</summary>
public sealed class Region : ContentControl
{
    readonly Func<UIElement?> _render;
    public Region(Func<UIElement?> render) { _render = render; Focusable = false; Update(); }
    public void Update() => Content = _render();
}

/// <summary>Fixed-column grid with explicit placement and spans.</summary>
public sealed class Layout : Grid
{
    readonly double _gap;
    public Layout(int columns, double gap = 16)
    {
        _gap = gap;
        Margin = new Thickness(-gap / 2);
        for (var i = 0; i < columns; i++) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    }

    public Layout Put(UIElement e, int row, int col, int span = 1)
    {
        while (RowDefinitions.Count <= row) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (e is FrameworkElement fe) fe.Margin = new Thickness(_gap / 2);
        SetRow(e, row); SetColumn(e, col); SetColumnSpan(e, span);
        Children.Add(e);
        return this;
    }
}
