using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Presets and grouped tweak rows for one category. Re-renders when statuses change.</summary>
public sealed class TweakList : ContentControl
{
    readonly string _category;
    readonly HashSet<string> _open = new();
    string _q = "";

    public TweakList(string category) { _category = category; Focusable = false; Update(); }

    public string Search { set { _q = value.Trim(); Update(); } }

    public void Update() => Content = Render();

    UIElement Render()
    {
        var cat = State.Catalog;
        if (cat == null) return U.Empty("info", L.T("common.loading"));
        bool Match(Tweak t) => _q.Length == 0 || (L.Loc(t.Title) + " " + L.Loc(t.Description)).Contains(_q, StringComparison.OrdinalIgnoreCase);
        var col = new StackPanel();
        void Add(UIElement e) { if (col.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(0, 16, 0, 0); col.Children.Add(e); }

        var all = cat.Tweaks.Where(t => t.Category == _category).ToList();
        if (_q.Length == 0 && all.Count > 0) Add(Stats(all, cat.Groups.Count(g => g.Category == _category && all.Any(t => t.Group == g.Id))));
        var presets = cat.Presets.Where(p => p.Category == _category).ToList();
        if (presets.Count > 0 && _q.Length == 0) Add(Presets(presets));
        var any = false;
        foreach (var g in cat.Groups.Where(g => g.Category == _category))
        {
            var tweaks = cat.Tweaks.Where(t => t.Category == _category && t.Group == g.Id && Match(t)).ToList();
            if (tweaks.Count == 0) continue;
            any = true;
            Add(GroupCard(g, tweaks));
        }
        if (!any) Add(U.Empty("search", L.T("common.noResults")));
        return col;
    }

    static bool TooOld(Tweak t) => t.MinBuild.HasValue && State.System != null && State.System.Build < t.MinBuild;

    /// <summary>Header strip: progress ring, counts and "apply all recommended".</summary>
    UIElement Stats(List<Tweak> all, int groups)
    {
        var usable = all.Where(t => !t.Locked && State.StatusOf(t) != TweakStatus.Unavailable && !TooOld(t)).ToList();
        var applied = usable.Count(t => State.StatusOf(t) == TweakStatus.Applied);
        var rec = usable.Where(t => t.Recommended).ToList();
        var recApplied = rec.Count(t => State.StatusOf(t) == TweakStatus.Applied);
        var pending = rec.Where(t => State.StatusOf(t) is TweakStatus.NotApplied or TweakStatus.Partial).ToList();
        var locked = all.Count(t => t.Locked);
        var pct = usable.Count == 0 ? 0 : (double)applied / usable.Count;

        var ring = Fx.ScoreRing("cat." + _category, pct, 74, $"{Math.Round(pct * 100)}%");
        var head = U.Col(4, U.Txt(L.T("stats.active", ("a", applied), ("n", usable.Count)), 20, Theme.Text, FontWeights.SemiBold, font: Theme.Display),
            U.Txt(L.T("stats.sub", ("n", all.Count), ("g", groups)), 12.5, Theme.Muted));
        head.VerticalAlignment = VerticalAlignment.Center;
        var left = U.Row(18, ring, head);

        UIElement Num(string label, string value, string icon)
        {
            var c = U.Col(3, U.Row(6, Icons.Get(icon, 12, Theme.Muted), U.Txt(label.ToUpperInvariant(), 10.5, Theme.Muted, FontWeights.SemiBold)),
                U.Txt(value, 17, Theme.Text, FontWeights.SemiBold, font: Theme.Display));
            c.VerticalAlignment = VerticalAlignment.Center;
            return c;
        }
        UIElement Div() => new Border { Width = 1, Height = 34, Background = Theme.Line2, VerticalAlignment = VerticalAlignment.Center };

        UIElement action;
        if (pending.Count > 0)
        {
            var b = new Btn(L.T("stats.applyRecommended", ("n", pending.Count)), "zap", BtnKind.Primary) { Busy = pending.Any(p => State.Busy.Contains(p.Id)) };
            b.Effect = Fx.Glow(16, 0.35);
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
        else action = U.Chip(L.T(rec.Count > 0 ? "stats.allRecommended" : "stats.noRecommended"), "checkCircle", Theme.White);

        var right = U.Row(22, Num(L.T("stats.recommended"), $"{recApplied}/{rec.Count}", "star"), Div(), Num(L.T("stats.groups"), groups.ToString(), "layers"), Div(),
            Num(L.T("stats.locked"), locked.ToString(), "lock"), action);
        right.VerticalAlignment = VerticalAlignment.Center;
        return U.Box(U.Split(left, right), Fx.HeroBg(), new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), 16, new Thickness(22, 18, 22, 18));
    }

    UIElement GroupCard(TweakGroup g, List<Tweak> tweaks)
    {
        var pending = tweaks.Where(t => !t.Locked && State.StatusOf(t) is TweakStatus.NotApplied or TweakStatus.Partial).ToList();
        Btn? all = null;
        if (pending.Count > 1)
        {
            all = new Btn(L.T("tweak.applyAll", ("n", pending.Count)), "zap") { Busy = pending.Any(p => State.Busy.Contains(p.Id)) };
            all.Click += async () =>
            {
                if (await Overlay.Confirm(L.T("tweak.applyGroupTitle", ("n", pending.Count)), Overlay.Bullets(pending.Select(t => L.Loc(t.Title))), L.T("tweak.apply")))
                    await State.RunTweaks(true, pending.Select(t => t.Id).ToList());
            };
        }
        var usable = tweaks.Where(t => !t.Locked && State.StatusOf(t) != TweakStatus.Unavailable).ToList();
        var applied = usable.Count(t => State.StatusOf(t) == TweakStatus.Applied);
        var lit = usable.Count > 0 && applied == usable.Count;

        var title = U.Col(3, U.Txt(L.Loc(g.Title), 15, Theme.Text, FontWeights.SemiBold),
            g.Description != null ? U.Txt(L.Loc(g.Description), 12.5, Theme.Muted, wrap: true) : null);
        title.VerticalAlignment = VerticalAlignment.Center;
        var headL = new Grid();
        headL.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headL.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var tile = Fx.GlowTile(Fx.GroupIcon(g.Id), 40, applied > 0);
        tile.Margin = new Thickness(0, 0, 14, 0);
        tile.VerticalAlignment = VerticalAlignment.Top;
        headL.Children.Add(tile);
        Grid.SetColumn(title, 1); headL.Children.Add(title);

        var bar = new Progress(usable.Count == 0 ? 0 : (double)applied / usable.Count, height: 4) { Width = 84, VerticalAlignment = VerticalAlignment.Center };
        if (applied > 0) bar.Effect = Fx.Glow(8, 0.5);
        var meter = U.Row(8, bar, U.Txt($"{applied}/{usable.Count}", 12, lit ? Theme.White : Theme.Muted, FontWeights.SemiBold));
        meter.VerticalAlignment = VerticalAlignment.Center;
        var head = U.Split(headL, meter, all);
        head.Margin = new Thickness(0, 0, 0, 12);

        var rows = new StackPanel();
        rows.Children.Add(head);
        var impacts = Fx.Impacts(g.Id);
        foreach (var t in tweaks)
        {
            rows.Children.Add(new Border { Height = 1, Background = Theme.Line });
            rows.Children.Add(Row(t, impacts));
        }
        var card = U.Box(rows, Theme.Surface, lit ? new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)) : Theme.Line, 16, new Thickness(20, 18, 20, 6));
        return Fx.Lift(card);
    }

    UIElement Row(Tweak t, string[] impacts)
    {
        var status = State.StatusOf(t);
        var busy = State.Busy.Contains(t.Id);
        var tooOld = TooOld(t);
        var open = _open.Contains(t.Id);

        var title = U.Row(7, U.Txt(L.Loc(t.Title), 13.5, t.Locked ? Theme.Text2 : Theme.Text, FontWeights.SemiBold),
            t.Recommended && !t.Locked ? Fx.RecommendedChip() : t.Recommended ? U.Chip(L.T("tweak.recommended"), "star") : null,
            t.Experimental ? U.Chip(L.T("tweak.experimental"), null, Theme.Warn) : null,
            t.Risk != "low" ? U.Chip(L.T("risk." + t.Risk), "shield", t.Risk == "high" ? Theme.Err : Theme.Warn) : null,
            t.RequiresRestart != "none" ? U.Chip(L.T("restartShort." + t.RequiresRestart), "restart") : null);
        var tags = impacts.Length > 0 ? U.Row(6, impacts.Select(k => (UIElement?)Fx.ImpactChip(k)).ToArray()) : null;
        if (tags != null) tags.Margin = new Thickness(0, 5, 0, 0);
        var text = U.Col(3, title, U.Txt(L.Loc(t.Description), 12.5, Theme.Muted, wrap: true), tags);
        text.Margin = new Thickness(0, 0, 16, 0);

        var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        void S(UIElement e) { if (side.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(10, 0, 0, 0); side.Children.Add(e); }
        if (status == TweakStatus.Locked) S(U.LockBadge(t.Tier));
        else
        {
            if (t.Tier != Tier.Member) S(U.TierBadge(t.Tier, true));
            S(U.StatusPill(status));
            var isNv = t.Actions!.Any(a => a["type"]?.ToString() == "nvidia");
            if (status == TweakStatus.Unknown && !busy && isNv) S(U.Txt(L.T("gpu.readFirst"), 12, Theme.Muted));
            else
            {
                var tg = new Toggle(status == TweakStatus.Applied, null, L.Loc(t.Title)) { Busy = busy, IsEnabled = status != TweakStatus.Unavailable && !tooOld };
                tg.Changed += next => Toggle(t, next);
                S(tg);
            }
        }
        var chev = new Btn(null, open ? "chevronDown" : "chevronRight", BtnKind.Ghost) { Padding = new Thickness(5) };
        chev.Click += () => { if (!_open.Remove(t.Id)) _open.Add(t.Id); Update(); };
        S(chev);

        var g = new Grid { Margin = new Thickness(0, 12, 0, 12), Background = Theme.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(text);
        Grid.SetColumn(side, 1); g.Children.Add(side);
        text.Cursor = Cursors.Hand;
        text.MouseLeftButtonUp += (_, _) => { if (!_open.Remove(t.Id)) _open.Add(t.Id); Update(); };
        if (t.Locked) g.Opacity = 0.7;
        UIElement row = g;
        if (t.Recommended && !t.Locked && status != TweakStatus.Applied)
        {
            // A white edge and a faint wash from the left mark recommended tweaks that are still open.
            var edge = new Border { Width = 2, CornerRadius = new CornerRadius(1), Background = Theme.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 12), Effect = Fx.Glow(8, 0.8) };
            row = new Grid
            {
                Margin = new Thickness(-20, 0, -20, 0),
                Background = new LinearGradientBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0),
                Children = { edge, new Border { Padding = new Thickness(20, 0, 20, 0), Child = g } },
            };
        }
        if (!open) return row;

        var details = new Layout(2, 20)
            .Put(U.Col(4, U.Txt(L.T("tweak.whatItDoes"), 11.5, Theme.Muted, FontWeights.SemiBold), U.Txt(L.Loc(t.Description), 12.5, Theme.Text2, wrap: true)), 0, 0)
            .Put(U.Col(4, U.Txt(L.T("tweak.consequences"), 11.5, Theme.Muted, FontWeights.SemiBold), U.Txt(L.Loc(t.Consequences), 12.5, Theme.Text2, wrap: true)), 0, 1);
        var meta = U.Row(16, U.Row(6, Icons.Get("shield", 13, Theme.Muted), U.Muted(L.T("risk." + t.Risk), 12, false)), U.Row(6, Icons.Get("restart", 13, Theme.Muted), U.Muted(L.T("restart." + t.RequiresRestart), 12, false)),
            tooOld ? U.Row(6, Icons.Get("warning", 13, Theme.Warn), U.Txt(L.T("tweak.needsBuild", ("build", t.MinBuild)), 12, Theme.Warn)) : null,
            status == TweakStatus.Partial ? U.Row(6, Icons.Get("info", 13, Theme.Warn), U.Txt(L.T("tweak.partialHint"), 12, Theme.Warn)) : null);
        meta.Margin = new Thickness(0, 12, 0, 0);
        var box = new Border { Background = Theme.Bg2, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = Theme.RadiusSm, Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 12), Child = U.Col(0, details, meta) };
        U.FadeIn(box, 4);
        return U.Col(0, row, box);
    }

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
            var done = ids.Count > 0 && applied == ids.Count;
            UIElement? action = null;
            if (!locked)
            {
                var b = new Btn(done ? L.T("preset.done") : L.T("preset.apply"), null, done ? BtnKind.Ghost : BtnKind.Primary) { Busy = busy, IsEnabled = !done };
                b.Click += () => RunPreset(p, byId);
                action = b;
            }
            var top = U.Split(Fx.GlowTile(Fx.PresetIcon(p.Id), 36, done), p.Tier == Tier.Member ? null : locked ? U.LockBadge(p.Tier) : U.TierBadge(p.Tier, true));
            var foot = U.Col(10, U.Txt(L.T("preset.progress", ("a", applied), ("n", ids.Count > 0 ? ids.Count : p.TweakIds.Count)), 12, Theme.Muted), action);
            var col = U.Col(10, top, U.Txt(L.Loc(p.Title), 14, Theme.Text, FontWeights.SemiBold), new TextBlock { Text = L.Loc(p.Description), FontSize = 12.5, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, Height = 68 }, foot);
            var box = Fx.Lift(U.Box(col, done ? Fx.HeroBg() : Theme.Surface, pad: new Thickness(16)));
            if (locked) box.Opacity = 0.7;
            return (UIElement)box;
        });
        return U.Cols(Math.Min(5, presets.Count), cards, 14);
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
