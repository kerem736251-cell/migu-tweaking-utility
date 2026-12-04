using System.Windows;
using System.Windows.Controls;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

/// <summary>Scan first, preview exactly what would be deleted, then clean the selected categories.</summary>
public sealed class CleanupPage : PageBase
{
    static readonly (string Id, string Icon, string Group)[] Cats =
    {
        ("userTemp", "folder", "system"), ("winTemp", "folder", "system"), ("wuCache", "download", "system"), ("doCache", "globe", "system"),
        ("crashDumps", "error", "system"), ("winLogs", "logs", "system"),
        ("dxShader", "gpu", "cache"), ("nvShader", "gpu", "cache"), ("amdShader", "gpu", "cache"), ("thumbCache", "eye", "cache"), ("browserCache", "globe", "cache"),
        ("launcherCache", "download", "cache"), ("appCache", "community", "cache"), ("steamShader", "gpu", "cache"),
        ("prefetch", "layers", "deep"), ("gameLogs", "logs", "deep"), ("kernelDumps", "error", "deep"), ("memoryDump", "error", "deep"), ("oldDrivers", "settings", "deep"),
        ("recycleBin", "trash", "personal"),
    };
    /// <summary>Needs administrator rights just to scan, so it is only scanned by Deep Scan, not when the page opens.</summary>
    static readonly HashSet<string> OnDemand = new() { "oldDrivers" };
    static readonly HashSet<string> DefaultSel = new() { "userTemp", "winTemp", "dxShader", "nvShader", "amdShader", "crashDumps" };

    readonly HashSet<string> _sel = new(DefaultSel);
    readonly Dictionary<string, CleanupScan> _scans = new();
    bool _scanning, _cleaning, _dism;
    Region? _main;

    public override void Build()
    {
        _main = new Region(Render);
        Add(_main);
        On(() => State.SystemChanged += _main.Update, () => State.SystemChanged -= _main.Update);
        Scan(Cats.Select(c => c.Id).Where(id => !OnDemand.Contains(id)));
    }

    void Update() => _main?.Update();

    List<string> Selected() => _sel.Where(id => _scans.TryGetValue(id, out var s) && (s.Bytes > 0 || id == "doCache")).ToList();

    UIElement Render()
    {
        var col = new StackPanel();
        void Add(UIElement e) { if (col.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(0, 18, 0, 0); col.Children.Add(e); }
        var sel = Selected();
        var total = sel.Sum(id => _scans[id].Bytes);
        var rescan = new Btn(L.T("cleanup.deepScan"), "search", BtnKind.Secondary) { Busy = _scanning };
        rescan.Click += DeepScan;
        var clean = new Btn(L.T("cleanup.cleanSelected", ("size", L.Bytes(total))), "cleanup", BtnKind.Primary) { Busy = _cleaning, IsEnabled = sel.Count > 0 && !_scanning };
        clean.Click += Clean;
        Add(U.PageHeader("cleanup", L.T("nav.cleanup"), L.T("cleanup.subtitle"), rescan, clean));

        // Total that can be reclaimed without touching personal files.
        var reclaim = _scans.Where(kv => kv.Key != "recycleBin").Sum(kv => kv.Value.Bytes);
        var totalRow = U.Split(
            U.Col(2, new TextBlock { Text = L.Bytes(reclaim), FontSize = 28, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, FontFamily = Theme.Display },
                U.Muted(_scanning ? L.T("cleanup.scanning") : L.T("cleanup.reclaimable", ("n", _scans.Count(kv => kv.Value.Bytes > 0 && kv.Key != "recycleBin"))), 12.5)),
            new Btn(L.T("cleanup.selectAll"), "check", BtnKind.Ghost, () => { foreach (var kv in _scans) if (kv.Key != "recycleBin" && kv.Value.Bytes > 0) _sel.Add(kv.Key); Update(); }) { IsEnabled = !_scanning });
        Add(U.Box(totalRow, Theme.Surface, Theme.Line, 12, new Thickness(18, 14, 18, 14)));

        // Storage + DISM
        var drives = U.Col(12, (State.System?.Drives ?? new()).Select(d =>
        {
            var pct = d.TotalBytes > 0 ? (double)(d.TotalBytes - d.FreeBytes) / d.TotalBytes : 0;
            return (UIElement)U.Col(6, U.Split(U.Txt(d.Name, 13, Theme.Text, FontWeights.SemiBold), U.Muted(L.T("cleanup.free", ("free", L.Bytes(d.FreeBytes)), ("total", L.Bytes(d.TotalBytes))), 12, false)), new Progress(pct, pct > 0.9));
        }).ToArray());
        var dism = new Btn(_dism ? L.T("cleanup.dismRunning") : L.T("common.start"), "layers") { Busy = _dism };
        dism.Click += RunDism;
        var dismRow = U.Split(U.Col(2, U.Txt(L.T("cleanup.dism"), 13, Theme.Text, FontWeights.SemiBold), U.Muted(L.T("cleanup.dismDesc"), 12)), dism);
        var storage = U.Card(L.T("cleanup.storage"), "storage", U.Col(0, drives, U.Divider(), dismRow));

        var recs = Cats.Where(c => c.Group != "personal" && _scans.TryGetValue(c.Id, out var s) && s.Bytes > 200L * 1048576).OrderByDescending(c => _scans[c.Id].Bytes).Take(4).ToList();
        UIElement recBody = recs.Count == 0 ? U.Muted(_scanning ? L.T("cleanup.scanning") : L.T("cleanup.noRecs"))
            : U.Col(2, recs.Select(c => (UIElement)U.ListRow(c.Icon, L.T("cleanup.cat." + c.Id), L.T("cleanup.recText", ("size", L.Bytes(_scans[c.Id].Bytes))),
                _sel.Contains(c.Id) ? U.Chip(L.T("cleanup.selected"), "check") : new Btn(L.T("cleanup.select"), "plus", BtnKind.Ghost, () => { _sel.Add(c.Id); Update(); }))).ToArray());
        Add(new Layout(2).Put(storage, 0, 0).Put(U.Card(L.T("cleanup.recommendations"), "star", recBody), 0, 1));

        foreach (var g in new[] { "system", "cache", "deep", "personal" })
        {
            var items = Cats.Where(c => c.Group == g).Select(c => (UIElement)Item(c.Id, c.Icon));
            Add(U.Card(L.T("cleanup.group." + g), null, U.Cols(g == "personal" ? 2 : 3, items, 12)));
        }
        return col;
    }

    UIElement Item(string id, string icon)
    {
        _scans.TryGetValue(id, out var s);
        var on = _sel.Contains(id);
        var check = new Check(on, null, v => { if (v) _sel.Add(id); else _sel.Remove(id); Update(); });
        var title = U.Row(6, U.Txt(L.T("cleanup.cat." + id), 13, Theme.Text, FontWeights.SemiBold), s?.Admin == true ? Icons.Get("shield", 12, Theme.Muted) : null);
        if (s?.Admin == true) title.ToolTip = L.T("cleanup.adminNote");
        var text = U.Col(2, title, U.Txt(L.T("cleanup.desc." + id), 11.5, Theme.Muted, wrap: true));
        var side = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        if (s == null) side.Children.Add(new Spinner(14));
        else
        {
            side.Children.Add(new TextBlock { Text = L.Bytes(s.Bytes), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = s.Bytes > 0 ? Theme.Text : Theme.Dim, HorizontalAlignment = HorizontalAlignment.Right });
            if (s.Files > 0)
            {
                var pv = new Btn(L.T("cleanup.preview", ("n", s.Files)), null, BtnKind.Ghost) { Padding = new Thickness(6, 3, 6, 4), HorizontalAlignment = HorizontalAlignment.Right };
                pv.Click += () => Preview(s);
                side.Children.Add(pv);
            }
            if (s.Partial) side.Children.Add(new ContentControl { Content = Icons.Get("info", 12, Theme.Muted), ToolTip = L.T("cleanup.partial"), HorizontalAlignment = HorizontalAlignment.Right });
        }
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        check.VerticalAlignment = VerticalAlignment.Top;
        check.Margin = new Thickness(0, 8, 12, 0);
        g.Children.Add(check);
        var tile = U.IconTile(icon, 32, 15);
        tile.Margin = new Thickness(0, 0, 12, 0);
        tile.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(tile, 1); g.Children.Add(tile);
        Grid.SetColumn(text, 2); g.Children.Add(text);
        side.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(side, 3); g.Children.Add(side);
        return U.Box(g, on ? Theme.Surface2 : Theme.Bg2, on ? Theme.Line3 : Theme.Line, 12, new Thickness(14));
    }

    void DeepScan() => Scan(Cats.Select(c => c.Id));

    async void Scan(IEnumerable<string> ids)
    {
        _scanning = true; Update();
        try { foreach (var s in await Cleanup.Scan(ids.ToList())) _scans[s.Id] = s; }
        catch (Exception e) { Overlay.Error(e); }
        finally { _scanning = false; Update(); }
    }

    void Preview(CleanupScan s) => _ = Overlay.Modal(close =>
    {
        var list = new StackPanel();
        foreach (var f in s.Preview)
            list.Children.Add(U.Split(U.Mono(f.Path, 11, Theme.Text2), U.Txt(L.Bytes(f.Bytes), 11.5, Theme.Text, FontWeights.SemiBold)));
        var head = U.Row(12, U.IconTile("eye", 36, 18), U.Txt(L.T("cleanup.previewTitle", ("name", L.T("cleanup.cat." + s.Id))), 16, Theme.Text, FontWeights.SemiBold));
        var close1 = new Btn(L.T("common.close"), null, BtnKind.Secondary, () => close(false)) { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        return U.Col(10, head, U.Muted(L.T("cleanup.previewInfo", ("n", s.Files), ("size", L.Bytes(s.Bytes)), ("shown", s.Preview.Count)), 12),
            U.Mono(string.Join("  ·  ", s.Roots), 11),
            new Border { Background = Theme.Bg2, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = Theme.RadiusSm, Padding = new Thickness(12, 8, 12, 8),
                Child = new ScrollViewer { Content = list, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } },
            close1);
    }, 760);

    async void Clean()
    {
        var sel = Selected();
        if (sel.Count == 0) return;
        var hasBin = sel.Contains("recycleBin");
        var total = sel.Sum(id => _scans[id].Bytes);
        var body = Overlay.Bullets(sel.Select(id => $"{L.T("cleanup.cat." + id)}: {L.Bytes(_scans[id].Bytes)}" + (_scans[id].Files > 0 ? $" · {_scans[id].Files} {L.T("cleanup.files")}" : "")), L.T("cleanup.confirmBody"));
        if (sel.Any(id => _scans[id].Admin)) body.Children.Add(new TextBlock { Text = L.T("cleanup.adminNote"), Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        if (!await Overlay.Confirm(L.T("cleanup.confirmTitle", ("size", L.Bytes(total))), body, L.T("cleanup.clean"), danger: hasBin, requireCheck: hasBin ? L.T("cleanup.binAck") : null)) return;
        _cleaning = true; Update();
        try
        {
            var r = await Cleanup.Clean(sel);
            var freed = r.Sum(x => x.FreedBytes);
            var errs = r.Where(x => x.Error != null).ToList();
            var detail = new[] { L.T("cleanup.doneDetail", ("d", r.Sum(x => x.Deleted)), ("s", r.Sum(x => x.Skipped))) }.Concat(errs.Select(e => $"{L.T("cleanup.cat." + e.Id)}: {e.Error}"));
            Overlay.Toast(errs.Count > 0 ? ToastKind.Warning : ToastKind.Success, L.T("cleanup.done", ("size", L.Bytes(freed))), string.Join("\n", detail));
            foreach (var s in await Cleanup.Scan(sel)) _scans[s.Id] = s;
            await State.LoadSystem(true);
        }
        catch (Exception e) { Overlay.Error(e); }
        finally { _cleaning = false; Update(); }
    }

    async void RunDism()
    {
        if (!await Overlay.Confirm(L.T("cleanup.dismTitle"), L.T("cleanup.dismBody"), L.T("common.start"))) return;
        _dism = true; Update();
        try
        {
            await Cleanup.ComponentCleanup();
            Overlay.Toast(ToastKind.Success, L.T("cleanup.dismDone"));
            await State.LoadSystem(true);
        }
        catch (Exception e) { Overlay.Error(e); }
        finally { _dism = false; Update(); }
    }
}
