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
            if (_status?.Configured == true)
                Add(U.Box(U.Empty("bios", L.T("bios.readFirstTitle"), L.T("bios.readFirstBody"), new Btn(L.T("bios.read"), "refresh", BtnKind.Primary, Read) { Busy = _reading })));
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
        var all = (State.Catalog?.Bios ?? new()).Select(tw =>
        {
            var m = Bios.Match(tw, _dump!);
            var current = m?.Setting.Options.FirstOrDefault(o => o.Current);
            return (Tw: tw, Setting: m?.Setting, Target: m?.Option, Current: current, Applied: m != null && current?.Value == m.Value.Option.Value);
        }).ToList();
        var available = all.Count(m => m.Setting != null);
        var unlocked = all.Count(m => State.Can(m.Tw.Tier));
        // "Apply recommended" only touches recommended, unlocked settings that exist on this board; the rest are picked one by one.
        var pending = all.Where(m => m.Tw.Recommended && m.Setting != null && !m.Applied && State.Can(m.Tw.Tier)).ToList();
        Btn? applyRec = null;
        if (pending.Count > 0)
        {
            applyRec = new Btn(L.T("bios.applyRecommended", ("n", pending.Count)), "zap", BtnKind.Primary) { Busy = _applying };
            applyRec.Click += () => Apply(pending.Select(m => new BiosChange(m.Setting!.Index, m.Target!.Value)).ToList(), pending.Select(m => $"{L.Loc(m.Tw.Title)}: {m.Target!.Label}").ToList());
        }

        var body = new StackPanel();
        var summary = U.Split(
            U.Txt(L.T("bios.summary", ("total", all.Count), ("avail", available), ("unlocked", unlocked)), 12.5, Theme.Muted, wrap: true),
            new Segmented(new[] { ("avail", L.T("bios.filterAvailable")), ("all", L.T("bios.filterAll", ("n", all.Count))) }, id => (id == "avail") == _onlyAvailable, id => { _onlyAvailable = id == "avail"; _main?.Update(); }));
        summary.Margin = new Thickness(0, 0, 0, 8);
        body.Children.Add(summary);

        var groups = (State.Catalog?.BiosGroups ?? new()).Select(g => (g.Id, Title: L.Loc(g.Title))).ToList();
        foreach (var id in all.Select(m => m.Tw.Group ?? "").Distinct().Where(id => groups.All(g => g.Id != id))) groups.Add((id, L.T("bios.sectionOther")));

        foreach (var (gid, gtitle) in groups)
        {
            var items = all.Where(m => (m.Tw.Group ?? "") == gid && (!_onlyAvailable || m.Setting != null)).ToList();
            if (items.Count == 0) continue;
            var applied = items.Count(m => m.Applied);
            var open = _open.Contains(gid);
            var rows = new StackPanel { Visibility = open ? Visibility.Visible : Visibility.Collapsed };
            foreach (var m in items) rows.Children.Add(TweakRow(m.Tw, m.Setting, m.Target, m.Current, m.Applied));

            var chev = new ContentControl { Content = Icons.Get(open ? "chevronDown" : "chevronRight", 14, Theme.Muted), Focusable = false };
            var head = U.Split(U.Row(8, chev, U.Txt(gtitle, 13.5, Theme.Text, FontWeights.SemiBold)),
                U.Txt(L.T("bios.sectionCount", ("n", items.Count), ("applied", applied)), 12, Theme.Muted));
            var headBox = new Border { Child = head, Padding = new Thickness(4, 10, 4, 10), Background = Theme.Transparent, Cursor = System.Windows.Input.Cursors.Hand, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0) };
            headBox.MouseLeftButtonUp += (_, _) =>
            {
                var nowOpen = rows.Visibility != Visibility.Visible;
                rows.Visibility = nowOpen ? Visibility.Visible : Visibility.Collapsed;
                chev.Content = Icons.Get(nowOpen ? "chevronDown" : "chevronRight", 14, Theme.Muted);
                if (nowOpen) _open.Add(gid); else _open.Remove(gid);
            };
            body.Children.Add(headBox);
            body.Children.Add(rows);
        }
        if (_onlyAvailable && available == 0) body.Children.Add(U.Empty("bios", L.T("bios.noneAvailable")));
        return U.Card(L.T("bios.tweaksTitle"), "zap", body, applyRec);
    }

    UIElement TweakRow(BiosTweak tw, BiosSetting? setting, BiosOption? target, BiosOption? current, bool applied)
    {
        var locked = !State.Can(tw.Tier);
        var title = U.Row(7, U.Txt(L.Loc(tw.Title), 13, Theme.Text, FontWeights.SemiBold), tw.Recommended ? U.Chip(L.T("tweak.recommended"), "star") : null);
        var text = U.Col(3, title, U.Txt(L.Loc(tw.Description), 12.5, Theme.Muted, wrap: true), U.Txt(L.T("tweak.consequences") + ": " + L.Loc(tw.Consequences), 12, Theme.Muted, wrap: true),
            setting != null && !locked ? U.Mono($"{setting.Question}: {current?.Label} -> {target?.Label}", 11.5, Theme.Text2) : null);
        UIElement side;
        if (locked) side = U.LockBadge(tw.Tier);
        else if (setting == null) side = U.StatusPill(TweakStatus.Unavailable);
        else
        {
            var b = new Btn(L.T("tweak.apply")) { Busy = _applying, Visibility = applied ? Visibility.Collapsed : Visibility.Visible };
            b.Click += () => Apply(new() { new BiosChange(setting.Index, target!.Value) }, new() { $"{L.Loc(tw.Title)}: {target.Label}" });
            side = U.Row(10, tw.Tier != Tier.Member ? U.TierBadge(tw.Tier, true) : null, U.StatusPill(applied ? TweakStatus.Applied : TweakStatus.NotApplied), b);
        }
        var row = U.Split(text, side);
        row.Margin = new Thickness(26, 10, 4, 10);
        if (locked) row.Opacity = 0.65;
        return row;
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
