using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App.Pages;

public sealed class DebloatPage : PageBase
{
    string _tab = "tweaks";
    Region? _body;
    TweakList? _list;

    public override void Build()
    {
        _list = new TweakList("debloat");
        Pin(U.PageHeader("debloat", L.T("nav.debloat"), L.T("debloat.subtitle")));
        Region? tabs = null, tools = null;
        tabs = new Region(() => new Tabs(new (string, string, string?, bool)[]
        {
            ("tweaks", L.T("debloat.tabTweaks"), null, false), ("apps", L.T("debloat.tabApps"), null, false),
            ("startup", L.T("debloat.tabStartup"), null, false), ("features", L.T("debloat.tabFeatures"), null, false),
        }, _tab, id => { _tab = id; tabs!.Update(); tools!.Update(); _body!.Update(); }));
        Pin(tabs);
        tools = new Region(() => _tab == "tweaks" ? Detach(_list.Toolbar) : null);
        Pin(tools);
        _body = new Region(() => _tab switch
        {
            "apps" => new AppsPanel(),
            "startup" => new StartupPanel(),
            "features" => new FeaturesPanel(),
            _ => _list,
        });
        Add(_body);
        On(() => State.Changed += _list.Update, () => State.Changed -= _list.Update);
    }

    static UIElement Detach(FrameworkElement e)
    {
        if (e.Parent is ContentControl c) c.Content = null;
        return e;
    }

    // ------------------------------------------------------------------ preinstalled apps

    sealed class AppsPanel : ContentControl
    {
        List<AppxApp>? _apps;
        readonly HashSet<string> _sel = new();
        string _q = "";
        bool _onlyKnown = true, _busy;
        readonly Region _list;
        readonly Btn _remove;

        public AppsPanel()
        {
            _remove = new Btn(L.T("debloat.removeN", ("n", 0)), "trash", BtnKind.Danger) { IsEnabled = false };
            _remove.Click += Remove;
            _list = new Region(List);
            var actions = new UIElement[] { new SearchBox(null, q => { _q = q; _list.Update(); }), new Check(true, L.T("debloat.onlyKnown"), v => { _onlyKnown = v; _list.Update(); }), _remove };
            var body = U.Col(14, U.Muted(L.T("debloat.appsDesc")), _list);
            Content = U.Card(L.T("debloat.appsTitle"), "layers", body, actions);
            Load();
        }

        Dictionary<string, KnownApp> Known => (State.Catalog?.KnownApps ?? new()).GroupBy(k => k.Id.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());

        async void Load()
        {
            try { _apps = await Apps.ListApps(); }
            catch (Exception e) { Overlay.Error(e, L.T("debloat.appsLoadFailed")); _apps = new(); }
            _list.Update();
        }

        List<AppxApp> Visible()
        {
            var known = Known;
            return (_apps ?? new()).Where(a => (!_onlyKnown || known.ContainsKey(a.Name.ToLowerInvariant()) || a.Removed)
                && (_q.Length == 0 || a.Name.Contains(_q, StringComparison.OrdinalIgnoreCase) || L.Loc(known.GetValueOrDefault(a.Name.ToLowerInvariant())?.Name).Contains(_q, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        List<AppxApp> Selected() => Visible().Where(a => _sel.Contains(a.FullName) && !a.Removed).ToList();

        UIElement List()
        {
            var n = Selected().Count;
            _remove.Text = L.T("debloat.removeN", ("n", n));
            _remove.IsEnabled = n > 0 && !_busy;
            if (_apps == null) return new Spinner(22) { Margin = new Thickness(30) };
            var list = Visible();
            if (list.Count == 0) return U.Empty("checkCircle", L.T("common.noResults"));
            var known = Known;
            var col = new StackPanel();
            foreach (var a in list)
            {
                var k = known.GetValueOrDefault(a.Name.ToLowerInvariant());
                var name = k != null ? L.Loc(k.Name) : a.Name;
                var title = U.Row(8, U.Txt(name, 13, Theme.Text, FontWeights.SemiBold), k?.Recommended == true ? U.Chip(L.T("debloat.safeToRemove"), "star") : null);
                var text = U.Col(2, title, U.Txt($"{a.Name} · {a.Version} · {a.Publisher}", 11.5, Theme.Muted));
                UIElement left = a.Removed ? text : U.Row(12, new Check(_sel.Contains(a.FullName), null, v => { if (v) _sel.Add(a.FullName); else _sel.Remove(a.FullName); _list.Update(); }), text);
                UIElement right;
                if (a.Removed)
                {
                    var r = new Btn(L.T("debloat.restore"), "undo", BtnKind.Ghost) { Busy = _busy };
                    r.Click += () => Restore(a);
                    right = r;
                }
                else right = Installed();
                var row = U.Split(left, right);
                row.Margin = new Thickness(0, 8, 0, 8);
                if (a.Removed) row.Opacity = 0.75;
                if (col.Children.Count > 0) col.Children.Add(new Border { Height = 1, Background = Theme.Line });
                col.Children.Add(row);
            }
            return col;
        }

        static UIElement Installed() => U.Chip(L.T("debloat.installed"), "check", Theme.Text2);

        async void Remove()
        {
            var sel = Selected();
            if (sel.Count == 0) return;
            var known = Known;
            var ok = await Overlay.Confirm(L.T("debloat.removeTitle", ("n", sel.Count)), Overlay.Bullets(sel.Select(a => known.TryGetValue(a.Name.ToLowerInvariant(), out var k) ? L.Loc(k.Name) : a.Name), L.T("debloat.removeBody")), L.T("debloat.remove"), danger: true);
            if (!ok) return;
            _busy = true; _list.Update();
            try
            {
                var r = await Apps.RemoveApps(sel);
                var failed = r.Where(x => !x.Ok).ToList();
                Overlay.Toast(failed.Count > 0 ? ToastKind.Warning : ToastKind.Success, L.T("debloat.removed", ("n", r.Count - failed.Count)), failed.Count > 0 ? string.Join("\n", failed.Select(f => $"{f.Id}: {f.Error}")) : null);
                _sel.Clear();
                _apps = await Apps.ListApps();
            }
            catch (Exception e) { Overlay.Error(e); }
            finally { _busy = false; _list.Update(); }
        }

        async void Restore(AppxApp a)
        {
            _busy = true; _list.Update();
            try
            {
                var ok = await Apps.RestoreApp(a);
                Overlay.Toast(ok ? ToastKind.Success : ToastKind.Info, ok ? L.T("debloat.restored", ("name", a.Name)) : L.T("debloat.restoreStore"));
                _apps = await Apps.ListApps();
            }
            catch (Exception e) { Overlay.Error(e); }
            finally { _busy = false; _list.Update(); }
        }
    }

    // ------------------------------------------------------------------ startup apps

    sealed class StartupPanel : ContentControl
    {
        List<StartupItem>? _items;
        string? _busy;
        readonly Region _list;

        public StartupPanel()
        {
            _list = new Region(List);
            var refresh = new Btn(L.T("common.refresh"), "refresh", BtnKind.Ghost);
            refresh.Click += Load;
            Content = U.Card(L.T("startup.title"), "power", U.Col(14, U.Muted(L.T("startup.desc")), _list), refresh);
            Load();
        }

        async void Load()
        {
            try { _items = await Apps.ListStartup(); }
            catch (Exception e) { Overlay.Error(e); _items = new(); }
            _list.Update();
        }

        UIElement List()
        {
            if (_items == null) return new Spinner(22) { Margin = new Thickness(30) };
            if (_items.Count == 0) return U.Empty("power", L.T("startup.none"));
            var col = new StackPanel();
            foreach (var it in _items)
            {
                var tg = new Toggle(it.Enabled, null, it.Name) { Busy = _busy == it.Id };
                tg.Changed += v => Set(it, v);
                var src = U.Chip(L.T("startup.src." + it.Source), it.Admin ? "shield" : null);
                if (it.Admin) src.ToolTip = L.T("cleanup.adminNote");
                var row = U.ListRow("power", it.Name, null, U.Row(12, src, tg));
                var cmd = U.Mono(it.Command, 11);
                cmd.Margin = new Thickness(42, -4, 0, 6);
                if (col.Children.Count > 0) col.Children.Add(new Border { Height = 1, Background = Theme.Line });
                col.Children.Add(U.Col(0, row, cmd));
            }
            return col;
        }

        async void Set(StartupItem it, bool on)
        {
            if (!on && Regex.IsMatch(it.Name + it.Command, "security|defender|windowsdefender|securityhealth", RegexOptions.IgnoreCase))
            {
                if (!await Overlay.Confirm(L.T("startup.securityTitle"), L.T("startup.securityBody"), L.T("startup.disableAnyway"), danger: true)) return;
            }
            _busy = it.Id; _list.Update();
            try
            {
                await Apps.SetStartup(it, on);
                Overlay.Toast(ToastKind.Success, L.T(on ? "startup.enabled" : "startup.disabled", ("name", it.Name)));
                _items = await Apps.ListStartup();
            }
            catch (Exception e) { Overlay.Error(e); }
            finally { _busy = null; _list.Update(); }
        }
    }

    // ------------------------------------------------------------------ optional features

    sealed class FeaturesPanel : ContentControl
    {
        List<OptionalFeature>? _items;
        string? _busy;
        string _q = "";
        readonly Region _list;

        public FeaturesPanel()
        {
            _list = new Region(List);
            Content = U.Card(L.T("features.title"), "windows", U.Col(14, U.Muted(L.T("features.desc")), _list), new SearchBox(null, q => { _q = q; _list.Update(); }));
            Load();
        }

        async void Load()
        {
            try { _items = await Apps.ListFeatures(); }
            catch (Exception e) { Overlay.Error(e); _items = new(); }
            _list.Update();
        }

        UIElement List()
        {
            if (_items == null) return new Spinner(22) { Margin = new Thickness(30) };
            var col = new StackPanel();
            foreach (var f in _items.Where(f => _q.Length == 0 || (f.Caption + f.Name).Contains(_q, StringComparison.OrdinalIgnoreCase)))
            {
                var tg = new Toggle(f.State == "enabled", null, f.Caption) { Busy = _busy == f.Name, IsEnabled = _busy == null || _busy == f.Name };
                tg.Changed += v => Set(f, v);
                var row = U.Split(U.Col(2, U.Txt(f.Caption, 13, Theme.Text, FontWeights.SemiBold), U.Mono(f.Name, 11)), tg);
                row.Margin = new Thickness(0, 8, 0, 8);
                if (col.Children.Count > 0) col.Children.Add(new Border { Height = 1, Background = Theme.Line });
                col.Children.Add(row);
            }
            return col;
        }

        async void Set(OptionalFeature f, bool on)
        {
            if (!await Overlay.Confirm(L.T(on ? "features.enableTitle" : "features.disableTitle", ("name", f.Caption)), L.T("features.body"))) return;
            _busy = f.Name; _list.Update();
            try
            {
                var restart = await Apps.SetFeature(f.Name, on);
                Overlay.Toast(ToastKind.Success, L.T(on ? "features.enabled" : "features.disabled", ("name", f.Caption)), restart ? L.T("toast.needsReboot") : null);
                _items = await Apps.ListFeatures();
            }
            catch (Exception e) { Overlay.Error(e); }
            finally { _busy = null; _list.Update(); }
        }
    }
}
