using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>
/// Tweaks of one category as a compact list: a summary line, presets, then one section per group with table-like rows.
/// <see cref="Toolbar"/> (search + filter) is meant to be pinned above the scrolling content by the page.
/// </summary>
public sealed class TweakList : ContentControl
{
    readonly string _category;
    readonly HashSet<string> _open = new();
    string _q = "", _filter = "all", _app = "all";
    /// <summary>App Tuner shows one tab per app (Discord, Chrome …) at the top instead of the status filters.</summary>
    bool AppTabs => _category == "apps";
    readonly Region _filterBar;

    public TweakList(string category)
    {
        _category = category;
        Focusable = false;
        _filterBar = new Region(FilterBar);
        Toolbar = U.Split(_filterBar, new SearchBox(null, q => { _q = q.Trim(); Update(); }, 240));
        Update();
    }

    /// <summary>Filter segments and search box.</summary>
    public FrameworkElement Toolbar { get; }

    public void Update()
    {
        _filterBar.Update();
        Content = Render();
    }

    UIElement FilterBar()
    {
        var all = State.Catalog?.Tweaks.Where(t => t.Category == _category).ToList() ?? new();
        string Label(string id, int n) => $"{L.T("filter." + id)}  {n}";
        if (AppTabs) return AppBar(all);
        return new Segmented(new[]
        {
            ("all", Label("all", all.Count)),
            ("applied", Label("applied", all.Count(t => State.StatusOf(t) == TweakStatus.Applied))),
            ("rec", Label("rec", all.Count(t => t.Recommended))),
            ("locked", Label("locked", all.Count(t => t.Locked))),
        }, id => id == _filter, id => { _filter = id; Update(); }) { HorizontalAlignment = HorizontalAlignment.Left };
    }

    /// <summary>App Tuner: one card per app (icon, name, applied count) so you pick the app instead of scrolling.</summary>
    UIElement AppBar(List<Tweak> all)
    {
        var bar = new WrapPanel { Orientation = Orientation.Horizontal };
        var items = new List<(string Id, string Name, string Icon, List<Tweak> Tweaks)> { ("all", L.T("filter.all"), "sliders", all) };
        foreach (var g in State.Catalog?.Groups.Where(g => g.Category == _category) ?? Enumerable.Empty<TweakGroup>())
        {
            var ts = all.Where(t => t.Group == g.Id).ToList();
            if (ts.Count > 0) items.Add((g.Id, L.Loc(g.Title), Fx.GroupIcon(g.Id), ts));
        }
        foreach (var (id, name, icon, ts) in items)
        {
            var on = id == _app;
            var applied = ts.Count(t => State.StatusOf(t) == TweakStatus.Applied);
            var text = U.Col(1, U.Txt(name, Theme.FsBody, on ? Theme.White : Theme.Text, FontWeights.SemiBold),
                U.Txt($"{applied} / {ts.Count}", Theme.FsSmall, Theme.Muted));
            var card = new Border
            {
                CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(10, 8, 16, 8),
                Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, MinWidth = 130,
                Background = on ? Fx.HeroBg() : Theme.Bg2, BorderBrush = on ? Fx.HeroEdge() : Theme.Line2,
                Child = U.Row(10, Fx.GlowTile(icon, 30, on), text),
            };
            if (on) card.Effect = Fx.Glow(16, 0.25);
            card.MouseEnter += (_, _) => { if (!on) card.Background = Theme.Surface2; };
            card.MouseLeave += (_, _) => { if (!on) card.Background = Theme.Bg2; };
            card.MouseLeftButtonUp += (_, _) => { _app = id; Update(); };
            bar.Children.Add(card);
        }
        return bar;
    }

    bool Keep(Tweak t) =>
        (_q.Length == 0 || (L.Loc(t.Title) + " " + L.Loc(t.Description)).Contains(_q, StringComparison.OrdinalIgnoreCase)) &&
        _filter switch
        {
            "applied" => State.StatusOf(t) == TweakStatus.Applied,
            "rec" => t.Recommended,
            "locked" => t.Locked,
            _ => true,
        };

    UIElement Render()
    {
        var cat = State.Catalog;
        if (cat == null) return U.Empty("info", L.T("common.loading"));
        var col = new StackPanel();
        void Add(UIElement e, double gap = 24) { if (col.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(0, gap, 0, 0); col.Children.Add(e); }

        var all = cat.Tweaks.Where(t => t.Category == _category).ToList();
        if (all.Count == 0) return U.Box(U.Empty("sliders", L.T("tweak.noneYet"), L.T("tweak.noneYetBody")));
        var plain = _q.Length == 0 && _filter == "all" && _app == "all";
        if (plain) Add(Summary(all));
        var presets = cat.Presets.Where(p => p.Category == _category).ToList();
        if (presets.Count > 0 && plain) Add(Presets(presets), 16);
        var any = false;
        foreach (var g in cat.Groups.Where(g => g.Category == _category))
        {
            if (_app != "all" && g.Id != _app) continue;
            var tweaks = all.Where(t => t.Group == g.Id && Keep(t)).ToList();
            if (tweaks.Count == 0) continue;
            any = true;
            Add(Section(g, tweaks), col.Children.Count == 0 ? 0 : 28);
        }
        if (!any) Add(U.Box(U.Empty("search", L.T("common.noResults"))), 0);
        return col;
    }

    static bool TooOld(Tweak t) => t.MinBuild.HasValue && State.System != null && State.System.Build < t.MinBuild;

    // ------------------------------------------------------------------ summary

    /// <summary>One line: progress, recommended count and the "apply recommended" action.</summary>
    UIElement Summary(List<Tweak> all)
    {
        var usable = all.Where(t => !t.Locked && State.StatusOf(t) != TweakStatus.Unavailable && !TooOld(t)).ToList();
        var applied = usable.Count(t => State.StatusOf(t) == TweakStatus.Applied);
        var rec = usable.Where(t => t.Recommended).ToList();
        var recApplied = rec.Count(t => State.StatusOf(t) == TweakStatus.Applied);
        var pending = rec.Where(t => State.StatusOf(t) is TweakStatus.NotApplied or TweakStatus.Partial).ToList();
        var locked = all.Count(t => t.Locked);

        UIElement Stat(string label, string value) => U.Col(2, U.Txt(label, Theme.FsLabel, Theme.Muted), U.Txt(value, Theme.FsSection, Theme.Text, FontWeights.SemiBold, font: Theme.Display));
        UIElement Div() => new Border { Width = 1, Background = Theme.Line, Margin = new Thickness(0, 2, 0, 2) };

        var bar = new Progress(usable.Count == 0 ? 0 : (double)applied / usable.Count, height: 4) { Width = 140, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        var progress = U.Col(2, U.Txt(L.T("stats.progress"), Theme.FsLabel, Theme.Muted),
            U.Row(6, U.Txt($"{applied}", Theme.FsSection, Theme.Text, FontWeights.SemiBold, font: Theme.Display), U.Txt($"/ {usable.Count}", Theme.FsBody, Theme.Muted)), bar);
        var stats = U.Row(24, progress, Div(), Stat(L.T("stats.recommended"), $"{recApplied} / {rec.Count}"), Div(),
            Stat(L.T("stats.locked"), locked == 0 ? "0" : $"{locked}"));

        UIElement action;
        if (pending.Count > 0)
        {
            var b = new Btn(L.T("stats.applyRecommended", ("n", pending.Count)), "zap", BtnKind.Primary) { Busy = pending.Any(p => State.Busy.Contains(p.Id)) };
            b.Click += async () =>
            {
                var body = Overlay.Bullets(pending.Select(t => $"{L.Loc(t.Title)}: {L.Loc(t.Consequences)}"));
                var note = U.Txt(L.T("tweak.backupNote"), 12, Theme.Muted, wrap: true);
                note.Margin = new Thickness(0, 12, 0, 0);
                body.Children.Add(note);
                if (await Overlay.Confirm(L.T("stats.applyRecommendedTitle", ("n", pending.Count)), body, L.T("tweak.apply")))
                    await State.RunTweaks(true, pending.Select(t => t.Id).ToList());
            };
            action = b;
        }
        else action = U.Row(6, Icons.Get("check", 13, Theme.Text2), U.Txt(L.T(rec.Count > 0 ? "stats.allRecommended" : "stats.noRecommended"), Theme.FsSmall, Theme.Text2));
        var box = U.Box(U.Split(U.Row(16, Fx.ScoreRing("cat." + _category, usable.Count == 0 ? 0 : (double)applied / usable.Count, 52, usable.Count == 0 ? "–" : $"{(int)Math.Round(100.0 * applied / usable.Count)}"), stats), action), Fx.HeroBg(), Fx.HeroEdge(), 14, new Thickness(18, 14, 18, 14));
        box.Effect = Fx.Glow(26, 0.05);
        return box;
    }

    // ------------------------------------------------------------------ groups

    UIElement Section(TweakGroup g, List<Tweak> tweaks)
    {
        var usable = tweaks.Where(t => !t.Locked && State.StatusOf(t) != TweakStatus.Unavailable && !TooOld(t)).ToList();
        var applied = usable.Count(t => State.StatusOf(t) == TweakStatus.Applied);
        var pending = usable.Where(t => State.StatusOf(t) is TweakStatus.NotApplied or TweakStatus.Partial).ToList();
        Btn? all = null;
        if (pending.Count > 1)
        {
            all = new Btn(L.T("tweak.applyAll", ("n", pending.Count)), null, BtnKind.Ghost) { Busy = pending.Any(p => State.Busy.Contains(p.Id)) };
            all.Click += async () =>
            {
                if (await Overlay.Confirm(L.T("tweak.applyGroupTitle", ("n", pending.Count)), Overlay.Bullets(pending.Select(t => L.Loc(t.Title))), L.T("tweak.apply")))
                    await State.RunTweaks(true, pending.Select(t => t.Id).ToList());
            };
        }
        var done = usable.Count > 0 && applied == usable.Count;
        var count = U.Chip($"{applied}/{usable.Count}", done ? "check" : null, done ? Theme.White : Theme.Text2, done ? Theme.Surface4 : Theme.Surface3, done ? Theme.Line3 : Theme.Line2);
        var title = U.Row(10, U.Txt(L.Loc(g.Title), Theme.FsSection + 1, Theme.White, FontWeights.SemiBold, font: Theme.Display), count);
        var text = U.Col(3, title, g.Description != null ? U.Txt(L.Loc(g.Description), Theme.FsSmall, Theme.Muted) : null);
        text.VerticalAlignment = VerticalAlignment.Center;
        var head = U.Split(U.Row(14, Fx.GlowTile(Fx.GroupIcon(g.Id), 38, applied > 0), text), all);
        head.Margin = new Thickness(2, 0, 0, 12);

        var rows = new StackPanel();
        var impacts = Fx.Impacts(g.Id);
        foreach (var t in tweaks)
        {
            if (rows.Children.Count > 0) rows.Children.Add(new Border { Height = 1, Background = Theme.Line });
            rows.Children.Add(Row(t, impacts));
        }
        var box = new Border { Background = Fx.HeroBg(), BorderBrush = Theme.Line2, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = rows } };
        return U.Col(0, head, box);
    }

    UIElement Row(Tweak t, string[] impacts)
    {
        var status = State.StatusOf(t);
        var busy = State.Busy.Contains(t.Id);
        var tooOld = TooOld(t);
        var open = _open.Contains(t.Id);
        void Flip() { if (!_open.Remove(t.Id)) _open.Add(t.Id); Update(); }

        // [dot] [name + one-line description] [impact] [role] [state + toggle] [chevron]
        var g = new Grid { MinHeight = 56 };
        foreach (var w in new[] { new GridLength(22), new GridLength(1, GridUnitType.Star), new GridLength(170), new GridLength(44), new GridLength(124), new GridLength(34) })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });

        var dotFill = status switch { TweakStatus.Applied => Theme.White, TweakStatus.Partial => Theme.Warn, _ => Theme.Transparent };
        var dot = new Ellipse { Width = 7, Height = 7, Fill = dotFill, Stroke = status == TweakStatus.Applied ? null : Theme.Dim, StrokeThickness = 1.2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = L.T("status." + StatusKey(status)) };
        if (status == TweakStatus.Applied) dot.Effect = Fx.Glow(8, 0.9);
        g.Children.Add(dot);

        var name = U.Row(8, U.Txt(L.Loc(t.Title), Theme.FsBody, t.Locked ? Theme.Text2 : Theme.Text, FontWeights.Medium),
            t.Recommended ? Fx.RecommendedChip() : null,
            t.Experimental ? InlineTag(L.T("tweak.experimental"), false, Theme.Warn) : null,
            t.Risk != "low" ? InlineTag(L.T("risk." + t.Risk), false, t.Risk == "high" ? Theme.Err : Theme.Warn) : null);
        var desc = U.Txt(L.Loc(t.Description), Theme.FsSmall, Theme.Muted);
        desc.ToolTip = L.Loc(t.Description);
        var text = U.Col(2, name, desc);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Margin = new Thickness(4, 9, 16, 9);
        Grid.SetColumn(text, 1); g.Children.Add(text);

        var imp = U.Row(4, impacts.Select(k => (UIElement?)Fx.ImpactChip(k)).ToArray());
        imp.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(imp, 2); g.Children.Add(imp);

        UIElement? role = status == TweakStatus.Locked ? U.LockBadge(t.Tier) : t.Tier != Tier.Member ? U.TierBadge(t.Tier, true) : null;
        if (role is FrameworkElement rf) { rf.HorizontalAlignment = HorizontalAlignment.Center; rf.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(rf, 3); g.Children.Add(rf); }

        UIElement? control = null;
        if (status != TweakStatus.Locked)
        {
            var isNv = t.Actions!.Any(a => a["type"]?.ToString() == "nvidia");
            if (status == TweakStatus.Unknown && !busy && isNv) control = U.Txt(L.T("gpu.readFirst"), Theme.FsSmall, Theme.Muted);
            else
            {
                var tg = new Toggle(status == TweakStatus.Applied, null, L.Loc(t.Title)) { Busy = busy, IsEnabled = status != TweakStatus.Unavailable && !tooOld };
                tg.Changed += next => Toggle(t, next);
                var label = U.Txt(L.T("status." + StatusKey(status)), Theme.FsSmall, status == TweakStatus.Applied ? Theme.Text : Theme.Muted);
                label.Width = 74;
                label.TextAlignment = TextAlignment.Right;
                control = U.Row(10, label, tg);
            }
        }
        if (control is FrameworkElement cf) { cf.HorizontalAlignment = HorizontalAlignment.Right; cf.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(cf, 4); g.Children.Add(cf); }

        var chev = Icons.Get(open ? "chevronDown" : "chevronRight", 14, Theme.Muted);
        chev.HorizontalAlignment = HorizontalAlignment.Center;
        chev.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(chev, 5); g.Children.Add(chev);

        var accent = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 10), CornerRadius = new CornerRadius(1), Background = Theme.White, Opacity = open ? 1 : 0, Effect = Fx.Glow(8, 0.8) };
        Grid.SetColumnSpan(accent, 6); g.Children.Add(accent);
        var row = new Border { Background = open ? Theme.Surface2 : Theme.Transparent, Child = g, Cursor = Cursors.Hand, Padding = new Thickness(0, 0, 6, 0) };
        row.MouseEnter += (_, _) => { if (!open) { row.Background = Theme.Surface2; accent.Opacity = 0.6; } };
        row.MouseLeave += (_, _) => { if (!open) { row.Background = Theme.Transparent; accent.Opacity = 0; } };
        row.MouseLeftButtonUp += (_, _) => Flip();
        if (t.Locked) text.Opacity = 0.75;
        if (!open) return row;

        var details = new Layout(3, 24)
            .Put(Detail(L.T("tweak.whatItDoes"), L.Loc(t.Description)), 0, 0)
            .Put(Detail(L.T("tweak.consequences"), L.Loc(t.Consequences)), 0, 1)
            .Put(U.Col(6, U.Txt(L.T("tweak.details").ToUpperInvariant(), Theme.FsLabel, Theme.Muted, FontWeights.SemiBold),
                Meta("shield", L.T("risk." + t.Risk)), Meta("restart", L.T("restart." + t.RequiresRestart)),
                tooOld ? Meta("warning", L.T("tweak.needsBuild", ("build", t.MinBuild)), Theme.Warn) : null,
                status == TweakStatus.Partial ? Meta("info", L.T("tweak.partialHint"), Theme.Warn) : null), 0, 2);
        var box = new Border { Background = Theme.Surface2, Padding = new Thickness(34, 4, 24, 16), Child = details };
        U.FadeIn(box, 3);
        return U.Col(0, row, box);
    }

    static UIElement Detail(string label, string body) =>
        U.Col(5, U.Txt(label.ToUpperInvariant(), Theme.FsLabel, Theme.Muted, FontWeights.SemiBold), U.Txt(body, Theme.FsSmall, Theme.Text2, wrap: true));

    static UIElement Meta(string icon, string text, Brush? fg = null) =>
        U.Row(6, Icons.Get(icon, 12, fg ?? Theme.Muted), U.Txt(text, Theme.FsSmall, fg ?? Theme.Text2, wrap: true));

    static string StatusKey(TweakStatus s) => s switch
    {
        TweakStatus.Applied => "applied", TweakStatus.NotApplied => "not_applied", TweakStatus.Partial => "partial",
        TweakStatus.Unavailable => "unavailable", TweakStatus.Locked => "locked", _ => "unknown",
    };

    /// <summary>Small inline tag next to a tweak name.</summary>
    static Border InlineTag(string text, bool strong, Brush? fg = null) => new()
    {
        BorderBrush = strong ? Theme.Line3 : Theme.Transparent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
        Padding = new Thickness(5, 0, 5, 1), VerticalAlignment = VerticalAlignment.Center,
        Child = U.Txt(text, 10.5, fg ?? (strong ? Theme.Text : Theme.Muted), FontWeights.Medium),
    };

    static async void Toggle(Tweak t, bool next)
    {
        var confirmFirst = SettingsStore.Current.ConfirmActions || t.Risk != "low" || t.RequiresRestart == "reboot";
        if (confirmFirst)
        {
            var body = new StackPanel();
            body.Children.Add(U.Txt(L.Loc(t.Description), 13, Theme.Text2, wrap: true));
            if (next) { var c = U.Callout("warning", L.T("tweak.consequences"), L.Loc(t.Consequences), warn: true); c.Margin = new Thickness(0, 12, 0, 0); body.Children.Add(c); }
            if (t.RequiresRestart != "none") { var c = U.Callout("restart", null, L.T("restart." + t.RequiresRestart)); c.Margin = new Thickness(0, 10, 0, 0); body.Children.Add(c); }
            var note = U.Txt(next ? L.T("tweak.backupNote") : L.T("tweak.revertNote"), 12, Theme.Muted, wrap: true);
            note.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(note);
            var ok = await Overlay.Confirm(next ? L.T("tweak.confirmApply", ("name", L.Loc(t.Title))) : L.T("tweak.confirmRevert", ("name", L.Loc(t.Title))), body,
                next ? L.T("tweak.apply") : L.T("tweak.revert"), danger: next && t.Risk == "high", requireCheck: next && t.Risk == "high" ? L.T("tweak.highRiskAck") : null);
            if (!ok) return;
        }
        await State.RunTweaks(next, new[] { t.Id });
    }

    // ------------------------------------------------------------------ presets

    UIElement Presets(List<Preset> presets)
    {
        var cat = State.Catalog!;
        var byId = cat.Tweaks.ToDictionary(t => t.Id);
        var cards = presets.Select(p =>
        {
            var locked = !State.Can(p.Tier);
            var ids = p.TweakIds.Where(id => byId.TryGetValue(id, out var t) && !t.Locked).ToList();
            var applied = ids.Count(id => State.Statuses.TryGetValue(id, out var s) && s == TweakStatus.Applied);
            var busy = ids.Any(State.Busy.Contains);
            var total = ids.Count > 0 ? ids.Count : p.TweakIds.Count;
            var done = ids.Count > 0 && applied == ids.Count;

            var head = U.Split(U.Row(10, Fx.GlowTile(Fx.PresetIcon(p.Id), 32, done), U.Txt(L.Loc(p.Title), 13.5, Theme.White, FontWeights.SemiBold)),
                p.Tier == Tier.Member ? null : locked ? U.LockBadge(p.Tier) : U.TierBadge(p.Tier, true));
            var desc = new TextBlock { Text = L.Loc(p.Description), FontSize = Theme.FsSmall, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, Height = 34, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = L.Loc(p.Description) };
            var bar = new Progress(total == 0 ? 0 : (double)applied / total, height: 3) { VerticalAlignment = VerticalAlignment.Center };
            var count = U.Txt($"{applied}/{total}", Theme.FsSmall, Theme.Muted);
            var foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.Children.Add(bar);
            count.Margin = new Thickness(10, 0, 10, 0);
            Grid.SetColumn(count, 1); foot.Children.Add(count);
            if (!locked)
            {
                var b = new Btn(done ? L.T("preset.done") : L.T("preset.apply"), done ? "check" : "zap", done ? BtnKind.Ghost : BtnKind.Primary) { Busy = busy, IsEnabled = !done };
                b.Click += () => RunPreset(p, byId);
                Grid.SetColumn(b, 2); foot.Children.Add(b);
            }
            var box = Fx.Lift(U.Box(U.Col(10, head, desc, foot), Fx.HeroBg(), Theme.Line2, 14, new Thickness(16, 14, 14, 14)));
            if (locked) box.Opacity = 0.7;
            return (UIElement)box;
        });
        return U.Cols(Math.Min(presets.Count <= 4 ? 4 : 3, presets.Count), cards, 12);
    }

    static async void RunPreset(Preset p, Dictionary<string, Tweak> byId)
    {
        var tweaks = p.TweakIds.Select(id => byId.GetValueOrDefault(id)).Where(t => t != null && !t.Locked && State.StatusOf(t) is not (TweakStatus.Applied or TweakStatus.Unavailable)).Select(t => t!).ToList();
        if (tweaks.Count == 0) return;
        var body = Overlay.Bullets(tweaks.Select(t => $"{L.Loc(t.Title)}: {L.Loc(t.Consequences)}"), L.Loc(p.Description));
        if (await Overlay.Confirm(L.T("preset.confirm", ("name", L.Loc(p.Title))), body, L.T("preset.apply")))
            await State.RunTweaks(true, tweaks.Select(t => t.Id).ToList());
    }
}
