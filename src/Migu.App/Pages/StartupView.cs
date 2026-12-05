using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>
/// Start-up checks shown before the app opens: internet connection, updates, administrator rights and Discord roles.
/// Each check reports its result in a row; only a failed connection or an available update waits for the user.
/// Returns the verified auth state for the main window.
/// </summary>
public sealed class StartupView : Grid
{
    enum Mark { Pending, Running, Ok, Info, Warn, Fail }

    sealed class Step
    {
        public readonly Border Icon = new() { Width = 26, Height = 26 };
        public readonly TextBlock Title = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text };
        public readonly TextBlock Detail = new() { FontSize = 12, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        public readonly StackPanel Extra = new() { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        public readonly Grid Row = new() { Margin = new Thickness(0, 0, 0, 16) };
    }

    static readonly HttpClient Http = CreateHttp();
    static HttpClient CreateHttp() { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(6) }; h.DefaultRequestHeaders.UserAgent.ParseAdd($"MiguTweakingUtility/{AppConfig.Version}"); return h; }

    readonly Step _net, _upd, _adm, _role;
    bool _closing;
    readonly Progress _bar = new(0, height: 3) { Margin = new Thickness(0, 6, 0, 0) };
    readonly TextBlock _status = new() { FontSize = 11.5, Foreground = Theme.Dim, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0), FontFamily = Theme.Mono };

    public StartupView()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x06, 0x06, 0x08));
        Children.Add(new Rectangle
        {
            IsHitTestVisible = false,
            Fill = new RadialGradientBrush
            {
                RadiusX = 0.6, RadiusY = 0.6,
                GradientStops = { new GradientStop(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Colors.Transparent, 1) },
            },
        });

        var col = new StackPanel { Width = 440, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var logo = Icons.Logo(76);
        logo.HorizontalAlignment = HorizontalAlignment.Center;
        var glow = new DropShadowEffect { Color = Colors.White, ShadowDepth = 0, BlurRadius = 24, Opacity = 0.35 };
        logo.Effect = glow;
        if (Theme.Animations)
        {
            var a = new DoubleAnimation(0.2, 0.55, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
            Timeline.SetDesiredFrameRate(a, 30);
            glow.BeginAnimation(DropShadowEffect.OpacityProperty, a);
        }
        col.Children.Add(logo);
        col.Children.Add(new TextBlock
        {
            Text = "Migu Tweaking Utility", FontSize = 24, FontWeight = FontWeights.Bold, FontFamily = Theme.Display, Foreground = Theme.Text,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 26),
            Effect = new DropShadowEffect { Color = Colors.White, ShadowDepth = 0, BlurRadius = 16, Opacity = 0.35 },
        });

        _net = AddStep(col, "wifi", L.T("boot.internet"));
        _upd = AddStep(col, "download", L.T("boot.updates"));
        _adm = AddStep(col, "shield", L.T("boot.admin"));
        _role = AddStep(col, "verified", L.T("boot.roles"));

        col.Children.Add(_bar);
        _status.Text = L.T("boot.starting");
        col.Children.Add(_status);

        var card = new Border
        {
            Padding = new Thickness(34, 30, 34, 24), CornerRadius = new CornerRadius(22), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Background = new LinearGradientBrush(Color.FromArgb(0xF0, 0x11, 0x11, 0x15), Color.FromArgb(0xF5, 0x09, 0x09, 0x0C), 90),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), 90), BorderThickness = new Thickness(1),
            Child = col,
        };
        Children.Add(card);
        U.FadeIn(card, 14);
    }

    Step AddStep(StackPanel parent, string icon, string title)
    {
        var s = new Step();
        s.Row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        s.Row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(Icons.Get(icon, 14, Theme.Text2));
        s.Title.Text = title;
        s.Title.Margin = new Thickness(8, 0, 0, 0);
        head.Children.Add(s.Title);
        var text = new StackPanel { Margin = new Thickness(14, 2, 0, 0), Children = { head, s.Detail, s.Extra } };
        Grid.SetColumn(text, 1);
        s.Row.Children.Add(s.Icon);
        s.Row.Children.Add(text);
        s.Icon.VerticalAlignment = VerticalAlignment.Top;
        Set(s, Mark.Pending, "");
        s.Row.Opacity = 0.45;
        parent.Children.Add(s.Row);
        return s;
    }

    static void Set(Step s, Mark m, string detail, UIElement? extra = null)
    {
        s.Row.Opacity = m == Mark.Pending ? 0.45 : 1;
        s.Detail.Text = detail;
        s.Detail.Foreground = m switch { Mark.Fail => Theme.Err, Mark.Warn => Theme.Warn, Mark.Ok => Theme.Text2, _ => Theme.Muted };
        s.Extra.Children.Clear();
        if (extra != null) s.Extra.Children.Add(extra);
        s.Extra.Visibility = extra == null ? Visibility.Collapsed : Visibility.Visible;

        UIElement inner = m switch
        {
            Mark.Running => new Spinner(14, Theme.White),
            Mark.Ok => Icons.Get("check", 13, Theme.Black, 2.6),
            Mark.Fail => Icons.Get("close", 12, Theme.Err, 2.4),
            Mark.Warn => Icons.Get("warning", 13, Theme.Warn, 2),
            Mark.Info => Icons.Get("info", 13, Theme.Text2, 2),
            _ => new Ellipse { Width = 6, Height = 6, Fill = Theme.Dim },
        };
        ((FrameworkElement)inner).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)inner).VerticalAlignment = VerticalAlignment.Center;
        s.Icon.Child = inner;
        s.Icon.CornerRadius = new CornerRadius(13);
        s.Icon.Background = m == Mark.Ok ? Theme.White : Theme.Surface3;
        s.Icon.BorderBrush = m switch { Mark.Fail => Theme.Err, Mark.Warn => Theme.Warn, Mark.Ok => Theme.White, _ => Theme.Line2 };
        s.Icon.BorderThickness = new Thickness(1);
        s.Icon.Effect = m == Mark.Ok ? new DropShadowEffect { Color = Colors.White, ShadowDepth = 0, BlurRadius = 12, Opacity = 0.55 } : null;
    }

    static StackPanel Buttons(params Btn[] b)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < b.Length; i++) { if (i > 0) b[i].Margin = new Thickness(8, 0, 0, 0); p.Children.Add(b[i]); }
        return p;
    }

    void Progress(int done) => _bar.Value = done / 4.0;

    static Task Beat(int ms = 280) => Task.Delay(Theme.Animations ? ms : 60);

    /// <summary>Runs all checks. Returns null when the app is closing (update install or admin relaunch).</summary>
    public async Task<AuthState?> Run()
    {
        // 1. Internet connection (the Migu server's health endpoint).
        var online = false;
        while (true)
        {
            Set(_net, Mark.Running, L.T("boot.internet.checking"));
            var sw = Stopwatch.StartNew();
            try
            {
                using var r = await Http.GetAsync(AppConfig.BackendUrl + "/healthz");
                online = r.IsSuccessStatusCode;
            }
            catch { online = false; }
            await Beat();
            if (online) { Set(_net, Mark.Ok, L.T("boot.internet.ok", ("ms", sw.ElapsedMilliseconds))); break; }

            var choice = new TaskCompletionSource<bool>();
            var retry = new Btn(L.T("common.retry"), "refresh", BtnKind.Secondary, () => choice.TrySetResult(true));
            var offline = new Btn(L.T("boot.offline"), null, BtnKind.Ghost, () => choice.TrySetResult(false));
            Set(_net, Mark.Fail, L.T("boot.internet.fail"), Api.HasToken ? Buttons(retry, offline) : Buttons(retry));
            if (!await choice.Task) { Set(_net, Mark.Warn, L.T("boot.offlineUsed")); break; }
        }
        Progress(1);

        // 2. Updates. A release build installs a newer build on its own; local builds (Build 0) only offer it.
        if (!online) Set(_upd, Mark.Info, L.T("boot.updates.skipped"));
        else if (!SettingsStore.Current.AutoCheckUpdates) Set(_upd, Mark.Info, L.T("boot.updates.off"));
        else
        {
            Set(_upd, Mark.Running, L.T("boot.updates.checking"));
            // With automatic downloads on, Check() also downloads; show its progress meanwhile.
            void OnProgress(UpdateState s) => Dispatcher.BeginInvoke(() =>
            {
                if (s.Status == UpdateStatus.Downloading) Set(_upd, Mark.Running, L.T("boot.updates.downloading", ("v", s.Version), ("p", s.Percent)));
            });
            Updater.Changed += OnProgress;
            UpdateState u;
            try { u = await Updater.Check(); } finally { Updater.Changed -= OnProgress; }
            await Beat();
            if (u.Status is UpdateStatus.Available or UpdateStatus.Downloading or UpdateStatus.Downloaded)
            {
                if (AppConfig.Build > 0 && await AutoUpdate()) return null;
                if (await AskUpdate()) return null;
            }
            else if (u.Status == UpdateStatus.Error) Set(_upd, Mark.Warn, L.T("boot.updates.failed"));
            else Set(_upd, Mark.Ok, L.T("boot.updates.current", ("v", AppConfig.Version)));
        }
        Progress(2);

        // 3. Administrator rights: never forced; the app asks per action when it needs them.
        Set(_adm, Mark.Running, "");
        await Beat(200);
        var admin = PowerShell.IsAdmin;
        if (admin) Set(_adm, Mark.Ok, L.T("boot.admin.ok"));
        else
        {
            var relaunch = new Btn(L.T("boot.admin.relaunch"), "shield", BtnKind.Ghost, RelaunchAsAdmin);
            Set(_adm, Mark.Info, L.T("boot.admin.limited"), relaunch);
        }
        Progress(3);

        // 4. Discord roles, verified by the server.
        Set(_role, Mark.Running, L.T("boot.roles.checking"));
        var auth = await Auth.Refresh();
        await Beat();
        switch (auth.Status)
        {
            case AuthStatus.SignedIn:
                var who = auth.Session!.User.Display;
                Set(_role, Mark.Ok, L.T("boot.roles.ok", ("name", who)), Roles.Badge(auth.Session.Tier));
                ((FrameworkElement)_role.Extra.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
                break;
            case AuthStatus.NotMember: Set(_role, Mark.Warn, L.T("boot.roles.notMember")); break;
            case AuthStatus.Error: Set(_role, Mark.Warn, L.T("boot.roles.failed") + (auth.Message != null ? ": " + auth.Message : "")); break;
            default: Set(_role, Mark.Info, L.T("boot.roles.signedOut")); break;
        }
        Progress(4);
        _status.Text = L.T("boot.ready");

        // Give a moment to read the results; a bit longer when the admin restart option is offered.
        await Task.Delay(Theme.Animations ? (admin ? 700 : 2000) : 200);
        if (_closing) return null;
        return auth;
    }

    /// <summary>Downloads, verifies and installs the update without asking; returns false (and the user can choose) if that fails.</summary>
    async Task<bool> AutoUpdate()
    {
        var bar = new Progress(0, height: 4) { Width = 250, HorizontalAlignment = HorizontalAlignment.Left };
        void OnChange(UpdateState s) => Dispatcher.BeginInvoke(() =>
        {
            bar.Value = s.Percent / 100.0;
            Set(_upd, Mark.Running, L.T("boot.updates.downloading", ("v", AppConfig.Display(s.Version)), ("p", s.Percent)), bar);
        });
        Updater.Changed += OnChange;
        try
        {
            if (Updater.State.Status != UpdateStatus.Downloaded) await Updater.Download();
            if (Updater.State.Status != UpdateStatus.Downloaded) return false;
            Set(_upd, Mark.Running, L.T("boot.updates.installing", ("v", AppConfig.Display(Updater.State.Version))));
            await Task.Delay(900);
            Updater.Install();
            Application.Current.Shutdown();
            return true;
        }
        catch (Exception e) { Log.Write(LogLevel.Warning, "update", "Automatic update failed", details: e.Message); return false; }
        finally { Updater.Changed -= OnChange; }
    }

    /// <summary>Shows the available update with progress; returns true when the installer was started.</summary>
    async Task<bool> AskUpdate()
    {
        var choice = new TaskCompletionSource<bool>();
        var bar = new Progress(0, height: 4) { Width = 250, HorizontalAlignment = HorizontalAlignment.Left };
        var install = new Btn(L.T("boot.installNow"), "download", BtnKind.Primary);
        var later = new Btn(L.T("boot.later"), null, BtnKind.Ghost, () => choice.TrySetResult(false));
        var extra = new StackPanel { Children = { bar, Buttons(install, later) } };
        ((FrameworkElement)extra.Children[1]).Margin = new Thickness(0, 10, 0, 0);

        void Show(UpdateState u)
        {
            var v = AppConfig.Display(u.Version);
            var text = u.Status switch
            {
                UpdateStatus.Downloading => L.T("boot.updates.downloading", ("v", v), ("p", u.Percent)),
                UpdateStatus.Downloaded => L.T("boot.updates.ready", ("v", v)),
                UpdateStatus.Error => L.T("boot.updates.failed") + (u.Message != null ? ": " + u.Message : ""),
                _ => L.T("boot.updates.available", ("v", v)),
            };
            bar.Value = u.Percent / 100.0;
            bar.Visibility = u.Status is UpdateStatus.Downloading or UpdateStatus.Downloaded ? Visibility.Visible : Visibility.Collapsed;
            install.Busy = u.Status == UpdateStatus.Downloading;
            Set(_upd, u.Status == UpdateStatus.Error ? Mark.Warn : Mark.Info, text, extra);
        }

        void OnChange(UpdateState u) => Dispatcher.BeginInvoke(() => Show(u));
        Updater.Changed += OnChange;
        install.Click += async () =>
        {
            try
            {
                if (Updater.State.Status != UpdateStatus.Downloaded) await Updater.Download();
                if (Updater.State.Status != UpdateStatus.Downloaded) return;
                Updater.Install();
                choice.TrySetResult(true);
            }
            catch (Exception e) { Overlay.Error(e); }
        };
        Show(Updater.State);
        var installed = await choice.Task;
        Updater.Changed -= OnChange;
        if (installed) { Application.Current.Shutdown(); return true; }
        Set(_upd, Mark.Info, L.T("boot.updates.available", ("v", AppConfig.Display(Updater.State.Version))));
        return false;
    }

    void RelaunchAsAdmin()
    {
        try
        {
            var exe = Environment.ProcessPath!;
            Process.Start(new ProcessStartInfo(exe, "--relaunch") { UseShellExecute = true, Verb = "runas" });
            _closing = true;
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception) { /* UAC prompt was cancelled: keep running without admin rights */ }
    }
}
