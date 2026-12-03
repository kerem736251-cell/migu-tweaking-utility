using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

public sealed class HomePage : PageBase
{
    readonly MainWindow _w;
    Region? _hw, _rec, _recent, _ops, _tiers;

    public HomePage(MainWindow w) { _w = w; }

    public override void Build()
    {
        var s = State.Session!;
        var hour = DateTime.Now.Hour;
        var greet = L.T(hour < 12 ? "home.morning" : hour < 18 ? "home.afternoon" : "home.evening");

        // Hero
        var avatar = MainWindow.Avatar(s.User, 60);
        var meta = U.Row(10, U.TierBadge(s.Tier), U.Chip(L.T("auth.verifiedDiscord"), "verified", Theme.Text), U.Muted("@" + s.User.Username, 12, false));
        var left = U.Row(18, avatar, U.Col(4, U.Txt(greet.ToUpperInvariant(), 11, Theme.Muted, FontWeights.SemiBold), U.Txt(L.T("home.welcome", ("name", s.User.Display)), 26, Theme.Text, FontWeights.SemiBold, font: Theme.Display), meta));
        var stats = U.Row(28, Stat(L.T("home.appVersion"), "v" + AppConfig.Version), Stat(L.T("home.library"), State.Catalog?.Version ?? "-"));
        var hero = U.Box(U.Split(left, stats), pad: new Thickness(26, 24, 26, 24));
        hero.Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x16, 0x16, 0x16), System.Windows.Media.Color.FromRgb(0x0C, 0x0C, 0x0C), 0);
        Add(hero);

        _hw = new Region(Hardware);
        Add(_hw);

        // Quick actions
        var quick = new[] { ("bios", "bios"), ("gpu", "gpu"), ("debloat", "debloat"), ("windows", "windows"), ("cleanup", "cleanup") }
            .Select(q => (UIElement)Quick(q.Item1, q.Item2));
        Add(U.Cols(5, quick));

        _rec = new Region(Recommended);
        _recent = new Region(RecentTweaks);
        _ops = new Region(RecentOps);
        _tiers = new Region(TierCards);
        var layout = new Layout(3)
            .Put(_rec, 0, 0, 2)
            .Put(U.Card(L.T("home.community"), "community", U.Col(10, Social.All())), 0, 2)
            .Put(_recent, 1, 0)
            .Put(_ops, 1, 1)
            .Put(Announcements(), 1, 2)
            .Put(Updates(), 2, 0)
            .Put(_tiers, 2, 1, 2);
        Add(layout);

        On(() => State.Changed += Refresh, () => State.Changed -= Refresh);
        On(() => State.SystemChanged += _hw.Update, () => State.SystemChanged -= _hw.Update);
        Action<LogEntry> onLog = _ => Dispatcher.BeginInvoke(_ops.Update);
        On(() => Log.Added += onLog, () => Log.Added -= onLog);
    }

    void Refresh() { _rec?.Update(); _recent?.Update(); _tiers?.Update(); }

    static UIElement Stat(string label, string value) => U.Col(2, U.Txt(label, 11.5, Theme.Muted), U.Txt(value, 15, Theme.Text, FontWeights.SemiBold));

    UIElement Hardware()
    {
        var sys = State.System;
        var gpu = sys?.Nvidia ?? sys?.Gpus.FirstOrDefault();
        return U.Cols(4, new UIElement[]
        {
            HwTile("cpu", L.T("hw.cpu"), sys?.CpuName, sys != null ? L.T("hw.cores", ("c", sys.Cores), ("t", sys.Threads)) : null),
            HwTile("gpu", L.T("hw.gpu"), gpu?.Name, gpu != null ? L.Bytes(gpu.VramBytes) + (gpu.NvidiaDriver != null ? " · " + L.T("hw.driver") + " " + gpu.NvidiaDriver : "") : null),
            HwTile("ram", L.T("hw.ram"), sys != null ? L.Bytes(sys.RamBytes) : null, sys != null ? $"{sys.RamModules} × {L.T("hw.modules")}" + (sys.RamSpeedMhz > 0 ? $" · {sys.RamSpeedMhz} MT/s" : "") : null),
            HwTile("windows", L.T("hw.windows"), sys?.OsCaption, sys != null ? $"{sys.OsDisplayVersion} · Build {sys.Build}.{sys.Ubr}" : null),
        });
    }

    static UIElement HwTile(string icon, string label, string? value, string? sub)
    {
        var v = value != null ? (UIElement)new TextBlock { Text = value, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value } : new Spinner(14) { HorizontalAlignment = HorizontalAlignment.Left };
        var text = U.Col(2, U.Txt(label, 11.5, Theme.Muted), v, sub != null ? U.Txt(sub, 11.5, Theme.Muted) : null);
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var tile = U.IconTile(icon, 38, 18);
        tile.Margin = new Thickness(0, 0, 12, 0);
        g.Children.Add(tile);
        Grid.SetColumn(text, 1); g.Children.Add(text);
        return U.Box(g, pad: new Thickness(14));
    }

    Border Quick(string id, string icon)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tile = U.IconTile(icon, 40, 20);
        tile.Margin = new Thickness(0, 0, 12, 0);
        g.Children.Add(tile);
        var text = U.Col(1, U.Txt(L.T("nav." + id), 13.5, Theme.Text, FontWeights.SemiBold), U.Txt(L.T("quick." + id), 11.5, Theme.Muted));
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1); g.Children.Add(text);
        var arrow = Icons.Get("chevronRight", 16);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(arrow, 2); g.Children.Add(arrow);
        var b = U.Box(g, pad: new Thickness(14));
        b.Cursor = Cursors.Hand;
        TextElement.SetForeground(b, Theme.Dim);
        b.MouseEnter += (_, _) => { b.BorderBrush = Theme.Line3; b.Background = Theme.Surface2; TextElement.SetForeground(b, Theme.White); };
        b.MouseLeave += (_, _) => { b.BorderBrush = Theme.Line; b.Background = Theme.Surface; TextElement.SetForeground(b, Theme.Dim); };
        b.MouseLeftButtonUp += (_, _) => _w.Go(id);
        return b;
    }

    UIElement Recommended()
    {
        var rec = (State.Catalog?.Tweaks ?? new()).Where(t => t.Recommended && !t.Locked && State.StatusOf(t) is TweakStatus.NotApplied or TweakStatus.Partial).Take(5).ToList();
        Btn? all = null;
        if (rec.Count > 0)
        {
            all = new Btn(L.T("home.applyAll"), "zap", BtnKind.Primary) { Busy = rec.Any(r => State.Busy.Contains(r.Id)) };
            all.Click += async () =>
            {
                var ok = await Overlay.Confirm(L.T("home.applyRecommendedTitle", ("n", rec.Count)), Overlay.Bullets(rec.Select(t => $"{L.Loc(t.Title)}: {L.Loc(t.Consequences)}")), L.T("tweak.apply"));
                if (ok) await State.RunTweaks(true, rec.Select(r => r.Id).ToList());
            };
        }
        UIElement body;
        if (State.Detecting && State.Statuses.Count == 0) body = new Spinner(20) { Margin = new Thickness(20) };
        else if (rec.Count == 0) body = U.Empty("checkCircle", L.T("home.allSet"), L.T("home.allSetBody"));
        else body = U.Col(4, rec.Select(t => (UIElement)U.ListRow(t.Category == "gpu" ? "gpu" : t.Category == "debloat" ? "debloat" : "windows", L.Loc(t.Title), L.Loc(t.Description),
            new Btn(L.T("common.view"), null, BtnKind.Ghost, () => _w.Go(t.Category)))).ToArray());
        return U.Card(L.T("home.recommended"), "star", body, all);
    }

    UIElement RecentTweaks()
    {
        var h = HistoryStore.Recent().Take(5).ToList();
        UIElement body = h.Count == 0 ? U.Empty("sliders", L.T("home.noTweaks")) : U.Col(2, h.Select(x =>
        {
            var name = L.Loc(State.Catalog?.Tweaks.FirstOrDefault(t => t.Id == x.Id)?.Title);
            return (UIElement)U.ListRow(x.Action == "apply" ? "check" : "undo", string.IsNullOrEmpty(name) ? x.Id : name,
                L.T(x.Action == "apply" ? "home.applied" : "home.reverted") + " · " + L.FromMs(x.Ts));
        }).ToArray());
        return U.Card(L.T("home.recentTweaks"), "clock", body);
    }

    UIElement RecentOps()
    {
        var logs = Log.ReadAll().Take(6).ToList();
        UIElement body = logs.Count == 0 ? U.Empty("logs", L.T("logs.empty")) : U.Col(2, logs.Select(e =>
            (UIElement)U.ListRow(LogIcon(e.Level), State.LogText(e), L.DateTime(e.Time), iconFg: LogBrush(e.Level))).ToArray());
        return U.Card(L.T("home.recentOps"), "logs", body, new Btn(L.T("common.viewAll"), null, BtnKind.Ghost, () => _w.Go("logs")));
    }

    public static string LogIcon(LogLevel l) => l switch { LogLevel.Success => "check", LogLevel.Error => "error", LogLevel.Warning => "warning", _ => "info" };
    public static System.Windows.Media.Brush LogBrush(LogLevel l) => l switch { LogLevel.Error => Theme.Err, LogLevel.Warning => Theme.Warn, LogLevel.Success => Theme.White, _ => Theme.Text2 };

    public static UIElement NewsItem(string? chip, string date, string? title, string body)
    {
        var top = U.Row(8, chip != null ? U.Chip(chip) : null, U.Muted(date, 11.5, false));
        return U.Col(6, top, title != null ? U.Txt(title, 13.5, Theme.Text, FontWeights.SemiBold, wrap: true) : null, U.Txt(body, 12.5, Theme.Text2, wrap: true));
    }

    static UIElement Announcements()
    {
        var items = Api.Content?.Announcements.Take(3).ToList() ?? new();
        UIElement body = items.Count == 0 ? U.Empty("megaphone", L.T("home.noAnnouncements")) : U.Col(16, items.Select(a => NewsItem(L.T("news." + a.Kind), L.Date(a.Date), L.Loc(a.Title), L.Loc(a.Body))).ToArray());
        return U.Card(L.T("home.announcements"), "megaphone", body);
    }

    static UIElement Updates()
    {
        var items = Api.Content?.Changelog.Take(3).ToList() ?? new();
        UIElement body = items.Count == 0 ? U.Empty("rocket", L.T("home.noUpdates")) : U.Col(16, items.Select(c => NewsItem("v" + c.Version, L.Date(c.Date), null, L.Loc(c.Notes))).ToArray());
        return U.Card(L.T("home.updates"), "rocket", body);
    }

    UIElement TierCards()
    {
        var s = State.Session!;
        var cards = Enum.GetValues<Tier>().Select(tier =>
        {
            var unlocked = State.Can(tier);
            var top = U.Split(U.IconTile(U.TierIcon(tier), 34, 16, unlocked ? Theme.White : Theme.Muted),
                unlocked ? U.Chip(L.T("home.unlocked"), "check", Theme.Text) : U.LockBadge(tier));
            var col = U.Col(8, top, U.Txt(L.Tier(tier), 14, unlocked ? Theme.Text : Theme.Text2, FontWeights.SemiBold), U.Txt(L.T("home.featuresOf." + Tiers.Key(tier)), 12, Theme.Muted, wrap: true),
                U.Txt(L.T("home.tweakCount", ("n", State.Catalog?.Tweaks.Count(x => x.Tier == tier) ?? 0)), 11.5, Theme.Dim));
            var b = U.Box(col, unlocked ? Theme.Surface2 : Theme.Bg2, s.Tier == tier ? Theme.Line3 : Theme.Line, 12, new Thickness(14));
            if (!unlocked) b.Opacity = 0.75;
            return (UIElement)b;
        });
        return U.Card(L.T("home.exclusive"), "crown", U.Cols(2, cards, 10));
    }
}
