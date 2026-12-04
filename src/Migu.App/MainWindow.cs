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
        FontSize = 13.5;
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
        _root.Background = new RadialGradientBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF)) { Center = new Point(0.75, -0.1), GradientOrigin = new Point(0.75, -0.1), RadiusX = 0.7, RadiusY = 0.6 };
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
            if (u.Status == UpdateStatus.Downloaded) Overlay.Toast(ToastKind.Info, L.T("update.downloaded", ("v", u.Version)), L.T("settings.installRestart"));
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
        if (State.Session != null && page is "home" or "windows" or "debloat" or "gpu" or "cleanup" or "logs" or "settings") Go(page!);
        if (State.Session != null) _ = State.RefreshStatuses();
        _authTimer.Start();
        _updateTimer.Start();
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
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(248) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(Sidebar());
        Grid.SetColumn(_scroll, 1);
        if (_scroll.Parent is Grid old) old.Children.Remove(_scroll);
        g.Children.Add(_scroll);
        _body.Content = g;
        Go(_pageId);
    }

    // ------------------------------------------------------------------ title bar

    UIElement TitleBar()
    {
        var g = new Grid { Background = Theme.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = U.Txt("MIGU TWEAKING UTILITY", 10.5, Theme.Dim, FontWeights.SemiBold);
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
        return new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = g };
    }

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

    static readonly (string Id, string Icon)[] Nav =
    {
        ("home", "home"), ("bios", "bios"), ("gpu", "gpu"), ("debloat", "debloat"), ("windows", "windows"), ("cleanup", "cleanup"),
        ("logs", "logs"), ("settings", "settings"),
    };

    UIElement Sidebar()
    {
        var dock = new DockPanel { LastChildFill = true };
        var brand = U.Row(12, Icons.Logo(42), U.Col(0, U.Txt("Migu", 17, Theme.Text, FontWeights.Bold, font: Theme.Display), U.Txt("TWEAKING UTILITY", 10.5, Theme.Muted, FontWeights.Medium)));
        brand.Margin = new Thickness(8, 4, 8, 22);
        DockPanel.SetDock(brand, Dock.Top);
        dock.Children.Add(brand);
        _profile = new ContentControl();
        DockPanel.SetDock(_profile, Dock.Bottom);
        dock.Children.Add(_profile);
        _nav = new StackPanel();
        dock.Children.Add(_nav);
        RenderNav();
        RenderProfile();
        return new Border
        {
            BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(14, 18, 14, 14),
            Background = new LinearGradientBrush(Color.FromArgb(5, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90),
            Child = dock,
        };
    }

    void RenderNav()
    {
        if (_nav == null) return;
        _nav.Children.Clear();
        for (var i = 0; i < Nav.Length; i++)
        {
            if (i == 6) _nav.Children.Add(new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(10, 10, 10, 10) });
            _nav.Children.Add(NavItem(Nav[i].Id, Nav[i].Icon));
        }
        _nav.Children.Add(new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(10, 10, 10, 10) });
        _nav.Children.Add(NavItem("community", "community"));
    }

    Border NavItem(string id, string icon)
    {
        var active = _pageId == id;
        var fg = active ? Theme.White : Theme.Muted;
        var ic = Icons.Get(icon, 18);
        // The active item's icon glows white.
        if (active) ic.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.White, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.7 };
        var row = U.Row(12, ic, U.Txt(L.T("nav." + id), 13.5, null, FontWeights.Medium));
        var lockTier = id switch { "bios" => State.Catalog?.Features.Bios, _ => null };
        if (lockTier is { } lt && !State.Can(lt)) row.Children.Add(new Border { Margin = new Thickness(8, 0, 0, 0), Child = Icons.Get("lock", 12, Theme.Dim) });
        var b = new Border
        {
            CornerRadius = Theme.RadiusSm, Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand,
            Background = active ? Theme.Surface3 : Theme.Transparent, BorderBrush = active ? Theme.Line2 : Theme.Transparent, BorderThickness = new Thickness(1),
            Child = active
                ? new Grid
                {
                    Children =
                    {
                        // Glowing accent bar on the active item's left edge.
                        new Border
                        {
                            Width = 3, Height = 16, CornerRadius = new CornerRadius(2), Background = Theme.White, HorizontalAlignment = HorizontalAlignment.Left,
                            Margin = new Thickness(-12, 0, 0, 0), Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.White, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.8 },
                        },
                        row,
                    },
                }
                : row,
        };
        TextElement.SetForeground(b, fg);
        b.MouseEnter += (_, _) => { if (_pageId != id) { b.Background = Theme.Hover; TextElement.SetForeground(b, Theme.Text); } };
        b.MouseLeave += (_, _) => { if (_pageId != id) { b.Background = Theme.Transparent; TextElement.SetForeground(b, Theme.Muted); } };
        b.MouseLeftButtonUp += (_, _) => Go(id);
        return b;
    }

    void RenderProfile()
    {
        if (_profile == null || State.Session is not { } s) return;
        var avatar = Avatar(s.User, 36, s.Tier);
        var name = U.Txt(s.User.Display, 13, Theme.Text, FontWeights.SemiBold);
        var badge = U.TierBadge(s.Tier);
        badge.HorizontalAlignment = HorizontalAlignment.Left;
        var verified = U.Row(4, Icons.Get("verified", 12, Theme.Text2), U.Txt(L.T("auth.verifiedDiscord"), 11, Theme.Muted));
        var meta = U.Col(3, name, badge, verified);
        var row = U.Row(11, avatar, meta);
        var rc = Roles.Color(s.Tier);
        var b = new Border
        {
            CornerRadius = Theme.RadiusSm, Padding = new Thickness(10), Cursor = Cursors.Hand, Child = row, ToolTip = L.T("auth.verified"),
            Background = new LinearGradientBrush(Color.FromArgb(0x1A, rc.R, rc.G, rc.B), Color.FromArgb(0x00, rc.R, rc.G, rc.B), 0) { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) },
            BorderBrush = Roles.Brush(s.Tier, 0x45), BorderThickness = new Thickness(1),
        };
        b.MouseLeftButtonUp += (_, _) => Go("settings");
        _profile.Content = b;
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
                Margin = new Thickness(-3), StrokeThickness = size >= 48 ? 2.2 : 1.8,
                Stroke = new LinearGradientBrush(Roles.Light(t), Color.FromArgb(0x90, c.R, c.G, c.B), 45),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = c, BlurRadius = size * 0.35, ShadowDepth = 0, Opacity = 0.55 },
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
            "windows" => new WindowsPage(),
            "cleanup" => new CleanupPage(),
            "logs" => new LogsPage(),
            "settings" => new SettingsPage(this),
            "community" => new CommunityPage(),
            _ => new HomePage(this),
        };
        page.MaxWidth = 1320;
        page.Margin = new Thickness(32, 28, 32, 40);
        page.Build();
        _page = page;
        _scroll.Content = page;
        _scroll.ScrollToTop();
        U.FadeIn(page, 10);
    }
}
