using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>BIOS settings through AMI SCEWIN: read, apply recommended settings, raw editor (developer), restore backups.</summary>
public sealed class BiosPage : PageBase
{
    ScewinStatus? _status;
    BiosDump? _dump;
    bool _reading, _applying, _needsRestart;
    string _tab = "tweaks", _q = "";
    readonly Dictionary<int, string> _pending = new();
    Region? _main;

    public override void Build()
    {
        var gate = State.Catalog?.Features.Bios ?? Tier.Vip;
        if (!State.Can(gate))
        {
            Add(U.PageHeader("bios", L.T("nav.bios"), L.T("bios.subtitle")));
            Add(U.LockedPanel(gate, L.T("nav.bios")));
            return;
        }
        _main = new Region(Render);
        Add(_main);
        On(() => State.SystemChanged += Update, () => State.SystemChanged -= Update);
        try { _status = Bios.Status(); _dump = Bios.Cached(); } catch (Exception e) { Overlay.Error(e); }
        _main.Update();
    }

    void Update() => _main?.Update();

    bool RawAllowed => State.Can(State.Catalog?.Features.BiosRawEditor ?? Tier.Developer);

    UIElement Render()
    {
        var col = new StackPanel();
        void Add(UIElement? e) { if (e == null) return; if (col.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(0, 18, 0, 0); col.Children.Add(e); }

        Btn? readBtn = null;
        if (_status?.Configured == true)
        {
            readBtn = new Btn(_dump != null ? L.T("bios.reread") : L.T("bios.read"), "refresh", BtnKind.Primary) { Busy = _reading };
            readBtn.Click += Read;
        }
        Add(U.PageHeader("bios", L.T("nav.bios"), L.T("bios.subtitle"), readBtn));
        if (_needsRestart) Add(U.Callout("restart", L.T("bios.restartTitle"), L.T("bios.restartBody"), warn: true));

        var sys = State.System;
        var ami = Regex.IsMatch(sys?.BiosVendor ?? "", "american megatrends|ami", RegexOptions.IgnoreCase);
        var compat = U.Card(L.T("bios.compat"), "shield", U.Col(14,
            U.Kv(U.KvText(L.T("bios.board"), sys != null ? $"{sys.BoardManufacturer} {sys.BoardProduct}" : "-"), U.KvText(L.T("bios.vendor"), sys?.BiosVendor ?? "-"),
                U.KvText(L.T("bios.version"), sys?.BiosVersion ?? "-"), U.KvText(L.T("bios.engine"), "AMI SCEWIN")),
            U.Callout(ami ? "checkCircle" : "warning", null, ami ? L.T("bios.amiYes") : L.T("bios.amiNo"), warn: !ami)));

        UIElement scewinBody;
        if (_status == null) scewinBody = new Spinner(18);
        else if (_status.Configured)
            scewinBody = U.Col(12, U.Kv(U.KvText(L.T("bios.location"), _status.Dir ?? "", mono: true),
                    U.KvText(L.T("bios.drivers"), _status.Drivers.Count > 0 ? string.Join(", ", _status.Drivers) : L.T("bios.driversMissing")),
                    U.KvText(L.T("bios.lastRead"), _dump != null ? L.DateTime(_dump.ReadAt) : L.T("bios.never")),
                    U.KvText(L.T("bios.settingsFound"), _dump?.Settings.Count.ToString() ?? "-")),
                new Btn(L.T("bios.change"), "folder", BtnKind.Ghost, Choose) { HorizontalAlignment = HorizontalAlignment.Left });
        else
            scewinBody = U.Col(12, U.Muted(L.T("bios.setupBody")), new Btn(L.T("bios.select"), "folder", BtnKind.Primary, Choose) { HorizontalAlignment = HorizontalAlignment.Left });
        Add(new Layout(2).Put(compat, 0, 0).Put(U.Card(L.T("bios.scewin"), "folder", scewinBody), 0, 1));

        if (_dump == null)
        {
            // Without a BIOS read the catalog is still shown, so everyone sees what exists and what their role unlocks.
            if (_status?.Configured == true)
                Add(U.Callout("info", L.T("bios.readFirstTitle"), L.T("bios.readFirstBody"), action: new Btn(L.T("bios.read"), "refresh", BtnKind.Primary, Read) { Busy = _reading }));
            Add(TweaksCard());
            return col;
        }

        var rawTier = State.Catalog?.Features.BiosRawEditor ?? Tier.Developer;
        Add(new Tabs(new (string, string, string?, bool)[]
        {
            ("tweaks", L.T("bios.tabTweaks"), "zap", false), ("all", L.T("bios.tabAll"), "sliders", !RawAllowed), ("backups", L.T("bios.tabBackups"), "undo", false),
        }, _tab, id => { _tab = id; Update(); }));

        Add(_tab switch
        {
            "all" => RawAllowed ? RawEditor() : U.LockedPanel(rawTier, L.T("bios.tabAll")),
            "backups" => Backups(),
            _ => TweaksCard(),
        });
        return col;
    }

    // ------------------------------------------------------------------ recommended settings

    bool _onlyAvailable = true;
    readonly HashSet<string> _open = new();

    UIElement TweaksCard()
    {
        var read = _dump != null;
        var all = (State.Catalog?.Bios ?? new()).Select(tw =>
        {
            var m = read ? Bios.Match(tw, _dump!) : null;
            var current = m?.Setting.Options.FirstOrDefault(o => o.Current);
            return (Tw: tw, Setting: m?.Setting, Target: m?.Option, Current: current, Applied: m != null && current?.Value == m.Value.Option.Value);
        }).ToList();
        var onlyAvail = read && _onlyAvailable;
        var available = all.Count(m => m.Setting != null);
        var unlocked = all.Count(m => State.Can(m.Tw.Tier));
        // "Apply recommended" only touches recommended, unlocked settings that exist on this board; the rest are picked one by one.
        var pending = all.Where(m => m.Tw.Recommended && m.Setting != null && !m.Applied && State.Can(m.Tw.Tier)).ToList();

        var col = new StackPanel();
        // Summary strip
        UIElement Stat(string label, string value) => U.Col(2, U.Txt(label, Theme.FsLabel, Theme.Muted), U.Txt(value, Theme.FsSection, Theme.Text, FontWeights.SemiBold, font: Theme.Display));
        UIElement Div() => new Border { Width = 1, Background = Theme.Line, Margin = new Thickness(0, 2, 0, 2) };
        var stats = U.Row(24, Stat(L.T("bios.statTotal"), all.Count.ToString()), Div(), Stat(L.T("bios.statUnlocked"), unlocked.ToString()), Div(),
            Stat(L.T("bios.statBoard"), read ? available.ToString() : "–"));
        UIElement? action = null;
        if (pending.Count > 0)
        {
            var b = new Btn(L.T("bios.applyRecommended", ("n", pending.Count)), "zap", BtnKind.Primary) { Busy = _applying };
            b.Click += () => Apply(pending.Select(m => new BiosChange(m.Setting!.Index, m.Target!.Value)).ToList(), pending.Select(m => $"{L.Loc(m.Tw.Title)}: {m.Target!.Label}").ToList());
            action = b;
        }
        var right = U.Row(12, read ? new Segmented(new[] { ("avail", L.T("bios.filterAvailable")), ("all", L.T("bios.filterAll", ("n", all.Count))) }, id => (id == "avail") == _onlyAvailable, id => { _onlyAvailable = id == "avail"; _main?.Update(); }) : null, action);
        col.Children.Add(U.Box(U.Split(stats, right), Theme.HeroBg, Theme.Edge, 10, new Thickness(18, 14, 16, 14)));

        var groups = (State.Catalog?.BiosGroups ?? new()).Select(g => (g.Id, Title: L.Loc(g.Title))).ToList();
        foreach (var id in all.Select(m => m.Tw.Group ?? "").Distinct().Where(id => groups.All(g => g.Id != id))) groups.Add((id, L.T("bios.sectionOther")));

        foreach (var (gid, gtitle) in groups)
        {
            var items = all.Where(m => (m.Tw.Group ?? "") == gid && (!onlyAvail || m.Setting != null)).ToList();
            if (items.Count == 0) continue;
            var free = items.Count(m => State.Can(m.Tw.Tier));
            var open = _open.Contains(gid);
            var rows = new StackPanel { Visibility = open ? Visibility.Visible : Visibility.Collapsed };
            foreach (var m in items)
            {
                rows.Children.Add(new Border { Height = 1, Background = Theme.Line });
                rows.Children.Add(TweakRow(m.Tw, m.Setting, m.Target, m.Current, m.Applied, read));
            }
            var chev = new ContentControl { Content = Icons.Get(open ? "chevronDown" : "chevronRight", 14, Theme.Muted), Focusable = false };
            var count = read
                ? L.T("bios.sectionCount", ("n", items.Count), ("applied", items.Count(m => m.Applied)))
                : L.T("bios.sectionFree", ("n", items.Count), ("free", free));
            var head = U.Split(U.Row(12, Fx.GlowTile(BiosIcon(gid), 30, free > 0), U.Txt(gtitle, Theme.FsSection, Theme.Text, FontWeights.SemiBold), U.Txt(count, Theme.FsSmall, Theme.Muted)), chev);
            var headBox = new Border { Child = head, Padding = new Thickness(14, 10, 14, 10), Background = Theme.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
            headBox.MouseLeftButtonUp += (_, _) =>
            {
                var nowOpen = rows.Visibility != Visibility.Visible;
                rows.Visibility = nowOpen ? Visibility.Visible : Visibility.Collapsed;
                chev.Content = Icons.Get(nowOpen ? "chevronDown" : "chevronRight", 14, Theme.Muted);
                if (nowOpen) _open.Add(gid); else _open.Remove(gid);
            };
            var box = Fx.Lift(new Border { Background = Theme.CardBg, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = U.Col(0, headBox, rows), Margin = new Thickness(0, 10, 0, 0) });
            col.Children.Add(box);
        }
        if (onlyAvail && available == 0) col.Children.Add(U.Box(U.Empty("bios", L.T("bios.noneAvailable"))));
        return col;
    }

    static string BiosIcon(string g) => g switch
    {
        "cpu-power" => "power", "cpu-features" or "amd" or "intel" => "cpu", "memory" => "ram", "pcie" => "gpu", "storage" => "storage",
        "usb" => "mouse", "devices" => "sliders", "boot" => "rocket", "virtualization" => "layers", "clocks" => "clock", "debug" => "code", _ => "bios",
    };

    UIElement TweakRow(BiosTweak tw, BiosSetting? setting, BiosOption? target, BiosOption? current, bool applied, bool read)
    {
        var locked = !State.Can(tw.Tier);
        var g = new Grid { MinHeight = 50 };
        foreach (var w in new[] { new GridLength(22), new GridLength(1, GridUnitType.Star), new GridLength(44), new GridLength(170) })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 7, Height = 7, Fill = applied ? Theme.White : Theme.Transparent, Stroke = applied ? null : Theme.Dim, StrokeThickness = 1.2,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
        };
        if (applied) dot.Effect = Fx.Glow(8, 0.9);
        g.Children.Add(dot);
        var name = U.Row(8, U.Txt(L.Loc(tw.Title), Theme.FsBody, locked ? Theme.Text2 : Theme.Text, FontWeights.Medium),
            tw.Recommended ? new Border { BorderBrush = Theme.EdgeHover, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Child = U.Txt(L.T("tweak.recommended"), 10.5, Theme.Text, FontWeights.Medium) } : null);
        var desc = U.Txt(L.Loc(tw.Description), Theme.FsSmall, Theme.Muted);
        desc.ToolTip = L.Loc(tw.Description) + "\n\n" + L.T("tweak.consequences") + ": " + L.Loc(tw.Consequences);
        var text = U.Col(2, name, desc, setting != null && !locked ? U.Mono($"{setting.Question}: {current?.Label} → {target?.Label}", 11, Theme.Text2) : null);
        text.Margin = new Thickness(4, 9, 16, 9);
        text.VerticalAlignment = VerticalAlignment.Center;
        if (locked) text.Opacity = 0.75;
        Grid.SetColumn(text, 1); g.Children.Add(text);
        var role = locked ? U.LockBadge(tw.Tier) : tw.Tier != Tier.Member ? U.TierBadge(tw.Tier, true) : null;
        if (role != null) { role.HorizontalAlignment = HorizontalAlignment.Center; role.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(role, 2); g.Children.Add(role); }
        UIElement side;
        if (locked) side = U.Txt(L.T("bios.lockedFor", ("role", L.Tier(tw.Tier))), Theme.FsSmall, Theme.Muted);
        else if (!read) side = U.Txt(L.T("bios.notRead"), Theme.FsSmall, Theme.Muted);
        else if (setting == null) side = U.Txt(L.T("status.unavailable"), Theme.FsSmall, Theme.Muted);
        else if (applied) side = U.Txt(L.T("status.applied"), Theme.FsSmall, Theme.Text);
        else
        {
            var b = new Btn(L.T("tweak.apply")) { Busy = _applying };
            b.Click += () => Apply(new() { new BiosChange(setting.Index, target!.Value) }, new() { $"{L.Loc(tw.Title)}: {target.Label}" });
            side = b;
        }
        if (side is FrameworkElement sf) { sf.HorizontalAlignment = HorizontalAlignment.Right; sf.VerticalAlignment = VerticalAlignment.Center; sf.Margin = new Thickness(0, 0, 14, 0); }
        Grid.SetColumn(side, 3); g.Children.Add(side);
        return g;
    }

    // ------------------------------------------------------------------ raw editor (developer)

    UIElement RawEditor()
    {
        var applyBtn = new Btn(L.T("bios.applyChanges", ("n", _pending.Count)), null, BtnKind.Primary) { IsEnabled = _pending.Count > 0, Busy = _applying };
        applyBtn.Click += () =>
        {
            var changes = _pending.Select(kv =>
            {
                var s = _dump!.Settings.First(x => x.Index == kv.Key);
                return s.Options.Count > 0 ? new BiosChange(s.Index, kv.Value) : new BiosChange(s.Index, Numeric: kv.Value);
            }).ToList();
            Apply(changes, changes.Select(c =>
            {
                var s = _dump!.Settings.First(x => x.Index == c.Index);
                return $"{s.Question}: {(c.Option != null ? s.Options.FirstOrDefault(o => o.Value == c.Option)?.Label : c.Numeric)}";
            }).ToList());
        };
        var list = new Region(RawList);
        var search = new SearchBox(null, q => { _q = q; list.Update(); }, text: _q);
        return U.Card(L.T("bios.allTitle", ("n", _dump!.Settings.Count)), "sliders", U.Col(14, U.Callout("warning", null, L.T("bios.rawWarning"), warn: true), list), search, applyBtn);

        UIElement RawList()
        {
            var col = new StackPanel();
            foreach (var s in _dump!.Settings.Where(s => _q.Length == 0 || s.Question.Contains(_q, StringComparison.OrdinalIgnoreCase)).Take(300))
            {
                var cur = s.Options.FirstOrDefault(o => o.Current)?.Value ?? s.Numeric ?? "";
                var val = _pending.TryGetValue(s.Index, out var p) ? p : cur;
                void Set(string v)
                {
                    if (v == cur) _pending.Remove(s.Index); else _pending[s.Index] = v;
                    applyBtn.Text = L.T("bios.applyChanges", ("n", _pending.Count));
                    applyBtn.IsEnabled = _pending.Count > 0;
                }
                UIElement editor;
                if (s.Options.Count > 0) editor = new Dropdown<string>(s.Options.Select(o => (o.Value, o.Label)), val, Set, 220);
                else if (s.Numeric != null)
                {
                    var box = new SearchBox("", null, 140, "sliders", val);
                    box.Changed += v => Set(v.Trim());
                    editor = box;
                }
                else editor = U.Muted("-", 12, false);
                var info = U.Col(2, U.Txt(s.Question, 13, Theme.Text, FontWeights.SemiBold), U.Mono($"Token {s.Token} · Offset {s.Offset} · {L.T("bios.default")}: {s.BiosDefault}", 11),
                    string.IsNullOrEmpty(s.Help) ? null : U.Txt(s.Help, 11.5, Theme.Dim, wrap: true));
                var row = U.Split(info, editor);
                row.Margin = new Thickness(0, 8, 0, 8);
                if (col.Children.Count > 0) col.Children.Add(new Border { Height = 1, Background = Theme.Line });
                col.Children.Add(row);
            }
            return col;
        }
    }

    // ------------------------------------------------------------------ backups

    UIElement Backups()
    {
        var col = new StackPanel();
        col.Children.Add(U.Muted(L.T("bios.backupsDesc")));
        foreach (var b in _status?.Backups ?? new())
        {
            var title = b.Original ? L.DateTime(b.Ts) + "  ·  " + L.T("bios.original") : L.DateTime(b.Ts);
            var r = new Btn(L.T("bios.restore"), "undo", BtnKind.Ghost) { Busy = _applying };
            r.Click += () => Restore(b.File);
            var row = U.ListRow(b.Original ? "shield" : "clock", title, b.File, r);
            row.Margin = new Thickness(0, 10, 0, 0);
            col.Children.Add(row);
        }
        return U.Card(L.T("bios.backupsTitle"), "undo", col);
    }

    // ------------------------------------------------------------------ actions

    void Choose()
    {
        var dlg = new OpenFileDialog { Title = "SCEWIN_64.exe", Filter = "SCEWIN_64.exe|SCEWIN_64.exe|*.exe|*.exe", CheckFileExists = true };
        if (dlg.ShowDialog() != true) return;
        try { _status = Bios.SetScewin(dlg.FileName); }
        catch (Exception e) { Overlay.Error(e); }
        Update();
    }

    async void Read()
    {
        _reading = true; Update();
        try
        {
            _dump = await Bios.Read();
            _status = Bios.Status();
            Overlay.Toast(ToastKind.Success, L.T("bios.readOk"));
        }
        catch (Exception e) { Overlay.Error(e, L.T("bios.readFailed")); }
        finally { _reading = false; Update(); }
    }

    async void Apply(List<BiosChange> changes, List<string> names)
    {
        var body = new StackPanel { Children = { Overlay.Bullets(names) } };
        var warn = U.Callout("warning", null, L.T("bios.applyWarning"), warn: true);
        warn.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(warn);
        var note = U.Muted(L.T("bios.backupNote"), 12);
        note.Margin = new Thickness(0, 10, 0, 0);
        body.Children.Add(note);
        if (!await Overlay.Confirm(L.T("bios.applyTitle", ("n", changes.Count)), body, L.T("bios.apply"), danger: true, requireCheck: L.T("bios.ack"))) return;
        _applying = true; Update();
        try
        {
            if (SettingsStore.Current.CreateRestorePoint) { try { await Tweaks.CreateRestorePoint(); } catch { } }
            var r = await Bios.Apply(changes);
            _dump = r.Dump;
            _pending.Clear();
            _needsRestart = true;
            if (r.Ok) Overlay.Toast(ToastKind.Success, L.T("bios.applied", ("n", changes.Count)), L.T("toast.needsReboot"));
            else Overlay.Toast(ToastKind.Error, L.T("bios.notConfirmed"), string.Join(", ", r.Results.Where(x => !x.Ok).Select(x => x.Question)) + (r.Output.Length > 0 ? "\n" + Tail(r.Output) : ""));
            _status = Bios.Status();
        }
        catch (Exception e) { Overlay.Error(e); }
        finally { _applying = false; Update(); }
    }

    async void Restore(string file)
    {
        if (!await Overlay.Confirm(L.T("bios.restoreTitle"), L.T("bios.restoreBody", ("file", file)), L.T("bios.restore"), danger: true, requireCheck: L.T("bios.ack"))) return;
        _applying = true; Update();
        try
        {
            var r = await Bios.Restore(file);
            if (r.Dump != null) _dump = r.Dump;
            _needsRestart = true;
            Overlay.Toast(r.Ok ? ToastKind.Success : ToastKind.Error, r.Ok ? L.T("bios.restored") : L.T("bios.restoreFailed"), r.Ok ? L.T("toast.needsReboot") : Tail(r.Output));
            _status = Bios.Status();
        }
        catch (Exception e) { Overlay.Error(e); }
        finally { _applying = false; Update(); }
    }

    static string Tail(string s) => s.Length > 300 ? s[^300..] : s;
}
