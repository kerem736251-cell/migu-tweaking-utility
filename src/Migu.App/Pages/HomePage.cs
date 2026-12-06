using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Dashboard: live load, optimization score, open recommendations, system facts, presets and recent activity.</summary>
public sealed class HomePage : PageBase
{
    readonly MainWindow _w;
    Region? _rec, _ops, _score, _sys, _presets, _goals;
    readonly Sparkline _cpuLine = new() { Height = 52 }, _gpuLine = new() { Height = 52 }, _ramLine = new() { Height = 52 };
    readonly TextBlock _cpuVal = Big(), _gpuVal = Big(), _ramVal = Big(), _ramSub = U.Txt("", Theme.FsSmall, Theme.Muted), _cpuSub = U.Txt("", Theme.FsSmall, Theme.Muted), _gpuSub = U.Txt("", Theme.FsSmall, Theme.Muted);

    public HomePage(MainWindow w) { _w = w; }

    static TextBlock Big()
    {
        var t = U.Txt("–", 26, Theme.White, FontWeights.SemiBold, font: Theme.Display);
        t.Effect = Fx.Glow(12, 0.3);
        return t;
    }

    public override void Build()
    {
        var s = State.Session!;
        var hour = DateTime.Now.Hour;
        var greet = L.T(hour < 12 ? "home.morning" : hour < 18 ? "home.afternoon" : "home.evening");
        var refresh = new Btn(L.T("common.refresh"), "refresh", BtnKind.Ghost) { Busy = State.Detecting };
        refresh.Click += async () => { refresh.Busy = true; await State.RefreshStatuses(); refresh.Busy = false; };

        // Hero: who is signed in, the optimization score and the library version, on a glowing gradient card.
        var avatar = MainWindow.Avatar(s.User, 60, s.Tier);
        var meta = U.Row(10, U.TierBadge(s.Tier), U.Chip(L.T("auth.verifiedDiscord"), "verified", Theme.Text), U.Txt("@" + s.User.Username, 12, Theme.Muted));
        var left = U.Row(18, avatar, U.Col(4, U.Txt(greet.ToUpperInvariant(), Theme.FsLabel, Theme.Muted, FontWeights.SemiBold),
            U.Txt(L.T("home.welcome", ("name", s.User.Display)), 26, Theme.White, FontWeights.SemiBold, font: Theme.Display), meta));
        _score = new Region(Score);
        var divider = new Border { Width = 1, Background = Theme.Line2, Margin = new Thickness(6, 6, 6, 6) };
        var stats = U.Col(12, Stat(L.T("home.appVersion"), "v" + AppConfig.Version), Stat(L.T("home.library"), State.Catalog?.Version ?? "-"));
        stats.VerticalAlignment = VerticalAlignment.Center;
        var hero = U.Box(U.Split(left, _score, divider, stats, refresh), Fx.HeroBg(), Fx.HeroEdge(), pad: new Thickness(26, 22, 26, 22));
        hero.Effect = Fx.Glow(30, 0.06);
        Add(hero);

        // Live load
        Add(U.Cols(3, new UIElement[]
        {
            Metric("cpu", "CPU", _cpuVal, _cpuSub, _cpuLine),
            Metric("gpu", "GPU", _gpuVal, _gpuSub, _gpuLine),
            Metric("ram", L.T("hw.ram"), _ramVal, _ramSub, _ramLine),
        }, 12));
        Action sample = OnSample;
        On(() => Perf.Sampled += sample, () => Perf.Sampled -= sample);
        OnSample();

        // Optimize by goal: one click applies the safe, recommended tweaks for a goal, one click reverts it.
        _goals = new Region(Goals);
        Add(_goals);

        // Quick actions
        var quick = new[] { ("bios", "bios"), ("gpu", "gpu"), ("debloat", "debloat"), ("windows", "windows"), ("cleanup", "cleanup") }
            .Select(q => (UIElement)Quick(q.Item1, q.Item2));
        Add(new Border { Child = U.Cols(5, quick, 12) });

        _rec = new Region(Recommended);
        _sys = new Region(SystemCard);
        _presets = new Region(Presets);
        _ops = new Region(RecentOps);
        Add(new Border
        {
            Child = new Layout(3, 12)
                .Put(_rec, 0, 0, 2)
                .Put(_sys, 0, 2)
                .Put(_presets, 1, 0)
                .Put(_ops, 1, 1)
                .Put(News(), 1, 2),
        });

        On(() => State.Changed += Refresh, () => State.Changed -= Refresh);
        Action sysChanged = () => { _sys.Update(); Names(); };
        On(() => State.SystemChanged += sysChanged, () => State.SystemChanged -= sysChanged);
        Names();
        Action<LogEntry> onLog = _ => Dispatcher.BeginInvoke(_ops.Update);
        On(() => Log.Added += onLog, () => Log.Added -= onLog);
    }

    void Refresh() { _rec?.Update(); _score?.Update(); _presets?.Update(); _goals?.Update(); }

    void Names()
    {
        var sys = State.System;
        _cpuSub.Text = sys?.CpuName ?? "";
        _gpuSub.Text = (sys?.Nvidia ?? sys?.Gpus.FirstOrDefault())?.Name ?? "";
    }

    void OnSample()
    {
        _cpuVal.Text = Perf.Cpu.Count == 0 ? "–" : $"{Perf.Last(Perf.Cpu):0}%";
        _gpuVal.Text = !Perf.GpuAvailable ? "n/a" : Perf.Gpu.Count == 0 ? "–" : $"{Perf.Last(Perf.Gpu):0}%";
        _ramVal.Text = Perf.Ram.Count == 0 ? "–" : $"{Perf.Last(Perf.Ram):0}%";
        _ramSub.Text = Perf.RamTotalGb > 0 ? $"{Perf.RamUsedGb:0.0} / {Perf.RamTotalGb:0} GB" : "";
        _cpuLine.Set(Perf.Cpu);
        _gpuLine.Set(Perf.Gpu);
        _ramLine.Set(Perf.Ram);
    }

    static readonly (string Id, string Icon, string[] Groups)[] GoalDefs =
    {
        ("frames", "rocket", new[] { "gaming", "games", "visuals", "wingfx", "nvdriver", "background", "cpu", "customos" }),
        ("smooth", "layers", new[] { "memory", "storage", "responsiveness", "powersave", "services" }),
        ("input", "mouse", new[] { "input", "latency", "nvsystem" }),
        ("ping", "wifi", new[] { "network", "net-adapter", "net-bufferbloat", "net-dns" }),
        ("clean", "trash", new[] { "privacy", "telemetry", "ads", "edge", "updates", "winprivacy", "taskbar", "start", "explorer" }),
    };

    UIElement Goals()
    {
        var cat = State.Catalog;
        if (cat == null) return new Border();
        var cards = GoalDefs.Select((d, i) =>
        {
            var tweaks = cat.Tweaks.Where(t => d.Groups.Contains(t.Group)).ToList();
            var usable = tweaks.Where(t => !t.Locked && State.StatusOf(t) is not (TweakStatus.Unavailable or TweakStatus.Locked)).ToList();
            var applied = usable.Where(t => State.StatusOf(t) == TweakStatus.Applied).ToList();
            var pending = usable.Where(t => t.Recommended && State.StatusOf(t) is TweakStatus.NotApplied or TweakStatus.Partial).ToList();
            var locked = tweaks.Count(t => t.Locked);
            var busy = tweaks.Any(t => State.Busy.Contains(t.Id));

            var num = U.Txt($"0{i + 1}", 12, Theme.Dim, FontWeights.SemiBold, font: Theme.Mono);
            var head = U.Split(Fx.GlowTile(d.Icon, 36, applied.Count > 0), num);
            var title = U.Txt(L.T($"goal.{d.Id}"), 17, Theme.White, FontWeights.SemiBold, font: Theme.Display);
            var desc = new TextBlock { Text = L.T($"goal.{d.Id}.desc"), FontSize = Theme.FsSmall, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, MinHeight = 51 };
            var tags = new WrapPanel { MinHeight = 58 };
            foreach (var tag in L.T($"goal.{d.Id}.tags").Split('|'))
            {
                var c = U.Chip(tag, null, Theme.Text2, Theme.Transparent, Theme.Line2);
                c.Margin = new Thickness(0, 0, 5, 5);
                tags.Children.Add(c);
            }
            var bar = new Progress(usable.Count == 0 ? 0 : (double)applied.Count / usable.Count, height: 3);
            var count = U.Split(U.Txt(L.T("goal.applied", ("a", applied.Count), ("n", usable.Count)), 11.5, Theme.Muted),
                locked > 0 ? U.Row(4, Icons.Get("lock", 11, Theme.Dim), U.Txt($"{locked}", 11.5, Theme.Dim)) : null);

            var go = new Btn(pending.Count > 0 ? L.T("goal.optimize", ("n", pending.Count)) : L.T("goal.done"), pending.Count > 0 ? "zap" : "check", pending.Count > 0 ? BtnKind.Primary : BtnKind.Ghost)
            { Busy = busy, IsEnabled = pending.Count > 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            go.Click += async () =>
            {
                var body = Overlay.Bullets(pending.Select(t => $"{L.Loc(t.Title)}: {L.Loc(t.Consequences)}"));
                var note = U.Txt(L.T("tweak.backupNote"), 12, Theme.Muted, wrap: true);
                note.Margin = new Thickness(0, 12, 0, 0);
                body.Children.Add(note);
                if (await Overlay.Confirm(L.T("goal.confirm", ("name", L.T($"goal.{d.Id}")), ("n", pending.Count)), body, L.T("tweak.apply")))
                    await State.RunTweaks(true, pending.Select(t => t.Id).ToList());
            };
            var undo = new Btn(null, "restart", BtnKind.Ghost) { ToolTip = L.T("goal.revert"), IsEnabled = applied.Count > 0 && !busy };
            undo.Click += async () =>
            {
                if (await Overlay.Confirm(L.T("goal.revertConfirm", ("name", L.T($"goal.{d.Id}")), ("n", applied.Count)), Overlay.Bullets(applied.Select(t => L.Loc(t.Title))), L.T("tweak.revert")))
                    await State.RunTweaks(false, applied.Select(t => t.Id).ToList());
            };
            var actions = new Grid();
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actions.Children.Add(go);
            undo.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(undo, 1); actions.Children.Add(undo);

            var col = U.Col(10, head, U.Col(4, title, desc), tags, U.Col(6, count, bar), actions);
            return (UIElement)Fx.Lift(U.Box(col, Fx.HeroBg(), Theme.Edge, 16, new Thickness(18, 18, 18, 16)));
        });
        var label = U.Split(U.Col(3, U.Txt(L.T("goal.title"), 21, U.TitleBrush, FontWeights.SemiBold, font: Theme.Display), U.Txt(L.T("goal.sub"), Theme.FsSmall, Theme.Muted)));
        label.Margin = new Thickness(2, 10, 0, 14);
        return U.Col(0, label, U.Cols(5, cards, 12));
    }

    static Border Metric(string icon, string label, TextBlock value, TextBlock sub, Sparkline line)
    {
        sub.MaxWidth = 260;
        sub.HorizontalAlignment = HorizontalAlignment.Left;
        sub.TextTrimming = TextTrimming.CharacterEllipsis;
        var tile = Fx.GlowTile(icon, 34);
        var title = U.Row(10, tile, U.Txt(label.ToUpperInvariant(), Theme.FsLabel, Theme.Text2, FontWeights.SemiBold));
        var live = U.Row(5, new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = Theme.White, Effect = Fx.Glow(8, 0.9) }, U.Txt(L.T("home.live"), 10.5, Theme.Muted));
        var head = U.Split(title, live);
        line.Margin = new Thickness(0, 10, 0, 0);
        value.Margin = new Thickness(0, 6, 0, 0);
        return Fx.Lift(U.Box(U.Col(2, head, value, sub, line), Fx.HeroBg(), Theme.Edge, 16, new Thickness(20, 18, 20, 16)));
    }

    static UIElement Stat(string label, string value) => U.Col(2, U.Txt(label, 11.5, Theme.Muted), U.Txt(value, 15, Theme.Text, FontWeights.SemiBold));

    Border Quick(string id, string icon)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tile = Fx.GlowTile(icon, 38, false);
        tile.Margin = new Thickness(0, 0, 12, 0);
        g.Children.Add(tile);
        var text = U.Col(1, U.Txt(L.T("nav." + id), 13.5, Theme.Text, FontWeights.SemiBold), U.Txt(L.T("quick." + id), 11.5, Theme.Muted));
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1); g.Children.Add(text);
        var arrow = Icons.Get("chevronRight", 15);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(arrow, 2); g.Children.Add(arrow);
        var b = Fx.Lift(U.Box(g, pad: new Thickness(14)));
        b.Cursor = Cursors.Hand;
        TextElement.SetForeground(b, Theme.Dim);
        b.MouseEnter += (_, _) => { b.Background = Theme.Surface2; TextElement.SetForeground(b, Theme.White); tile.BorderBrush = Theme.Line3; };
        b.MouseLeave += (_, _) => { b.Background = Theme.Surface; TextElement.SetForeground(b, Theme.Dim); tile.BorderBrush = Theme.Line2; };
        b.MouseLeftButtonUp += (_, _) => _w.Go(id);
        return b;
    }

    /// <summary>Optimization score: share of the recommended tweaks (usable on this PC with this role) that are applied.</summary>
    UIElement Score()
    {
        var rec = (State.Catalog?.Tweaks ?? new()).Where(t => t.Recommended && !t.Locked && State.StatusOf(t) is not (TweakStatus.Unavailable or TweakStatus.Unknown)).ToList();
        var applied = rec.Count(t => State.StatusOf(t) == TweakStatus.Applied);
        var v = rec.Count == 0 ? 0 : (double)applied / rec.Count;
        var pct = (int)Math.Round(v * 100);
        var ready = State.Statuses.Count > 0;
        var ring = Fx.ScoreRing("home.score", v, 86, ready ? pct.ToString() : "–", L.T("home.scoreOf"));
        var level = !ready ? L.T("home.scoreWait") : L.T(pct >= 80 ? "home.scoreHigh" : pct >= 40 ? "home.scoreMid" : "home.scoreLow");
        var text = U.Col(4, U.Txt(L.T("home.score").ToUpperInvariant(), 10.5, Theme.Muted, FontWeights.SemiBold), U.Txt(level, 17, Theme.White, FontWeights.SemiBold, font: Theme.Display),
            U.Txt(L.T("home.scoreSub", ("a", applied), ("n", rec.Count)), 12, Theme.Muted));
        text.VerticalAlignment = VerticalAlignment.Center;
        return U.Row(16, ring, text);
    }

    UIElement Recommended()
    {
        var rec = (State.Catalog?.Tweaks ?? new()).Where(t => t.Recommended && !t.Locked && State.StatusOf(t) is TweakStatus.NotApplied or TweakStatus.Partial).ToList();
        Btn? all = null;
        if (rec.Count > 0)
        {
            all = new Btn(L.T("home.applyAllN", ("n", rec.Count)), "zap", BtnKind.Primary) { Busy = rec.Any(r => State.Busy.Contains(r.Id)) };
            all.Click += async () =>
            {
                var ok = await Overlay.Confirm(L.T("home.applyRecommendedTitle", ("n", rec.Count)), Overlay.Bullets(rec.Select(t => $"{L.Loc(t.Title)}: {L.Loc(t.Consequences)}")), L.T("tweak.apply"));
                if (ok) await State.RunTweaks(true, rec.Select(r => r.Id).ToList());
            };
        }
        UIElement body;
        if (State.Detecting && State.Statuses.Count == 0) body = new Spinner(18) { Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Left };
        else if (rec.Count == 0) body = U.Empty("checkCircle", L.T("home.allSet"), L.T("home.allSetBody"));
        else
        {
            var list = new StackPanel();
            foreach (var t in rec.Take(7))
            {
                if (list.Children.Count > 0) list.Children.Add(new Border { Height = 1, Background = Theme.Line });
                var cat = U.Txt(L.T("nav." + t.Category), Theme.FsSmall, Theme.Muted);
                cat.Width = 110;
                var name = U.Row(12, Fx.GlowTile(Fx.GroupIcon(t.Group), 30, false), U.Col(1, U.Txt(L.Loc(t.Title), Theme.FsBody, Theme.Text, FontWeights.Medium), U.Txt(L.Loc(t.Description), Theme.FsSmall, Theme.Muted)));
                var go = Icons.Get("chevronRight", 14, Theme.Muted);
                var row = new Border { Padding = new Thickness(4, 8, 4, 8), Cursor = Cursors.Hand, Background = Theme.Transparent, Child = U.Split(name, cat, go) };
                row.MouseEnter += (_, _) => row.Background = Theme.Surface2;
                row.MouseLeave += (_, _) => row.Background = Theme.Transparent;
                row.MouseLeftButtonUp += (_, _) => _w.Go(t.Category);
                list.Children.Add(row);
            }
            if (rec.Count > 7) list.Children.Add(U.Txt(L.T("home.more", ("n", rec.Count - 7)), Theme.FsSmall, Theme.Muted));
            body = list;
        }
        return U.Card(L.T("home.recommended"), "star", body, all);
    }

    UIElement SystemCard()
    {
        var sys = State.System;
        if (sys == null) return U.Card(L.T("home.system"), null, new Spinner(16) { HorizontalAlignment = HorizontalAlignment.Left });
        var gpu = sys.Nvidia ?? sys.Gpus.FirstOrDefault();
        (string, UIElement) R(string k, string v) => (k, U.Txt(v, Theme.FsSmall, Theme.Text, wrap: true));
        var kv = U.Kv(
            R(L.T("hw.cpu"), $"{sys.CpuName}\n{L.T("hw.cores", ("c", sys.Cores), ("t", sys.Threads))}"),
            R(L.T("hw.gpu"), gpu == null ? "-" : $"{gpu.Name}\n{L.Bytes(gpu.VramBytes)}" + (gpu.NvidiaDriver != null ? $" · {L.T("hw.driver")} {gpu.NvidiaDriver}" : "")),
            R(L.T("hw.ram"), $"{L.Bytes(sys.RamBytes)} · {sys.RamModules} × {L.T("hw.modules")}" + (sys.RamSpeedMhz > 0 ? $" · {sys.RamSpeedMhz} MT/s" : "")),
            R(L.T("bios.board"), $"{sys.BoardManufacturer} {sys.BoardProduct}".Trim()),
            R("BIOS", sys.BiosVersion),
            R(L.T("hw.windows"), $"{sys.OsCaption.Replace("Microsoft ", "")}\n{sys.OsDisplayVersion} · Build {sys.Build}.{sys.Ubr}"));
        kv.ColumnDefinitions[0].Width = new GridLength(118);
        return U.Card(L.T("home.system"), "cpu", kv);
    }

    UIElement Presets()
    {
        var cat = State.Catalog;
        if (cat == null) return U.Card(L.T("home.presets"), null, new Spinner(16));
        var byId = cat.Tweaks.ToDictionary(t => t.Id);
        var list = new StackPanel();
        foreach (var p in cat.Presets.Take(6))
        {
            var ids = p.TweakIds.Where(id => byId.TryGetValue(id, out var t) && !t.Locked).ToList();
            var applied = ids.Count(id => State.Statuses.TryGetValue(id, out var st) && st == TweakStatus.Applied);
            var locked = !State.Can(p.Tier);
            UIElement right = locked ? U.LockBadge(p.Tier) : U.Txt($"{applied}/{ids.Count}", Theme.FsSmall, applied == ids.Count && ids.Count > 0 ? Theme.Text : Theme.Muted);
            var name = U.Row(8, Icons.Get(Fx.PresetIcon(p.Id), 14, Theme.Text2), U.Txt(L.Loc(p.Title), Theme.FsBody, Theme.Text));
            var row = new Border { Padding = new Thickness(4, 8, 4, 8), Cursor = Cursors.Hand, Background = Theme.Transparent, Child = U.Split(name, right) };
            row.MouseEnter += (_, _) => row.Background = Theme.Surface2;
            row.MouseLeave += (_, _) => row.Background = Theme.Transparent;
            row.MouseLeftButtonUp += (_, _) => _w.Go(p.Category);
            if (list.Children.Count > 0) list.Children.Add(new Border { Height = 1, Background = Theme.Line });
            list.Children.Add(row);
        }
        return U.Card(L.T("home.presets"), "rocket", list);
    }

    UIElement RecentOps()
    {
        var logs = Log.ReadAll().Take(6).ToList();
        UIElement body = logs.Count == 0 ? U.Empty("logs", L.T("logs.empty")) : U.Col(0, logs.Select(e =>
        {
            var g = U.Split(U.Row(8, Icons.Get(LogIcon(e.Level), 13, LogBrush(e.Level)), U.Txt(State.LogText(e), Theme.FsSmall, Theme.Text2)), U.Txt(Ago(e.Ts), 11, Theme.Dim));
            g.Margin = new Thickness(0, 6, 0, 6);
            return (UIElement)g;
        }).ToArray());
        return U.Card(L.T("home.recentOps"), "logs", body, new Btn(L.T("common.viewAll"), null, BtnKind.Ghost, () => _w.Go("logs")));
    }

    static string Ago(long ms)
    {
        var d = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(ms);
        if (d.TotalMinutes < 1) return L.T("ago.now");
        if (d.TotalHours < 1) return L.T("ago.min", ("n", (int)d.TotalMinutes));
        if (d.TotalDays < 1) return L.T("ago.h", ("n", (int)d.TotalHours));
        return L.FromMs(ms);
    }

    public static string LogIcon(LogLevel l) => l switch { LogLevel.Success => "check", LogLevel.Error => "error", LogLevel.Warning => "warning", _ => "info" };
    public static System.Windows.Media.Brush LogBrush(LogLevel l) => l switch { LogLevel.Error => Theme.Err, LogLevel.Warning => Theme.Warn, LogLevel.Success => Theme.White, _ => Theme.Text2 };

    public static UIElement NewsItem(string? chip, string date, string? title, string body)
    {
        var top = U.Row(8, chip != null ? U.Chip(chip) : null, U.Txt(date, 11, Theme.Muted));
        return U.Col(5, top, title != null ? U.Txt(title, Theme.FsBody, Theme.Text, FontWeights.Medium, wrap: true) : null, U.Txt(body, Theme.FsSmall, Theme.Muted, wrap: true));
    }

    static UIElement News()
    {
        var items = new List<UIElement>();
        foreach (var a in Api.Content?.Announcements.Take(2) ?? Enumerable.Empty<Announcement>())
            items.Add(NewsItem(L.T("news." + a.Kind), L.Date(a.Date), L.Loc(a.Title), L.Loc(a.Body)));
        foreach (var c in Api.Content?.Changelog.Take(2) ?? Enumerable.Empty<ChangelogEntry>())
            items.Add(NewsItem("v" + c.Version, L.Date(c.Date), null, L.Loc(c.Notes)));
        UIElement body = items.Count == 0 ? U.Empty("megaphone", L.T("home.noAnnouncements")) : U.Col(14, items.ToArray());
        return U.Card(L.T("home.news"), "megaphone", body);
    }
}
