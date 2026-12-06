using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

public sealed class GpuPage : PageBase
{
    string _tab = "tweaks";
    List<NvidiaLive>? _live;
    bool _liveLoaded;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    public override void Build()
    {
        Pin(U.PageHeader("gpu", L.T("nav.gpu"), L.T("gpu.subtitle")));
        var overview = new Region(Overview);
        Add(overview);
        _timer.Tick += async (_, _) => { _live = await Gpu.NvidiaSmi(); _liveLoaded = true; overview.Update(); };
        On(() => _timer.Start(), () => _timer.Stop());
        _ = Task.Run(async () => { var l = await Gpu.NvidiaSmi(); Dispatcher.Invoke(() => { _live = l; _liveLoaded = true; overview.Update(); }); });
        On(() => State.SystemChanged += overview.Update, () => State.SystemChanged -= overview.Update);

        if (State.System is { } sys && sys.Nvidia == null)
            Add(U.Callout("warning", L.T("gpu.noNvidia"), L.T("gpu.noNvidiaBody"), warn: true));

        var driverTier = State.Catalog?.Features.DriverLibrary ?? Tier.Member;
        var list = new TweakList("gpu");
        On(() => State.Changed += list.Update, () => State.Changed -= list.Update);
        Region? body = null, tabs = null;
        tabs = new Region(() => new Tabs(new (string, string, string?, bool)[]
        {
            ("tweaks", L.T("gpu.tabTweaks"), null, false), ("drivers", L.T("gpu.tabDrivers"), null, !State.Can(driverTier)),
        }, _tab, id => { _tab = id; tabs!.Update(); body!.Update(); }));
        Pin(tabs);
        body = new Region(() => _tab == "drivers"
            ? (State.Can(driverTier) ? new DriverLibrary() : U.LockedPanel(driverTier, L.T("gpu.tabDrivers")))
            : U.Col(16, NpiPanel(), DetachTb(list.Toolbar), Detach(list)));
        Add(body);
    }

    /// <summary>The tweak list is kept across tab switches; remove it from the previous panel before re-adding it.</summary>
    static UIElement DetachTb(FrameworkElement e)
    {
        if (e.Parent is Panel p) p.Children.Remove(e);
        return e;
    }

    static UIElement Detach(FrameworkElement e)
    {
        if (e.Parent is Panel p) p.Children.Remove(e);
        return e;
    }

    UIElement? Overview()
    {
        var g = _live?.FirstOrDefault();
        var sys = State.System?.Nvidia;
        if (g == null && sys == null) return null;
        var head = U.Row(16, U.IconTile("gpu", 54, 26), U.Col(3, U.Txt(L.T("gpu.detected").ToUpperInvariant(), 11, Theme.Muted, FontWeights.SemiBold),
            U.Txt(g?.Name ?? sys?.Name ?? "", 20, Theme.Text, FontWeights.SemiBold, font: Theme.Display),
            U.Muted($"{L.T("hw.driver")} {g?.Driver ?? sys?.NvidiaDriver ?? "-"} · {sys?.DriverVersion}", 12, false)));
        string F(double v, string unit) => v.ToString("0", CultureInfo.InvariantCulture) + " " + unit;
        var specs = U.Cols(6, new[]
        {
            Spec(L.T("gpu.vram"), g != null ? F(g.MemoryTotalMb / 1024, "GB") : sys != null ? L.Bytes(sys.VramBytes) : "-"),
            Spec(L.T("gpu.coreClock"), g != null ? F(g.MaxGraphicsMhz, "MHz") : "-"),
            Spec(L.T("gpu.memClock"), g != null ? F(g.MaxMemoryMhz, "MHz") : "-"),
            Spec(L.T("gpu.pcie"), g != null ? $"Gen {g.PcieGen} x{g.PcieWidth}" : "-"),
            Spec(L.T("gpu.temp"), g != null ? F(g.TemperatureC, "°C") : "-"),
            Spec(L.T("gpu.power"), g != null ? $"{g.PowerDrawW:0} / {g.PowerLimitW:0} W" : "-"),
        }, 10);
        specs.Margin = new Thickness(-5, 18, -5, -5);
        var col = U.Col(0, head, specs);
        if (_liveLoaded && _live == null) col.Children.Add(new TextBlock { Text = L.T("gpu.noSmi"), Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 12, 0, 0) });
        return U.Box(col, pad: new Thickness(22));
    }

    static UIElement Spec(string label, string value) =>
        U.Box(U.Col(3, U.Txt(label, 11.5, Theme.Muted), U.Txt(value, 15, Theme.Text, FontWeights.SemiBold)), Theme.Bg2, Theme.Line, 10, new Thickness(12, 10, 12, 10));

    UIElement? NpiPanel()
    {
        var hasNv = State.Catalog?.Tweaks.Any(x => x.Category == "gpu" && x.Actions?.Any(a => a["type"]?.ToString() == "nvidia") == true) ?? false;
        if (!hasNv) return null;
        var installed = Gpu.NpiInstalled;
        var state = Gpu.CachedState();
        var btn = new Btn(installed ? L.T("gpu.readProfile") : L.T("gpu.installNpi"), installed ? "refresh" : "download");
        Region? r = null;
        btn.Click += async () =>
        {
            btn.Busy = true;
            try
            {
                await Gpu.RefreshState();
                await State.RefreshStatuses();
                Overlay.Toast(ToastKind.Success, L.T("gpu.profileRead"));
            }
            catch (Exception e) { Overlay.Error(e); }
            finally { btn.Busy = false; r?.Update(); }
        };
        r = new Region(() => U.Callout("sliders", L.T("gpu.npiTitle"), installed ? (state != null ? L.T("gpu.npiReady") : L.T("gpu.npiNeedsRead")) : L.T("gpu.npiMissing"), action: btn));
        return r;
    }

    // ------------------------------------------------------------------ driver library

    sealed class DriverLibrary : ContentControl
    {
        DriverList? _data;
        string? _err, _busy;
        readonly Dictionary<string, string> _selected = new();
        readonly Dictionary<string, (long Got, long Total)> _progress = new();
        readonly Dictionary<string, CancellationTokenSource> _cts = new();
        readonly Dictionary<string, string> _stage = new();

        public DriverLibrary() { Focusable = false; Content = new Spinner(22) { Margin = new Thickness(30) }; Load(); }

        async void Load()
        {
            try { _data = await Drivers.List(); _err = null; }
            catch (Exception e) { _err = State.ErrorText(e); }
            Render();
        }

        static bool Older(string a, string? b) =>
            b != null && double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && x < y;

        void Render()
        {
            if (_err != null) { Content = U.Empty("error", L.T("drivers.loadFailed"), _err, new Btn(L.T("common.retry"), "refresh", BtnKind.Secondary, Load)); return; }
            if (_data == null) return;
            if (_data.Drivers.Count == 0) { Content = U.Empty("download", L.T("drivers.none")); return; }
            var col = new StackPanel();
            void Add(UIElement e) { if (col.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(0, 14, 0, 0); col.Children.Add(e); }
            Add(U.Callout("shield", L.T("drivers.secureTitle"), L.T("drivers.secureBody"), action: U.Chip($"{L.T("drivers.current")}: {_data.Current ?? "-"}")));

            foreach (var family in _data.Drivers.GroupBy(d => d.Entry.Name))
            {
                var versions = family.ToList();
                var d = versions.FirstOrDefault(v => _selected.TryGetValue(family.Key, out var s) && v.Entry.Id == s) ?? versions[0];
                var e = d.Entry;
                var tags = U.Row(6, U.Chip(L.T("drivers.kind." + e.Kind)), e.Tier != Tier.Member ? U.TierBadge(e.Tier, true) : null, U.Chip(L.Date(e.ReleaseDate), "clock"),
                    e.SizeBytes is > 0 ? U.Chip(L.Bytes(e.SizeBytes.Value)) : null, U.StatusPill(d.Installed ? TweakStatus.Applied : TweakStatus.NotApplied));
                var title = U.Col(6, U.Row(8, U.Txt(e.Name, 16, Theme.Text, FontWeights.SemiBold), U.Txt(e.Version, 16, Theme.Muted, FontWeights.SemiBold)), tags);
                var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                void A(UIElement x) { if (actions.Children.Count > 0 && x is FrameworkElement fe) fe.Margin = new Thickness(8, 0, 0, 0); actions.Children.Add(x); }
                if (versions.Count > 1)
                    A(new Dropdown<string>(versions.Select(v => (v.Entry.Id, $"{v.Entry.Version} · {L.Date(v.Entry.ReleaseDate)}" + (v.Installed ? $" ({L.T("drivers.isInstalled")})" : ""))), e.Id,
                        id => { _selected[family.Key] = id; Render(); }, 230));
                if (_stage.TryGetValue(e.Id, out var st))
                {
                    if (st == "download" && _progress.TryGetValue(e.Id, out var p))
                    {
                        A(U.Muted(L.T("drivers.stage.download"), 12, false));
                        A(new Progress(p.Total > 0 ? (double)p.Got / p.Total : 0.05) { Width = 140 });
                        A(U.Muted(L.Bytes(p.Got) + (p.Total > 0 ? " / " + L.Bytes(p.Total) : ""), 12, false));
                    }
                    else A(U.Row(8, new Spinner(14), U.Muted(L.T("drivers.stage." + st), 12, false)));
                    if (st is "download" or "extract" or "debloat")
                        A(new Btn(L.T("common.cancel"), "close", BtnKind.Ghost, () => { if (_cts.TryGetValue(e.Id, out var c)) c.Cancel(); }));
                }
                else if (_stage.TryGetValue(e.Id, out var stage))
                {
                    A(new Spinner(16));
                    A(U.Muted(stage, 12, false));
                }
                else if (d.Installed) A(U.Chip(L.T("drivers.isInstalled"), "check", Theme.Text));
                else
                {
                    var rollback = Older(e.Version, _data.Current);
<<<<<<< Updated upstream
                    A(new Btn(L.T(rollback ? "drivers.cleanRollback" : "drivers.cleanInstall"), "play", BtnKind.Primary, () => CleanInstall(d, rollback)) { Busy = _busy == e.Id, IsEnabled = _busy == null });
=======
                    A(new Btn(L.T(rollback ? "drivers.rollback" : "drivers.cleanInstall"), rollback ? "undo" : "download", BtnKind.Primary, () => CleanInstall(d, rollback)) { Busy = _busy == e.Id, IsEnabled = _busy == null || _busy == e.Id });
>>>>>>> Stashed changes
                    if (d.Downloaded) A(new Btn(null, "trash", BtnKind.Ghost, () => { Drivers.DeleteDownload(e.Id); Load(); }) { ToolTip = L.T("drivers.deleteDownload") });
                }

                var head = U.Split(U.Row(14, U.IconTile("gpu", 44, 20), title), actions);
                var specs = U.Kv(U.KvText(L.T("drivers.gpus"), e.SupportedGpus), U.KvText(L.T("drivers.windows"), e.SupportedWindows), U.KvText(L.T("drivers.signer"), e.Signer),
                    U.KvText("SHA-256", string.IsNullOrEmpty(e.Sha256) ? L.T("drivers.signatureOnly") : e.Sha256!, mono: true));
                var changelog = U.Collapsible(L.T("drivers.changelog"), new TextBlock { Text = L.Loc(e.Changelog), Foreground = Theme.Text2, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
                var body = U.Col(12, U.Txt(L.Loc(e.Description), 13, Theme.Text2, wrap: true), specs, changelog);
                body.Margin = new Thickness(58, 14, 0, 0);
                Add(U.Box(U.Col(0, head, body), pad: new Thickness(20)));
            }

            if (_data.History.Count > 0)
                Add(U.Card(L.T("drivers.history"), "clock", U.Col(2, _data.History.Select(h =>
                    (UIElement)U.ListRow("check", h.Version, L.FromMs(h.Ts) + (h.From != null ? $" · {L.T("drivers.from")} {h.From}" : ""))).ToArray())));
            Content = col;
        }

<<<<<<< Updated upstream
        /// <summary>
        /// Clean install in one go: download, extract and strip the bloat in the background, then only NVIDIA's
        /// progress window is shown while the driver installs.
        /// </summary>
        async void CleanInstall(DriverRow d, bool rollback)
        {
            var body = Overlay.Bullets(new[] { L.T("drivers.cleanStep1"), L.T("drivers.cleanStep2"), L.T("drivers.cleanStep3"), L.T("drivers.installStep3") }, L.T("drivers.cleanBody"));
            if (!await Overlay.Confirm(L.T(rollback ? "drivers.rollbackTitle" : "drivers.installTitle", ("v", d.Entry.Version)), body, L.T(rollback ? "drivers.cleanRollback" : "drivers.cleanInstall"))) return;
            var id = d.Entry.Id;
            var cts = new CancellationTokenSource();
            _cts[id] = cts; _busy = id; _stage[id] = "download"; _progress[id] = (0, d.Entry.SizeBytes ?? 0);
            Render();
            var last = DateTime.MinValue;
            var progress = new Progress<(long Got, long Total)>(p => { _progress[id] = p; if ((DateTime.Now - last).TotalMilliseconds > 400) { last = DateTime.Now; Render(); } });
            var stage = new Progress<string>(s => { _stage[id] = s; Render(); });
            try
            {
                await Drivers.PrepareClean(id, stage, progress, cts.Token);
                _stage[id] = "install"; Render();
                var r = await Drivers.Install(id);
                if (r.Ok) Overlay.Toast(ToastKind.Success, L.T("drivers.installed", ("v", d.Entry.Version)), L.T("toast.needsReboot"));
=======
        /// <summary>One click: confirm, download (in the app), strip the bloat (invisible), then show only NVIDIA's setup.</summary>
        async void CleanInstall(DriverRow d, bool rollback)
        {
            var e = d.Entry; var id = e.Id;
            var body = Overlay.Bullets(new[] { L.T("drivers.cleanStep1"), L.T("drivers.cleanStep2"), L.T("drivers.cleanStep3"), L.T("drivers.installStep3") }, L.T("drivers.cleanBody"));
            if (!await Overlay.Confirm(L.T(rollback ? "drivers.rollbackTitle" : "drivers.installTitle", ("v", e.Version)), body, L.T(rollback ? "drivers.rollback" : "drivers.cleanInstall"))) return;
            var cts = new CancellationTokenSource();
            _cts[id] = cts; _busy = id;
            try
            {
                if (!d.Downloaded)
                {
                    _progress[id] = (0, e.SizeBytes ?? 0); Render();
                    var last = DateTime.MinValue;
                    var progress = new Progress<(long Got, long Total)>(p => { if (!_progress.ContainsKey(id)) return; _progress[id] = p; if ((DateTime.Now - last).TotalMilliseconds > 400) { last = DateTime.Now; Render(); } });
                    await Drivers.Download(id, progress, cts.Token);
                    _progress.Remove(id);
                }
                _stage[id] = L.T("drivers.stageClean"); Render();
                await Drivers.Prepare(id, cts.Token);
                _stage[id] = L.T("drivers.stageSetup"); Render();
                var r = await Drivers.Install(id);
                if (r.Ok) Overlay.Toast(ToastKind.Success, L.T("drivers.installed", ("v", e.Version)), L.T("toast.needsReboot"));
>>>>>>> Stashed changes
                else Overlay.Toast(ToastKind.Warning, L.T("drivers.installUnconfirmed"), L.T("drivers.activeIs", ("v", r.Active ?? "?")));
                await State.LoadSystem(true);
            }
            catch (OperationCanceledException) { }
<<<<<<< Updated upstream
            catch (Exception e) { Overlay.Error(e, L.T("drivers.cleanFailed")); }
            finally { _stage.Remove(id); _progress.Remove(id); _cts.Remove(id); _busy = null; Load(); }
=======
            catch (Exception ex) { Overlay.Error(ex, L.T("drivers.cleanFailed")); }
            finally { _progress.Remove(id); _stage.Remove(id); _cts.Remove(id); _busy = null; Load(); }
>>>>>>> Stashed changes
        }
    }
}
