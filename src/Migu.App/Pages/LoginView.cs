using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Discord sign-in. Access requires membership on the Migu server; non-members get a Join Discord button.</summary>
public sealed class LoginView : Grid
{
    // Monochrome neon: pure white light at different intensities, no colored accents.
    static readonly Color Neon = Colors.White;                           // bright neon
    static readonly Color NeonDim = Color.FromRgb(0xB8, 0xB8, 0xB8);     // dimmer neon
    static readonly Color NeonSoft = Color.FromRgb(0xE6, 0xE6, 0xE6);    // soft neon

    readonly MainWindow _w;
    readonly Region _region;
    bool _busy;
    string? _err;

    public LoginView(MainWindow w)
    {
        _w = w;
        Background = new SolidColorBrush(Color.FromRgb(3, 3, 6));
        ClipToBounds = true;
        Children.Add(Backdrop());
        _region = new Region(Card) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
        Children.Add(_region);
        U.FadeIn(_region, 24);
    }

    // ------------------------------------------------------------------ animation helpers

    static bool Anim => Theme.Animations;

    static void Loop(Animatable target, DependencyProperty prop, double from, double to, double seconds, bool reverse = true, double delay = 0)
    {
        if (!Anim) return;
        target.BeginAnimation(prop, Ambient(new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
        {
            AutoReverse = reverse, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(delay),
            EasingFunction = reverse ? new SineEase { EasingMode = EasingMode.EaseInOut } : null,
        }));
    }

    static void Loop(UIElement target, DependencyProperty prop, double from, double to, double seconds, double delay = 0)
    {
        if (!Anim) return;
        target.BeginAnimation(prop, Ambient(new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }));
    }

    /// <summary>Slow ambient loops (glows, drifts) run at 30 fps: visually the same, about half the render cost.</summary>
    static T Ambient<T>(T t) where T : Timeline { Timeline.SetDesiredFrameRate(t, 30); return t; }

    static Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    static DropShadowEffect Glow(Color c, double blur, double opacity) => new() { Color = c, BlurRadius = blur, ShadowDepth = 0, Opacity = opacity };

    // ------------------------------------------------------------------ background: drifting neon orbs, grid, vignette

    static UIElement Backdrop()
    {
        var g = new Grid { IsHitTestVisible = false };

        UIElement Orb(Color c, double size, HorizontalAlignment h, VerticalAlignment v, Thickness m, double dx, double dy, double secs)
        {
            var e = new Ellipse
            {
                Width = size, Height = size, HorizontalAlignment = h, VerticalAlignment = v, Margin = m,
                Fill = new RadialGradientBrush(new GradientStopCollection { new(A(c, 0x22), 0), new(A(c, 0x0A), 0.45), new(A(c, 0), 1) }),
            };
            var t = new TranslateTransform();
            e.RenderTransform = t;
            Loop(t, TranslateTransform.XProperty, -dx, dx, secs);
            Loop(t, TranslateTransform.YProperty, -dy, dy, secs * 1.3);
            Loop(e, OpacityProperty, 0.65, 1, secs * 0.7);
            return e;
        }

        g.Children.Add(Orb(NeonDim, 760, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(-260, -300, 0, 0), 60, 40, 11));
        g.Children.Add(Orb(Neon, 680, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -240, -280), 50, 60, 13));
        g.Children.Add(Orb(NeonSoft, 520, HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(0), 80, 30, 17));

        // Faint neon grid that slowly scrolls.
        var tile = new DrawingBrush
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 46, 46), ViewportUnits = BrushMappingMode.Absolute,
            Drawing = new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)), 1), new GeometryGroup
            { Children = { new LineGeometry(new Point(0, 0), new Point(46, 0)), new LineGeometry(new Point(0, 0), new Point(0, 46)) } }),
        };
        var scroll = new TranslateTransform();
        tile.Transform = scroll;
        Loop(scroll, TranslateTransform.YProperty, 0, 46, 6, reverse: false);
        var grid = new Rectangle { Fill = tile };
        grid.OpacityMask = new RadialGradientBrush(new GradientStopCollection { new(Color.FromArgb(0xFF, 0, 0, 0), 0), new(Color.FromArgb(0x00, 0, 0, 0), 1) }) { RadiusX = 0.6, RadiusY = 0.7 };
        g.Children.Add(grid);

        // Vignette keeps the edges dark so the card stays the focus.
        g.Children.Add(new Rectangle { Fill = new RadialGradientBrush(new GradientStopCollection { new(Color.FromArgb(0, 0, 0, 0), 0.55), new(Color.FromArgb(0xC8, 0, 0, 0), 1) }) { RadiusX = 0.75, RadiusY = 0.75 } });
        return g;
    }

    // ------------------------------------------------------------------ logo with pulsing halo

    static UIElement NeonLogo()
    {
        var g = new Grid { Width = 150, Height = 150, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -6, 0, 0) };

        var halo = new Ellipse { Fill = new RadialGradientBrush(new GradientStopCollection { new(A(Neon, 0x60), 0), new(A(NeonDim, 0x28), 0.5), new(A(NeonDim, 0), 1) }) };
        var hs = new ScaleTransform(1, 1, 75, 75);
        halo.RenderTransform = hs;
        Loop(hs, ScaleTransform.ScaleXProperty, 0.85, 1.08, 2.6);
        Loop(hs, ScaleTransform.ScaleYProperty, 0.85, 1.08, 2.6);
        Loop(halo, OpacityProperty, 0.6, 1, 2.6);
        g.Children.Add(halo);

        // Rotating neon ring around the mark.
        var ringBrush = new LinearGradientBrush(new GradientStopCollection { new(A(Neon, 0xFF), 0), new(A(Neon, 0), 0.45), new(A(NeonDim, 0), 0.55), new(A(NeonDim, 0xFF), 1) }, 45);
        var ring = new Ellipse { Width = 116, Height = 116, Stroke = ringBrush, StrokeThickness = 1.6, Effect = Glow(Neon, 14, 0.9) };
        var rr = new RotateTransform(0, 58, 58);
        ring.RenderTransform = rr;
        Loop(rr, RotateTransform.AngleProperty, 0, 360, 7, reverse: false);
        g.Children.Add(ring);

        var logo = Icons.Logo(84);
        logo.HorizontalAlignment = HorizontalAlignment.Center;
        logo.VerticalAlignment = VerticalAlignment.Center;
        var glow = Glow(Colors.White, 26, 0.55);
        logo.Effect = glow;
        Loop(glow, DropShadowEffect.OpacityProperty, 0.35, 0.8, 2.6);
        g.Children.Add(logo);
        return g;
    }

    // ------------------------------------------------------------------ card

    UIElement Card()
    {
        var a = State.Auth;
        var col = new StackPanel { Width = 400 };
        col.Children.Add(NeonLogo());

        var titleBrush = new LinearGradientBrush(new GradientStopCollection { new(Colors.White, 0), new(Colors.White, 0.35), new(Neon, 0.7), new(NeonDim, 1) }, 0)
        { MappingMode = BrushMappingMode.RelativeToBoundingBox };
        var shift = new TranslateTransform();
        titleBrush.RelativeTransform = shift;
        Loop(shift, TranslateTransform.XProperty, -0.35, 0.35, 4);
        col.Children.Add(new TextBlock
        {
            Text = "Migu Tweaking Utility", FontSize = 30, FontWeight = FontWeights.Bold, FontFamily = Theme.Display, Foreground = titleBrush,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 8), Effect = Glow(Neon, 22, 0.45),
        });
        col.Children.Add(new TextBlock { Text = L.T("login.subtitle"), FontSize = 13.5, Foreground = Theme.Text2, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 10, 26) });

        if (a.Status == AuthStatus.NotMember)
        {
            col.Children.Add(U.Callout("lock", L.T("login.notMemberTitle", ("name", a.User?.Display ?? "")), L.T("login.notMemberBody"), warn: true));
            col.Children.Add(NeonButton(new Btn(L.T("login.joinDiscord"), "discord", BtnKind.Discord, () => U.Open(AppConfig.DiscordInvite), big: true), new Thickness(0, 16, 0, 0)));
            var recheck = new Btn(L.T("login.recheck"), "refresh", BtnKind.Secondary) { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch, Busy = _busy };
            recheck.Click += Recheck;
            col.Children.Add(recheck);
            var other = new Btn(L.T("login.otherAccount"), null, BtnKind.Ghost) { Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            other.Click += async () => { _w.SetAuth(await Auth.SignOut()); };
            col.Children.Add(other);
        }
        else
        {
            var signIn = new Btn(_busy ? L.T("login.waiting") : L.T("login.signIn"), "discord", BtnKind.Discord, null, big: true) { Busy = _busy };
            signIn.Click += SignIn;
            col.Children.Add(NeonButton(signIn, new Thickness(0)));
            if (_busy)
            {
                var cancel = new Btn(L.T("common.cancel"), null, BtnKind.Ghost, Auth.Cancel) { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                col.Children.Add(cancel);
            }
            var err = _err ?? (a.Status == AuthStatus.Error ? L.T("login.verifyFailed") + " " + (a.ErrorCode != null && L.Has("error." + a.ErrorCode) ? L.T("error." + a.ErrorCode) : a.Message) : null);
            if (err != null)
            {
                var errRow = U.Row(10, Icons.Get("error", 16, Theme.Err), new TextBlock { Text = err, Foreground = Theme.Err, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 330 });
                col.Children.Add(new Border
                {
                    Child = errRow, Background = Theme.ErrBg, BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xE0, 0x7A, 0x7A)), BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 14, 0, 0),
                    Effect = Glow(Color.FromRgb(0xE0, 0x5A, 0x5A), 18, 0.35),
                });
            }

            var points = new StackPanel { Margin = new Thickness(0, 24, 0, 0) };
            points.Children.Add(Point("shield", L.T("login.point1"), Neon));
            points.Children.Add(Point("verified", L.T("login.point2"), NeonSoft));
            points.Children.Add(Point("lock", L.T("login.point3"), NeonDim));
            col.Children.Add(points);
        }

        var lang = new Segmented(new[] { ("en", "English"), ("de", "Deutsch") }, id => L.Lang == id, id => { SettingsStore.Save(s => s.Language = id); _region.Update(); })
        { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 0) };
        col.Children.Add(lang);
        col.Children.Add(new TextBlock { Text = "v" + AppConfig.Version, FontFamily = Theme.Mono, FontSize = 10.5, Foreground = Theme.Dim, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) });

        return NeonFrame(col);
    }

    /// <summary>Glass card with an animated gradient border and soft outer glow.</summary>
    static UIElement NeonFrame(UIElement content)
    {
        var borderBrush = new LinearGradientBrush(new GradientStopCollection
        {
            new(A(Neon, 0xF0), 0), new(A(Neon, 0x10), 0.3), new(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), 0.5), new(A(NeonDim, 0x10), 0.7), new(A(NeonDim, 0xF0), 1),
        }, 35);
        var spin = new RotateTransform(0, 0.5, 0.5);
        borderBrush.RelativeTransform = spin;
        Loop(spin, RotateTransform.AngleProperty, 0, 360, 9, reverse: false);

        var glass = new LinearGradientBrush(Color.FromArgb(0xE6, 0x10, 0x10, 0x16), Color.FromArgb(0xEE, 0x08, 0x08, 0x0C), 90);

        var outer = new Border { CornerRadius = new CornerRadius(26), BorderBrush = borderBrush, BorderThickness = new Thickness(1.4), Background = glass, Padding = new Thickness(38, 30, 38, 24) };
        // Inner top highlight for a glassy edge.
        var inner = new Grid();
        inner.Children.Add(content);
        outer.Child = inner;

        // The glow sits on a separate layer behind the card, so the card's text keeps crisp ClearType rendering.
        var glow = Glow(Neon, 60, 0.28);
        var glowLayer = new Border { CornerRadius = new CornerRadius(26), Background = new SolidColorBrush(Color.FromRgb(8, 8, 12)), Effect = glow };
        if (Anim)
        {
            Loop(glow, DropShadowEffect.OpacityProperty, 0.18, 0.4, 3.2);
            var colorAnim = new ColorAnimation(Neon, NeonDim, TimeSpan.FromSeconds(4.5)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
            glow.BeginAnimation(DropShadowEffect.ColorProperty, Ambient(colorAnim));
        }
        var stack = new Grid();
        stack.Children.Add(glowLayer);
        stack.Children.Add(outer);
        return stack;
    }

    /// <summary>Wraps a button in a pulsing neon glow that brightens on hover.</summary>
    static UIElement NeonButton(Btn btn, Thickness margin)
    {
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        var glow = Glow(NeonSoft, 28, 0.55);
        var glowLayer = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(NeonSoft), Effect = glow, Margin = new Thickness(2), IsHitTestVisible = false };
        Loop(glow, DropShadowEffect.OpacityProperty, 0.4, 0.8, 1.8);
        btn.MouseEnter += (_, _) => { glow.BlurRadius = 44; };
        btn.MouseLeave += (_, _) => { glow.BlurRadius = 28; };
        var g = new Grid { Margin = margin };
        g.Children.Add(glowLayer);
        g.Children.Add(btn);
        return g;
    }

    static UIElement Point(string icon, string text, Color accent)
    {
        var tile = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(A(accent, 0x1C)),
            BorderBrush = new SolidColorBrush(A(accent, 0x55)), BorderThickness = new Thickness(1),
            Child = Icons.Get(icon, 15, new SolidColorBrush(accent)), Effect = Glow(accent, 14, 0.45),
        };
        ((FrameworkElement)tile.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)tile.Child).VerticalAlignment = VerticalAlignment.Center;
        var label = new TextBlock { Text = text, FontSize = 12.5, Foreground = Theme.Text2, TextWrapping = TextWrapping.Wrap, MaxWidth = 340, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 10) };
        row.Children.Add(tile);
        row.Children.Add(label);
        return row;
    }

    async void SignIn()
    {
        _busy = true; _err = null; _region.Update();
        try { var a = await Auth.SignIn(); _busy = false; _w.SetAuth(a); if (a.Status != AuthStatus.SignedIn) _region.Update(); }
        catch (MiguException e) when (e.Code == "CANCELLED") { _busy = false; _region.Update(); }
        catch (Exception e) { _busy = false; _err = State.ErrorText(e); _region.Update(); }
    }

    async void Recheck()
    {
        _busy = true; _err = null; _region.Update();
        try { var a = await Auth.Refresh(); _busy = false; _w.SetAuth(a); if (a.Status != AuthStatus.SignedIn) _region.Update(); }
        catch (Exception e) { _busy = false; _err = State.ErrorText(e); _region.Update(); }
    }
}
