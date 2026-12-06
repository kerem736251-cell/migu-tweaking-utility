using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Migu.App.Pages;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App;

/// <summary>Frameless main window: custom title bar, sidebar navigation, page host, modal and toast layers.</summary>
public sealed class MainWindow : Window
{
    readonly Grid _root = new();
    readonly ContentControl _body = new();
    readonly Grid _modal = new() { Visibility = Visibility.Collapsed };
    readonly StackPanel _toasts = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 22, 22) };
    readonly ContentControl _maxIcon = new();
    readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    readonly Border _pinned = new() { BorderBrush = Theme.Line, Padding = new Thickness(36, 24, 46, 14) };
    readonly Grid _main = new();
    StackPanel? _nav;
    ContentControl? _profile;
    PageBase? _page;
    string _pageId = "home";
    string _lang = SettingsStore.Current.Language;
    readonly DispatcherTimer _authTimer = new() { Interval = TimeSpan.FromMinutes(10) };
    readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(4) };

    public MainWindow()
    {
        Title = "Migu Tweaking Utility";
        Width = 1360; Height = 860; MinWidth = 1120; MinHeight = 700;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Bg;
        Foreground = Theme.Text;
        FontFamily = Theme.Font;
        FontSize = 13;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        UseLayoutRounding = true;
        try
        {
            using var s = typeof(MainWindow).Assembly.GetManifestResourceStream("migu.ico");
            if (s != null) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch { }
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 34, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });

        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.Children.Add(TitleBar());
        Grid.SetRow(_body, 1);
        _root.Children.Add(_body);
        Grid.SetRowSpan(_modal, 2);
        _root.Children.Add(_modal);
        Grid.SetRowSpan(_toasts, 2);
        _root.Children.Add(_toasts);
        Content = new Border { Background = Theme.Bg, BorderBrush = Theme.Line2, BorderThickness = new Thickness(1), Child = _root };
        Overlay.Init(this, _modal, _toasts);

        StateChanged += (_, _) =>
        {
            // A maximized frameless window extends past the screen edge by the resize border.
            ((Border)Content).Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            _maxIcon.Content = Icons.Get(WindowState == WindowState.Maximized ? "restore" : "maximize", 13);
        };
        SettingsStore.Changed += s =>
        {
            if (s.Language == _lang) return;
            _lang = s.Language;
            Dispatcher.BeginInvoke(Render);
        };
        Updater.Changed += u => Dispatcher.BeginInvoke(() =>
        {
            if (u.Status == UpdateStatus.Downloaded) Overlay.Toast(ToastKind.Info, L.T("update.downloaded", ("v", AppConfig.Display(u.Version))), L.T("settings.installRestart"));
        });
        _authTimer.Tick += async (_, _) => await Reverify();
        _updateTimer.Tick += async (_, _) => { if (SettingsStore.Current.AutoCheckUpdates) await Updater.Check(); };
        Loaded += async (_, _) => await Start();
    }

    // ------------------------------------------------------------------ startup / auth

    async Task Start()
    {
        Log.Prune(SettingsStore.Current.KeepLogsDays);
        Api.LoadToken();
        _ = State.LoadSystem();
        _ = Api.FetchContent();
        // Start-up checks (connection, updates, admin rights, Discord roles) before the app opens.
        var boot = new StartupView();
        _body.Content = boot;
        var auth = await boot.Run();
        if (auth == null) return; // closing: update installer or admin restart
        State.Auth = auth;
        Render();
        // --page=<id> opens a page directly (used for screenshots and support).
        var page = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--page="))?[7..];
        if (State.Session != null && page != null && Nav.Any(n => n.Id == page)) Go(page);
        if (State.Session != null) _ = State.RefreshStatuses();
        // --snapshot=<file.png> renders the window to a PNG after the page settled and exits (screenshots without a visible desktop).
        var snap = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--snapshot="))?[11..];
        if (snap != null) { await Task.Delay(8000); Snapshot(snap); Close(); return; }
        _authTimer.Start();
        _updateTimer.Start();
    }

    void Snapshot(string file)
    {
        var el = (FrameworkElement)Content;
        el.Measure(new Size(ActualWidth, ActualHeight));
        el.Arrange(new Rect(0, 0, ActualWidth, ActualHeight));
        el.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = System.IO.File.Create(file);
        enc.Save(fs);
    }

    /// <summary>Roles are re-verified by the server periodically; access changes apply immediately.</summary>
    async Task Reverify()
    {
        if (!Api.HasToken) return;
        var prevTier = State.Session?.Tier;
        var prevStatus = State.Auth.Status;
        var a = await Auth.Refresh();
        if (a.Status == AuthStatus.Error && prevStatus == AuthStatus.SignedIn) return; // keep working through brief outages
        SetAuth(a, a.Status != prevStatus || a.Session?.Tier != prevTier);
    }

    public void SetAuth(AuthState a, bool rerender = true)
    {
        State.Auth = a;
        if (!rerender) return;
        Render();
        if (a.Status == AuthStatus.SignedIn) _ = State.RefreshStatuses();
    }

    static FrameworkElement Splash()
    {
        var col = U.Col(22, Icons.Logo(64), new Spinner(20));
        col.HorizontalAlignment = HorizontalAlignment.Center;
        col.VerticalAlignment = VerticalAlignment.Center;
        ((FrameworkElement)col.Children[1]).HorizontalAlignment = HorizontalAlignment.Center;
        return col;
    }

    void Render()
    {
        _page?.Leave();
        _page = null;
        if (State.Auth.Status != AuthStatus.SignedIn) { _body.Content = new LoginView(this); return; }
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(Sidebar());
        if (_main.Parent is Grid old) old.Children.Remove(_main);
        if (_main.RowDefinitions.Count == 0)
        {
            _main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _main.Children.Add(_pinned);
            Grid.SetRow(_scroll, 1);
            _main.Children.Add(_scroll);
        }
        var ambient = Ambient();
        Grid.SetColumn(ambient, 1);
        g.Children.Add(ambient);
        Grid.SetColumn(_main, 1);
        g.Children.Add(_main);
        _body.Content = g;
        Go(_pageId);
    }

    /// <summary>Backdrop behind the pages: a soft light from the top and a faint dot grid that fades out downwards.</summary>
    static UIElement Ambient()
    {
        var glow = new Rectangle
        {
            Fill = new RadialGradientBrush
            {
                Center = new Point(0.55, -0.05), GradientOrigin = new Point(0.55, -0.05), RadiusX = 0.75, RadiusY = 0.6,
                GradientStops = { new GradientStop(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF), 0.45), new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1) },
            },
        };
        var dot = new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), null, new EllipseGeometry(new Point(1, 1), 1, 1));
        var tile = new DrawingBrush(new DrawingGroup { Children = { new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 26, 26))), dot } })
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 26, 26), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None,
        };
        var grid = new Rectangle
        {
            Fill = tile,
            OpacityMask = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                GradientStops = { new GradientStop(Colors.Black, 0), new GradientStop(Color.FromArgb(0x60, 0, 0, 0), 0.25), new GradientStop(Colors.Transparent, 0.6) },
            },
        };
        return new Grid { IsHitTestVisible = false, Children = { grid, glow } };
    }

    // ------------------------------------------------------------------ title bar

    UIElement TitleBar()
    {
        var g = new Grid { Background = Theme.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = U.Txt("Migu Tweaking Utility", 11.5, Theme.Muted);
        name.Margin = new Thickness(16, 0, 0, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Typography.Capitals = FontCapitals.Normal;
        g.Children.Add(name);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        _maxIcon.Content = Icons.Get("maximize", 13);
        buttons.Children.Add(Caption(Icons.Get("minimize", 14), () => WindowState = WindowState.Minimized, false));
        buttons.Children.Add(Caption(_maxIcon, () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, false));
        buttons.Children.Add(Caption(Icons.Get("close", 14), Close, true));
        Grid.SetColumn(buttons, 1);
        g.Children.Add(buttons);
        return new Border { Background = SideTop, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = g };
    }

    static readonly SolidColorBrush SideTop = new(Color.FromRgb(0x0C, 0x0C, 0x0E));

    static Border Caption(UIElement icon, Action click, bool close)
    {
        var b = new Border { Width = 46, Background = Theme.Transparent, Child = icon };
        ((FrameworkElement)icon).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)icon).VerticalAlignment = VerticalAlignment.Center;
        TextElement.SetForeground(b, Theme.Muted);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.MouseEnter += (_, _) => { b.Background = close ? Theme.CloseRed : Theme.Surface3; TextElement.SetForeground(b, Theme.White); };
        b.MouseLeave += (_, _) => { b.Background = Theme.Transparent; TextElement.SetForeground(b, Theme.Muted); };
        b.MouseLeftButtonUp += (_, _) => click();
        return b;
    }

    // ------------------------------------------------------------------ sidebar

    // Sections: null = no heading. Order is the order in the sidebar.
    static readonly (string Id, string Icon, string? Section)[] Nav =
    {
        ("home", "home", null),
        ("windows", "windows", "optimize"), ("debloat", "debloat", "optimize"), ("gpu", "gpu", "optimize"), ("bios", "bios", "optimize"), ("network", "wifi", "optimize"),
        ("cleanup", "cleanup", "tools"), ("apps", "layers", "tools"), ("migulag", "globe", "tools"), ("ai", "cpu", "tools"), ("logs", "logs", "tools"),
        ("settings", "settings", "more"), ("community", "community", "more"),
    };

    UIElement Sidebar()
    {
        var dock = new DockPanel { LastChildFill = true };
        var logo = Icons.Logo(40);
        logo.Effect = Fx.Glow(22, 0.55);
        var word = U.Txt("MIGU", 17, U.TitleBrush, FontWeights.Bold, font: Theme.Display);
        word.Effect = Fx.Glow(12, 0.25);
        var brand = U.Row(12, logo, U.Col(0, word, U.Txt("Tweaking Utility", 11, Theme.Muted)));
        brand.Margin = new Thickness(8, 4, 8, 22);
        DockPanel.SetDock(brand, Dock.Top);
        dock.Children.Add(brand);
        _profile = new ContentControl();
        DockPanel.SetDock(_profile, Dock.Bottom);
        dock.Children.Add(_profile);
        _nav = new StackPanel();
        dock.Children.Add(new ScrollViewer { Content = _nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        RenderNav();
        RenderProfile();
        return new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x0C, 0x0C, 0x0E), Color.FromRgb(0x05, 0x05, 0x06), 90),
            BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(12, 16, 12, 12), Child = dock,
        };
    }

    void RenderNav()
    {
        if (_nav == null) return;
        _nav.Children.Clear();
        string? section = null;
        foreach (var (id, icon, sec) in Nav)
        {
            if (sec != section && sec != null)
            {
                var h = U.Txt(sec == "more" ? "" : L.T("nav.section." + sec).ToUpperInvariant(), 10.5, Theme.Dim, FontWeights.SemiBold);
                h.Margin = new Thickness(12, sec == "more" ? 10 : 18, 0, 6);
                _nav.Children.Add(sec == "more" ? new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(10, 14, 10, 8) } : h);
            }
            section = sec;
            _nav.Children.Add(NavItem(id, icon));
        }
    }

    Border NavItem(string id, string icon)
    {
        var active = _pageId == id;
        var fg = active ? Theme.White : Theme.Text2;
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ic = Icons.Get(icon, 16);
        ic.Margin = new Thickness(0, 0, 11, 0);
        if (active) ic.Effect = Fx.Glow(10, 0.8);
        row.Children.Add(ic);
        var label = U.Txt(L.T("nav." + id), 13, null, active ? FontWeights.Medium : FontWeights.Normal);
        Grid.SetColumn(label, 1); row.Children.Add(label);
        UIElement? tail = id switch
        {
            "migulag" => NavTag("Beta"),
            "ai" => NavTag(L.T("nav.soon")),
            _ => null,
        };
        var lockTier = id switch { "bios" => State.Catalog?.Features.Bios, "migulag" => Tier.Booster, _ => (Tier?)null };
        if (lockTier is { } lt && !State.Can(lt)) tail = Icons.Get("lock", 12, Theme.Dim);
        if (tail is FrameworkElement tf) { tf.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(tf, 2); row.Children.Add(tf); }
        var b = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(11, 9, 9, 9), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand,
            Background = active ? new LinearGradientBrush(Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x05, 0xFF, 0xFF, 0xFF), 0) : Theme.Transparent,
            BorderBrush = active ? new LinearGradientBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF), 0) : Theme.Transparent, BorderThickness = new Thickness(1),
            Effect = active ? Fx.Glow(16, 0.10) : null,
            Child = active
                ? new Grid
                {
                    Children =
                    {
                        new Border
                        {
                            Width = 3, Height = 16, CornerRadius = new CornerRadius(2), Background = Theme.White, HorizontalAlignment = HorizontalAlignment.Left,
                            Margin = new Thickness(-11, 0, 0, 0), Effect = Fx.Glow(10, 0.9),
                        },
                        row,
                    },
                }
                : row,
        };
        TextElement.SetForeground(b, fg);
        b.MouseEnter += (_, _) => { if (_pageId != id) { b.Background = Theme.Hover; TextElement.SetForeground(b, Theme.White); } };
        b.MouseLeave += (_, _) => { if (_pageId != id) { b.Background = Theme.Transparent; TextElement.SetForeground(b, Theme.Text2); } };
        b.MouseLeftButtonUp += (_, _) => Go(id);
        return b;
    }

    static Border NavTag(string text) => new()
    {
        BorderBrush = Theme.Line2, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1),
        Child = U.Txt(text, 10, Theme.Muted, FontWeights.Medium),
    };

    void RenderProfile()
    {
        if (_profile == null || State.Session is not { } s) return;
        var avatar = Avatar(s.User, 30, s.Tier);
        var name = U.Txt(s.User.Display, 12.5, Theme.Text, FontWeights.Medium);
        var role = U.Txt(L.Tier(s.Tier), 11.5, Roles.Brush(s.Tier, 0xFF));
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        avatar.Margin = new Thickness(0, 0, 10, 0);
        g.Children.Add(avatar);
        var meta = U.Col(0, name, role);
        meta.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(meta, 1); g.Children.Add(meta);
        var gear = Icons.Get("settings", 15, Theme.Muted);
        gear.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(gear, 2); g.Children.Add(gear);
        var card = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(9), Cursor = Cursors.Hand, Child = g, ToolTip = L.T("auth.verified"), Background = Fx.HeroBg(), BorderBrush = Theme.Line2, BorderThickness = new Thickness(1) };
        card.MouseEnter += (_, _) => card.BorderBrush = Theme.Line3;
        card.MouseLeave += (_, _) => card.BorderBrush = Theme.Line2;
        card.MouseLeftButtonUp += (_, _) => Go("settings");
        var ver = U.Txt($"v{AppConfig.Version}  ·  {State.Catalog?.Version ?? "-"}", 10.5, Theme.Dim, font: Theme.Mono);
        ver.Margin = new Thickness(10, 6, 0, 0);
        _profile.Content = U.Col(0, new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(2, 0, 2, 8) }, card, ver);
    }

    /// <summary>Discord avatar with a verified check. With a role, it gets a ring and a soft glow in the role's color.</summary>
    public static FrameworkElement Avatar(DiscordUser u, double size, Tier? tier = null)
    {
        var g = new Grid { Width = size, Height = size };
        var circle = new Ellipse { Fill = Theme.Surface4, Stroke = Theme.Line2, StrokeThickness = 1 };
        if (tier is { } t)
        {
            var c = Roles.Color(t);
            g.Children.Add(new Ellipse
            {
                Margin = new Thickness(-2.5), StrokeThickness = size >= 48 ? 2 : 1.5,
                Stroke = new SolidColorBrush(Color.FromArgb(0xD0, c.R, c.G, c.B)),
            });
            circle.Stroke = null;
        }
        g.Children.Add(circle);
        if (!string.IsNullOrEmpty(u.AvatarUrl))
        {
            try { circle.Fill = new ImageBrush(new BitmapImage(new Uri(u.AvatarUrl))) { Stretch = Stretch.UniformToFill }; }
            catch { g.Children.Add(Icons.Get("user", size * 0.5, Theme.Text2)); }
        }
        else
        {
            var ic = Icons.Get("user", size * 0.5, Theme.Text2);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            ic.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(ic);
        }
        if (size < 40) return g;
        var check = new Border
        {
            Width = size * 0.38, Height = size * 0.38, CornerRadius = new CornerRadius(size), Background = Theme.White, BorderBrush = Theme.Bg, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -2),
            Child = Icons.Get("check", size * 0.22, Theme.Black, 3.2),
        };
        g.Children.Add(check);
        return g;
    }

    // ------------------------------------------------------------------ navigation

    public void Go(string id)
    {
        _page?.Leave();
        _pageId = id;
        RenderNav();
        RenderProfile();
        PageBase page = id switch
        {
            "bios" => new BiosPage(),
            "gpu" => new GpuPage(),
            "debloat" => new DebloatPage(),
            "windows" => new CategoryPage("windows"),
            "network" => new CategoryPage("network"),
            "apps" => new CategoryPage("apps"),
            "migulag" => new SoonPage("migulag", Tier.Booster),
            "ai" => new SoonPage("ai", null),
            "cleanup" => new CleanupPage(),
            "logs" => new LogsPage(),
            "settings" => new SettingsPage(this),
            "community" => new CommunityPage(),
            _ => new HomePage(this),
        };
        page.MaxWidth = 1240;
        page.Build();
        page.Pinned.MaxWidth = 1240;
        _pinned.Child = page.Pinned.Children.Count > 0 ? page.Pinned : null;
        _pinned.Visibility = page.Pinned.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _pinned.BorderThickness = new Thickness(0, 0, 0, page.Pinned.Children.Count > 0 ? 1 : 0);
        page.Margin = new Thickness(36, page.Pinned.Children.Count > 0 ? 20 : 26, 36, 40);
        _page = page;
        _scroll.Content = page;
        _scroll.ScrollToTop();
        U.FadeIn(page, 10);
    }
}
